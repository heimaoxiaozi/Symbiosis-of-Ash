using NUnit.Framework;
using SOA.Core;
using SOA.Core.Combat.UtilityAI;
using SOA.Core.Data;
using SOA.Core.Roster;

namespace SOA.Tests
{
    public class UtilityAITests
    {
        ConfigDatabase _db;

        [SetUp] public void Setup() => _db = TestConfig.Load();

        UtilityBrain Brain(string defId) => new UtilityBrain(_db, CompanionInstance.Create(_db.Companion(defId), defId + "_1"));

        static CombatContext Ctx() => new CombatContext()
            .Set(ContextKey.OwnerHpRatio, 1f).Set(ContextKey.SelfHpRatio, 1f).Set(ContextKey.TargetHpRatio, 1f);

        [Test]
        public void Curves_BasicShapes()
        {
            Assert.That(ResponseCurve.Evaluate(new CurveDef { type = CurveType.Linear }, 0.3f), Is.EqualTo(0.3f).Within(1e-4));
            Assert.That(ResponseCurve.Evaluate(new CurveDef { type = CurveType.Linear, invert = true }, 0.3f), Is.EqualTo(0.7f).Within(1e-4));
            Assert.That(ResponseCurve.Evaluate(new CurveDef { type = CurveType.Quadratic, k = 2 }, 0.5f), Is.EqualTo(0.25f).Within(1e-4));
            Assert.That(ResponseCurve.Evaluate(new CurveDef { type = CurveType.Step, threshold = 0.5f }, 0.49f), Is.EqualTo(0f));
            Assert.That(ResponseCurve.Evaluate(new CurveDef { type = CurveType.Logistic, m = 10, threshold = 0.5f }, 0.5f), Is.EqualTo(0.5f).Within(1e-4));
            Assert.That(ResponseCurve.Normalize(15f, 0f, 10f), Is.EqualTo(1f));
        }

        [Test]
        public void Ironjaw_FarTarget_Charges()
        {
            var d = Brain("ironjaw").Decide(Ctx().Set(ContextKey.DistanceToTarget, 9f).Set(ContextKey.TargetIsElite, true));
            Assert.That(d.skillId, Is.EqualTo("ironjaw_armor_charge"));
        }

        [Test]
        public void Ironjaw_AdjacentElite_BitesToExposeWeakPoint()
        {
            var d = Brain("ironjaw").Decide(Ctx().Set(ContextKey.DistanceToTarget, 0.5f).Set(ContextKey.TargetIsElite, true));
            Assert.That(d.skillId, Is.EqualTo("ironjaw_throat_rip"));
        }

        [Test]
        public void Ironjaw_Surrounded_Quakes()
        {
            var d = Brain("ironjaw").Decide(Ctx().Set(ContextKey.DistanceToTarget, 1.5f)
                .Set(ContextKey.EnemiesNearSelf, 6).Set(ContextKey.EnemiesNearOwner, 5)
                .Set(ContextKey.TargetWeakPointExposed, true));
            Assert.That(d.skillId, Is.EqualTo("ironjaw_bone_quake"));
        }

        [Test]
        public void Halo_OwnerLowHpUnderAttack_Shields()
        {
            var d = Brain("weeping_halo").Decide(Ctx().Set(ContextKey.DistanceToTarget, 8f)
                .Set(ContextKey.OwnerHpRatio, 0.15f).Set(ContextKey.OwnerUnderAttack, true));
            Assert.That(d.skillId, Is.EqualTo("halo_thorn_aegis"));
        }

        [Test]
        public void Executioner_LowHpTargetWithWeakPoint_Executes()
        {
            var d = Brain("abyssal_executioner").Decide(Ctx().Set(ContextKey.DistanceToTarget, 1f)
                .Set(ContextKey.TargetHpRatio, 0.1f).Set(ContextKey.TargetWeakPointExposed, true));
            Assert.That(d.skillId, Is.EqualTo("wuchang_decapitate"));
        }

        [Test]
        public void Cooldown_ForcesNextBestSkill_ThenRecovers()
        {
            var brain = Brain("ironjaw");
            var ctx = Ctx().Set(ContextKey.DistanceToTarget, 9f).Set(ContextKey.TargetIsElite, true);
            Assert.That(brain.Decide(ctx).skillId, Is.EqualTo("ironjaw_armor_charge"));
            brain.CommitSkill("ironjaw_armor_charge");
            Assert.That(brain.Decide(ctx).skillId, Is.Not.EqualTo("ironjaw_armor_charge"));
            brain.Tick(10f);
            Assert.That(brain.Decide(ctx).skillId, Is.EqualTo("ironjaw_armor_charge"));
        }

        [Test]
        public void RecallWhistle_PrefersProtect_SuppressesEngage()
        {
            var halo = Brain("weeping_halo");
            var ctx = Ctx().Set(ContextKey.DistanceToTarget, 10f).Set(ContextKey.OwnerHpRatio, 0.9f).Set(ContextKey.OwnerUnderAttack, true);
            Assert.That(halo.Decide(ctx).skillId, Is.EqualTo("halo_profane_bolt"));
            ctx.WithWhistle(WhistleCommand.Recall);
            Assert.That(halo.Decide(ctx).skillId, Is.EqualTo("halo_thorn_aegis"));
        }

        [Test]
        public void ComboWindow_OpensForPartnerOnly()
        {
            var party = new PartyCoordinator();
            var jaw = CompanionInstance.Create(_db.Companion("ironjaw"), "a");
            var wu = CompanionInstance.Create(_db.Companion("abyssal_executioner"), "b");
            party.NotifySkillUsed("a", _db.Skill("ironjaw_armor_charge"), new[] { jaw, wu });
            Assert.That(party.ComboOpenFor("b"), Is.True);
            Assert.That(party.ComboOpenFor("a"), Is.False);
            party.Tick(2f);
            Assert.That(party.ComboOpenFor("b"), Is.False);
        }

        [Test]
        public void NoViableSkill_ReturnsNullForDefaultBehaviour()
        {
            var brain = Brain("ironjaw");
            foreach (var s in brain.Self.loadout) brain.CommitSkill(s);
            Assert.That(brain.Decide(Ctx()).skillId, Is.Null);
        }
    }
}
