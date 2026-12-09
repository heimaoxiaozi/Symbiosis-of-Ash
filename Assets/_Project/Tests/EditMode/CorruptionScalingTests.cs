using System;
using NUnit.Framework;
using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Data;
using SOA.Core.World;

namespace SOA.Tests
{
    /// <summary>区域腐蚀难度修正：纯函数系数、GameSession 查询、结算奖励放大。</summary>
    public class CorruptionScalingTests
    {
        static readonly CorruptionRulesDef Rules = new CorruptionRulesDef(); // 默认系数

        [Test]
        public void Evaluate_OnLevel_IsNeutral()
        {
            var m = CorruptionScaling.Evaluate(2, 2, Rules);
            Assert.That(m.incomingDamageMul, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(m.rewardMul, Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void Evaluate_UnderLeveled_RaisesRiskAndReward()
        {
            // 区域推荐 4、玩家 1 → gap=3：risk=1+3*0.15=1.45，reward=1+3*0.2=1.6。
            var m = CorruptionScaling.Evaluate(4, 1, Rules);
            Assert.That(m.incomingDamageMul, Is.EqualTo(1.45f).Within(1e-5f));
            Assert.That(m.rewardMul, Is.EqualTo(1.6f).Within(1e-5f));
        }

        [Test]
        public void Evaluate_OverLeveled_SuppressesDamage_NoRewardBonus()
        {
            // 区域推荐 0、玩家 4 → gap=-4：risk=1-4*0.05=0.8，reward=1（碾压不加成）。
            var m = CorruptionScaling.Evaluate(0, 4, Rules);
            Assert.That(m.incomingDamageMul, Is.EqualTo(0.8f).Within(1e-5f));
            Assert.That(m.rewardMul, Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void Evaluate_Clamps_ToConfiguredBounds()
        {
            // 超大差值被上下限钳制。
            var hi = CorruptionScaling.Evaluate(99, 0, Rules);
            Assert.That(hi.incomingDamageMul, Is.EqualTo(Rules.maxRiskMul).Within(1e-5f));
            Assert.That(hi.rewardMul, Is.EqualTo(Rules.maxRewardMul).Within(1e-5f));
            var lo = CorruptionScaling.Evaluate(0, 99, Rules);
            Assert.That(lo.incomingDamageMul, Is.EqualTo(Rules.minRiskMul).Within(1e-5f));
        }

        [Test]
        public void Evaluate_NullRules_UsesDefaults()
        {
            var m = CorruptionScaling.Evaluate(1, 0, null);
            Assert.That(m.incomingDamageMul, Is.EqualTo(1.15f).Within(1e-5f));
            Assert.That(m.rewardMul, Is.EqualTo(1.2f).Within(1e-5f));
        }

        [Test]
        public void GameSession_ZoneDifficulty_ReadsRecommendedAndPlayerCorruption()
        {
            var s = new GameSession(TestConfig.Load(), 200f);
            s.Player.corruptionLevel = 0;
            // zone2 推荐腐蚀 1 → rewardMul=1.2。
            Assert.That(s.ZoneDifficulty("zone2_spore_cathedral").rewardMul, Is.EqualTo(1.2f).Within(1e-5f));
            // 未知生态区按推荐 0 处理 → 中性。
            Assert.That(s.ZoneDifficulty("zone_unknown").rewardMul, Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void Settle_HighCorruptionZone_ScalesSoulReward()
        {
            var s = new GameSession(TestConfig.Load(), 200f);
            s.Player.corruptionLevel = 0;
            // enc_sector02_spore 属 zone2（推荐腐蚀 1）→ 胜利保留 1.0 后再 ×1.2。
            var r = s.SettleEncounter("enc_sector02_spore", EncounterOutcome.Victory, new SystemRandom(11));
            int expected = (int)Math.Floor(r.rolledRewards.soulEssence * 1.2f);
            Assert.That(r.grantedRewards.soulEssence, Is.EqualTo(expected));
            Assert.That(s.Inventory.soulEssences, Is.EqualTo(expected));
        }

        [Test]
        public void Settle_OnLevelZone_LeavesSoulUnscaled()
        {
            var s = new GameSession(TestConfig.Load(), 200f);
            s.Player.corruptionLevel = 0;
            // zone1 推荐腐蚀 0 → rewardMul=1：魂质不放大。
            var r = s.SettleEncounter("enc_sector01_rust", EncounterOutcome.Victory, new SystemRandom(12));
            Assert.That(r.grantedRewards.soulEssence, Is.EqualTo(r.rolledRewards.soulEssence));
        }
    }
}
