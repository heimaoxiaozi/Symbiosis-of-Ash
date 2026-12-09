using NUnit.Framework;
using SOA.Core.Combat;
using SOA.Core.Data;

namespace SOA.Tests
{
    /// <summary>前景掩体遮挡几何：墙顶对齐膝盖～大腿中段；Cover 下沉后完全藏到墙后。</summary>
    public class CoverOcclusionTests
    {
        // 与 PortraitCameraRig / SandboxSceneBuilder 默认布局一致：镜头 (y 3.0, z −7.8)，墙 z −0.95，角色 z 0
        const float CamY = 3.0f, CamZ = -7.8f, WallZ = -0.95f, ActorZ = 0f;

        [Test]
        public void WallTop_RoundTrips_ToTargetHeight()
        {
            float target = 0.36f * 1.85f;
            float top = CoverOcclusion.WallTopFor(CamY, CamZ, target, WallZ, ActorZ);
            Assert.That(CoverOcclusion.ProjectedHeight(CamY, CamZ, top, WallZ, ActorZ), Is.EqualTo(target).Within(1e-4));
            Assert.That(top, Is.GreaterThan(target), "镜头高于墙顶时，墙要比挡到的高度更高（透视）");
        }

        [Test]
        public void ConfiguredRatio_IsKneeToMidThigh()
        {
            var cover = TestConfig.Load().Combat.cover;
            Assert.That(CoverOcclusion.InKneeToMidThigh(cover.occlusionTargetRatio), Is.True);
            var bad = new GameConfig();
            bad.combat.cover.occlusionTargetRatio = 0.6f; // 挡到腰以上：Aiming 露不出上半身
            Assert.That(new ConfigDatabase(bad).Validate(), Has.Some.Contains("occlusionTargetRatio"));
        }

        [Test]
        public void CoverSink_HidesWholeBody_BehindWall()
        {
            var cover = TestConfig.Load().Combat.cover;
            const float coverScale = 0.92f;
            float sink = CoverOcclusion.CoverSinkRatio(cover.occlusionTargetRatio, coverScale, cover.coverPeekRatio);
            float visibleTop = coverScale - sink;
            Assert.That(visibleTop, Is.LessThanOrEqualTo(cover.occlusionTargetRatio + cover.coverPeekRatio + 1e-4));
            Assert.That(sink, Is.GreaterThan(0.4f).And.LessThan(0.95f));
        }

        [Test]
        public void WallBehindSquad_ProjectsAboveWallTop()
        {
            // 掩体在角色身后（z +0.9）：镜头高于墙顶时，墙顶线在角色身上的投影高于墙本身
            float occ = CoverOcclusion.ProjectedHeight(CamY, CamZ, 1.05f, 0.9f, ActorZ);
            Assert.That(occ, Is.GreaterThan(1.05f).And.LessThan(CamY));
            Assert.Throws<System.ArgumentException>(() => CoverOcclusion.ProjectedHeight(CamY, CamZ, 1f, -9f, ActorZ), "墙在镜头后面");
        }
    }
}
