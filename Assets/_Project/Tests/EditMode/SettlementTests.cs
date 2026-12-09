using NUnit.Framework;
using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Data;

namespace SOA.Tests
{
    /// <summary>战斗结算：胜/撤/灭的奖励保留、理智/腐蚀度/理智上限变化、安全屋衔接与事件。</summary>
    public class SettlementTests
    {
        static GameSession Session()
        {
            var s = new GameSession(TestConfig.Load(), 200f);
            s.Player.sanity = 50f;   // 预留上下调整空间，便于观察理智变化
            return s;
        }

        [Test]
        public void Victory_KeepsFullRewards_AndRaisesSanity()
        {
            var s = Session();
            var r = s.SettleEncounter("enc_sector01_rust", EncounterOutcome.Victory, new SystemRandom(1));
            Assert.That(r.grantedRewards.soulEssence, Is.EqualTo(r.rolledRewards.soulEssence));
            Assert.That(r.grantedRewards.CountOf(DropKind.Organ, "rust_tyrant_furnace_heart"), Is.GreaterThanOrEqualTo(1));
            Assert.That(s.Player.sanity, Is.EqualTo(52f));      // 50 + victory(+2)
            Assert.That(r.corruptionDelta, Is.EqualTo(0));
        }

        [Test]
        public void Retreat_HalvesRewards_AndDropsSanity()
        {
            var s = Session();
            var r = s.SettleEncounter("enc_sector01_rust", EncounterOutcome.Retreat, new SystemRandom(2));
            Assert.That(r.grantedRewards.soulEssence, Is.EqualTo(r.rolledRewards.soulEssence / 2));
            Assert.That(s.Player.sanity, Is.EqualTo(45f));      // 50 - retreat(5)
        }

        [Test]
        public void Wipe_LosesRewards_AddsCorruption_AndPenalizesSanityMax()
        {
            var s = Session();
            float sanityMaxBefore = s.Player.SanityMax;         // 100
            int corruptionBefore = s.Player.corruptionLevel;
            var r = s.SettleEncounter("enc_sector01_rust", EncounterOutcome.Wipe, new SystemRandom(3));

            Assert.That(r.grantedRewards.soulEssence, Is.EqualTo(0));     // 团灭不入账
            Assert.That(r.rolledRewards.soulEssence, Is.GreaterThan(0));  // 但掉落行囊可跑尸捡回
            Assert.That(s.Player.corruptionLevel, Is.EqualTo(corruptionBefore + 1));
            Assert.That(s.Player.SanityMax, Is.EqualTo(sanityMaxBefore - 10f));
            Assert.That(s.Player.sanity, Is.EqualTo(35f));      // 50 - wipe(15)
        }

        [Test]
        public void SafehouseOutpost_Victory_UnlocksBaseSlot_AndPublishesEvent()
        {
            var s = Session();
            int before = s.Roster.UnlockedBaseSlots;
            bool reached = false;
            int reportedSlots = -1;
            s.Bus.Subscribe<SafehouseReached>(e => { reached = true; reportedSlots = e.unlockedBaseSlots; });

            var r = s.SettleEncounter("enc_safehouse_outpost", EncounterOutcome.Victory, new SystemRandom(4));
            Assert.That(r.safehouseAdvanced, Is.True);
            Assert.That(s.Roster.UnlockedBaseSlots, Is.EqualTo(before + 1));
            Assert.That(reached, Is.True);
            Assert.That(reportedSlots, Is.EqualTo(before + 1));
        }

        [Test]
        public void NonOutpost_Victory_DoesNotUnlockBaseSlot()
        {
            var s = Session();
            int before = s.Roster.UnlockedBaseSlots;
            var r = s.SettleEncounter("enc_sector02_spore", EncounterOutcome.Victory, new SystemRandom(5));
            Assert.That(r.safehouseAdvanced, Is.False);
            Assert.That(s.Roster.UnlockedBaseSlots, Is.EqualTo(before));
        }

        [Test]
        public void BattleSettled_Event_CarriesGrantedSoulEssence()
        {
            var s = Session();
            int captured = -1;
            s.Bus.Subscribe<BattleSettled>(e => captured = e.soulEssence);
            var r = s.SettleEncounter("enc_sector03_subway", EncounterOutcome.Victory, new SystemRandom(6));
            Assert.That(captured, Is.EqualTo(r.grantedRewards.soulEssence));
        }
    }
}
