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

        /// <summary>按给定序列逐次返回的确定性随机源（超出长度后循环）。</summary>
        class SeqRandom : IRandom
        {
            readonly float[] _v; int _i;
            public SeqRandom(params float[] v) { _v = v; }
            public float Value() { var x = _v[_i % _v.Length]; _i++; return x; }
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
        public void Scale_OrganRetention_IsProbabilistic_PerOrgan()
        {
            var b = new RewardBundle();
            b.Add(DropKind.Organ, "cathedral_spore_lung", 4);
            b.Add(DropKind.Material, "raw_meat", 1);

            // ratio=0.5，rng 序列 0.1(<0.5 留)/0.9(弃)/0.2(留)/0.8(弃) → 4 个器官逐个判定留 2 个。
            var half = b.Scale(0.5f, new SeqRandom(0.1f, 0.9f, 0.2f, 0.8f));
            Assert.That(half.CountOf(DropKind.Organ, "cathedral_spore_lung"), Is.EqualTo(2));
            Assert.That(half.CountOf(DropKind.Material, "raw_meat"), Is.EqualTo(0)); // 1*0.5 向下取整=0

            // 不再有确定性保底：rng 全部 ≥ratio 时器官可被判定清零。
            var none = b.Scale(0.5f, new SeqRandom(0.9f));
            Assert.That(none.CountOf(DropKind.Organ, "cathedral_spore_lung"), Is.EqualTo(0));

            // ratio≥1 必留全部（无需 rng）；ratio=0 空包。
            Assert.That(b.Scale(1f, null).CountOf(DropKind.Organ, "cathedral_spore_lung"), Is.EqualTo(4));
            Assert.That(b.Scale(0f, new SeqRandom(0.1f)).items.Count, Is.EqualTo(0));
        }

        [Test]
        public void Retreat_HalvesSoul_AndOrganRetentionWithinRolled()
        {
            var s = Session();
            var r = s.SettleEncounter("enc_sector01_rust", EncounterOutcome.Retreat, new SystemRandom(2));
            // zone1 推荐腐蚀 0、玩家腐蚀 0 → rewardMul=1：魂质按 0.5 折算。
            Assert.That(r.grantedRewards.soulEssence, Is.EqualTo(r.rolledRewards.soulEssence / 2));
            // 器官按概率保留：入账量 ≤ 掉落量，且与结算结果一致（可能为 0）。
            int rolledOrgan = r.rolledRewards.CountOf(DropKind.Organ, "rust_tyrant_furnace_heart");
            int grantedOrgan = r.grantedRewards.CountOf(DropKind.Organ, "rust_tyrant_furnace_heart");
            Assert.That(grantedOrgan, Is.LessThanOrEqualTo(rolledOrgan));
            Assert.That(s.Inventory.OrganCount("rust_tyrant_furnace_heart"), Is.EqualTo(grantedOrgan));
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
        public void Wipe_SecondTime_OverwritesCorpseBag_AndPublishesEvent()
        {
            var s = Session();
            CorpseBagOverwritten? evt = null;
            s.Bus.Subscribe<CorpseBagOverwritten>(e => evt = e);

            s.SettleEncounter("enc_sector01_rust", EncounterOutcome.Wipe, new SystemRandom(3));
            Assert.That(evt, Is.Null, "首次团灭无旧行囊，不应发覆盖事件");

            s.SettleEncounter("enc_sector02_spore", EncounterOutcome.Wipe, new SystemRandom(4));
            Assert.That(s.PendingCorpseBag.encounterId, Is.EqualTo("enc_sector02_spore")); // 旧行囊被覆盖
            Assert.That(evt.HasValue, Is.True, "再次团灭覆盖旧行囊应发事件");
            Assert.That(evt.Value.oldEncounterId, Is.EqualTo("enc_sector01_rust"));
            Assert.That(evt.Value.newEncounterId, Is.EqualTo("enc_sector02_spore"));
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
