using NUnit.Framework;
using SOA.Core.Combat;
using SOA.Core.Data;

namespace SOA.Tests
{
    public class MonsterCombatPlannerTests
    {
        static MonsterCombatDef Def(
            float attackDepth = 0.5f, float tel = 0.5f, float atk = 0.2f, float rec = 0.4f,
            float cd = 2f, bool repeat = true, float poise = 0f, bool superArmor = false)
        {
            return new MonsterCombatDef
            {
                attackDepth = attackDepth,
                telegraphSeconds = tel,
                attackSeconds = atk,
                recoverSeconds = rec,
                attackCooldown = cd,
                repeat = repeat,
                poiseMax = poise,
                superArmorInTelegraph = superArmor
            };
        }

        // 推进若未达纵深阈值，始终不起手（可在抵达掩体前就已能攻击，但未到阈值不行）。
        [Test]
        public void BelowDepthThreshold_NeverTelegraphs()
        {
            var p = new MonsterCombatPlanner(Def(attackDepth: 0.6f));
            for (int i = 0; i < 100; i++) p.Tick(0.1f, 0.3f);
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Advancing));
            Assert.That(p.ShowAttackPose, Is.False);
            Assert.That(p.CanAdvance, Is.True);
        }

        // 达到纵深阈值即起手——无需抵达掩体（attackDepth<1）。
        [Test]
        public void ReachingDepth_StartsTelegraphWithoutReachingCover()
        {
            var p = new MonsterCombatPlanner(Def(attackDepth: 0.5f, tel: 0.5f));
            p.Tick(0.016f, 0.55f);
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Telegraphing));
            Assert.That(p.TelegraphStartedThisTick, Is.True);
            Assert.That(p.ShowAttackPose, Is.True);
            Assert.That(p.CanAdvance, Is.False); // 起手后停止推进
        }

        // 完整时序：推进→前摇→出手(单帧 FiredThisTick)→收招→推进。
        [Test]
        public void FullCycle_TelegraphAttackRecover()
        {
            var p = new MonsterCombatPlanner(Def(attackDepth: 0.5f, tel: 0.5f, atk: 0.2f, rec: 0.4f, cd: 1f));
            p.Tick(0.1f, 1f); // 进入前摇
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Telegraphing));

            // 跑完前摇：下一次使 timer 归零的 tick 应切到 Attacking 并 Fired
            bool fired = false;
            for (int i = 0; i < 10 && !fired; i++) { p.Tick(0.1f, 1f); fired = p.FiredThisTick; }
            Assert.That(fired, Is.True, "应有且仅进入 Attacking 的那一帧 FiredThisTick=true");
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Attacking));

            // 攻击窗口后进入收招
            for (int i = 0; i < 5 && p.Phase == MonsterCombatPhase.Attacking; i++) p.Tick(0.1f, 1f);
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Recovering));

            // 收招结束回到推进
            for (int i = 0; i < 6 && p.Phase == MonsterCombatPhase.Recovering; i++) p.Tick(0.1f, 1f);
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Advancing));
        }

        [Test]
        public void FiresExactlyOncePerAttack()
        {
            var p = new MonsterCombatPlanner(Def(tel: 0.3f, atk: 0.3f, rec: 0.3f, cd: 1f));
            int fires = 0;
            for (int i = 0; i < 20; i++) { p.Tick(0.1f, 1f); if (p.FiredThisTick) fires++; }
            Assert.That(fires, Is.EqualTo(1)); // 单个攻击周期内只结算一次（后续在冷却中）
        }

        // 循环怪：冷却结束后会再次起手。
        [Test]
        public void RepeatMonster_AttacksAgainAfterCooldown()
        {
            var p = new MonsterCombatPlanner(Def(tel: 0.2f, atk: 0.1f, rec: 0.1f, cd: 0.5f, repeat: true));
            int fires = 0;
            for (int i = 0; i < 100; i++) { p.Tick(0.1f, 1f); if (p.FiredThisTick) fires++; }
            Assert.That(fires, Is.GreaterThanOrEqualTo(2));
            Assert.That(p.Exhausted, Is.False);
        }

        // 一次性怪（扑击）：只出手一次，之后标记 Exhausted，不再起手。
        [Test]
        public void OneShotMonster_FiresOnceThenExhausted()
        {
            var p = new MonsterCombatPlanner(Def(tel: 0.2f, atk: 0.1f, rec: 0.1f, cd: 0.5f, repeat: false));
            int fires = 0;
            for (int i = 0; i < 100; i++) { p.Tick(0.1f, 1f); if (p.FiredThisTick) fires++; }
            Assert.That(fires, Is.EqualTo(1));
            Assert.That(p.Exhausted, Is.True);
        }

        // 无霸体怪：起手期间任意受击即被打断进入硬直。
        [Test]
        public void NoPoise_HitDuringTelegraphInterrupts()
        {
            var p = new MonsterCombatPlanner(Def(tel: 1f, poise: 0f));
            p.Tick(0.1f, 1f);
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Telegraphing));
            bool interrupted = p.ApplyHitPoise(1f);
            Assert.That(interrupted, Is.True);
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Staggered));
            Assert.That(p.StaggeredThisTick, Is.True);
        }

        // 有霸体怪：单发不足以削破韧性，不被打断；累计削破才硬直。
        [Test]
        public void Poise_SingleHitDoesNotStunlock_DepletionDoes()
        {
            var p = new MonsterCombatPlanner(Def(tel: 2f, poise: 10f));
            p.Tick(0.1f, 1f);
            Assert.That(p.ApplyHitPoise(3f), Is.False); // 单发
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Telegraphing));
            p.ApplyHitPoise(3f);
            Assert.That(p.ApplyHitPoise(5f), Is.True);  // 累计 11 > 10，削破
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Staggered));
        }

        // 精英/Boss 前摇霸体：起手期间完全免打断。
        [Test]
        public void SuperArmor_NeverInterruptedInTelegraph()
        {
            var p = new MonsterCombatPlanner(Def(tel: 1f, poise: 5f, superArmor: true));
            p.Tick(0.1f, 1f);
            for (int i = 0; i < 10; i++) Assert.That(p.ApplyHitPoise(100f), Is.False);
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Telegraphing));
        }

        // 已进入出手结算后再受击，攻击照样落地（不被取消）。
        [Test]
        public void HitDuringAttack_DoesNotCancelStrike()
        {
            var p = new MonsterCombatPlanner(Def(tel: 0.1f, atk: 0.5f, poise: 0f));
            p.Tick(0.1f, 1f); // 前摇
            p.Tick(0.1f, 1f); // 结算
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Attacking));
            Assert.That(p.ApplyHitPoise(999f), Is.False);
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Attacking));
        }

        // 推进/收招阶段受击不触发硬直（没有起手可打断）。
        [Test]
        public void HitWhileAdvancing_IsNoOp()
        {
            var p = new MonsterCombatPlanner(Def(attackDepth: 0.9f));
            p.Tick(0.1f, 0.2f);
            Assert.That(p.ApplyHitPoise(999f), Is.False);
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Advancing));
        }

        [Test]
        public void NullDef_DefaultsToMeleeAtCover()
        {
            var p = new MonsterCombatPlanner(null);
            Assert.That(p.Style, Is.EqualTo(MonsterAttackStyle.Melee));
            // 默认 attackDepth=1 → 只有抵达掩体线(≥1)才起手
            p.Tick(0.1f, 0.99f);
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Advancing));
            p.Tick(0.1f, 1f);
            Assert.That(p.Phase, Is.EqualTo(MonsterCombatPhase.Telegraphing));
        }
    }
}
