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
    }
}
