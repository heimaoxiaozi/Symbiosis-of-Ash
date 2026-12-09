using System.Collections.Generic;
using NUnit.Framework;
using SOA.Core;
using SOA.Core.Narrative;

namespace SOA.Tests
{
    /// <summary>序章 3 分钟流程状态机。</summary>
    public class PrologueTests
    {
        static (PrologueController, EventBus, List<ProloguePhaseChanged>, List<PrologueCompleted>) Make()
        {
            var bus = new EventBus();
            var changes = new List<ProloguePhaseChanged>();
            var completed = new List<PrologueCompleted>();
            bus.Subscribe<ProloguePhaseChanged>(e => changes.Add(e));
            bus.Subscribe<PrologueCompleted>(e => completed.Add(e));
            return (new PrologueController(bus), bus, changes, completed);
        }

        [Test]
        public void StartsNotStarted()
        {
            var (p, _, changes, _) = Make();
            Assert.That(p.Phase, Is.EqualTo(ProloguePhase.NotStarted));
            Assert.That(p.IsStarted, Is.False);
            Assert.That(p.IsComplete, Is.False);
            Assert.That(changes, Is.Empty);
        }

        [Test]
        public void Begin_EntersPhase1_AndBroadcasts()
        {
            var (p, _, changes, _) = Make();
            Assert.That(p.Begin(), Is.True);
            Assert.That(p.Phase, Is.EqualTo(ProloguePhase.Phase1_Escape));
            Assert.That(changes.Count, Is.EqualTo(1));
            Assert.That(changes[0].from, Is.EqualTo(ProloguePhase.NotStarted));
            Assert.That(changes[0].to, Is.EqualTo(ProloguePhase.Phase1_Escape));
        }

        [Test]
        public void Begin_IsIdempotent()
        {
            var (p, _, changes, _) = Make();
            Assert.That(p.Begin(), Is.True);
            Assert.That(p.Begin(), Is.False);
            Assert.That(changes.Count, Is.EqualTo(1));
        }

        [Test]
        public void Advance_WalksAllFivePhasesInOrder()
        {
            var (p, _, changes, completed) = Make();
            var expected = new[]
            {
                ProloguePhase.Phase1_Escape,
                ProloguePhase.Phase2_IronjawAmbush,
                ProloguePhase.Phase3_FieldRescue,
                ProloguePhase.Phase4_FirstFusion,
                ProloguePhase.Phase5_GasStationCamp,
            };
            p.Begin();
            for (int i = 1; i < expected.Length; i++)
                Assert.That(p.Advance(), Is.True);

            Assert.That(changes.Count, Is.EqualTo(5));
            for (int i = 0; i < expected.Length; i++)
                Assert.That(changes[i].to, Is.EqualTo(expected[i]));
            Assert.That(p.Phase, Is.EqualTo(ProloguePhase.Phase5_GasStationCamp));
            Assert.That(p.IsComplete, Is.True);
        }

        [Test]
        public void ReachingGasStation_BroadcastsCompletedOnce()
        {
            var (p, _, _, completed) = Make();
            p.Begin();
            while (p.Advance()) { }
            Assert.That(completed.Count, Is.EqualTo(1));
            Assert.That(completed[0].finalPhase, Is.EqualTo(ProloguePhase.Phase5_GasStationCamp));
        }

        [Test]
        public void Advance_FromUnstarted_EntersPhase1()
        {
            var (p, _, _, _) = Make();
            Assert.That(p.Advance(), Is.True);
            Assert.That(p.Phase, Is.EqualTo(ProloguePhase.Phase1_Escape));
        }

        [Test]
        public void Advance_PastLast_ReturnsFalse_NoExtraEvents()
        {
            var (p, _, changes, completed) = Make();
            p.Begin();
            while (p.Advance()) { }
            int c = changes.Count;
            Assert.That(p.Advance(), Is.False);
            Assert.That(changes.Count, Is.EqualTo(c));
            Assert.That(completed.Count, Is.EqualTo(1));
        }

        [Test]
        public void AdvanceFrom_OnlyAdvancesWhenOnExpectedPhase()
        {
            var (p, _, _, _) = Make();
            p.Begin(); // Phase1
            Assert.That(p.AdvanceFrom(ProloguePhase.Phase2_IronjawAmbush), Is.False, "不在该阶段时不推进");
            Assert.That(p.Phase, Is.EqualTo(ProloguePhase.Phase1_Escape));
            Assert.That(p.AdvanceFrom(ProloguePhase.Phase1_Escape), Is.True);
            Assert.That(p.Phase, Is.EqualTo(ProloguePhase.Phase2_IronjawAmbush));
            // 幂等：同一触发器再次调用不会连跳
            Assert.That(p.AdvanceFrom(ProloguePhase.Phase1_Escape), Is.False);
            Assert.That(p.Phase, Is.EqualTo(ProloguePhase.Phase2_IronjawAmbush));
        }

        [Test]
        public void RestorePhase_Silent_DoesNotBroadcast()
        {
            var (p, _, changes, completed) = Make();
            p.RestorePhase(ProloguePhase.Phase3_FieldRescue);
            Assert.That(p.Phase, Is.EqualTo(ProloguePhase.Phase3_FieldRescue));
            Assert.That(changes, Is.Empty);
            Assert.That(completed, Is.Empty);
        }

        [Test]
        public void RestorePhase_Notify_BroadcastsChanged()
        {
            var (p, _, changes, completed) = Make();
            p.RestorePhase(ProloguePhase.Phase3_FieldRescue, true);
            Assert.That(p.Phase, Is.EqualTo(ProloguePhase.Phase3_FieldRescue));
            Assert.That(changes.Count, Is.EqualTo(1));
            Assert.That(changes[0].from, Is.EqualTo(ProloguePhase.NotStarted));
            Assert.That(changes[0].to, Is.EqualTo(ProloguePhase.Phase3_FieldRescue));
            Assert.That(completed, Is.Empty);
        }

        [Test]
        public void RestoreAndNotify_ToFinalPhase_AlsoBroadcastsCompleted()
        {
            var (p, _, changes, completed) = Make();
            p.RestoreAndNotify(ProloguePhase.Phase5_GasStationCamp);
            Assert.That(p.IsComplete, Is.True);
            Assert.That(changes.Count, Is.EqualTo(1));
            Assert.That(changes[0].to, Is.EqualTo(ProloguePhase.Phase5_GasStationCamp));
            Assert.That(completed.Count, Is.EqualTo(1));
            Assert.That(completed[0].finalPhase, Is.EqualTo(ProloguePhase.Phase5_GasStationCamp));
        }

        [Test]
        public void GameSession_ExposesPrologue()
        {
            var session = new GameSession(TestConfig.Load());
            Assert.That(session.Prologue, Is.Not.Null);
            Assert.That(session.Prologue.Phase, Is.EqualTo(ProloguePhase.NotStarted));
            session.Prologue.Begin();
            Assert.That(session.Prologue.Phase, Is.EqualTo(ProloguePhase.Phase1_Escape));
        }
    }
}
