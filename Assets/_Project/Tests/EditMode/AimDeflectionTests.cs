using NUnit.Framework;
using SOA.Core.Combat;
using SOA.Core.Data;

namespace SOA.Tests
{
    public class AimDeflectionTests
    {
        static AimTuningDef Aim() => new AimTuningDef { maxYawDeg = 35f, maxPitchDeg = 20f, followSmooth = 12f };

        [Test]
        public void Resolve_MapsOffsetToSafeFan()
        {
            var a = AimDeflection.Resolve(1f, 1f, Aim());
            Assert.That(a.yawDeg, Is.EqualTo(35f).Within(1e-4));
            Assert.That(a.pitchDeg, Is.EqualTo(20f).Within(1e-4));

            var mid = AimDeflection.Resolve(0.5f, -0.5f, Aim());
            Assert.That(mid.yawDeg, Is.EqualTo(17.5f).Within(1e-4));
            Assert.That(mid.pitchDeg, Is.EqualTo(-10f).Within(1e-4));
        }

        [Test]
        public void Resolve_ClampsBeyondFan()
        {
            var a = AimDeflection.Resolve(5f, -9f, Aim());
            Assert.That(a.yawDeg, Is.EqualTo(35f).Within(1e-4));
            Assert.That(a.pitchDeg, Is.EqualTo(-20f).Within(1e-4));
        }

        [Test]
        public void ApproachAngle_MovesTowardTarget_NeverOvershoots()
        {
            float cur = 0f;
            const float target = 35f;
            for (int i = 0; i < 200; i++)
            {
                cur = AimDeflection.ApproachAngle(cur, target, 12f, 0.016f);
                Assert.That(cur, Is.LessThanOrEqualTo(target + 1e-3));
                Assert.That(cur, Is.GreaterThanOrEqualTo(0f - 1e-3));
            }
            Assert.That(cur, Is.EqualTo(target).Within(0.5f), "应收敛到目标角附近");
        }

        [Test]
        public void ApproachAngle_ZeroDt_NoChange()
        {
            Assert.That(AimDeflection.ApproachAngle(10f, 35f, 12f, 0f), Is.EqualTo(10f));
        }
    }
}
