using NUnit.Framework;
using SOA.Core;
using SOA.Core.Combat;

namespace SOA.Tests
{
    // 共生融合（Fusion）战斗系统已退役，由 Burst 连携取代；本文件只保留替死/重塑/弱点/医务规则。
    public class DeathRulesTests
    {
        GameSession NewSession(out SOA.Core.Roster.CompanionInstance jaw)
        {
            var s = new GameSession(TestConfig.Load(), 200f);
            jaw = s.GrantCompanion("ironjaw");
            return s;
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

            // 重伤后不能再替死。
            Assert.That(s.DamagePlayer(999f, out _), Is.EqualTo(LethalOutcome.PlayerDown));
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
        public void Cover_AbsorbsLethalHit_WhenInCover()
        {
            var s = NewSession(out _);
            s.Stance.EnterCover();
            // 掩体满耐久 300，一次致命 999：掩体吸收 300 碎裂，溢出 699 转主角 → 倒地（无忠诚伙伴替死）。
            Assert.That(s.DamagePlayer(999f, out _), Is.EqualTo(LethalOutcome.PlayerDown));
            Assert.That(s.Cover.Shattered, Is.True);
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
