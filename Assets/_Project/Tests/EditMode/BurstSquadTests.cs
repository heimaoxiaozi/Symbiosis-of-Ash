using NUnit.Framework;
using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Data;

namespace SOA.Tests
{
    /// <summary>
    /// 阶段B 拍板：单武器聚焦写进配置；小队分阶 Burst（铁证 I → 泣环 II → 烬 III → Full Burst）；
    /// 铁证改名只改显示名、id 保持 ironjaw。
    /// </summary>
    public class BurstSquadTests
    {
        static GameSession NewSessionWithSquad(ConfigDatabase db)
        {
            var s = new GameSession(db, 200f);
            s.GrantCompanion("ironjaw");
            s.GrantCompanion("weeping_halo");
            return s;
        }

        [Test]
        public void Ironjaw_DisplayNameIsTiezheng_IdUnchanged()
        {
            var db = TestConfig.Load();
            Assert.That(db.HasCompanion("ironjaw"), Is.True, "id 必须保持 ironjaw，存档与 meta 依赖它");
            Assert.That(db.Companion("ironjaw").nameZh, Is.EqualTo("铁证"));
        }

        [Test]
        public void SingleWeapons_AreDeclaredInConfig()
        {
            var db = TestConfig.Load();
            var hero = db.Combat.hero;
            Assert.That(hero.nameZh, Is.EqualTo("烬"));
            Assert.That(hero.weapon.type, Is.EqualTo(WeaponType.AssaultRifle));
            Assert.That(hero.weapon.recoilTier, Is.EqualTo(RecoilTier.BurstFire));

            var halo = db.Companion("weeping_halo").weapon;
            Assert.That(halo, Is.Not.Null);
            Assert.That(halo.type, Is.EqualTo(WeaponType.ThornChakram));

            var launcher = db.Companion("ironjaw").weapon;
            Assert.That(launcher, Is.Not.Null);
            Assert.That(launcher.type, Is.EqualTo(WeaponType.SlagLauncher));
            Assert.That(launcher.recoilTier, Is.EqualTo(RecoilTier.Heavy));
            Assert.That(launcher.attackInterval, Is.GreaterThan(halo.attackInterval), "火箭筒应比环刃慢");
            Assert.That(SplashRules.HasSplash(launcher), Is.True, "火箭筒必须有爆炸溅射");
        }

        [Test]
        public void BurstStages_AreFixedPerCharacter()
        {
            var db = TestConfig.Load();
            var s = NewSessionWithSquad(db);
            Assert.That(s.BurstStageOf("ironjaw"), Is.EqualTo(BurstStage.I));
            Assert.That(s.BurstStageOf("weeping_halo"), Is.EqualTo(BurstStage.II));
            Assert.That(s.BurstStageOf(GameSession.HeroBurstOwnerId), Is.EqualTo(BurstStage.III));
            Assert.That(s.BurstOwnerOf(BurstStage.I), Is.EqualTo("ironjaw"));
            Assert.That(s.BurstOwnerOf(BurstStage.II), Is.EqualTo("weeping_halo"));
            Assert.That(s.BurstOwnerOf(BurstStage.III), Is.EqualTo(GameSession.HeroBurstOwnerId));
        }

        [Test]
        public void SquadRelay_I_II_III_EntersFullBurst()
        {
            var db = TestConfig.Load();
            var s = NewSessionWithSquad(db);
            s.Burst.AddGauge(db.Combat.burst.gaugeMax);

            // 不按顺序：泣环 / 烬 都不能起手
            Assert.That(s.CanBurstBy("weeping_halo"), Is.False);
            Assert.That(s.TryBurstBy(GameSession.HeroBurstOwnerId), Is.False);
            Assert.That(s.CanBurstBy("ironjaw"), Is.True);

            Assert.That(s.TryBurstBy("ironjaw"), Is.True);
            Assert.That(s.Burst.Stage, Is.EqualTo(BurstStage.I));
            Assert.That(s.TryBurstBy("ironjaw"), Is.False, "同一人不能连按两段");
            Assert.That(s.TryBurstBy("weeping_halo"), Is.True);
            Assert.That(s.Burst.Stage, Is.EqualTo(BurstStage.II));
            Assert.That(s.TryBurstBy(GameSession.HeroBurstOwnerId), Is.True);

            // Burst III 触发后立即进入 Full Burst（无额外等待），Full 期间 1.5× 增伤
            Assert.That(s.Burst.IsFullBurst, Is.True);
            Assert.That(s.Burst.OutgoingDamageMultiplier, Is.EqualTo(db.Combat.burst.fullBurstDamageMul).Within(1e-4));
            Assert.That(s.Burst.FullBurstRemaining, Is.EqualTo(db.Combat.burst.fullBurstDuration).Within(1e-4));
        }

        [Test]
        public void FullBurst_SpeedsUpAttacks_ThenResets()
        {
            var db = TestConfig.Load();
            var s = NewSessionWithSquad(db);
            Assert.That(s.Burst.AttackIntervalScale, Is.EqualTo(1f).Within(1e-4));
            s.Burst.AddGauge(db.Combat.burst.gaugeMax);
            s.TryBurstNext(); s.TryBurstNext(); s.TryBurstNext();
            Assert.That(s.Burst.IsFullBurst, Is.True);
            Assert.That(s.Burst.AttackIntervalScale, Is.EqualTo(1f / db.Combat.burst.fullBurstAttackSpeedMul).Within(1e-4));
            // Full Burst 结束 → 回到 None，可重新充能开始下一轮循环
            s.Burst.Tick(db.Combat.burst.fullBurstDuration + 0.1f);
            Assert.That(s.Burst.Idle, Is.True);
            Assert.That(s.Burst.AttackIntervalScale, Is.EqualTo(1f).Within(1e-4));
            s.Burst.AddGauge(db.Combat.burst.gaugeMax);
            Assert.That(s.CanBurstBy("ironjaw"), Is.True, "Full Burst 结束后能重新起手");
        }

        [Test]
        public void TryBurstNext_RoutesToCurrentStageOwner()
        {
            var db = TestConfig.Load();
            var s = NewSessionWithSquad(db);
            s.Burst.AddGauge(db.Combat.burst.gaugeMax);
            Assert.That(s.TryBurstNext(), Is.True); Assert.That(s.Burst.Stage, Is.EqualTo(BurstStage.I));
            Assert.That(s.TryBurstNext(), Is.True); Assert.That(s.Burst.Stage, Is.EqualTo(BurstStage.II));
            Assert.That(s.TryBurstNext(), Is.True); Assert.That(s.Burst.IsFullBurst, Is.True);
            Assert.That(s.TryBurstNext(), Is.False, "Full Burst 期间不接受新的连携");
        }

        [Test]
        public void OwnerNotInSquad_CannotTrigger_AndChainIsBlocked()
        {
            var db = TestConfig.Load();
            var s = new GameSession(db, 200f);
            s.GrantCompanion("weeping_halo"); // 小队里没有铁证
            s.Burst.AddGauge(db.Combat.burst.gaugeMax);
            Assert.That(s.BurstOwnerOf(BurstStage.I), Is.Null);
            Assert.That(s.TryBurstBy("ironjaw"), Is.False, "不在随行小队里的角色不能触发");
            Assert.That(s.TryBurstNext(), Is.False);
        }

        [Test]
        public void Recoil_HammerIsHeavy_FullBurstForcesHeavy()
        {
            Assert.That(RecoilProfile.IsHeavy(RecoilTier.Heavy, false), Is.True);
            Assert.That(RecoilProfile.IsHeavy(RecoilTier.BurstFire, false), Is.False);
            Assert.That(RecoilProfile.IsHeavy(RecoilTier.BurstFire, true), Is.True, "Full Burst 走 heavy 档");
        }

        [Test]
        public void WeaponDamage_ScalesShotDamageByWeaponMul()
        {
            var db = TestConfig.Load();
            var fire = db.Combat.fire;
            var hammer = db.Companion("ironjaw").weapon;
            Assert.That(WeaponRules.BaseShotDamage(fire, hammer), Is.EqualTo(fire.shotDamage * hammer.damageMul).Within(1e-4));
            Assert.That(WeaponRules.BaseShotDamage(fire, null), Is.EqualTo(fire.shotDamage).Within(1e-4));
            Assert.That(WeaponRules.BurstBaseDamage(fire, hammer), Is.EqualTo(fire.shotDamage * hammer.damageMul).Within(1e-4), "未配置 burstDamageMul 时沿用 damageMul");
        }

        [Test]
        public void Validate_FlagsBadWeaponAndUncoveredStage()
        {
            var cfg = new GameConfig();
            cfg.combat.hero.burstStage = 3;
            cfg.combat.hero.weapon.attackInterval = 0f;           // 非法
            cfg.companions.Add(new CompanionDef { id = "x", burstStage = 5 }); // 超出 0~3
            cfg.companions.Add(new CompanionDef { id = "y", burstStage = 1 }); // 担当却没武器
            var errors = new ConfigDatabase(cfg).Validate();
            Assert.That(errors, Has.Some.Contains("combat.hero.weapon.attackInterval"));
            Assert.That(errors, Has.Some.Contains("companion x.burstStage"));
            Assert.That(errors, Has.Some.Contains("companion y 担当 Burst 1 却没有配置 weapon"));
            Assert.That(errors, Has.Some.Contains("没有任何角色担当 Burst 2"));
        }
    

        [Test]
        public void BurstStageSkills_FollowConfig()
        {
            var db = TestConfig.Load();
            var b = db.Combat.burst;
            const float baseDmg = 10f;
            var p1 = BurstSkillRules.Plan(BurstStage.I, b, baseDmg);
            Assert.That(p1.hits, Is.EqualTo(1));
            Assert.That(p1.damagePerHit, Is.EqualTo(baseDmg * b.stageIDamageMul).Within(1e-4));
            Assert.That(p1.exposeSeconds, Is.GreaterThan(0f), "铁证破盾必须暴露弱点");

            var p2 = BurstSkillRules.Plan(BurstStage.II, b, baseDmg);
            Assert.That(p2.radius, Is.EqualTo(b.stageIIRadius), "泣环 Burst II 是范围群控");
            Assert.That(BurstSkillRules.InRadius(1f, 1f, p2.radius), Is.True);
            Assert.That(BurstSkillRules.InRadius(p2.radius, 1f, p2.radius), Is.False);

            var p3 = BurstSkillRules.Plan(BurstStage.III, b, baseDmg);
            Assert.That(p3.hits, Is.EqualTo(b.stageIIIShots));
            Assert.That(p3.interval, Is.EqualTo(b.stageIIIShotInterval));

            Assert.That(BurstSkillRules.Plan(BurstStage.Full, b, baseDmg).IsValid, Is.False, "Full Burst 不放分段技能");
            Assert.That(BurstSkillRules.Plan(BurstStage.None, b, baseDmg).IsValid, Is.False);
        }

        [Test]
        public void BurstStageSkills_InvalidConfig_IsRejected()
        {
            var cfg = new GameConfig();
            cfg.combat.burst.stageIIRadius = 0f;
            cfg.combat.burst.stageIIIShots = 0;
            var all = string.Join("\n", new ConfigDatabase(cfg).Validate());
            Assert.That(all, Does.Contain("stageIIRadius"));
            Assert.That(all, Does.Contain("stageIIIShots"));
        }
    }
}
