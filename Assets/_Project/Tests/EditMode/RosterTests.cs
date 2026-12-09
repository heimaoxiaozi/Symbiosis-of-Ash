using NUnit.Framework;
using SOA.Core;
using SOA.Core.Data;
using SOA.Core.Roster;

namespace SOA.Tests
{
    public class RosterTests
    {
        ConfigDatabase _db;
        CompanionRoster _roster;
        int _n;

        [SetUp]
        public void Setup()
        {
            _db = TestConfig.Load();
            _roster = new CompanionRoster(_db.Raw.roster, new EventBus());
            _n = 0;
        }

        CompanionInstance Make(string defId) => CompanionInstance.Create(_db.Companion(defId), "c" + (++_n));

        [Test]
        public void FirstTwoGoActive_ThenBase()
        {
            Assert.That(_roster.Add(Make("ironjaw")), Is.EqualTo(AddResult.AddedToActive));
            Assert.That(_roster.Add(Make("weeping_halo")), Is.EqualTo(AddResult.AddedToActive));
            Assert.That(_roster.Add(Make("abyssal_executioner")), Is.EqualTo(AddResult.AddedToBase));
            Assert.That(_roster.Active.Count, Is.EqualTo(2));
        }

        [Test]
        public void CapacityGrowsWithCampExpansion_MaxFive()
        {
            Assert.That(_roster.Capacity, Is.EqualTo(3)); // 2 随行 + 1 初始驻守岗
            Assert.That(_roster.UnlockBaseSlot(), Is.True);
            Assert.That(_roster.UnlockBaseSlot(), Is.True);
            Assert.That(_roster.UnlockBaseSlot(), Is.False);
            Assert.That(_roster.Capacity, Is.EqualTo(5));
            for (int i = 0; i < 5; i++) Assert.That(_roster.Add(Make("ironjaw")), Is.Not.EqualTo(AddResult.RosterFull));
            Assert.That(_roster.IsFull, Is.True);
            Assert.That(_roster.Add(Make("ironjaw")), Is.EqualTo(AddResult.RosterFull));
        }

        [Test]
        public void Release_RequiresHomeZone_AndReturnsLegacy()
        {
            var jaw = Make("ironjaw");
            _roster.Add(jaw);
            _roster.Add(Make("weeping_halo"));
            var def = _db.Companion("ironjaw");
            jaw.GetSkill("ironjaw_throat_rip").uses = 10;

            Assert.That(_roster.Release(jaw.instanceId, "zone3_subway_underworld", def, out _), Is.EqualTo(ReleaseResult.WrongZone));
            Assert.That(_roster.Release(jaw.instanceId, def.homeZone, def, out var core), Is.EqualTo(ReleaseResult.Ok));
            Assert.That(_roster.Count, Is.EqualTo(1));
            Assert.That(core.inheritedSkills.Find(s => s.skillId == "ironjaw_throat_rip").uses, Is.EqualTo(3));
        }

        [Test]
        public void CannotReleaseLastCompanion()
        {
            var jaw = Make("ironjaw");
            _roster.Add(jaw);
            Assert.That(_roster.Release(jaw.instanceId, "zone1_rust_overpass", _db.Companion("ironjaw"), out _),
                Is.EqualTo(ReleaseResult.LastCompanion));
        }

        [Test]
        public void SwapActiveWithBase()
        {
            var a = Make("ironjaw"); var b = Make("weeping_halo"); var c = Make("abyssal_executioner");
            _roster.Add(a); _roster.Add(b); _roster.Add(c);
            Assert.That(_roster.SwapActiveWithBase(0, 0), Is.True);
            Assert.That(_roster.Active[0], Is.SameAs(c));
            Assert.That(_roster.GetBaseSlot(0), Is.SameAs(a));
        }

        [Test]
        public void Loadout_MaxFourKnownUniqueSkills()
        {
            var jaw = Make("ironjaw");
            Assert.That(jaw.TrySetLoadout(new[] { "ironjaw_throat_rip", "ironjaw_bone_quake" }, 4), Is.True);
            Assert.That(jaw.TrySetLoadout(new[] { "ironjaw_throat_rip", "ironjaw_throat_rip" }, 4), Is.False);
            Assert.That(jaw.TrySetLoadout(new[] { "halo_profane_bolt" }, 4), Is.False);
        }

        [Test]
        public void Devour_OrganGrantsSkill_ChecksLineageAndTier()
        {
            var jaw = Make("ironjaw");
            var halo = Make("weeping_halo");
            var heart = _db.Organ("rust_tyrant_furnace_heart");
            var lung = _db.Organ("cathedral_spore_lung");

            Assert.That(halo.Devour(heart), Is.EqualTo(DevourResult.IncompatibleLineage));
            Assert.That(jaw.Devour(lung), Is.EqualTo(DevourResult.TierTooLow));
            Assert.That(jaw.Devour(heart), Is.EqualTo(DevourResult.Ok));
            Assert.That(jaw.Knows("organ_slag_breath"), Is.True);
            Assert.That(jaw.geneStability, Is.EqualTo(82f));
            Assert.That(jaw.visualParts, Does.Contain("part_furnace_chest"));
            Assert.That(jaw.Devour(heart), Is.EqualTo(DevourResult.AlreadyKnown));
        }

        [Test]
        public void SkillEvolves_NascentToMatureToCalamity()
        {
            var jaw = Make("ironjaw");
            var def = _db.Skill("ironjaw_bone_quake");
            int evolutions = 0;
            for (int i = 0; i < 200; i++) if (jaw.RecordSkillUse(def)) evolutions++;
            Assert.That(evolutions, Is.EqualTo(2));
            Assert.That(jaw.GetSkill(def.id).stage, Is.EqualTo(SkillStage.Calamity));
        }
    }
}
