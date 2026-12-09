using System.Collections.Generic;
using NUnit.Framework;
using SOA.Core.Data;

namespace SOA.Tests
{
    /// <summary>权威生态区配置：加载、按前置遭遇解锁、以及据此校验伙伴/怪物/遭遇的 zoneId。</summary>
    public class ZoneConfigTests
    {
        [Test]
        public void RealConfig_HasFiveAuthoritativeZones_DrivingKnownZones()
        {
            var db = TestConfig.Load();
            Assert.That(db.Raw.zones.Count, Is.EqualTo(5));
            var known = db.KnownZones();
            foreach (var id in new[] { "zone1_rust_overpass", "zone2_spore_cathedral",
                "zone3_subway_underworld", "zone4_acid_foundry", "zone5_black_sun_spire" })
                Assert.That(known.Contains(id), Is.True, id);
            // 所有伙伴 homeZone 都在权威生态区内
            foreach (var c in db.Raw.companions)
                Assert.That(known.Contains(c.homeZone), Is.True, c.id);
        }

        [Test]
        public void ZonesUnlockedBy_GatesOnPrerequisiteEncounters()
        {
            var db = TestConfig.Load();
            var none = db.ZonesUnlockedBy(new HashSet<string>());
            Assert.That(none.Contains("zone1_rust_overpass"), Is.True);   // 开局即解锁
            Assert.That(none.Contains("zone2_spore_cathedral"), Is.False); // 需前置

            var afterRust = db.ZonesUnlockedBy(new HashSet<string> { "enc_sector01_rust" });
            Assert.That(afterRust.Contains("zone2_spore_cathedral"), Is.True);
            Assert.That(afterRust.Contains("zone3_subway_underworld"), Is.False);
        }

        [Test]
        public void Validate_RejectsCompanionHomeZoneOutsideAuthoritativeZones()
        {
            var cfg = Minimal();
            cfg.companions[0].homeZone = "zone_rogue";
            var errors = new ConfigDatabase(cfg).Validate();
            Assert.That(errors.Exists(e => e.Contains("homeZone 不在权威生态区内")), Is.True,
                string.Join("\n", errors));
        }

        [Test]
        public void Validate_RejectsZoneUnlockReferencingMissingEncounter()
        {
            var cfg = Minimal();
            cfg.zones.Add(new ZoneDef { zoneId = "zoneB", unlockByEncounterId = "enc_missing" });
            var errors = new ConfigDatabase(cfg).Validate();
            Assert.That(errors.Exists(e => e.Contains("前置解锁遭遇不存在")), Is.True,
                string.Join("\n", errors));
        }

        // 最小但合法：一个权威生态区 zoneA + 一只落在其中的伙伴。
        static GameConfig Minimal()
        {
            var cfg = new GameConfig();
            cfg.zones.Add(new ZoneDef { zoneId = "zoneA", nameZh = "甲区" });
            cfg.companions.Add(new CompanionDef
            {
                id = "c0", lineage = Lineage.AbyssBeast, role = CombatRole.Tank,
                dietGroup = "d0", homeZone = "zoneA",
                defaultSkills = new List<string> { "s0", "s1" },
            });
            cfg.skills.Add(StubSkill("s0"));
            cfg.skills.Add(StubSkill("s1"));
            cfg.dietGroups.Add(new DietGroupDef { id = "d0" });
            return cfg;
        }

        static SkillDef StubSkill(string id)
        {
            var s = new SkillDef { id = id };
            s.considerations.Add(new ConsiderationDef { name = "k", input = ContextKey.Constant });
            s.stages.Add(new SkillStageDef { stage = SkillStage.Nascent });
            s.stages.Add(new SkillStageDef { stage = SkillStage.Mature });
            s.stages.Add(new SkillStageDef { stage = SkillStage.Calamity });
            return s;
        }
    }
}
