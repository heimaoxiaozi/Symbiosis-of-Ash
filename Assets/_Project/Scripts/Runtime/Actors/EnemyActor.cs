using System;
using System.Collections.Generic;
using SOA.Core.Combat;
using SOA.Core.Data;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// MVP 敌人：追主角、近身攻击、受击闪白与飘字反馈、死亡掉落魂质与变异提取物。
    /// 所有敌人注册到静态列表，供伙伴感知层查询。
    /// </summary>
    public class EnemyActor : MonoBehaviour
    {
        public static readonly List<EnemyActor> All = new List<EnemyActor>();
        static int _nextId = 1;

        [SerializeField] float maxHp = 120f;
        [SerializeField] bool isElite;
        [SerializeField] float moveSpeed = 2.5f;
        [SerializeField] float attackRange = 1.6f;
        [SerializeField] float attackDamage = 12f;
        [SerializeField] int soulReward = 35;

        public int Id { get; private set; }
        public float Hp { get; private set; }
        public float MaxHp => maxHp;
        public bool IsElite => isElite;
        public bool IsBoss { get; private set; }
        public string MonsterId { get; private set; }
        public bool IsAlive => Hp > 0f;
        public float HpRatio => maxHp <= 0f ? 0f : Hp / maxHp;

        Action<EnemyActor> _onKilled;
        bool _managedByEncounter;

        // ---- 交火状态机（点 1/2）：纵深逼近 → 前摇 → 出手 → 收招，规则在 Core ----
        MonsterCombatDef _combat;                 // 本怪交火参数（可空 → 抵达掩体的默认近战）
        MonsterCombatPlanner _planner;
        float _spawnDistance = -1f;               // 出生时与玩家的水平距离，用于归一化推进纵深
        BillboardSpriteView _spriteView;          // 双姿态贴图切换用（可空）

        public void ConfigureFromMonster(MonsterDef def, bool waveElite, bool waveBoss, Action<EnemyActor> onKilled)
        {
            if (def != null)
            {
                MonsterId = def.id;
                maxHp = Mathf.Max(1f, def.baseHp);
                attackDamage = Mathf.Max(1f, def.baseAttack);
                IsBoss = def.rank == MonsterRank.Boss || waveBoss;
                isElite = IsBoss || def.rank == MonsterRank.Elite || waveElite;
                moveSpeed = IsBoss ? 2.1f : (isElite ? 2.5f : 2.9f);
                attackRange = IsBoss ? 2.6f : (isElite ? 2.0f : 1.6f);
                _combat = def.combat;
            }
            // 出手伤害以交火配置的 coverDamage 为准（命中会按架势由掩体或主角承受），缺省回退 baseAttack
            if (_combat != null && _combat.coverDamage > 0f) attackDamage = _combat.coverDamage;
            _planner = new MonsterCombatPlanner(_combat);
            Hp = maxHp;
            _onKilled = onKilled;
            _managedByEncounter = true;
        }

        /// <summary>被打时记录攻击者，给“主角正在挨打”等感知用。</summary>
        public float LastAttackTime { get; private set; } = -99f;

        PlayerActor _player;
        float _flashTimer;
        IActorView _view;
        Renderer[] _renderers;
        Color[] _baseColors;

        void OnEnable()
        {
            Id = _nextId++;
            Hp = maxHp;
            All.Add(this);
        }

        void OnDisable() => All.Remove(this);

        void Start()
        {
            _player = FindAnyObjectByType<PlayerActor>();
            _view = ActorViews.Find(this);
            _spriteView = _view as BillboardSpriteView;
            if (_planner == null) _planner = new MonsterCombatPlanner(_combat); // 未经 Encounter 配置时的默认近战
            if (_player != null)
            {
                var d = _player.transform.position - transform.position; d.y = 0f;
                _spawnDistance = Mathf.Max(attackRange + 0.01f, d.magnitude);
            }
            _renderers = GetComponentsInChildren<Renderer>(true);
            _baseColors = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null && _renderers[i].sharedMaterial != null && _renderers[i].sharedMaterial.HasProperty("_Color"))
                    _baseColors[i] = _renderers[i].sharedMaterial.color;
                else
                    _baseColors[i] = Color.white;
            }
        }

        void Update()
        {
            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.deltaTime;
                if (_flashTimer <= 0f) RestoreTint();
            }

            if (!IsAlive || _player == null || GameBootstrap.Session == null) return;
            float dt = Time.deltaTime;

            var to = _player.transform.position - transform.position;
            to.y = 0f;
            float dist = to.magnitude;
            Vector3 dir = dist > 1e-3f ? to / dist : transform.forward;

            // 推进纵深 0~1：出生点(最远)→抵达玩家/掩体线。作为交火状态机的空间输入。
            float approachDepth = ComputeApproachDepth(dist);
            float attackDepth = _combat != null ? _combat.attackDepth : 1f;

            _planner.Tick(dt, approachDepth);

            // 起手/出手阶段切换到攻击姿态整图（缺差分图时此调用无视觉变化，由下方程序化挥击 + 预警兜底）
            _spriteView?.SetAttackPoseHeld(_planner.ShowAttackPose);

            if (_planner.TelegraphStartedThisTick)
            {
                transform.forward = dir;
                // 前摇预警：缺攻击差分图时的“微抖动 / 高亮”兜底提示（有差分图时换姿态本身即预警）
                if (_spriteView != null) _spriteView.Flash(new Color(1f, 0.55f, 0.15f), Mathf.Max(0.12f, (_combat?.telegraphSeconds ?? 0.6f) * 0.5f));
            }

            if (_planner.StaggeredThisTick)
            {
                _spriteView?.SetAttackPoseHeld(false);
                TriggerHitFlash(false);
            }

            if (_planner.FiredThisTick)
            {
                // 出手结算：转向目标、播放挥击/扑咬、对掩体或主角结算一次伤害、按体型镜头反馈
                LastAttackTime = Time.time;
                transform.forward = dir;
                _view?.TriggerAttack(_player.transform.position);
                _player.ReceiveHit(attackDamage);
                CombatFeedbackBus.RaiseCameraShake(IsBoss ? 0.4f : (isElite ? 0.24f : 0.12f), IsBoss ? 0.3f : 0.16f);
                if (IsBoss || isElite) CombatFeedbackBus.RaiseHitStop(IsBoss ? 0.05f : 0.03f);
            }

            // 推进：仅在推进相位且尚未抵达本怪的起手纵深时前移；到位/起手/收招/硬直则驻足施压
            bool reachedStandoff = approachDepth >= attackDepth - 1e-3f;
            if (_planner.CanAdvance && !reachedStandoff && dist > attackRange)
            {
                transform.position += dir * moveSpeed * dt;
                transform.forward = dir;
                _view?.SetMoveVelocity(dir * moveSpeed);
            }
            else
            {
                _view?.SetMoveVelocity(Vector3.zero);
            }
        }

        /// <summary>推进纵深 0~1：出生点为 0，贴到攻击距离(attackRange)为 1。喂给交火状态机判定起手时机。</summary>
        float ComputeApproachDepth(float currentDist)
        {
            if (_spawnDistance <= attackRange) return 1f;
            float denom = _spawnDistance - attackRange;
            float traveled = _spawnDistance - currentDist;
            float d = traveled / denom;
            return d < 0f ? 0f : (d > 1f ? 1f : d);
        }

        public void TakeDamage(float amount, bool isCritical = false)
        {
            if (!IsAlive) return;
            Hp = Mathf.Max(0f, Hp - amount);

            // 韧性削减：仅能打断“起手前摇”；精英/Boss 霸体免疫单发锁控，普通怪累计削破才硬直
            if (_planner != null && _planner.ApplyHitPoise(isCritical ? 12f : 5f))
                _spriteView?.SetAttackPoseHeld(false);

            // 视觉受击反馈：飘字 + 闪红/闪白 + 轻微击退
            CombatFeedbackBus.RaiseDamagePopup(
                transform.position + Vector3.up * (isElite ? 2.6f : 1.7f),
                amount,
                isCritical,
                false);
            TriggerHitFlash(isCritical);
            if (_player != null)
            {
                var push = (transform.position - _player.transform.position);
                push.y = 0f;
                if (push.sqrMagnitude > 0.01f)
                    transform.position += push.normalized * (isCritical ? 0.35f : 0.14f);
            }

            if (!IsAlive) Die();
        }

        void TriggerHitFlash(bool critical)
        {
            _flashTimer = critical ? 0.16f : 0.09f;
            if (_view != null)
            {
                var viewFlash = critical ? new Color(1f, 0.35f, 0.25f) : Color.white;
                if (_view is BillboardSpriteView sv) sv.Flash(viewFlash, _flashTimer);
                else if (_view is Billboard25D bb) bb.Flash(viewFlash, _flashTimer);
                else _view.TriggerHit();
                return;
            }
            if (_renderers == null) return;
            var flashCol = critical ? new Color(1f, 0.25f, 0.2f) : Color.white;
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null || r.GetComponentInParent<WeakPointMarker>() != null) continue;
                if (r.material != null && r.material.HasProperty("_Color")) r.material.color = flashCol;
            }
        }

        void RestoreTint()
        {
            if (_view != null) return;
            if (_renderers == null || _baseColors == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null || r.GetComponentInParent<WeakPointMarker>() != null) continue;
                if (r.material != null && r.material.HasProperty("_Color")) r.material.color = _baseColors[i];
            }
        }

        void Die()
        {
            // 击杀 / 处决镜头微震：按体型收敛，杂兵几乎只是一顿，精英/首领略强，始终不破坏竖屏阅读
            if (IsBoss) { CombatFeedbackBus.RaiseCameraShake(0.5f, 0.4f); CombatFeedbackBus.RaiseHitStop(0.06f); }
            else if (isElite) { CombatFeedbackBus.RaiseCameraShake(0.28f, 0.2f); CombatFeedbackBus.RaiseHitStop(0.035f); }
            else CombatFeedbackBus.RaiseCameraShake(0.14f, 0.18f);

            if (!_managedByEncounter)
            {
                var s = GameBootstrap.Session;
                if (s != null)
                {
                    int souls = soulReward > 0 ? soulReward : (isElite ? 250 : 35);
                    s.Inventory.AddSoul(souls);
                    CombatFeedbackBus.RaiseCurrencyChanged();
                }
            }
            var cb = _onKilled;
            _onKilled = null;
            gameObject.SetActive(false);
            cb?.Invoke(this);
        }

        static void AddWorldCounter(Core.GameSession s, string key, int delta)
        {
            s.World.flags.TryGetValue(key, out int cur);
            s.World.flags[key] = cur + delta;
        }

        public static int CountNear(Vector3 pos, float radius)
        {
            int n = 0;
            float r2 = radius * radius;
            foreach (var e in All) if (e.IsAlive && (e.transform.position - pos).sqrMagnitude <= r2) n++;
            return n;
        }
    }
}
