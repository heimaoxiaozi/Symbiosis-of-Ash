// 远距离伤害衰减（纯 C#）：小队在怪物刚出现时就开火，远处只打出部分伤害，贴近掩体才全额。
using System;

namespace SOA.Core.Combat
{
    public static class DamageFalloff
    {
        /// <summary>start 内 = 1；start→end 平滑下降到 minMul；end 以外 = minMul。</summary>
        public static float Multiplier(float distance, float start, float end, float minMul)
        {
            if (minMul > 1f) minMul = 1f;
            if (minMul < 0f) minMul = 0f;
            if (distance <= start || end <= start) return 1f;
            if (distance >= end) return minMul;
            float t = (distance - start) / (end - start);
            t = t * t * (3f - 2f * t);
            return 1f + (minMul - 1f) * t;
        }
    }
}
