using System;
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
        [SerializeField] string defaultEncounterId = "enc_sector01_rust";
        [SerializeField] bool autoStartOnSessionReady = true;
        [SerializeField] Vector2 spawnAreaX = new Vector2(-6.5f, 6.5f);
        [SerializeField] Vector2 spawnAreaZ = new Vector2(8.5f, 18.5f);

        [Header("场景引用")]
        [SerializeField] PlayerActor player;
        [SerializeField] BattleSettlementPanelController settlementPanel;

        static readonly string[] EncounterCycle =
        {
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

        /// <summary>沙盒便捷：切到上一个战斗节点（与 StartNextEncounter 反向循环），方便快速验证不同遭遇。</summary>
        public void StartPreviousEncounter()
        {
            string cur = _currentDef != null ? _currentDef.encounterId : defaultEncounterId;
            int idx = Array.IndexOf(EncounterCycle, cur);
            if (idx < 0) idx = 0;
            string prev = EncounterCycle[(idx - 1 + EncounterCycle.Length) % EncounterCycle.Length];
            StartEncounter(prev);
        }

        /// <summary>当前遭遇 ID（无激活遭遇时回退默认），供调试 HUD 显示战斗节点。</summary>
        public string CurrentEncounterId => _currentDef != null ? _currentDef.encounterId : defaultEncounterId;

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
            Debug.Log($"[SOA Encounter] 波次开始：{evt.waveId} ({evt.index + 1}/{enc.waves.Count}) 数量={evt.monsterCount} 精英={evt.isElite} 首领={evt.isBoss}");
            if (evt.isBoss) CombatFeedbackBus.RaiseCameraShake(0.45f, 0.35f);

            int spawnIdx = 0;
            int total = Mathf.Max(1, evt.monsterCount);
            foreach (var wm in wave.monsters)
            {
                var monDef = _session.Db.Monster(wm.monsterId);
                if (monDef == null)
                    Debug.LogWarning($"[SOA Encounter] 波次 {evt.waveId} 引用了缺失的怪物配置 '{wm.monsterId}'，使用安全回退外观与默认数值刷出（不再抛空引用）。");
                for (int i = 0; i < wm.count; i++)
                {
                    SpawnMonster(monDef, wm.monsterId, wave.isElite, wave.isBoss, spawnIdx++, total);
                }
            }
        }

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

        void SpawnMonster(MonsterDef def, string monsterId, bool waveElite, bool waveBoss, int index, int total)
        {
            // 安全回退：怪物配置缺失时，用波次标记推断体型、用 monsterId 作为立绘 key（找不到立绘再回退程序化剪影），
            // 绝不解引用 null def，避免整波刷怪因一个缺表条目崩掉。
            MonsterRank rank = def != null ? def.rank : (waveBoss ? MonsterRank.Boss : waveElite ? MonsterRank.Elite : MonsterRank.Normal);
            string artKey = def != null && !string.IsNullOrEmpty(def.id) ? def.id
                : !string.IsNullOrEmpty(monsterId) ? monsterId : "enemy_unknown";
            bool isBoss = rank == MonsterRank.Boss || waveBoss;
            bool isElite = isBoss || rank == MonsterRank.Elite || waveElite;
            float scale = isBoss ? 2.15f : (isElite ? 1.45f : 1.0f);

            // 扇形/错落分布在主角前方纵深区域
            float t = total <= 1 ? 0.5f : (float)index / (total - 1);
            float x = isBoss ? 0f : Mathf.Lerp(spawnAreaX.x, spawnAreaX.y, t) + UnityEngine.Random.Range(-0.8f, 0.8f);
            float z = isBoss ? 15f : Mathf.Lerp(spawnAreaZ.x, spawnAreaZ.y, (index % 3) / 2f) + UnityEngine.Random.Range(-1.2f, 1.2f);
            Vector3 spawnPos = new Vector3(x, 0f, z);

            var go = new GameObject($"{(isBoss ? "BOSS_" : isElite ? "ELITE_" : "MOB_")}{artKey}_{index}");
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

            // 弱点准星子物体
            var wp = new GameObject("WeakPoint");
            wp.transform.SetParent(go.transform, false);
            wp.transform.localPosition = new Vector3(0f, 1.35f * scale, 0.4f * scale);
            var wpCol = wp.AddComponent<SphereCollider>();
            wpCol.isTrigger = true;
            wpCol.radius = 0.65f * scale;

            // 世界空间弱点标记：细红环（原来是实心红球，会整块挡住怪物与飘字）。
            // 用 SpriteRenderer + 程序化圆环，与脚底阵营光圈同一路径，不新建运行时 Shader / 材质。
            var vis = new GameObject("WeakPointVisual");
            vis.transform.SetParent(wp.transform, false);
            vis.transform.localScale = Vector3.one * (0.55f * scale);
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
            for (int i = _spawnedEnemies.Count - 1; i >= 0; i--)
            {
                if (_spawnedEnemies[i] != null)
                    Destroy(_spawnedEnemies[i].gameObject);
            }
            _spawnedEnemies.Clear();
        }
    }
}
