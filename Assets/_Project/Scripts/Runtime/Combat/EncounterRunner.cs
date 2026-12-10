using System;
using System.Collections;
using System.Collections.Generic;
using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace SOA.Runtime
{
    /// <summary>
    /// 遭遇与波次运行时驱动器：
    /// - 调用 GameSession.StartEncounter(encounterId) 并每帧驱动 WaveController.Tick(dt)；
    /// - 监听 EventBus 的 EncounterStarted / WaveStarted / WaveCleared / EncounterCompleted / EncounterFailed；
    /// - 按波次配置生成 2.5D Billboard EnemyActor（区分普通/精英/首领视觉与体型），击杀时回报 NotifyMonsterKilled(1)；
    /// - 遭遇结束（胜利/撤退/团灭）时调用 GameSession.SettleEncounter(...) 并将 BattleSettlementResult 交由结算面板展示。
    /// </summary>
    public class EncounterRunner : MonoBehaviour
    {
        [Header("遭遇配置")]
        [Tooltip("开局默认启动的遭遇 ID（对应 StreamingAssets/Config/encounters.json）")]
        [SerializeField] string defaultEncounterId = "enc_mutant_sandbox";
        [SerializeField] bool autoStartOnSessionReady = true;
        [SerializeField] Vector2 spawnAreaX = new Vector2(-7.5f, 7.5f);
        [SerializeField] Vector2 spawnAreaZ = new Vector2(26f, 36f);   // 远景出生（在索敌范围内，一出现就交火），向中景推进停靠

        [Header("场景引用")]
        [SerializeField] PlayerActor player;
        [SerializeField] BattleSettlementPanelController settlementPanel;

        static readonly string[] EncounterCycle =
        {
            "enc_mutant_sandbox",
            "enc_sector01_rust",
            "enc_safehouse_outpost",
            "enc_sector02_spore",
            "enc_sector03_subway",
            "enc_sector04_foundry",
            "enc_sector05_blacksun"
        };

        GameSession _session;
        WaveController _waveController;
        EncounterDef _currentDef;
        bool _settled;
        int _spawnEpoch;   // 每次清场/重开/新遭遇自增，令仍在排队的错峰刷怪协程失效
        readonly List<EnemyActor> _spawnedEnemies = new List<EnemyActor>();

        public WaveController ActiveWaveController => _waveController;
        public EncounterDef CurrentEncounterDef => _currentDef;
        public bool IsEncounterActive => _waveController != null && !_waveController.IsTerminal && _waveController.State != EncounterState.NotStarted;

        void OnEnable()
        {
            GameBootstrap.SessionReady += BindSession;
            if (GameBootstrap.Session != null) BindSession(GameBootstrap.Session);
        }

        void OnDisable()
        {
            GameBootstrap.SessionReady -= BindSession;
            UnbindSession();
        }

        void BindSession(GameSession s)
        {
            UnbindSession();
            _session = s;
            if (_session == null) return;

            _session.Bus.Subscribe<EncounterStarted>(OnEncounterStarted);
            _session.Bus.Subscribe<WaveStarted>(OnWaveStarted);
            _session.Bus.Subscribe<WaveCleared>(OnWaveCleared);
            _session.Bus.Subscribe<EncounterCompleted>(OnEncounterCompleted);
            _session.Bus.Subscribe<EncounterFailed>(OnEncounterFailed);

            if (autoStartOnSessionReady && !string.IsNullOrEmpty(defaultEncounterId))
                StartEncounter(defaultEncounterId);
        }

        void UnbindSession()
        {
            if (_session == null) return;
            _session.Bus.Unsubscribe<EncounterStarted>(OnEncounterStarted);
            _session.Bus.Unsubscribe<WaveStarted>(OnWaveStarted);
            _session.Bus.Unsubscribe<WaveCleared>(OnWaveCleared);
            _session.Bus.Unsubscribe<EncounterCompleted>(OnEncounterCompleted);
            _session.Bus.Unsubscribe<EncounterFailed>(OnEncounterFailed);
            _session = null;
        }

        void Update()
        {
            if (_waveController == null || _waveController.IsTerminal) return;
            _waveController.Tick(Time.deltaTime);
        }

        // ======================= 外部控制接口 =======================

        public void StartEncounter(string encounterId)
        {
            if (_session == null || string.IsNullOrEmpty(encounterId)) return;

            CleanupSpawnedEnemies();
            _settled = false;
            _currentDef = _session.Db.Encounter(encounterId);

            // 若主角刚倒下重开，恢复满血与位置
            if (_session.Player.IsDead)
                _session.Player.hp = _session.Player.maxHp;
            if (player != null)
                player.transform.position = new Vector3(0f, 0.05f, 0f);

            // 注意：StartEncounter 内部会同步调用 Begin() 并广播 EncounterStarted / WaveStarted
            _waveController = _session.StartEncounter(encounterId);
        }

        public void RetryCurrentEncounter()
        {
            string id = _currentDef != null ? _currentDef.encounterId : defaultEncounterId;
            StartEncounter(id);
        }

        public void StartNextEncounter()
        {
            string cur = _currentDef != null ? _currentDef.encounterId : defaultEncounterId;
            int idx = Array.IndexOf(EncounterCycle, cur);
            string next = EncounterCycle[(idx + 1) % EncounterCycle.Length];
            StartEncounter(next);
        }

        public void TriggerRetreat()
        {
            if (!IsEncounterActive) return;
            _waveController.Abort(EncounterOutcome.Retreat);
        }

        public void TriggerWipe()
        {
            if (!IsEncounterActive) return;
            _waveController.Abort(EncounterOutcome.Wipe);
        }

        public float RemainingSurviveSeconds()
        {
            if (_currentDef == null || _waveController == null) return 0f;
            if (_currentDef.clearCondition != EncounterClearCondition.SurviveDuration) return 0f;
            return Mathf.Max(0f, _currentDef.clearDuration - _waveController.Elapsed);
        }

        // ======================= EventBus 回调 =======================

        void OnEncounterStarted(EncounterStarted evt)
        {
            Debug.Log($"[SOA Encounter] 遭遇开始：{evt.encounterId} (Zone: {evt.zoneId})");
        }

        void OnWaveStarted(WaveStarted evt)
        {
            if (_session == null) return;
            var enc = _session.Db.Encounter(evt.encounterId);
            if (enc == null || evt.index < 0 || evt.index >= enc.waves.Count) return;

            var wave = enc.waves[evt.index];
            Debug.Log($"[SOA Encounter] 波次开始：{evt.waveId} ({evt.index + 1}/{enc.waves.Count}) 数量={evt.monsterCount} 精英={evt.isElite} 首领={evt.isBoss} 编队={wave.formation} 错峰={wave.spawnStagger:0.00}s");
            if (evt.isBoss) CombatFeedbackBus.RaiseCameraShake(0.45f, 0.35f);

            // 把本波所有怪物（含不同种类、不同数量）摊平成一个刷怪清单，整波一次性编队同屏生成，
            // 不再“杀一只出一只”。站位由 Core 的 WaveFormationResolver 产出归一化槽位，这里只做坐标映射与轻微抖动。
            var queue = new List<(MonsterDef def, string id)>();
            foreach (var wm in wave.monsters)
            {
                var monDef = _session.Db.Monster(wm.monsterId);
                if (monDef == null)
                    Debug.LogWarning($"[SOA Encounter] 波次 {evt.waveId} 引用了缺失的怪物配置 '{wm.monsterId}'，使用安全回退外观与默认数值刷出（不再抛空引用）。");
                for (int i = 0; i < Mathf.Max(0, wm.count); i++) queue.Add((monDef, wm.monsterId));
            }

            int total = queue.Count;
            if (total == 0) return;

            var slots = WaveFormationResolver.Resolve(total, wave.formation, wave.depthBias);
            float stagger = Mathf.Max(0f, wave.spawnStagger);

            // 首领波：只有首领级怪物才算首领（从天而降、居中落位）；随行小怪按编队槽位从两侧进场，
            // 不再全部被当成首领挤到同一个落点（旧逻辑会让护卫小怪也从天上砸到首领正中间）。
            var ranks = new MonsterRank[total];
            for (int i = 0; i < total; i++) ranks[i] = queue[i].def != null ? queue[i].def.rank : MonsterRank.Normal;
            var bossFlags = MonsterStaging.ResolveBossUnits(ranks, wave.isBoss);

            if (stagger <= 0f)
            {
                for (int i = 0; i < total; i++)
                    SpawnMonster(queue[i].def, queue[i].id, wave.isElite, bossFlags[i], SlotToWorld(slots[i], bossFlags[i], wave.isBoss));
            }
            else
            {
                StartCoroutine(SpawnStaggered(queue, slots, wave.isElite, bossFlags, wave.isBoss, stagger, _spawnEpoch));
            }
        }

        IEnumerator SpawnStaggered(List<(MonsterDef def, string id)> queue, FormationSlot[] slots,
            bool waveElite, bool[] bossFlags, bool bossWave, float stagger, int epoch)
        {
            for (int i = 0; i < queue.Count; i++)
            {
                // 清场/重开/遭遇切换会自增 _spawnEpoch，令本协程安全失效，避免往已结束的遭遇里继续刷怪。
                if (epoch != _spawnEpoch || _session == null) yield break;
                SpawnMonster(queue[i].def, queue[i].id, waveElite, bossFlags[i], SlotToWorld(slots[i], bossFlags[i], bossWave));
                if (i < queue.Count - 1) yield return new WaitForSeconds(stagger);
            }
        }

        /// <summary>归一化编队槽位 → 世界刷怪坐标；Boss 永远居中靠后单刷；首领波的随行小怪左右交替分到两翼，避开首领躯干通道。</summary>
        Vector3 SlotToWorld(FormationSlot slot, bool isBoss, bool bossWave = false)
        {
            if (isBoss) return new Vector3(0f, 0f, 15f);
            float x = Mathf.Lerp(spawnAreaX.x, spawnAreaX.y, (slot.lateral + 1f) * 0.5f) + UnityEngine.Random.Range(-0.6f, 0.6f);
            float z = Mathf.Lerp(spawnAreaZ.x, spawnAreaZ.y, slot.depth) + UnityEngine.Random.Range(-0.8f, 0.8f);
            if (bossWave)
            {
                float side = (slot.order % 2 == 0) ? -1f : 1f;
                x = side * Mathf.Lerp(escortLaneMinX, spawnAreaX.y, Mathf.Abs(slot.lateral) * 0.5f + UnityEngine.Random.Range(0f, 0.25f));
            }
            return new Vector3(x, 0f, z);
        }

        [Tooltip("首领波随行小怪离中线的最小横向距离（米），保证不挡首领躯干")]
        [SerializeField] float escortLaneMinX = 4f;

        void OnWaveCleared(WaveCleared evt)
        {
            Debug.Log($"[SOA Encounter] 波次清空：{evt.waveId} (index={evt.index})");
        }

        void OnEncounterCompleted(EncounterCompleted evt)
        {
            FinishAndSettle(evt.encounterId, evt.outcome);
        }

        void OnEncounterFailed(EncounterFailed evt)
        {
            FinishAndSettle(evt.encounterId, evt.outcome);
        }

        void FinishAndSettle(string encounterId, EncounterOutcome outcome)
        {
            if (_settled || _session == null) return;
            _settled = true;

            CleanupSpawnedEnemies();
            var enc = _session.Db.Encounter(encounterId);

            // 团灭前检测是否已有未取回的旧遗骸行囊（再次团灭将覆盖旧行囊）
            bool corpseBagOverwritten = outcome == EncounterOutcome.Wipe && _session.PendingCorpseBag.pending;

            var rng = new SystemRandom(Environment.TickCount ^ encounterId.GetHashCode());
            // Core 的 SettleEncounter 已自动将非团灭奖励入账 Session.Inventory，或将团灭掉落写入 Session.PendingCorpseBag
            var result = _session.SettleEncounter(encounterId, outcome, rng);
            CombatFeedbackBus.RaiseCurrencyChanged();

            Debug.Log($"[SOA Encounter] 战斗结算：{encounterId} -> {outcome} | 魂质 +{result.grantedRewards.soulEssence} | 道具种类 {result.grantedRewards.items.Count} | 安全屋解锁={result.safehouseAdvanced} | 覆盖旧遗骸={corpseBagOverwritten}");

            if (settlementPanel != null)
                settlementPanel.Show(enc, result, corpseBagOverwritten);
        }

        // ======================= 刷怪与清理 =======================

        void SpawnMonster(MonsterDef def, string monsterId, bool waveElite, bool waveBoss, Vector3 spawnPos)
        {
            // 安全回退：怪物配置缺失时，用波次标记推断体型、用 monsterId 作为立绘 key（找不到立绘再回退程序化剪影），
            // 绝不解引用 null def，避免整波刷怪因一个缺表条目崩掉。
            MonsterRank rank = def != null ? def.rank : (waveBoss ? MonsterRank.Boss : waveElite ? MonsterRank.Elite : MonsterRank.Normal);
            string artKey = def != null && !string.IsNullOrEmpty(def.id) ? def.id
                : !string.IsNullOrEmpty(monsterId) ? monsterId : "enemy_unknown";
            bool isBoss = rank == MonsterRank.Boss || waveBoss;
            bool isElite = isBoss || rank == MonsterRank.Elite || waveElite;
            float scale = isBoss ? 2.15f : (isElite ? 1.45f : 1.0f);

            var go = new GameObject($"{(isBoss ? "BOSS_" : isElite ? "ELITE_" : "MOB_")}{artKey}_{_spawnedEnemies.Count}");
            go.transform.position = spawnPos;

            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.0f * scale, 0f);
            col.height = 2.0f * scale;
            col.radius = 0.55f * scale;

            // 2.5D 立绘外观：优先 art.json 中的去底立绘 + 分部位动效，缺图回退概念图 / 程序化剪影
            //（回退色：首领暗红熔金 / 精英紫金 / 普通灰绿）
            var visualGo = new GameObject("Visual_25D");
            visualGo.transform.SetParent(go.transform, false);
            var view = visualGo.AddComponent<BillboardSpriteView>();
            Color bodyCol = isBoss ? new Color(0.45f, 0.16f, 0.14f)
                : isElite ? new Color(0.34f, 0.20f, 0.38f)
                : new Color(0.24f, 0.30f, 0.22f);
            Color accentCol = isBoss ? new Color(1.0f, 0.42f, 0.12f)
                : isElite ? new Color(0.85f, 0.38f, 0.95f)
                : new Color(0.55f, 0.22f, 0.22f);
            Color eyeCol = isBoss ? new Color(1f, 0.18f, 0.10f) : new Color(0.95f, 0.82f, 0.22f);
            view.Configure(artKey, ActorFaction.Enemy, scale,
                isBoss ? Billboard25D.Archetype.BossTyrant : Billboard25D.Archetype.EnemyGhoul,
                bodyCol, accentCol, eyeCol);
            view.Initialize(artKey);
            // 点击 / 弱点按立绘实际高度摆放（art.json worldHeight 放大后，旧的固定 1.35m 会落在脚上）
            float vh = view.WorldHeight > 0.1f ? view.WorldHeight : 2f * scale;
            float vhov = view.HoverHeight;
            col.center = new Vector3(0f, vhov + vh * 0.5f, 0f);
            col.height = vh;
            col.radius = Mathf.Max(0.55f * scale, vh * 0.22f);

            // 弱点准星子物体（胸口偏上）
            var wp = new GameObject("WeakPoint");
            wp.transform.SetParent(go.transform, false);
            wp.transform.localPosition = new Vector3(0f, vhov + vh * 0.6f, -0.3f);
            var wpCol = wp.AddComponent<SphereCollider>();
            wpCol.isTrigger = true;
            wpCol.radius = Mathf.Max(0.65f * scale, vh * 0.12f);

            // 世界空间弱点标记：细红环（原来是实心红球，会整块挡住怪物与飘字）。
            // 用 SpriteRenderer + 程序化圆环，与脚底阵营光圈同一路径，不新建运行时 Shader / 材质。
            var vis = new GameObject("WeakPointVisual");
            vis.transform.SetParent(wp.transform, false);
            vis.transform.localScale = Vector3.one * Mathf.Max(0.55f * scale, vh * 0.11f);
            var vsr = vis.AddComponent<SpriteRenderer>();
            vsr.sprite = ActorMaterialFactory.FactionRing;
            vsr.color = new Color(1f, 0.24f, 0.18f, 0.9f);
            vsr.sortingOrder = 5;
            vsr.shadowCastingMode = ShadowCastingMode.Off;
            vsr.receiveShadows = false;

            var enemy = go.AddComponent<EnemyActor>();
            enemy.ConfigureFromMonster(def, waveElite, waveBoss, OnMonsterKilled);

            var marker = wp.AddComponent<WeakPointMarker>();
            marker.BindRuntime(enemy, vis);

            _spawnedEnemies.Add(enemy);
        }

        void OnMonsterKilled(EnemyActor enemy)
        {
            _spawnedEnemies.Remove(enemy);
            if (_waveController != null && !_waveController.IsTerminal)
                _waveController.NotifyMonsterKilled(1);
        }

        void CleanupSpawnedEnemies()
        {
            _spawnEpoch++;             // 作废仍在排队的错峰刷怪协程
            StopAllCoroutines();       // 立即停掉未落地的 SpawnStaggered，防止清场后又刷出残留
            for (int i = _spawnedEnemies.Count - 1; i >= 0; i--)
            {
                if (_spawnedEnemies[i] != null)
                    Destroy(_spawnedEnemies[i].gameObject);
            }
            _spawnedEnemies.Clear();
        }
    }
}
