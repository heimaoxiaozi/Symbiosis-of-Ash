using SOA.Core.Data;

namespace SOA.Core.World
{
    /// <summary>区域腐蚀难度修正系数：进入主角的受伤倍率 + 结算奖励倍率。</summary>
    public struct CorruptionModifier
    {
        public float incomingDamageMul; // 受伤倍率（战斗层乘在进入主角的伤害上）
        public float rewardMul;         // 奖励倍率（结算层乘在魂质 / 材料上，器官不受影响）
    }

    /// <summary>
    /// 依据区域推荐侵蚀阶与玩家当前侵蚀阶，计算“高危 / 压制”系数（纯函数，确定性，便于单测）。
    /// gap = recommendedCorruption − playerCorruption：
    ///   gap&gt;0 玩家越级（区域更危险）→ 受伤与奖励同步上调（高风险高回报）；
    ///   gap&lt;0 玩家碾压（侵蚀阶高于推荐）→ 腐蚀压制减伤，奖励不加成；
    ///   gap=0 对位 → 系数均为 1（不改变既有数值）。
    /// 不依赖 UnityEngine。
    /// </summary>
    public static class CorruptionScaling
    {
        public static CorruptionModifier Evaluate(int recommendedCorruption, int playerCorruption, CorruptionRulesDef rules)
        {
            rules = rules ?? new CorruptionRulesDef();
            int gap = recommendedCorruption - playerCorruption; // >0：玩家越级，区域更危险
            float risk, reward;
            if (gap >= 0)
            {
                risk = 1f + gap * rules.riskPerStep;
                reward = 1f + gap * rules.rewardPerStep;
            }
            else
            {
                risk = 1f + gap * rules.reliefPerStep; // gap<0 → 减伤（腐蚀压制）
                reward = 1f;                           // 碾压不额外加成奖励
            }
            return new CorruptionModifier
            {
                incomingDamageMul = Clamp(risk, rules.minRiskMul, rules.maxRiskMul),
                rewardMul = Clamp(reward, 1f, rules.maxRewardMul),
            };
        }

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
    }
}
