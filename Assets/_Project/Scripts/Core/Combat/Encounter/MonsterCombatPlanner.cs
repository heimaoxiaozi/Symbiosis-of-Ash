// 怪物交火状态机（纯 C#，不依赖 UnityEngine）：纵深逼近 → 前摇预警 → 出手结算 → 收招，
// 外加冷却与霸体/抗打断。Runtime 每帧把“推进纵深”等空间查询结果喂进来，读回相位与“本帧是否出手”，
// 再去做贴图切换（常态↔攻击）、掩体/玩家承伤与表现层反馈。规则与数值只写在这里，便于离线测试。
using System;
using SOA.Core.Data;

namespace SOA.Core.Combat
{
    /// <summary>怪物交火相位。</summary>
    public enum MonsterCombatPhase
    {
        Advancing,     // 推进/常态（显示常态图，Runtime 可向前移动）
        Telegraphing,  // 起手前摇（显示攻击姿态 + 预警，尚未结算）
        Attacking,     // 出手结算（进入瞬间造成一次伤害）
        Recovering,    // 收招恢复（显示常态图，不移动）
        Staggered      // 被打断硬直（起手被破，短暂僵直后重回推进）
    }

    /// <summary>
    /// 单只怪物的交火规划器。生命周期由 Runtime 的 EnemyActor 持有；每帧调用 <see cref="Tick"/>，
    /// 受击时调用 <see cref="ApplyHitPoise"/> 判断是否打断起手。
    /// </summary>
    public class MonsterCombatPlanner
    {
        public const float StaggerSeconds = 0.4f;

        readonly MonsterCombatDef _def;
        MonsterCombatPhase _phase = MonsterCombatPhase.Advancing;
        float _phaseTimer;     // 当前相位剩余时间
        float _cooldown;       // 距离下次可起手的剩余冷却
        float _poise;          // 当前霸体韧性
        float _staggerTimer;   // 硬直剩余时间
        bool _firedOnce;       // 非循环怪(repeat=false)是否已出手过

        public MonsterCombatPlanner(MonsterCombatDef def)
        {
            _def = def ?? new MonsterCombatDef();
            _poise = Max(0f, _def.poiseMax);
        }

        public MonsterCombatPhase Phase => _phase;

        /// <summary>是否显示攻击姿态贴图（起手 + 出手阶段）。</summary>
        public bool ShowAttackPose => _phase == MonsterCombatPhase.Telegraphing || _phase == MonsterCombatPhase.Attacking;

        /// <summary>Runtime 是否允许继续向前推进（仅推进相位移动）。</summary>
        public bool CanAdvance => _phase == MonsterCombatPhase.Advancing;

        /// <summary>非循环怪已出手完毕（可据此让其快速退场/转为近战）。</summary>
        public bool Exhausted => !_def.repeat && _firedOnce
                                 && (_phase == MonsterCombatPhase.Recovering || _phase == MonsterCombatPhase.Advancing);

        public float Poise => _poise;
        public float PoiseRatio => _def.poiseMax <= 0f ? 0f : Clamp01(_poise / _def.poiseMax);
        public float CooldownRemaining => _cooldown < 0f ? 0f : _cooldown;
        public MonsterAttackStyle Style => _def.style;
        public float CoverDamage => _def.coverDamage;

        // ---- 单帧输出（Tick 内刷新）----
        /// <summary>本帧刚进入出手结算：此刻造成一次伤害并切到攻击命中帧。</summary>
        public bool FiredThisTick { get; private set; }
        /// <summary>本帧刚起手：此刻播放前摇预警（抖动/蓄光/粒子）。</summary>
        public bool TelegraphStartedThisTick { get; private set; }
        /// <summary>本帧刚被打断：此刻播放硬直反馈。</summary>
        public bool StaggeredThisTick { get; private set; }

        /// <param name="dt">帧间隔秒。</param>
        /// <param name="approachDepth">推进纵深 0~1：0=刚出生(最远)，1=已抵达玩家/掩体线。由 Runtime 空间查询填入。</param>
        public void Tick(float dt, float approachDepth)
        {
            FiredThisTick = false;
            TelegraphStartedThisTick = false;
            StaggeredThisTick = false;
            if (dt <= 0f) return;

            if (_cooldown > 0f) _cooldown -= dt;

            switch (_phase)
            {
                case MonsterCombatPhase.Staggered:
                    _staggerTimer -= dt;
                    if (_staggerTimer <= 0f)
                    {
                        _phase = MonsterCombatPhase.Advancing;
                        _poise = Max(0f, _def.poiseMax); // 硬直结束回满霸体
                    }
                    break;

                case MonsterCombatPhase.Advancing:
                    // 非循环怪出手过一次后不再起手（扑一次就打完）
                    if (_def.repeat || !_firedOnce)
                    {
                        if (_cooldown <= 0f && approachDepth >= _def.attackDepth)
                            EnterTelegraph();
                    }
                    break;

                case MonsterCombatPhase.Telegraphing:
                    _phaseTimer -= dt;
                    if (_phaseTimer <= 0f)
                    {
                        _phase = MonsterCombatPhase.Attacking;
                        _phaseTimer = Max(0f, _def.attackSeconds);
                        _firedOnce = true;
                        FiredThisTick = true; // 出手结算瞬间
                    }
                    break;

                case MonsterCombatPhase.Attacking:
                    _phaseTimer -= dt;
                    if (_phaseTimer <= 0f)
                    {
                        _phase = MonsterCombatPhase.Recovering;
                        _phaseTimer = Max(0f, _def.recoverSeconds);
                        _cooldown = Max(0f, _def.attackCooldown);
                    }
                    break;

                case MonsterCombatPhase.Recovering:
                    _phaseTimer -= dt;
                    if (_phaseTimer <= 0f)
                        _phase = MonsterCombatPhase.Advancing;
                    break;
            }
        }

        void EnterTelegraph()
        {
            _phase = MonsterCombatPhase.Telegraphing;
            _phaseTimer = Max(0f, _def.telegraphSeconds);
            TelegraphStartedThisTick = true;
        }

        /// <summary>
        /// 受击施加韧性削减；仅在起手前摇窗口可能被打断。
        /// 返回 true 表示本次受击打断了起手（进入硬直）。精英/Boss 的 superArmorInTelegraph 使其免疫。
        /// </summary>
        public bool ApplyHitPoise(float poiseDamage)
        {
            if (_phase != MonsterCombatPhase.Telegraphing) return false; // 只有起手能被打断
            if (_def.superArmorInTelegraph) return false;               // 霸体：单发无法锁控
            if (_def.poiseMax <= 0f)
            {
                Stagger(); // 无霸体：任意受击即打断
                return true;
            }
            _poise -= Max(0f, poiseDamage);
            if (_poise <= 0f)
            {
                Stagger();
                return true;
            }
            return false;
        }

        void Stagger()
        {
            _phase = MonsterCombatPhase.Staggered;
            _staggerTimer = StaggerSeconds;
            _poise = 0f;
            // 打断后拉一段冷却，避免起手被破立刻又起手
            _cooldown = Max(_cooldown, _def.attackCooldown * 0.5f);
            StaggeredThisTick = true;
        }

        static float Max(float a, float b) => a > b ? a : b;
        static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
