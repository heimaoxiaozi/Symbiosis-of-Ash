// Burst 连携控制器（纯 C#，不依赖 UnityEngine）。
// NIKKE-like：集满爆裂能量后，玩家在衔接窗口内依次触发 Burst I → II → III，
// 第三段接续自动进入 Full Burst（全队增伤窗口）。窗口内未衔接则连携中断、回落到 None。
using System;

namespace SOA.Core.Combat
{
    /// <summary>Burst 阶位。None=未起手；I/II/III=连携三段；Full=Full Burst 爆发中。</summary>
    public enum BurstStage
    {
        None = 0,
        I = 1,
        II = 2,
        III = 3,
        Full = 4
    }

    /// <summary>
    /// 爆裂连携状态机：能量累积 → 起手 I → 窗口内 II → III → Full Burst。
    /// 玩家手动触发（自动开火 + 手动 Burst 的降级 AI 设计）。阶位变化发布事件供 HUD/演出订阅。
    /// </summary>
    public class BurstController
    {
        readonly EventBus _bus;
        readonly Data.BurstTuningDef _def;

        public float Gauge { get; private set; }
        public BurstStage Stage { get; private set; } = BurstStage.None;
        /// <summary>当前连携段的剩余衔接窗口（秒）。</summary>
        public float WindowRemaining { get; private set; }
        /// <summary>Full Burst 剩余时间（秒）。</summary>
        public float FullBurstRemaining { get; private set; }

        public bool IsFullBurst => Stage == BurstStage.Full;
        public bool GaugeFull => Gauge >= _def.gaugeMax;
        /// <summary>连携空闲（可累积能量）。</summary>
        public bool Idle => Stage == BurstStage.None;
        public float GaugeRatio => _def.gaugeMax <= 0f ? 0f : Gauge / _def.gaugeMax;
        /// <summary>Full Burst 期间全队增伤倍率，否则为 1。</summary>
        public float OutgoingDamageMultiplier => IsFullBurst ? _def.fullBurstDamageMul : 1f;
        /// <summary>攻击间隔缩放：Full Burst 期间 = 1 / fullBurstAttackSpeedMul（攻速提升），其余为 1。</summary>
        public float AttackIntervalScale => IsFullBurst && _def.fullBurstAttackSpeedMul > 0f ? 1f / _def.fullBurstAttackSpeedMul : 1f;

        public BurstController(Data.BurstTuningDef def, EventBus bus = null)
        {
            _def = def ?? new Data.BurstTuningDef();
            _bus = bus;
        }

        /// <summary>累积爆裂能量（仅连携空闲时），封顶到 gaugeMax。</summary>
        public void AddGauge(float amount)
        {
            if (!Idle || amount <= 0f) return;
            Gauge = Math.Min(_def.gaugeMax, Gauge + amount);
        }

        /// <summary>
        /// 玩家点击触发某一阶位。必须按 None(能量满)→I→II→III 顺序，且后续段需在窗口内。
        /// 触发 III 会接续自动进入 Full Burst。成功返回 true。
        /// </summary>
        /// <summary>此刻能否触发该阶位（与 TryAdvance 条件一致，但不改变状态；供 HUD 点亮分阶按钮）。</summary>
        public bool CanAdvance(BurstStage requested)
        {
            if (IsFullBurst) return false;
            if (Idle) return GaugeFull && requested == BurstStage.I;
            return WindowRemaining > 0f && (int)requested == (int)Stage + 1;
        }

        /// <summary>下一段应触发的阶位：None→I、I→II、II→III；III/Full 时返回 None。</summary>
        public BurstStage NextStage
        {
            get
            {
                switch (Stage)
                {
                    case BurstStage.None: return BurstStage.I;
                    case BurstStage.I: return BurstStage.II;
                    case BurstStage.II: return BurstStage.III;
                    default: return BurstStage.None;
                }
            }
        }

        public bool TryAdvance(BurstStage requested)
        {
            if (IsFullBurst) return false;

            if (Idle)
            {
                // 起手：需能量集满且请求的是第一段。
                if (!GaugeFull || requested != BurstStage.I) return false;
                Gauge = 0f;
                Enter(BurstStage.I);
                return true;
            }

            // 后续段：必须在窗口内，且恰为当前阶位 +1。
            if (WindowRemaining <= 0f) return false;
            if ((int)requested != (int)Stage + 1) return false;
            Enter(requested);
            return true;
        }

        public void Tick(float dt)
        {
            if (dt <= 0f) return;

            if (IsFullBurst)
            {
                FullBurstRemaining -= dt;
                if (FullBurstRemaining <= 0f)
                {
                    FullBurstRemaining = 0f;
                    Transition(BurstStage.None);
                }
                return;
            }

            if (Idle) return;

            WindowRemaining -= dt;
            if (WindowRemaining <= 0f)
            {
                // 连携中断：窗口超时回落。
                WindowRemaining = 0f;
                Transition(BurstStage.None);
            }
        }

        /// <summary>重置（遭遇结束 / 团灭）。</summary>
        public void Reset()
        {
            Gauge = 0f;
            WindowRemaining = 0f;
            FullBurstRemaining = 0f;
            if (Stage != BurstStage.None) Transition(BurstStage.None);
        }

        void Enter(BurstStage next)
        {
            WindowRemaining = _def.stageWindowSeconds;
            Transition(next);
            if (next == BurstStage.III) TriggerFull();
        }

        void TriggerFull()
        {
            WindowRemaining = 0f;
            FullBurstRemaining = _def.fullBurstDuration;
            Transition(BurstStage.Full);
            _bus?.Publish(new FullBurstTriggered { duration = _def.fullBurstDuration });
        }

        void Transition(BurstStage next)
        {
            if (next == Stage) return;
            var prev = Stage;
            Stage = next;
            _bus?.Publish(new BurstStageAdvanced { from = prev, to = next });
        }
    }
}
