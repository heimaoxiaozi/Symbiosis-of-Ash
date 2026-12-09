using System.Linq;
using NUnit.Framework;
using SOA.Core.Data;

namespace SOA.Tests
{
    /// <summary>第 4、第 5 只伙伴（熔炉巨灵 / 蚀日残影）及其招式、食谱、器官配置校验。</summary>
    public class NewCompanionsConfigTests
    {
        [Test]
        public void FiveCompanions_Total()
        {
            var db = TestConfig.Load();
            Assert.That(db.Raw.companions.Count, Is.EqualTo(5));
        }

        [Test]
        public void Hellforge_IsMechaTankInFoundry_WithFourStagedSkills()
        {
            var db = TestConfig.Load();
            var c = db.Companion("hellforge");
            Assert.That(c.lineage, Is.EqualTo(Lineage.MechaGraft));
            Assert.That(c.role, Is.EqualTo(CombatRole.Tank));
            Assert.That(c.homeZone, Is.EqualTo("zone4_acid_foundry"));
            Assert.That(c.dietGroup, Is.EqualTo("mecha_graft"));
            Assert.That(c.defaultSkills.Count, Is.EqualTo(4));
            foreach (var s in c.defaultSkills)
                Assert.That(db.Skill(s).stages.Count, Is.EqualTo(3), s);
            // 招式侧重高温熔岩喷射与重甲护盾
            Assert.That(c.defaultSkills, Does.Contain("hellforge_lava_spray"));
            Assert.That(db.Skill("hellforge_bulwark").category, Is.EqualTo(SkillCategory.Protect));
        }

        [Test]
        public void VoidEclipse_IsFallenAngelInSpire_WithGravityControlAndTrueDamage()
        {
            var db = TestConfig.Load();
            var c = db.Companion("void_eclipse");
            Assert.That(c.lineage, Is.EqualTo(Lineage.FallenAngel));
            Assert.That(c.homeZone, Is.EqualTo("zone5_black_sun_spire"));
            Assert.That(c.dietGroup, Is.EqualTo("void_old_god"));
            Assert.That(c.defaultSkills.Count, Is.EqualTo(4));
            foreach (var s in c.defaultSkills)
                Assert.That(db.Skill(s).stages.Count, Is.EqualTo(3), s);
            // 黑洞引力控场
            Assert.That(db.Skill("void_singularity").category, Is.EqualTo(SkillCategory.Control));
            Assert.That(db.Skill("void_singularity").aoeRadius, Is.GreaterThan(0f));
            // 高额真实伤害：灾厄段倍率更高
            Assert.That(db.Skill("void_eclipse_lance").stages[2].power, Is.GreaterThanOrEqualTo(2.0f));
        }

        [Test]
        public void NewDietGroups_PreferSignatureFoods()
        {
            var db = TestConfig.Load();
            // 熔炉巨灵偏爱熔渣核心 / 高能电池
            var mecha = db.Diet("mecha_graft");
            Assert.That(db.Food("slag_core").tags.Any(t => mecha.preferredTags.Contains(t)), Is.True);
            Assert.That(db.Food("power_cell").tags.Any(t => mecha.preferredTags.Contains(t)), Is.True);
            // 蚀日残影偏爱虚空结晶 / 黑日残片
            var vog = db.Diet("void_old_god");
            Assert.That(db.Food("void_crystal").tags.Any(t => vog.preferredTags.Contains(t)), Is.True);
            Assert.That(db.Food("black_sun_shard").tags.Any(t => vog.preferredTags.Contains(t)), Is.True);
        }

        [Test]
        public void NewOrgans_GrantExistingSkills_ForMatchingLineages()
        {
            var db = TestConfig.Load();
            var foundry = db.Organ("foundry_colossus_core");
            Assert.That(db.HasSkill(foundry.grantsSkillId), Is.True);
            Assert.That(foundry.compatibleLineages, Does.Contain(Lineage.MechaGraft));

            var eye = db.Organ("black_sun_matrix_eye");
            Assert.That(db.HasSkill(eye.grantsSkillId), Is.True);
            Assert.That(eye.compatibleLineages, Does.Contain(Lineage.FallenAngel));
        }
    }
}
