using System.Collections.Generic;
using NUnit.Framework;
using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Data;

namespace SOA.Tests
{
    public class BurstControllerTests
    {
        static BurstController New(out EventBus bus, out List<BurstStageAdvanced> advances, out List<FullBurstTriggered> fulls)
        {
            bus = new EventBus();
            var a = new List<BurstStageAdvanced>();
            var f = new List<FullBurstTriggered>();
            bus.Subscribe<BurstStageAdvanced>(e => a.Add(e));
            bus.Subscribe<FullBurstTriggered>(e => f.Add(e));
            advances = a; fulls = f;
            return new BurstController(new BurstTuningDef
            {
                gaugeMax = 100f,
                stageWindowSeconds = 3f,
                fullBurstDuration = 10f,
                fullBurstDamageMul = 1.5f
            }, bus);
        }

        [Test]
        public void CannotStart_WithoutFullGauge()
        {
            var b = New(out _, out _, out _);
            Assert.That(b.TryAdvance(BurstStage.I), Is.False);
            b.AddGauge(99f);
            Assert.That(b.TryAdvance(BurstStage.I), Is.False);
            Assert.That(b.Stage, Is.EqualTo(BurstStage.None));
        }

        [Test]
        public void FullChain_I_II_III_AutoTriggersFullBurst()
        {
            var b = New(out _, out var advances, out var fulls);
            b.AddGauge(100f);
            Assert.That(b.GaugeFull, Is.True);

            Assert.That(b.TryAdvance(BurstStage.I), Is.True);
            Assert.That(b.Gauge, Is.EqualTo(0f), "起手应清空能量");
            Assert.That(b.TryAdvance(BurstStage.II), Is.True);
            Assert.That(b.TryAdvance(BurstStage.III), Is.True);

            // III 接续自动进入 Full Burst。
            Assert.That(b.Stage, Is.EqualTo(BurstStage.Full));
            Assert.That(b.IsFullBurst, Is.True);
            Assert.That(b.OutgoingDamageMultiplier, Is.EqualTo(1.5f).Within(1e-4));
            Assert.That(fulls.Count, Is.EqualTo(1));
            Assert.That(fulls[0].duration, Is.EqualTo(10f).Within(1e-4));
            // None→I→II→III→Full 共 4 次阶位切换。
            Assert.That(advances.Count, Is.EqualTo(4));
        }

        [Test]
        public void OutOfOrder_OrOutOfWindow_Fails()
        {
            var b = New(out _, out _, out _);
            b.AddGauge(100f);
            b.TryAdvance(BurstStage.I);
            Assert.That(b.TryAdvance(BurstStage.III), Is.False, "必须按 +1 顺序");
            Assert.That(b.Stage, Is.EqualTo(BurstStage.I));
        }

        [Test]
        public void WindowTimeout_DropsBackToNone()
        {
            var b = New(out _, out _, out _);
            b.AddGauge(100f);
            b.TryAdvance(BurstStage.I);
            b.Tick(3.1f); // 超过衔接窗口
            Assert.That(b.Stage, Is.EqualTo(BurstStage.None));
            Assert.That(b.TryAdvance(BurstStage.II), Is.False);
        }

        [Test]
        public void FullBurst_ExpiresAfterDuration()
        {
            var b = New(out _, out _, out _);
            b.AddGauge(100f);
            b.TryAdvance(BurstStage.I);
            b.TryAdvance(BurstStage.II);
            b.TryAdvance(BurstStage.III);
            Assert.That(b.IsFullBurst, Is.True);
            b.Tick(9.9f);
            Assert.That(b.IsFullBurst, Is.True);
            b.Tick(0.2f);
            Assert.That(b.Stage, Is.EqualTo(BurstStage.None));
            Assert.That(b.OutgoingDamageMultiplier, Is.EqualTo(1f).Within(1e-4));
        }

        [Test]
        public void CannotChargeGauge_WhileChaining()
        {
            var b = New(out _, out _, out _);
            b.AddGauge(100f);
            b.TryAdvance(BurstStage.I);
            b.AddGauge(100f);             // 连携中不得累积
            Assert.That(b.Gauge, Is.EqualTo(0f));
        }
    }
}
