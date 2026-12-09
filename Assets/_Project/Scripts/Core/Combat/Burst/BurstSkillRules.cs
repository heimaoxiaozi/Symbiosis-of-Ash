// Burst 分段技能规则（纯 C#，不依赖 UnityEngine）。
// 每段 Burst 由担当者释放一次分段技能（数值全部来自 rules.json 的 combat.burst），Runtime 只负责表现与空间查询：
//   I  （铁证 · 熔渣战锤）：破盾重击 —— 单体高倍率 + 暴露弱点若干秒；
//   II （泣环 · 荆棘环刃）：紫电环刃群控爆裂 —— 环刃命中点半径内所有敌人受到伤害；
//   III（烬 · 突击步枪） ：全速爆发 —— 极短间隔连射若干发；
//   Full Burst 不额外放技能（全队增伤 / 攻速 / 后坐 / 特效增强由 BurstController 提供）。
using SOA.Core.Data;

namespace SOA.Core.Combat
{
    /// <summary>一次 Burst 分段技能的结算计划。hits=0 表示该阶位没有分段技能。</summary>
    public struct BurstStrikePlan
    {
        public BurstStage stage;
        public float damagePerHit;   // 每次命中的基础伤害（再经 Full Burst 增伤等通用结算）
        public int hits;             // 命中次数（III 为连射发数，I / II 为 1）
        public float interval;       // 多段之间的间隔（秒）
        public float radius;         // 范围半径（米），0 = 单体
        public float exposeSeconds;  // 命中后暴露弱点的时长（秒），0 = 不暴露

        public bool IsValid => hits > 0;
    }

    public static class BurstSkillRules
    {
        /// <summary>按阶位与担当者武器基础伤害生成分段技能计划。</summary>
        public static BurstStrikePlan Plan(BurstStage stage, BurstTuningDef def, float weaponBaseDamage)
        {
            def = def ?? new BurstTuningDef();
            var p = new BurstStrikePlan { stage = stage };
            switch (stage)
            {
                case BurstStage.I:
                    p.hits = 1;
                    p.damagePerHit = weaponBaseDamage * def.stageIDamageMul;
                    p.exposeSeconds = def.stageIExposeSeconds;
                    break;
                case BurstStage.II:
                    p.hits = 1;
                    p.damagePerHit = weaponBaseDamage * def.stageIIDamageMul;
                    p.radius = def.stageIIRadius;
                    break;
                case BurstStage.III:
                    p.hits = def.stageIIIShots > 0 ? def.stageIIIShots : 1;
                    p.damagePerHit = weaponBaseDamage * def.stageIIIShotDamageMul;
                    p.interval = def.stageIIIShotInterval;
                    break;
            }
            return p;
        }

        /// <summary>范围判定（纯数学，供 Runtime 做空间查询后过滤）：平面距离平方 ≤ 半径平方。</summary>
        public static bool InRadius(float dx, float dz, float radius) => radius > 0f && dx * dx + dz * dz <= radius * radius;
    }
}
