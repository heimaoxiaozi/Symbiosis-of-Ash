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
            Assert.That(c.fire.shotDamage, Is.EqualTo(18f).Within(1e-4));
            Assert.That(c.fire.autoAimRadius, Is.EqualTo(55f).Within(1e-4));
            Assert.That(c.fire.autoAimRadius, Is.GreaterThanOrEqualTo(c.fire.falloffEnd), "索敌半径要覆盖到衰减终点（远景出生点）");
            Assert.That(c.fire.burstGainOnDealt, Is.EqualTo(0.12f).Within(1e-4));
            Assert.That(c.fire.burstGainOnHit, Is.EqualTo(0.25f).Within(1e-4));
        }

        [Test]
        public void Validate_FlagsBadFireValues()
        {
            var cfg = new GameConfig();
            cfg.combat.fire.shotDamage = 0f;
            cfg.combat.fire.autoAimRadius = -0.1f;
            cfg.combat.fire.burstGainOnHit = -1f;
            var errors = new ConfigDatabase(cfg).Validate();
            Assert.That(errors, Has.Some.Contains("combat.fire.shotDamage"));
            Assert.That(errors, Has.Some.Contains("combat.fire.autoAimRadius"));
            Assert.That(errors, Has.Some.Contains("combat.fire.burstGainOnHit"));
        }

        [Test]
        public void EncounterStart_ResetsStanceCoverAndBurst()
        {
            var db = TestConfig.Load();
            var s = new GameSession(db, 200f);
            // 上一场残留：蹲伏中、掩体打碎、Burst 打进 Full。
            s.Stance.EnterCover();
            s.Cover.Absorb(s.Cover.Max + 10f);
            s.Burst.AddGauge(db.Combat.burst.gaugeMax);
            Assert.That(s.Burst.TryAdvance(BurstStage.I), Is.True);
            Assert.That(s.Burst.TryAdvance(BurstStage.II), Is.True);
            Assert.That(s.Burst.TryAdvance(BurstStage.III), Is.True);
            Assume.That(s.Cover.Shattered && s.Burst.IsFullBurst && s.Stance.InCover);

            var anyEncounter = db.Raw.encounters[0].encounterId;
            s.StartEncounter(anyEncounter);

            Assert.That(s.Stance.IsAiming, Is.True, "新遭遇应起身回 Aiming");
            Assert.That(s.Cover.Shattered, Is.False, "新遭遇掩体应修满");
            Assert.That(s.Cover.Ratio, Is.EqualTo(1f).Within(1e-4));
            Assert.That(s.Burst.Idle, Is.True, "新遭遇 Burst 连携应清零");
            Assert.That(s.Burst.Gauge, Is.EqualTo(0f));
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
            float share = s.CombatTuning.cover.aimingAbsorbRatio;
            // Aiming（默认）：掩体在小队与敌群之间，按 aimingAbsorbRatio 分担，其余打到主角。
            s.DamagePlayer(50f, out _);
            Assert.That(s.Player.hp, Is.EqualTo(200f - 50f * (1f - share)).Within(1e-3));
            Assert.That(s.Cover.Durability, Is.EqualTo(300f - 50f * share).Within(1e-3), "Aiming 时怪物命中也要扣 COVER");

            // 进入 Cover：整发由掩体承受，主角不掉血。
            float hp = s.Player.hp, cover = s.Cover.Durability;
            s.Stance.EnterCover();
            s.DamagePlayer(100f, out _);
            Assert.That(s.Player.hp, Is.EqualTo(hp).Within(1e-4), "掩体未碎时完全吸收");
            Assert.That(s.Cover.Durability, Is.EqualTo(cover - 100f).Within(1e-3));
        }

        [Test]
        public void CoverAimingShare_IsValidated()
        {
            var cfg = new GameConfig();
            cfg.combat.cover.aimingAbsorbRatio = 1.5f;
            Assert.That(new ConfigDatabase(cfg).Validate(), Has.Some.Contains("aimingAbsorbRatio"));
            Assert.That(TestConfig.Load().Combat.cover.aimingAbsorbRatio, Is.InRange(0f, 1f));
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
    
        [Test]
        public void HeroRifle_IsRapidFire_ButBurstKeepsFullBase()
        {
            var db = TestConfig.Load();
            var w = db.Combat.hero.weapon;
            Assert.That(w.attackInterval, Is.LessThanOrEqualTo(0.15f), "突击步枪应为连射（≥ 约 7 发/秒）");
            float dps = SOA.Core.Combat.WeaponRules.BaseShotDamage(db.Combat.fire, w) / w.attackInterval;
            Assert.That(dps, Is.InRange(30f, 45f), "提高射速时单发伤害同比下调，DPS 不应暴涨");
            Assert.That(SOA.Core.Combat.WeaponRules.BurstBaseDamage(db.Combat.fire, w), Is.EqualTo(db.Combat.fire.shotDamage).Within(1e-3), "Burst 基准不受连射单发降低影响");
        }
}
}
