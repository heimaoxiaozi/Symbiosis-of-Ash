using System.Collections.Generic;
using NUnit.Framework;
using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Data;

namespace SOA.Tests
{
    /// <summary>掉落结算的确定性：固定掉落、概率门、权重抽取、首领保底器官、同种子复现。</summary>
    public class RewardResolverTests
    {
        /// <summary>脚本化随机源：按给定序列返回 [0,1) 值，循环复用，完全可预测。</summary>
        class ScriptedRandom : IRandom
        {
            readonly float[] _v; int _i;
            public ScriptedRandom(params float[] v) { _v = v; }
            public float Value() { var x = _v[_i % _v.Length]; _i++; return x; }
        }

        static ConfigDatabase Db(params DropTableDef[] tables)
        {
            var cfg = new GameConfig();
            cfg.foods.Add(new FoodDef { id = "f_a" });
            cfg.foods.Add(new FoodDef { id = "f_b" });
            foreach (var t in tables) cfg.dropTables.Add(t);
            return new ConfigDatabase(cfg);
        }

        [Test]
        public void Guaranteed_FixedAmounts_AlwaysDrop()
        {
            var table = new DropTableDef
            {
                id = "t",
                guaranteed = new List<DropEntryDef>
                {
                    new DropEntryDef { kind = DropKind.SoulEssence, min = 5, max = 5 },
                    new DropEntryDef { kind = DropKind.Material, itemId = "f_a", min = 2, max = 2 },
                },
            };
            var r = new CombatRewardResolver(Db(table)).Roll("t", new SystemRandom(0));
            Assert.That(r.soulEssence, Is.EqualTo(5));
            Assert.That(r.CountOf(DropKind.Material, "f_a"), Is.EqualTo(2));
        }

        [Test]
        public void ChanceGate_RespectsProbability()
        {
            var table = new DropTableDef
            {
                id = "t",
                guaranteed = new List<DropEntryDef>
                {
                    new DropEntryDef { kind = DropKind.Material, itemId = "f_a", min = 1, max = 1, chance = 0.5f },
                },
            };
            var resolver = new CombatRewardResolver(Db(table));
            Assert.That(resolver.Roll("t", new ScriptedRandom(0.1f)).CountOf(DropKind.Material, "f_a"), Is.EqualTo(1));
            Assert.That(resolver.Roll("t", new ScriptedRandom(0.9f)).CountOf(DropKind.Material, "f_a"), Is.EqualTo(0));
        }

        [Test]
        public void Weighted_PicksAccordingToWeight()
        {
            var table = new DropTableDef
            {
                id = "t",
                weightedRolls = 1,
                weighted = new List<DropEntryDef>
                {
                    new DropEntryDef { kind = DropKind.Material, itemId = "f_a", min = 1, max = 1, weight = 1 },
                    new DropEntryDef { kind = DropKind.Material, itemId = "f_b", min = 1, max = 1, weight = 3 },
                },
            };
            var resolver = new CombatRewardResolver(Db(table));
            // total weight = 4; r = value*4, 依次扣 A(1)、B(3)
            Assert.That(resolver.Roll("t", new ScriptedRandom(0.1f)).CountOf(DropKind.Material, "f_a"), Is.EqualTo(1));
            Assert.That(resolver.Roll("t", new ScriptedRandom(0.5f)).CountOf(DropKind.Material, "f_b"), Is.EqualTo(1));
        }

        [Test]
        public void BossEncounter_GuaranteesOrganDrop()
        {
            var db = TestConfig.Load();
            var resolver = new CombatRewardResolver(db);
            var rolled = resolver.RollEncounter(db.Encounter("enc_sector01_rust"), new SystemRandom(12345));
            Assert.That(rolled.CountOf(DropKind.Organ, "rust_tyrant_furnace_heart"), Is.GreaterThanOrEqualTo(1));
            Assert.That(rolled.soulEssence, Is.GreaterThan(0));
        }

        [Test]
        public void SameSeed_Reproducible()
        {
            var db = TestConfig.Load();
            var resolver = new CombatRewardResolver(db);
            var enc = db.Encounter("enc_sector05_blacksun");
            var a = resolver.RollEncounter(enc, new SystemRandom(777));
            var b = resolver.RollEncounter(enc, new SystemRandom(777));
            Assert.That(a.soulEssence, Is.EqualTo(b.soulEssence));
            Assert.That(a.items.Count, Is.EqualTo(b.items.Count));
            foreach (var s in a.items)
                Assert.That(b.CountOf(s.kind, s.itemId), Is.EqualTo(s.amount), s.itemId);
        }
    }
}
