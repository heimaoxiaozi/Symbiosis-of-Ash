using System;

namespace SOA.Core.Combat
{
    /// <summary>主角生命 / 理智 / 左臂侵蚀。</summary>
    public class PlayerVitals
    {
        public float maxHp;
        public float hp;
        public float baseSanityMax = 100f;
        public float sanityMaxPenalty;   // 死亡后暂时削减的理智上限，篝火休息逐步恢复
        public float sanity;
        public int corruptionLevel;      // 左臂异变加深层数（剧情/外观/结局分支读取）

        public float SanityMax => Math.Max(10f, baseSanityMax - sanityMaxPenalty);
        public float HpRatio => maxHp <= 0f ? 0f : hp / maxHp;
        public bool IsDead => hp <= 0f;

        public PlayerVitals(float maxHp)
        {
            this.maxHp = maxHp;
            hp = maxHp;
            sanity = baseSanityMax;
        }

        public void Heal(float amount) => hp = Math.Min(maxHp, hp + Math.Max(0f, amount));

        /// <summary>直接扣血（不触发替死判定，用于超载自损等）。</summary>
        public void Drain(float amount) => hp = Math.Max(0f, hp - Math.Max(0f, amount));
    }
}
