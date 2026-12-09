using NUnit.Framework;
using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Data;

namespace SOA.Tests
{
    public class CombatTuningConfigTests
    {
        [Test]
        public void RulesJson_CombatSection_LoadsWithExpectedValues()
        {
            var db = TestConfig.Load();
            var c = db.Combat;
            Assert.That(c, Is.Not.Null);
            Assert.That(c.cover.maxDurability, Is.EqualTo(300f).Within(1e-4));
            Assert.That(c.aim.maxYawDeg, Is.EqualTo(35f).Within(1e-4));
            Assert.That(c.aim.maxPitchDeg, Is.EqualTo(20f).Within(1e-4));
            Assert.That(c.burst.gaugeMax, Is.EqualTo(100f).Within(1e-4));
            Assert.That(c.burst.fullBurstDamageMul, Is.EqualTo(1.5f).Within(1e-4));
            Assert.That(c.recoil.burstFire.kickAmplitude, Is.EqualTo(0.04f).Within(1e-4));
            Assert.That(c.recoil.heavy.kickAmplitude, Is.EqualTo(0.14f).Within(1e-4));
        }

        [Test]
        public void RealConfig_PassesValidation()
        {
            Assert.That(TestConfig.Load().Validate(), Is.Empty);
        }

        [Test]
        public void Validate_FlagsBadCombatValues()
        {
            var cfg = new GameConfig();
            cfg.combat.cover.maxDurability = 0f;      // 非法
            cfg.combat.aim.maxYawDeg = 120f;          // 超出 (0,90]
            cfg.combat.burst.fullBurstDamageMul = 0.5f; // < 1
            cfg.combat.recoil.heavy.stiffness = -1f;  // 必须为正
            var errors = new ConfigDatabase(cfg).Validate();
            Assert.That(errors, Has.Some.Contains("combat.cover.maxDurability"));
            Assert.That(errors, Has.Some.Contains("combat.aim.maxYawDeg"));
            Assert.That(errors, Has.Some.Contains("combat.burst.fullBurstDamageMul"));
            Assert.That(errors, Has.Some.Contains("combat.recoil.heavy.stiffness"));
        }

        [Test]
        public void MissingCombatSection_UsesSafeDefaults_AndValidates()
        {
            // combat 字段缺省（新建 GameConfig 即模拟 rules.json 无 combat 段）。
            var cfg = new GameConfig();
            var db = new ConfigDatabase(cfg);
            Assert.That(db.Combat, Is.Not.Null);
            Assert.That(db.Combat.cover.maxDurability, Is.GreaterThan(0f));
            // 其余真实配置校验在别处；此处只确认 combat 默认值自身合法。
            foreach (var e in db.Validate())
                Assert.That(e, Does.Not.StartWith("combat."), "默认 combat 不应产生校验错误：" + e);
        }

        [Test]
        public void SpringDamper_KickThenSettlesBackToRest()
        {
            var s = new SpringState();
            s = SpringDamper.Kick(s, 0.2f);
            Assert.That(s.velocity, Is.EqualTo(0.2f).Within(1e-4));
            for (int i = 0; i < 600; i++)
                s = SpringDamper.Step(s, 0f, 120f, 14f, 0.016f);
            Assert.That(s.value, Is.EqualTo(0f).Within(1e-2), "应回正到静止");
            Assert.That(s.velocity, Is.EqualTo(0f).Within(1e-2));
        }

        [Test]
        public void RecoilProfile_PicksHeavyVsBurstFire()
        {
            var combat = new CombatTuningDef();
            Assert.That(RecoilProfile.Pick(combat, heavy: true).kickAmplitude,
                Is.EqualTo(combat.recoil.heavy.kickAmplitude).Within(1e-4));
            Assert.That(RecoilProfile.Pick(combat, heavy: false).kickAmplitude,
                Is.EqualTo(combat.recoil.burstFire.kickAmplitude).Within(1e-4));
        }

        [Test]
        public void GameSession_CoverAbsorbsDamage_WhenInCover()
        {
            var s = new GameSession(TestConfig.Load(), 200f);
            // Aiming（默认）：掩体不介入，主角直接受伤。
            s.DamagePlayer(50f, out _);
            Assert.That(s.Player.hp, Is.EqualTo(150f).Within(1e-4));
            Assert.That(s.Cover.Ratio, Is.EqualTo(1f).Within(1e-4));

            // 进入 Cover：伤害由掩体承受，主角不掉血。
            s.Stance.EnterCover();
            s.DamagePlayer(100f, out _);
            Assert.That(s.Player.hp, Is.EqualTo(150f).Within(1e-4), "掩体未碎时完全吸收");
            Assert.That(s.Cover.Durability, Is.EqualTo(200f).Within(1e-4));
        }

        [Test]
        public void GameSession_CoverOverflow_SpillsToPlayer()
        {
            var s = new GameSession(TestConfig.Load(), 200f);
            s.Stance.EnterCover();
            // 掩体满耐久 300，一次打 350：吸收 300 碎裂，溢出 50 转主角。
            s.DamagePlayer(350f, out _);
            Assert.That(s.Cover.Shattered, Is.True);
            Assert.That(s.Player.hp, Is.EqualTo(150f).Within(1e-4));
        }
    }
}
