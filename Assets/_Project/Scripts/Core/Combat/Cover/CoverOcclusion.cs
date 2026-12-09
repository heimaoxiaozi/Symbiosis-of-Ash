// 前景掩体遮挡几何（纯 C#，不依赖 UnityEngine）。
// 越肩镜头下，前景掩体墙位于“镜头与角色之间”。墙顶在角色身上挡到的高度取决于透视，
// 不等于墙的实际高度：镜头比墙顶高时，挡到的高度会低于墙高。
// 这里把“掩体顶缘对齐到膝盖～大腿中段”换算成墙高，并算出 Cover 时需要下沉多少才能完全藏到墙后。
// 只在 YZ 平面上计算（镜头正对纵深方向，左右偏移不影响遮挡高度）。
using System;

namespace SOA.Core.Combat
{
    public static class CoverOcclusion
    {
        /// <summary>膝盖～大腿中段的允许区间（占角色身高的比例，脚底为 0）。</summary>
        public const float KneeRatio = 0.28f;
        public const float MidThighRatio = 0.45f;

        /// <summary>沿视线把墙顶投到角色所在纵深平面上：墙顶在角色身上挡到的高度（米）。</summary>
        public static float ProjectedHeight(float camY, float camZ, float wallTopY, float wallZ, float actorZ)
        {
            float k = Ratio(camZ, wallZ, actorZ);
            return camY + (wallTopY - camY) * k;
        }

        /// <summary>要让墙顶恰好挡到角色身上 targetHeight（米）处，墙需要多高。</summary>
        public static float WallTopFor(float camY, float camZ, float targetHeight, float wallZ, float actorZ)
        {
            float k = Ratio(camZ, wallZ, actorZ);
            return camY + (targetHeight - camY) / k;
        }

        /// <summary>
        /// Cover 下沉比例（占身高）：缩放到 coverScale 后整体下沉，头顶最多露出 peekRatio。
        /// 可见顶部 = coverScale − sink ≤ occlusionRatio + peekRatio ⇒ sink ≥ coverScale − occlusionRatio − peekRatio。
        /// </summary>
        public static float CoverSinkRatio(float occlusionRatio, float coverScale, float peekRatio)
        {
            float sink = coverScale - occlusionRatio - peekRatio;
            return sink < 0f ? 0f : (sink > 0.95f ? 0.95f : sink);
        }

        /// <summary>挡到的高度是否落在膝盖～大腿中段（Aiming 时露出上半身与武器）。</summary>
        public static bool InKneeToMidThigh(float occlusionRatio) => occlusionRatio >= KneeRatio && occlusionRatio <= MidThighRatio;

        static float Ratio(float camZ, float wallZ, float actorZ)
        {
            float toWall = wallZ - camZ, toActor = actorZ - camZ;
            if (toWall <= 1e-4f || toActor <= toWall) throw new ArgumentException("掩体必须位于镜头与角色之间（camZ < wallZ < actorZ）");
            return toActor / toWall;
        }
    }
}
