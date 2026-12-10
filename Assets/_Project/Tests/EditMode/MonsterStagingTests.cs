using NUnit.Framework;
using SOA.Core.Combat;
using SOA.Core.Data;

namespace SOA.Tests
{
    public class MonsterStagingTests
    {
        [Test]
        public void EaseOutCubic_StartsFast_EndsAtOne()
        {
            Assert.That(MonsterStaging.EaseOutCubic(0f), Is.EqualTo(0f).Within(1e-5f));
            Assert.That(MonsterStaging.EaseOutCubic(1f), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(MonsterStaging.EaseOutCubic(0.5f), Is.GreaterThan(0.8f), "前半段应已走完大部分距离（缓出）");
            Assert.That(MonsterStaging.EaseOutCubic(2f), Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void EaseOutBack_Overshoots_ThenSettles()
        {
            Assert.That(MonsterStaging.EaseOutBack(1f, 1.4f), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(MonsterStaging.EaseOutBack(0.8f, 1.4f), Is.GreaterThan(1f));
        }

        [Test]
        public void PlanEntrance_Ground_ComesFromFarSideAlley()
        {
            var p = MonsterStaging.PlanEntrance(false, 0.6f, 3.9f, 0.5f);
            Assert.That(p.kind, Is.EqualTo(MonsterEntranceKind.Ground));
            Assert.That(p.offsetDepth, Is.GreaterThan(0f), "从更远处进场");
            Assert.That(p.offsetLateral, Is.GreaterThan(0f), "右侧槽位从右侧巷口进");
            Assert.That(p.startHeight, Is.EqualTo(0f));
            Assert.That(p.duration, Is.InRange(0.8f, 1.6f));
            var left = MonsterStaging.PlanEntrance(false, -0.6f, 3.9f, 0.5f);
            Assert.That(left.offsetLateral, Is.LessThan(0f));
        }

        [Test]
        public void PlanEntrance_Hover_DivesFromAbove()
        {
            var p = MonsterStaging.PlanEntrance(true, 0f, 5f, 0.2f);
            Assert.That(p.kind, Is.EqualTo(MonsterEntranceKind.Dive));
            Assert.That(p.startHeight, Is.GreaterThan(5f));
        }

        [Test]
        public void PlanEntrance_SeedsDesync_SameTypeMonsters()
        {
            var a = MonsterStaging.PlanEntrance(false, 0.3f, 3.9f, 0.1f);
            var b = MonsterStaging.PlanEntrance(false, 0.3f, 3.9f, 0.9f);
            Assert.That(a.duration, Is.Not.EqualTo(b.duration));
            Assert.That(a.delay, Is.Not.EqualTo(b.delay));
        }

        [Test]
        public void ClearLane_PushesOutOfBossTorso_RespectingStreetBounds()
        {
            // 已在通道外：不动
            Assert.That(MonsterStaging.ClearLaneTargetX(5f, 0f, 3f, -7.5f, 7.5f), Is.EqualTo(5f));
            // 通道内偏右：推到右缘
            Assert.That(MonsterStaging.ClearLaneTargetX(1f, 0f, 3f, -7.5f, 7.5f), Is.EqualTo(3f));
            // 通道内偏左：推到左缘
            Assert.That(MonsterStaging.ClearLaneTargetX(-0.5f, 0f, 3f, -7.5f, 7.5f), Is.EqualTo(-3f));
            // 首领靠右、右缘超界：改推左侧
            Assert.That(MonsterStaging.ClearLaneTargetX(6.5f, 6f, 3f, -7.5f, 7.5f), Is.EqualTo(3f));
        }

        [Test]
        public void Weave_FadesOutNearStandoff()
        {
            Assert.That(MonsterStaging.WeaveOffset(1.3f, 0.4f, 0.6f, 1f), Is.EqualTo(0f).Within(1e-5f));
            Assert.That(System.Math.Abs(MonsterStaging.WeaveOffset(0.37f, 0.4f, 0.6f, 0f)), Is.LessThanOrEqualTo(0.6f + 1e-5f));
        }

        [Test]
        public void BossWave_OnlyBossRankUnitsGetBossEntrance()
        {
            var f = MonsterStaging.ResolveBossUnits(new[] { MonsterRank.Boss, MonsterRank.Normal, MonsterRank.Normal }, true);
            Assert.That(f, Is.EqualTo(new[] { true, false, false }), "随行小怪不应被当成首领（否则全部从天而降挤到首领落点）");
            Assert.That(MonsterStaging.ResolveBossUnits(new[] { MonsterRank.Normal, MonsterRank.Normal }, true), Is.EqualTo(new[] { true, false }));
            Assert.That(MonsterStaging.ResolveBossUnits(new[] { MonsterRank.Boss }, false), Is.EqualTo(new[] { false }));
        }

        [Test]
        public void SandboxBossWave_HasExactlyOneBossUnit()
        {
            var db = TestConfig.Load();
            var enc = db.Encounter("enc_mutant_sandbox");
            foreach (var w in enc.waves)
            {
                if (!w.isBoss) continue;
                var ranks = new System.Collections.Generic.List<MonsterRank>();
                foreach (var m in w.monsters) for (int i = 0; i < m.count; i++) ranks.Add(db.Monster(m.monsterId).rank);
                var flags = MonsterStaging.ResolveBossUnits(ranks.ToArray(), true);
                Assert.That(System.Array.FindAll(flags, x => x).Length, Is.EqualTo(1), w.waveId);
            }
        }

        [Test]
        public void DamageFalloff_FullNear_ReducedFar()
        {
            Assert.That(DamageFalloff.Multiplier(10f, 18f, 50f, 0.6f), Is.EqualTo(1f));
            Assert.That(DamageFalloff.Multiplier(60f, 18f, 50f, 0.6f), Is.EqualTo(0.6f).Within(1e-5f));
            float mid = DamageFalloff.Multiplier(34f, 18f, 50f, 0.6f);
            Assert.That(mid, Is.LessThan(1f).And.GreaterThan(0.6f));
            Assert.That(DamageFalloff.Multiplier(40f, 18f, 50f, 0.6f), Is.LessThan(mid), "越远越低");
        }

        [Test]
        public void SandboxFire_ReachesSpawnArea()
        {
            // 远景出生点（约 26~36m + 进场纵深偏移）必须在索敌半径内：怪物一出现小队就开火
            var c = TestConfig.Load().Combat;
            Assert.That(c.fire.autoAimRadius, Is.GreaterThanOrEqualTo(36f + 6f + 5f));
        }

        [Test]
        public void Boss_IsNotKnockedBack()
        {
            Assert.That(MonsterStaging.KnockbackScale(MonsterRank.Boss), Is.EqualTo(0f), "首领霸体：受击不后退");
            Assert.That(MonsterStaging.KnockbackScale(MonsterRank.Elite), Is.InRange(0.01f, 0.5f));
            Assert.That(MonsterStaging.KnockbackScale(MonsterRank.Normal), Is.EqualTo(1f));
        }
    }
}
