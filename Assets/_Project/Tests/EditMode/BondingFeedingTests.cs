using NUnit.Framework;
using SOA.Core;
using SOA.Core.Bonding;
using SOA.Core.Roster;

namespace SOA.Tests
{
    public class BondingFeedingTests
    {
        [Test]
        public void RescuePlusPreferredFeed_ReachesResonance()
        {
            var db = TestConfig.Load();
            var bond = new BondingService(db);
            Assert.That(bond.Apply("wild_1", "ironjaw", BondAction.BattlefieldRescue), Is.False);  // 45
            Assert.That(bond.Apply("wild_1", "ironjaw", BondAction.BattlefieldRescue), Is.False);  // 重复救援不叠加
            Assert.That(bond.Apply("wild_1", "ironjaw", BondAction.EcologicalFeeding, "demon_heart"), Is.False); // 70
            Assert.That(bond.Apply("wild_1", "ironjaw", BondAction.EcologicalFeeding, "raw_meat"), Is.False);    // 95
            Assert.That(bond.Apply("wild_1", "ironjaw", BondAction.EcologicalFeeding, "holy_water"), Is.False);  // 禁忌 -25 → 70
            Assert.That(bond.Apply("wild_1", "ironjaw", BondAction.EcologicalFeeding, "demon_heart"), Is.False); // 95
            Assert.That(bond.Apply("wild_1", "ironjaw", BondAction.EcologicalFeeding, "rotting_carcass"), Is.True); // +10 → 105
        }

        [Test]
        public void DuelPlusRescue_Bonds_AndJoinsRoster()
        {
            var db = TestConfig.Load();
            var bond = new BondingService(db);
            var roster = new CompanionRoster(db.Raw.roster);
            bond.Apply("wild_2", "weeping_halo", BondAction.DuelRecognition);
            Assert.That(bond.Apply("wild_2", "weeping_halo", BondAction.BattlefieldRescue), Is.True);
            Assert.That(bond.Complete("wild_2", roster, "c1", out var inst), Is.EqualTo(AddResult.AddedToActive));
            Assert.That(inst.defId, Is.EqualTo("weeping_halo"));
        }

        [Test]
        public void ForbiddenFood_LowersAffinityAndStability_PublishesRejection()
        {
            var db = TestConfig.Load();
            var bus = new EventBus();
            bool rejected = false;
            bus.Subscribe<FeedingRejected>(_ => rejected = true);
            var feed = new FeedingService(db, bus);
            var halo = CompanionInstance.Create(db.Companion("weeping_halo"), "c1");
            float aff = halo.affinity;

            Assert.That(feed.Feed(halo, "rotting_carcass"), Is.EqualTo(FeedOutcome.Rejected));
            Assert.That(halo.affinity, Is.LessThan(aff));
            Assert.That(halo.geneStability, Is.LessThan(100f));
            Assert.That(rejected, Is.True);

            Assert.That(feed.Feed(halo, "saint_bone_powder"), Is.EqualTo(FeedOutcome.Preferred));
        }

        [Test]
        public void HolyFood_ForbiddenForAbyssBeast_EvenIfOtherTagMatches()
        {
            var db = TestConfig.Load();
            var feed = new FeedingService(db);
            var jaw = CompanionInstance.Create(db.Companion("ironjaw"), "c1");
            Assert.That(feed.Feed(jaw, "saint_bone_powder"), Is.EqualTo(FeedOutcome.Rejected));
        }
    }
}
