using NUnit.Framework;
using SOA.Core;
using SOA.Core.Bonding;
using SOA.Core.Combat;
using SOA.Core.Data;
using SOA.Core.Roster;

namespace SOA.Tests
{
    /// <summary>奖励正式入账、器官撤退保底、跑尸行囊、库存投喂/吞噬打通。</summary>
    public class RewardAndInventoryTests
    {
        static GameSession Session()
        {
            var s = new GameSession(TestConfig.Load(), 200f);
            s.Player.sanity = 50f;
            return s;
        }

        [Test]
        public void GrantRewards_RoutesSoulMaterialsOrgansIntoInventory()
        {
            var s = Session();
            var b = new RewardBundle();
            b.Add(DropKind.SoulEssence, null, 12);
            b.Add(DropKind.Material, "raw_meat", 3);
            b.Add(DropKind.Organ, "rust_tyrant_furnace_heart", 1);
            s.GrantRewards(b);
            Assert.That(s.Inventory.soulEssences, Is.EqualTo(12));
            Assert.That(s.Inventory.MaterialCount("raw_meat"), Is.EqualTo(3));
            Assert.That(s.Inventory.OrganCount("rust_tyrant_furnace_heart"), Is.EqualTo(1));
        }

        [Test]
        public void Victory_PostsGrantedRewardsIntoInventory()
        {
            var s = Session();
            var r = s.SettleEncounter("enc_sector01_rust", EncounterOutcome.Victory, new SystemRandom(1));
            Assert.That(s.Inventory.soulEssences, Is.EqualTo(r.grantedRewards.soulEssence));
            Assert.That(s.Inventory.OrganCount("rust_tyrant_furnace_heart"), Is.GreaterThanOrEqualTo(1));
            Assert.That(s.World.IsEncounterCleared("enc_sector01_rust"), Is.True);
            Assert.That(s.World.IsBossDefeated("boss_rust_tyrant"), Is.True);
        }

        [Test]
        public void Scale_FloorProtectsRareOrgan_ButDropsAtZeroRatio()
        {
            var b = new RewardBundle();
            b.Add(DropKind.Organ, "cathedral_spore_lung", 1);
            b.Add(DropKind.Material, "raw_meat", 1);
            var half = b.Scale(0.5f);
            Assert.That(half.CountOf(DropKind.Organ, "cathedral_spore_lung"), Is.EqualTo(1)); // 器官保底
            Assert.That(half.CountOf(DropKind.Material, "raw_meat"), Is.EqualTo(0));           // 普通材料照常向下取整
            Assert.That(b.Scale(0f).items.Count, Is.EqualTo(0));                               // 团灭比例清零
        }

        [Test]
        public void Retreat_KeepsRareOrgan_InInventory()
        {
            var s = Session();
            var r = s.SettleEncounter("enc_sector01_rust", EncounterOutcome.Retreat, new SystemRandom(2));
            Assert.That(r.grantedRewards.CountOf(DropKind.Organ, "rust_tyrant_furnace_heart"), Is.GreaterThanOrEqualTo(1));
            Assert.That(s.Inventory.OrganCount("rust_tyrant_furnace_heart"), Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void Wipe_NoGrant_ButCorpseBagPending_ThenReclaimMerges()
        {
            var s = Session();
            var r = s.SettleEncounter("enc_sector01_rust", EncounterOutcome.Wipe, new SystemRandom(3));
            Assert.That(r.grantedRewards.soulEssence, Is.EqualTo(0));
            Assert.That(s.Inventory.soulEssences, Is.EqualTo(0));      // 团灭不入账
            Assert.That(s.PendingCorpseBag.pending, Is.True);
            Assert.That(s.PendingCorpseBag.encounterId, Is.EqualTo("enc_sector01_rust"));
            int bagSoul = s.PendingCorpseBag.contents.soulEssence;
            Assert.That(bagSoul, Is.GreaterThan(0));

            Assert.That(s.ReclaimCorpseBag(), Is.True);
            Assert.That(s.Inventory.soulEssences, Is.EqualTo(bagSoul)); // 跑尸找回入账
            Assert.That(s.PendingCorpseBag.pending, Is.False);
            Assert.That(s.ReclaimCorpseBag(), Is.False);                // 已回收，再次无行囊
        }

        [Test]
        public void Wipe_SecondTime_OverwritesCorpseBag()
        {
            var s = Session();
            s.SettleEncounter("enc_sector01_rust", EncounterOutcome.Wipe, new SystemRandom(3));
            s.SettleEncounter("enc_sector02_spore", EncounterOutcome.Wipe, new SystemRandom(4));
            Assert.That(s.PendingCorpseBag.encounterId, Is.EqualTo("enc_sector02_spore")); // 旧行囊被覆盖
        }

        [Test]
        public void DevourFromBackpack_RequiresStock_AndConsumesOnOk()
        {
            var s = Session();
            var c = s.GrantCompanion("ironjaw"); // AbyssBeast, tier1
            Assert.That(s.DevourOrganFromBackpack(c, "rust_tyrant_furnace_heart"), Is.EqualTo(DevourResult.NoStock));
            s.Inventory.AddOrgan("rust_tyrant_furnace_heart", 1);
            Assert.That(s.DevourOrganFromBackpack(c, "rust_tyrant_furnace_heart"), Is.EqualTo(DevourResult.Ok));
            Assert.That(s.Inventory.OrganCount("rust_tyrant_furnace_heart"), Is.EqualTo(0)); // 成功才扣
        }

        [Test]
        public void DevourFromBackpack_FailedDevour_DoesNotConsume()
        {
            var s = Session();
            var halo = s.GrantCompanion("weeping_halo"); // FallenAngel，与 AbyssBeast 器官不兼容
            s.Inventory.AddOrgan("rust_tyrant_furnace_heart", 1);
            var r = s.DevourOrganFromBackpack(halo, "rust_tyrant_furnace_heart");
            Assert.That(r, Is.EqualTo(DevourResult.IncompatibleLineage));
            Assert.That(s.Inventory.OrganCount("rust_tyrant_furnace_heart"), Is.EqualTo(1)); // 失败不扣，留着改日再试
        }

        [Test]
        public void FeedFromInventory_RequiresStock_AndConsumes()
        {
            var s = Session();
            var jaw = s.GrantCompanion("ironjaw");
            Assert.That(s.FeedCompanionFromInventory(jaw, "raw_meat"), Is.EqualTo(FeedOutcome.NoStock));
            s.Inventory.AddMaterial("raw_meat", 1);
            Assert.That(s.FeedCompanionFromInventory(jaw, "raw_meat"), Is.EqualTo(FeedOutcome.Preferred));
            Assert.That(s.Inventory.MaterialCount("raw_meat"), Is.EqualTo(0));
        }
    }
}
