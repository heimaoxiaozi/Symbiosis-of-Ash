using NUnit.Framework;
using SOA.Core.Data;

namespace SOA.Tests
{
    public class ConfigTests
    {
        [Test]
        public void AllConfigFiles_LoadAndValidate()
        {
            var db = TestConfig.Load();
            var errors = db.Validate();
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [Test]
        public void LaunchCompanions_HaveFourSkillsAndThreeStages()
        {
            var db = TestConfig.Load();
            foreach (var id in new[] { "ironjaw", "weeping_halo", "abyssal_executioner" })
            {
                var c = db.Companion(id);
                Assert.That(c.defaultSkills.Count, Is.EqualTo(4), id);
                foreach (var s in c.defaultSkills)
                    Assert.That(db.Skill(s).stages.Count, Is.EqualTo(3), s);
            }
        }

        [Test]
        public void EnumsParsedFromStrings()
        {
            var db = TestConfig.Load();
            Assert.That(db.Companion("weeping_halo").lineage, Is.EqualTo(Lineage.FallenAngel));
            Assert.That(db.Skill("halo_thorn_aegis").category, Is.EqualTo(SkillCategory.Protect));
            Assert.That(db.Skill("halo_thorn_aegis").stages[2].stage, Is.EqualTo(SkillStage.Calamity));
        }

        [Test]
        public void DuplicateIds_Throw()
        {
            var cfg = new GameConfig();
            cfg.foods.Add(new FoodDef { id = "x" });
            cfg.foods.Add(new FoodDef { id = "x" });
            Assert.Throws<ConfigException>(() => new ConfigDatabase(cfg));
        }
    }
}
