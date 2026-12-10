// 怪物进场 / 走位 / 首领让位的纯规则（纯 C#，不依赖 UnityEngine）。
// Runtime 只负责读位置、把这里算出的进度 / 目标横移写回 Transform 与立绘。
using System;
using SOA.Core.Data;

namespace SOA.Core.Combat
{
    /// <summary>怪物进场方式：地面怪从街道纵深 / 两侧巷口快步滑入；悬浮怪从高空俯冲落位。</summary>
    public enum MonsterEntranceKind
    {
        Ground,
        Dive
    }

    /// <summary>一只怪的进场轨迹参数（世界单位：米 / 秒），全部由 <see cref="MonsterStaging.PlanEntrance"/> 产出。</summary>
    public struct MonsterEntrancePlan
    {
        public MonsterEntranceKind kind;
        public float duration;      // 进场时长（秒）
        public float offsetLateral; // 起点相对落位的横向偏移（米，向外侧巷口）
        public float offsetDepth;   // 起点相对落位的纵深偏移（米，>0 = 更远）
        public float startHeight;   // 起点离地高度（米，俯冲用；地面怪 0）
        public float delay;         // 相位错开：每只怪进场前的随机延迟（秒）
    }

    public static class MonsterStaging
    {
        /// <summary>EaseOutCubic：起步快、到位前柔和减速（取消“闪现”的关键）。</summary>
        public static float EaseOutCubic(float x)
        {
            x = Clamp01(x);
            float u = 1f - x;
            return 1f - u * u * u;
        }

        /// <summary>EaseOutBack：落位时略微越过再回落（c = 过冲强度），俯冲收尾用。</summary>
        public static float EaseOutBack(float x, float c)
        {
            x = Clamp01(x);
            float c3 = c + 1f, u = x - 1f;
            return 1f + c3 * u * u * u + c * u * u;
        }

        /// <summary>
        /// 规划进场轨迹。lateral01 = 落位横向位置（−1 左 ~ +1 右），用于决定从哪侧巷口进；
        /// seed01 = 0..1 的个体随机数（同类怪错开时长 / 延迟 / 偏移幅度）。
        /// </summary>
        public static MonsterEntrancePlan PlanEntrance(bool hover, float lateral01, float worldHeight, float seed01)
        {
            seed01 = Clamp01(seed01);
            float side = lateral01 >= 0f ? 1f : -1f;
            float h = worldHeight > 0.1f ? worldHeight : 2f;
            if (hover)
            {
                return new MonsterEntrancePlan
                {
                    kind = MonsterEntranceKind.Dive,
                    duration = 0.95f + 0.3f * seed01,
                    offsetLateral = side * (1.5f + 1.5f * seed01),
                    offsetDepth = 4f + 2f * seed01,
                    startHeight = 7f + h * 0.8f,
                    delay = 0.35f * seed01
                };
            }
            return new MonsterEntrancePlan
            {
                kind = MonsterEntranceKind.Ground,
                duration = 1.05f + 0.35f * seed01,
                offsetLateral = side * (2.5f + 2f * Math.Abs(lateral01)) * (0.8f + 0.4f * seed01),
                offsetDepth = 4f + 2f * seed01,
                startHeight = 0f,
                delay = 0.3f * seed01
            };
        }

        /// <summary>
        /// 首领让位：返回该怪应移到的横向目标 x。若已在首领躯干通道（laneX ± halfWidth）之外，原地不动；
        /// 否则推到较近的一侧边缘之外；若那侧超出街道边界（minX..maxX），改推另一侧。
        /// </summary>
        public static float ClearLaneTargetX(float x, float laneX, float halfWidth, float minX, float maxX)
        {
            if (halfWidth <= 0f) return x;
            float dx = x - laneX;
            if (Math.Abs(dx) >= halfWidth) return x;
            float right = laneX + halfWidth, left = laneX - halfWidth;
            bool preferRight = dx >= 0f;
            float target = preferRight ? right : left;
            if (target > maxX || target < minX) target = preferRight ? left : right;
            return target < minX ? minX : (target > maxX ? maxX : target);
        }

        /// <summary>走位侧摆：推进时的横向蛇形漂移量（米），相位 / 频率按个体错开，靠近停靠点（progress→1）时收敛到 0。</summary>
        public static float WeaveOffset(float time, float seed01, float amplitude, float progress01)
        {
            float freq = 0.18f + 0.12f * Clamp01(seed01);   // 慢而大的弧线，不是左右抖
            float phase = seed01 * 6.2831853f;
            float fade = 1f - Clamp01(progress01);
            return (float)Math.Sin(time * freq * 6.2831853f + phase) * amplitude * fade;
        }

        /// <summary>
        /// 首领波里哪些怪按“首领”登场：只有首领级（rank == Boss）的怪物；波次标了首领但没有首领级怪物时（旧配置）取第一只。
        /// 非首领波全部为 false。随行小怪因此按普通编队从两翼进场，不会全部从天而降挤到首领落点。
        /// </summary>
        public static bool[] ResolveBossUnits(MonsterRank[] ranks, bool bossWave)
        {
            int n = ranks != null ? ranks.Length : 0;
            var flags = new bool[n];
            if (!bossWave || n == 0) return flags;
            bool any = false;
            for (int i = 0; i < n; i++) if (ranks[i] == MonsterRank.Boss) { flags[i] = true; any = true; }
            if (!any) flags[0] = true;
            return flags;
        }

        /// <summary>
        /// 受击击退倍率：首领霸体不后退（否则被持续火力一路推远、迟迟不出招，反而更好打）；精英只微退；普通怪全额。
        /// </summary>
        public static float KnockbackScale(MonsterRank rank)
        {
            switch (rank)
            {
                case MonsterRank.Boss: return 0f;
                case MonsterRank.Elite: return 0.35f;
                default: return 1f;
            }
        }

        static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
