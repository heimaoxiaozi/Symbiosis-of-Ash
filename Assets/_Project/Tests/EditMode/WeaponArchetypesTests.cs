using NUnit.Framework;
using SOA.Core.Combat;
using SOA.Core.Data;

namespace SOA.Tests
{
    public class WeaponArchetypesTests
    {
        [Test]
        public void BaselineThreeWeapons_MapToExpectedDeliveries()
        {
            Assert.That(WeaponArchetypes.DeliveryOf(WeaponType.AssaultRifle), Is.EqualTo(WeaponDelivery.Hitscan));
            Assert.That(WeaponArchetypes.DeliveryOf(WeaponType.PowerHammer), Is.EqualTo(WeaponDelivery.GroundShockwave));
            Assert.That(WeaponArchetypes.DeliveryOf(WeaponType.ThornChakram), Is.EqualTo(WeaponDelivery.ReturningProjectile));
            Assert.That(WeaponArchetypes.DeliveryOf(WeaponType.SlagLauncher), Is.EqualTo(WeaponDelivery.ExplosiveProjectile));
        }

        [Test]
        public void Splash_FullRatioAtCenter_HalfAtEdge_ZeroOutside()
        {
            var w = new WeaponDef { type = WeaponType.SlagLauncher, splashRadius = 2f, splashDamageRatio = 0.6f };
            Assert.That(SplashRules.Multiplier(w, 0f), Is.EqualTo(0.6f).Within(1e-4f));
            Assert.That(SplashRules.Multiplier(w, 2f), Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(SplashRules.Multiplier(w, 1f), Is.EqualTo(0.45f).Within(1e-4f));
            Assert.That(SplashRules.Multiplier(w, 2.01f), Is.EqualTo(0f));
        }

        [Test]
        public void Splash_NoRadiusOrNullWeapon_IsZero()
        {
            Assert.That(SplashRules.Multiplier(null, 0f), Is.EqualTo(0f));
            Assert.That(SplashRules.Multiplier(new WeaponDef { splashRadius = 0f }, 0f), Is.EqualTo(0f));
            Assert.That(SplashRules.HasSplash(new WeaponDef()), Is.False);
        }

        [Test]
        public void ReservedTypes_DefaultToHitscan()
        {
            Assert.That(WeaponArchetypes.DeliveryOf(WeaponType.Sniper), Is.EqualTo(WeaponDelivery.Hitscan));
            Assert.That(WeaponArchetypes.DeliveryOf(WeaponType.Shotgun), Is.EqualTo(WeaponDelivery.Hitscan));
        }

        [Test]
        public void ExplicitDeliveryOverride_WinsOverType()
        {
            var w = new WeaponDef { type = WeaponType.AssaultRifle, delivery = WeaponDelivery.GroundShockwave };
            Assert.That(WeaponArchetypes.DeliveryOf(w), Is.EqualTo(WeaponDelivery.GroundShockwave));
        }

        [Test]
        public void AutoDelivery_FallsBackToTypeMapping()
        {
            var w = new WeaponDef { type = WeaponType.ThornChakram, delivery = WeaponDelivery.Auto };
            Assert.That(WeaponArchetypes.DeliveryOf(w), Is.EqualTo(WeaponDelivery.ReturningProjectile));
        }

        [Test]
        public void NullWeapon_IsSafeHitscan()
        {
            Assert.That(WeaponArchetypes.DeliveryOf((WeaponDef)null), Is.EqualTo(WeaponDelivery.Hitscan));
            Assert.That(WeaponArchetypes.PelletsOf(null), Is.EqualTo(1));
        }

        [Test]
        public void Pellets_HonorsConfig_FloorsAtOne()
        {
            Assert.That(WeaponArchetypes.PelletsOf(new WeaponDef { type = WeaponType.AssaultRifle }), Is.EqualTo(1)); // 默认单发
            Assert.That(WeaponArchetypes.PelletsOf(new WeaponDef { type = WeaponType.Shotgun, pellets = 6 }), Is.EqualTo(6)); // 霰弹按配置多发
            Assert.That(WeaponArchetypes.PelletsOf(new WeaponDef { type = WeaponType.Shotgun, pellets = 0 }), Is.EqualTo(1)); // 非法值兜底
        }
    }
}
