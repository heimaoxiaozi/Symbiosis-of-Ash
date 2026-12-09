using NUnit.Framework;
using SOA.Core.Combat;
using SOA.Core.Data;

namespace SOA.Tests
{
    public class WaveFormationResolverTests
    {
        [Test]
        public void ZeroCount_ReturnsEmpty()
        {
            Assert.That(WaveFormationResolver.Resolve(0, WaveFormationKind.Scatter, 0.5f).Length, Is.EqualTo(0));
        }

        [Test]
        public void SingleMonster_IsCentered()
        {
            var s = WaveFormationResolver.Resolve(1, WaveFormationKind.Arc, 0.5f);
            Assert.That(s.Length, Is.EqualTo(1));
            Assert.That(s[0].lateral, Is.EqualTo(0f).Within(1e-4));
            Assert.That(s[0].order, Is.EqualTo(0));
        }

        [Test]
        public void AllFormations_RespectBoundsAndCountAndOrder()
        {
            foreach (WaveFormationKind k in System.Enum.GetValues(typeof(WaveFormationKind)))
            {
                var s = WaveFormationResolver.Resolve(6, k, 0.5f);
                Assert.That(s.Length, Is.EqualTo(6), k.ToString());
                for (int i = 0; i < s.Length; i++)
                {
                    Assert.That(s[i].lateral, Is.InRange(-1f, 1f), $"{k} lateral[{i}]");
                    Assert.That(s[i].depth, Is.InRange(0f, 1f), $"{k} depth[{i}]");
                    Assert.That(s[i].order, Is.EqualTo(i), $"{k} order[{i}]");
                }
            }
        }

        [Test]
        public void Line_HasConstantDepthAndSpreadsLaterally()
        {
            var s = WaveFormationResolver.Resolve(5, WaveFormationKind.Line, 0.4f);
            foreach (var slot in s) Assert.That(slot.depth, Is.EqualTo(0.4f).Within(1e-4));
            Assert.That(s[0].lateral, Is.LessThan(s[4].lateral)); // 一字排开，左到右
            Assert.That(s[0].lateral, Is.EqualTo(-1f).Within(1e-4));
            Assert.That(s[4].lateral, Is.EqualTo(1f).Within(1e-4));
        }

        [Test]
        public void Column_StacksDepthForwardAndStaysNearCenter()
        {
            var s = WaveFormationResolver.Resolve(4, WaveFormationKind.Column, 0.5f);
            for (int i = 1; i < s.Length; i++)
                Assert.That(s[i].depth, Is.GreaterThanOrEqualTo(s[i - 1].depth)); // 纵深单调推进
            foreach (var slot in s) Assert.That(System.Math.Abs(slot.lateral), Is.LessThanOrEqualTo(0.12f + 1e-4f));
        }

        [Test]
        public void Arc_CenterIsDeeperThanWings()
        {
            // 奇数个 → 正中一只（lateral≈0）纵深应比最外两翼更深。
            var s = WaveFormationResolver.Resolve(5, WaveFormationKind.Arc, 0.4f);
            float center = s[2].depth;      // i=2 → lateral 0
            Assert.That(center, Is.GreaterThan(s[0].depth)); // 左翼更浅（靠前）
            Assert.That(center, Is.GreaterThan(s[4].depth)); // 右翼更浅（靠前）
        }

        [Test]
        public void Flank_LeavesCenterGap()
        {
            var s = WaveFormationResolver.Resolve(6, WaveFormationKind.Flank, 0.5f);
            foreach (var slot in s)
                Assert.That(System.Math.Abs(slot.lateral), Is.GreaterThanOrEqualTo(0.4f - 1e-4f)); // 中路留空
            bool hasLeft = false, hasRight = false;
            foreach (var slot in s) { if (slot.lateral < 0) hasLeft = true; if (slot.lateral > 0) hasRight = true; }
            Assert.That(hasLeft && hasRight, Is.True); // 左右都有簇
        }

        [Test]
        public void DepthBias_IsClampedAndShiftsLayout()
        {
            var lo = WaveFormationResolver.Resolve(3, WaveFormationKind.Line, -5f);
            foreach (var slot in lo) Assert.That(slot.depth, Is.EqualTo(0f).Within(1e-4));
            var hi = WaveFormationResolver.Resolve(3, WaveFormationKind.Line, 5f);
            foreach (var slot in hi) Assert.That(slot.depth, Is.EqualTo(1f).Within(1e-4));
        }
    }
}
