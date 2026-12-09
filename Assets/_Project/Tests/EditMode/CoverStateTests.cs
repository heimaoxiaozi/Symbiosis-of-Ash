using NUnit.Framework;
using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Data;

namespace SOA.Tests
{
    public class CoverStateTests
    {
        static CoverState New(out EventBus bus, float max = 100f, float regen = 0f)
        {
            bus = new EventBus();
            return new CoverState(new CoverTuningDef { maxDurability = max, regenPerSec = regen }, bus);
        }

        [Test]
        public void StartsFull()
        {
            var cover = New(out _, 250f);
            Assert.That(cover.Max, Is.EqualTo(250f));
            Assert.That(cover.Durability, Is.EqualTo(250f));
            Assert.That(cover.Ratio, Is.EqualTo(1f).Within(1e-4));
            Assert.That(cover.Shattered, Is.False);
        }

        [Test]
        public void Absorb_ReducesDurability_ReturnsAbsorbed()
        {
            var cover = New(out _, 100f);
            Assert.That(cover.Absorb(30f), Is.EqualTo(30f).Within(1e-4));
            Assert.That(cover.Durability, Is.EqualTo(70f).Within(1e-4));
        }

        [Test]
        public void Absorb_OverkillClampsAndShattersOnce()
        {
            var cover = New(out var bus, 100f);
            int shatters = 0;
            bus.Subscribe<CoverShattered>(_ => shatters++);

            // 一次打超量：只吸收剩余 100，溢出由调用方处理。
            Assert.That(cover.Absorb(140f), Is.EqualTo(100f).Within(1e-4));
            Assert.That(cover.Shattered, Is.True);
            Assert.That(cover.Ratio, Is.EqualTo(0f).Within(1e-4));
            Assert.That(shatters, Is.EqualTo(1));

            // 已碎裂：不再吸收，不再重复发事件。
            Assert.That(cover.Absorb(10f), Is.EqualTo(0f));
            Assert.That(shatters, Is.EqualTo(1));
        }

        [Test]
        public void Regen_OnlyOutOfCover_AndNotWhenShattered()
        {
            var cover = New(out _, 100f, regen: 10f);
            cover.Absorb(50f); // 50 剩余

            cover.Tick(1f, inCover: true);   // 在掩体内不恢复
            Assert.That(cover.Durability, Is.EqualTo(50f).Within(1e-4));

            cover.Tick(1f, inCover: false);  // 脱离掩体恢复 10/s
            Assert.That(cover.Durability, Is.EqualTo(60f).Within(1e-4));

            // 碎裂后即便脱离掩体也不恢复（需 Reset 重建）。
            var broken = New(out _, 100f, regen: 10f);
            broken.Absorb(100f);
            broken.Tick(5f, inCover: false);
            Assert.That(broken.Shattered, Is.True);
            Assert.That(broken.Durability, Is.EqualTo(0f));
        }

        [Test]
        public void Reset_RebuildsToFull()
        {
            var cover = New(out _, 100f);
            cover.Absorb(100f);
            Assert.That(cover.Shattered, Is.True);
            cover.Reset();
            Assert.That(cover.Shattered, Is.False);
            Assert.That(cover.Durability, Is.EqualTo(100f).Within(1e-4));
        }

        // ===== 耐久分级状态机（完好 / 受损 / 濒破 / 碎裂）=====

        [Test]
        public void Tier_StartsIntact()
        {
            var cover = New(out _, 100f);
            Assert.That(cover.Tier, Is.EqualTo(CoverTier.Intact));
        }

        [Test]
        public void Tier_WalksDownIntactDamagedCriticalShattered()
        {
            // 默认阈值 damaged=0.6 / critical=0.25，max=100。
            var cover = New(out _, 100f);
            cover.Absorb(30f); // 70% -> 仍完好
            Assert.That(cover.Tier, Is.EqualTo(CoverTier.Intact));
            cover.Absorb(20f); // 50% -> 受损
            Assert.That(cover.Tier, Is.EqualTo(CoverTier.Damaged));
            cover.Absorb(30f); // 20% -> 濒破
            Assert.That(cover.Tier, Is.EqualTo(CoverTier.Critical));
            cover.Absorb(20f); // 0% -> 碎裂
            Assert.That(cover.Tier, Is.EqualTo(CoverTier.Shattered));
        }

        [Test]
        public void Tier_PublishesChangeOnEachCrossing()
        {
            var cover = New(out var bus, 100f);
            var hops = new System.Collections.Generic.List<(CoverTier, CoverTier)>();
            bus.Subscribe<CoverTierChanged>(e => hops.Add((e.from, e.to)));

            cover.Absorb(50f); // Intact -> Damaged
            cover.Absorb(30f); // Damaged -> Critical
            cover.Absorb(20f); // Critical -> Shattered

            Assert.That(hops.Count, Is.EqualTo(3));
            Assert.That(hops[0], Is.EqualTo((CoverTier.Intact, CoverTier.Damaged)));
            Assert.That(hops[1], Is.EqualTo((CoverTier.Damaged, CoverTier.Critical)));
            Assert.That(hops[2], Is.EqualTo((CoverTier.Critical, CoverTier.Shattered)));
        }

        [Test]
        public void Tier_NoEventWhenStayingInSameTier()
        {
            var cover = New(out var bus, 100f);
            int changes = 0;
            bus.Subscribe<CoverTierChanged>(_ => changes++);
            cover.Absorb(10f); // 90% 完好
            cover.Absorb(10f); // 80% 完好
            Assert.That(changes, Is.EqualTo(0));
            Assert.That(cover.Tier, Is.EqualTo(CoverTier.Intact));
        }

        [Test]
        public void Tier_ResetBackToIntact_PublishesChange()
        {
            var cover = New(out var bus, 100f);
            cover.Absorb(100f);
            Assert.That(cover.Tier, Is.EqualTo(CoverTier.Shattered));
            CoverTier to = CoverTier.Shattered;
            bus.Subscribe<CoverTierChanged>(e => to = e.to);
            cover.Reset();
            Assert.That(cover.Tier, Is.EqualTo(CoverTier.Intact));
            Assert.That(to, Is.EqualTo(CoverTier.Intact));
        }

        [Test]
        public void Tier_SwappedThresholdsAreSanitized()
        {
            // 配置写反（damaged<critical）时内部自动排序，不致分级错乱。
            var bus = new EventBus();
            var cover = new CoverState(
                new CoverTuningDef { maxDurability = 100f, damagedRatio = 0.2f, criticalRatio = 0.7f }, bus);
            cover.Absorb(40f); // 60% 落在 (0.2,0.7] -> 受损
            Assert.That(cover.Tier, Is.EqualTo(CoverTier.Damaged));
        }
    }
}
