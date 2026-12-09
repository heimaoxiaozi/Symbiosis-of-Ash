using System.Collections.Generic;
using NUnit.Framework;
using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Data;

namespace SOA.Tests
{
    /// <summary>波次推进状态机：事件、通关条件、延迟波次、存活计时、撤退/团灭中止。</summary>
    public class WaveControllerTests
    {
        EventBus _bus;
        List<string> _log;

        [SetUp]
        public void Setup()
        {
            _bus = new EventBus();
            _log = new List<string>();
            _bus.Subscribe<EncounterStarted>(e => _log.Add("start:" + e.encounterId));
            _bus.Subscribe<WaveStarted>(e => _log.Add("wave+:" + e.index + (e.isBoss ? "(boss)" : "")));
            _bus.Subscribe<WaveCleared>(e => _log.Add("wave-:" + e.index));
            _bus.Subscribe<EncounterCompleted>(e => _log.Add("done:" + e.outcome));
            _bus.Subscribe<EncounterFailed>(e => _log.Add("fail:" + e.outcome));
        }

        static EncounterDef Enc(EncounterClearCondition cond, float dur, params WaveDef[] waves)
        {
            return new EncounterDef
            {
                encounterId = "e", zoneId = "z", clearCondition = cond, clearDuration = dur,
                waves = new List<WaveDef>(waves),
            };
        }

        static WaveDef Wave(string id, WaveTrigger trig, int count, bool boss = false, float delay = 0f)
        {
            return new WaveDef
            {
                waveId = id, trigger = trig, isBoss = boss, spawnDelay = delay,
                monsters = new List<WaveMonsterDef> { new WaveMonsterDef { monsterId = "m", count = count } },
            };
        }

        [Test]
        public void AllWavesCleared_CompletesVictoryAfterLastWave()
        {
            var enc = Enc(EncounterClearCondition.AllWavesCleared, 0f,
                Wave("w1", WaveTrigger.Immediate, 3),
                Wave("w2", WaveTrigger.OnPreviousCleared, 2));
            var wc = new WaveController(enc, _bus);

            Assert.That(wc.Begin(), Is.True);
            Assert.That(wc.State, Is.EqualTo(EncounterState.WaveActive));
            Assert.That(wc.AliveInCurrentWave, Is.EqualTo(3));

            wc.NotifyMonsterKilled(3);
            Assert.That(wc.CurrentWaveIndex, Is.EqualTo(1));
            Assert.That(wc.AliveInCurrentWave, Is.EqualTo(2));

            wc.NotifyMonsterKilled();
            wc.NotifyMonsterKilled();
            Assert.That(wc.State, Is.EqualTo(EncounterState.Completed));
            Assert.That(_log, Is.EqualTo(new[] { "start:e", "wave+:0", "wave-:0", "wave+:1", "wave-:1", "done:Victory" }));
        }

        [Test]
        public void BossDefeated_CompletesOnBossWave()
        {
            var enc = Enc(EncounterClearCondition.BossDefeated, 0f,
                Wave("w1", WaveTrigger.Immediate, 2),
                Wave("boss", WaveTrigger.OnPreviousCleared, 1, boss: true));
            var wc = new WaveController(enc, _bus);
            wc.Begin();
            wc.NotifyMonsterKilled(2);     // clear w1 -> boss wave spawns
            Assert.That(wc.CurrentWave.isBoss, Is.True);
            wc.NotifyMonsterKilled(1);     // kill boss
            Assert.That(wc.BossDefeated, Is.True);
            Assert.That(wc.State, Is.EqualTo(EncounterState.Completed));
            Assert.That(_log, Does.Contain("wave+:1(boss)"));
            Assert.That(_log, Does.Contain("done:Victory"));
        }

        [Test]
        public void AfterDelay_Wave_SpawnsOnlyAfterTick()
        {
            var enc = Enc(EncounterClearCondition.AllWavesCleared, 0f,
                Wave("w1", WaveTrigger.Immediate, 1),
                Wave("w2", WaveTrigger.AfterDelay, 2, delay: 5f));
            var wc = new WaveController(enc, _bus);
            wc.Begin();
            wc.NotifyMonsterKilled(1);     // w1 cleared, w2 armed with delay
            Assert.That(wc.State, Is.EqualTo(EncounterState.AwaitingWave));
            Assert.That(_log, Does.Not.Contain("wave+:1"));

            wc.Tick(3f);
            Assert.That(wc.State, Is.EqualTo(EncounterState.AwaitingWave));
            wc.Tick(3f);                   // total 6 >= 5 -> spawn
            Assert.That(wc.State, Is.EqualTo(EncounterState.WaveActive));
            Assert.That(wc.AliveInCurrentWave, Is.EqualTo(2));
            Assert.That(_log, Does.Contain("wave+:1"));
        }

        [Test]
        public void SurviveDuration_CompletesByTimer_EvenIfEnemiesRemain()
        {
            var enc = Enc(EncounterClearCondition.SurviveDuration, 10f,
                Wave("w1", WaveTrigger.Immediate, 5));
            var wc = new WaveController(enc, _bus);
            wc.Begin();
            wc.Tick(4f);
            Assert.That(wc.State, Is.EqualTo(EncounterState.WaveActive));
            wc.Tick(7f);                   // total 11 >= 10
            Assert.That(wc.State, Is.EqualTo(EncounterState.Completed));
            Assert.That(_log, Does.Contain("done:Victory"));
        }

        [Test]
        public void Abort_Retreat_PublishesFailed_AndIgnoresFurtherKills()
        {
            var enc = Enc(EncounterClearCondition.AllWavesCleared, 0f, Wave("w1", WaveTrigger.Immediate, 3));
            var wc = new WaveController(enc, _bus);
            wc.Begin();
            wc.Abort(EncounterOutcome.Retreat);
            Assert.That(wc.State, Is.EqualTo(EncounterState.Failed));
            Assert.That(_log, Does.Contain("fail:Retreat"));

            wc.NotifyMonsterKilled(3);     // no effect after terminal
            Assert.That(wc.State, Is.EqualTo(EncounterState.Failed));
            Assert.That(_log, Does.Not.Contain("done:Victory"));
        }

        [Test]
        public void Begin_Twice_ReturnsFalse()
        {
            var enc = Enc(EncounterClearCondition.AllWavesCleared, 0f, Wave("w1", WaveTrigger.Immediate, 1));
            var wc = new WaveController(enc, _bus);
            Assert.That(wc.Begin(), Is.True);
            Assert.That(wc.Begin(), Is.False);
        }
    }
}
