using NUnit.Framework;
using SOA.Core;
using SOA.Core.Combat;

namespace SOA.Tests
{
    public class FusionAndDeathTests
    {
        GameSession NewSession(out SOA.Core.Roster.CompanionInstance jaw)
        {
            var s = new GameSession(TestConfig.Load(), 200f);
            jaw = s.GrantCompanion("ironjaw");
            s.SelectFusionPartner(jaw);
            return s;
        }

        [Test]
        public void Fusion_NeedsFullGauge_ThenArmor_ThenTimesOutToCooldown_ThenCharging()
        {
            var s = NewSession(out _);
            Assert.That(s.Fusion.Activate(), Is.EqualTo(FusionActivateResult.GaugeNotFull));
            s.Fusion.AddGauge(100f);
            Assert.That(s.Fusion.Activate(), Is.EqualTo(FusionActivateResult.EnteredArmor));
            Assert.That(s.Fusion.IncomingDamageMultiplier, Is.EqualTo(0.4f).Within(1e-4));
            s.Tick(12.1f);
            Assert.That(s.Fusion.State, Is.EqualTo(FusionState.Cooldown));
            Assert.That(s.Fusion.Activate(), Is.EqualTo(FusionActivateResult.OnCooldown));
            s.Tick(20.1f);
            Assert.That(s.Fusion.State, Is.EqualTo(FusionState.Charging));
        }

        [Test]
        public void SecondActivation_Overloads_DrainsHp_LifestealSustains()
        {
            var s = NewSession(out _);
            s.Fusion.AddGauge(100f);
            s.Fusion.Activate();
            Assert.That(s.Fusion.Activate(), Is.EqualTo(FusionActivateResult.EnteredOverload));
            s.Tick(1f);
            Assert.That(s.Player.hp, Is.EqualTo(200f - 200f * 0.035f).Within(1e-3));
            float before = s.Player.hp;
            s.Fusion.OnDamageDealt(20f);
            Assert.That(s.Player.hp, Is.EqualTo(before + 6f).Within(1e-3));
        }

        [Test]
        public void NearDeath_FullGauge_GoesStraightToOverload()
        {
            var s = NewSession(out _);
            s.Player.hp = 30f; // 15%
            s.Fusion.AddGauge(100f);
            Assert.That(s.Fusion.Activate(), Is.EqualTo(FusionActivateResult.EnteredOverload));
        }

        [Test]
        public void Overload_WithoutKills_EventuallyCollapses()
        {
            var s = NewSession(out _);
            s.Fusion.AddGauge(100f);
            s.Fusion.Activate(); s.Fusion.Activate();
            for (int i = 0; i < 400 && s.Fusion.State == FusionState.Overload; i++) s.Tick(0.1f);
            Assert.That(s.Player.IsDead, Is.True);
            Assert.That(s.Fusion.State, Is.EqualTo(FusionState.Cooldown));
        }

        [Test]
        public void LethalHit_LoyalCompanionSacrifices()
        {
            var s = NewSession(out var jaw);
            jaw.affinity = 60f;
            var r = s.DamagePlayer(999f, out var who);
            Assert.That(r, Is.EqualTo(LethalOutcome.SacrificeTriggered));
            Assert.That(who, Is.SameAs(jaw));
            Assert.That(jaw.criticallyInjured, Is.True);
            Assert.That(s.Player.hp, Is.GreaterThan(0f));

            // 重伤后不能再替死，也不能当融合对象
            Assert.That(s.DamagePlayer(999f, out _), Is.EqualTo(LethalOutcome.PlayerDown));
            Assert.That(s.Fusion.Activate(), Is.EqualTo(FusionActivateResult.CompanionUnfit));
        }

        [Test]
        public void Revive_DeepensCorruption_CutsSanityCap()
        {
            var s = NewSession(out var jaw);
            jaw.affinity = 0f;
            Assert.That(s.DamagePlayer(999f, out _), Is.EqualTo(LethalOutcome.PlayerDown));
            s.Death.ReviveAtCampfire(s.Player, "camp_gas_station");
            Assert.That(s.Player.hp, Is.EqualTo(200f));
            Assert.That(s.Player.corruptionLevel, Is.EqualTo(1));
            Assert.That(s.Player.SanityMax, Is.EqualTo(85f));
        }

        [Test]
        public void WeakPoint_ExposedBySkill_CritOnTap_ConsumedOnce()
        {
            var s = NewSession(out var jaw);
            s.ExecuteCompanionSkill(jaw, "ironjaw_throat_rip", 7);
            Assert.That(s.WeakPoints.IsExposed(7), Is.True);
            Assert.That(s.WeakPoints.ResolvePlayerShot(7, 10f, true, out var crit), Is.EqualTo(30f));
            Assert.That(crit, Is.True);
            Assert.That(s.WeakPoints.ResolvePlayerShot(7, 10f, true, out crit), Is.EqualTo(10f));
            Assert.That(crit, Is.False);
        }

        [Test]
        public void Infirmary_HealsInjuredCompanion()
        {
            var s = NewSession(out var jaw);
            jaw.criticallyInjured = true; jaw.hp = 1f;
            Infirmary.Treat(jaw, 10f, 20f);
            Assert.That(jaw.criticallyInjured, Is.False);
        }
    }
}
