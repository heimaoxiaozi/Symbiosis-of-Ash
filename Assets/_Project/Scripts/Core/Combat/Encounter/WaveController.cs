using System;
using SOA.Core.Data;

namespace SOA.Core.Combat
{
    /// <summary>
    /// 波次推进状态机（纯 C#）。Core 只跟踪“逻辑波次状态”并通过 <see cref="EventBus"/> 广播
    /// 波次开始 / 波次清理 / 遭遇完成 / 遭遇失败；真正的刷怪、空间查询、存活判定由 Runtime 完成：
    ///   - Runtime 读取 <see cref="CurrentWave"/> 生成敌人；
    ///   - 每击杀一只调用 <see cref="NotifyMonsterKilled"/>；
    ///   - 每帧调用 <see cref="Tick"/> 处理延迟波次与“存活到时”条件；
    ///   - 玩家撤退/团灭时调用 <see cref="Abort"/>。
    /// 不在此处写数值或空间判断，严守 Core 纯规则红线。
    /// </summary>
    public class WaveController
    {
        readonly EncounterDef _enc;
        readonly EventBus _bus;

        int _waveIndex = -1;
        int _aliveInWave;
        bool _awaiting;        // 正在等待延迟波次生成
        float _pendingDelay;
        float _elapsed;        // 遭遇总时长（SurviveDuration 用）
        bool _bossDefeated;

        public EncounterState State { get; private set; } = EncounterState.NotStarted;
        public string EncounterId => _enc.encounterId;
        public int CurrentWaveIndex => _waveIndex;
        public int TotalWaves => _enc.waves.Count;
        public int AliveInCurrentWave => _aliveInWave;
        public bool BossDefeated => _bossDefeated;
        public float Elapsed => _elapsed;
        public bool IsTerminal => State == EncounterState.Completed || State == EncounterState.Failed;

        public WaveDef CurrentWave =>
            (_waveIndex >= 0 && _waveIndex < _enc.waves.Count) ? _enc.waves[_waveIndex] : null;

        public WaveController(EncounterDef enc, EventBus bus = null)
        {
            _enc = enc ?? throw new ArgumentNullException(nameof(enc));
            _bus = bus;
        }

        /// <summary>开场：发布遭遇开始并装填第一波。重复调用返回 false。</summary>
        public bool Begin()
        {
            if (State != EncounterState.NotStarted) return false;
            _elapsed = 0f;
            _bus?.Publish(new EncounterStarted { encounterId = _enc.encounterId, zoneId = _enc.zoneId });
            if (_enc.waves.Count == 0) { Complete(); return true; }
            ArmWave(0);
            return true;
        }

        void ArmWave(int index)
        {
            _waveIndex = index;
            var w = _enc.waves[index];
            // 仅“非首波的 AfterDelay”才等待；首波即便标 AfterDelay 也立即生成，避免开局空转。
            if (w.trigger == WaveTrigger.AfterDelay && w.spawnDelay > 0f && index > 0)
            {
                _awaiting = true;
                _pendingDelay = w.spawnDelay;
                State = EncounterState.AwaitingWave;
            }
            else
            {
                SpawnCurrentWave();
            }
        }

        void SpawnCurrentWave()
        {
            var w = _enc.waves[_waveIndex];
            _aliveInWave = 0;
            foreach (var m in w.monsters) _aliveInWave += Math.Max(0, m.count);
            _awaiting = false;
            State = EncounterState.WaveActive;
            _bus?.Publish(new WaveStarted
            {
                encounterId = _enc.encounterId,
                waveId = w.waveId,
                index = _waveIndex,
                monsterCount = _aliveInWave,
                isElite = w.isElite,
                isBoss = w.isBoss,
            });
            if (_aliveInWave <= 0) OnWaveCleared(); // 空波自动清理
        }

        /// <summary>Runtime 报告击杀。只有在波次进行中才计数。</summary>
        public void NotifyMonsterKilled(int n = 1)
        {
            if (State != EncounterState.WaveActive || n <= 0) return;
            _aliveInWave -= n;
            if (_aliveInWave <= 0) OnWaveCleared();
        }

        void OnWaveCleared()
        {
            var w = _enc.waves[_waveIndex];
            _aliveInWave = 0;
            if (w.isBoss) _bossDefeated = true;
            _bus?.Publish(new WaveCleared { encounterId = _enc.encounterId, waveId = w.waveId, index = _waveIndex });

            if (_enc.clearCondition == EncounterClearCondition.BossDefeated && _bossDefeated) { Complete(); return; }

            bool last = _waveIndex >= _enc.waves.Count - 1;
            if (last)
            {
                // 所有波次已清：AllWavesCleared 直接通关；SurviveDuration 继续等计时（Tick 收口）。
                if (_enc.clearCondition == EncounterClearCondition.AllWavesCleared) Complete();
                else State = EncounterState.AwaitingWave; // 无待生成波次，仅等待存活计时
                return;
            }
            ArmWave(_waveIndex + 1);
        }

        /// <summary>每帧推进：处理延迟波次生成与“存活到时”通关。</summary>
        public void Tick(float dt)
        {
            if (IsTerminal || State == EncounterState.NotStarted || dt <= 0f) return;
            _elapsed += dt;

            if (_awaiting)
            {
                _pendingDelay -= dt;
                if (_pendingDelay <= 0f) SpawnCurrentWave();
            }

            if (_enc.clearCondition == EncounterClearCondition.SurviveDuration
                && _enc.clearDuration > 0f && _elapsed >= _enc.clearDuration)
                Complete();
        }

        void Complete()
        {
            if (IsTerminal) return;
            State = EncounterState.Completed;
            _bus?.Publish(new EncounterCompleted { encounterId = _enc.encounterId, outcome = EncounterOutcome.Victory });
        }

        /// <summary>玩家撤退或团灭：标记失败并广播（outcome 期望 Retreat 或 Wipe）。</summary>
        public void Abort(EncounterOutcome outcome)
        {
            if (IsTerminal) return;
            State = EncounterState.Failed;
            _bus?.Publish(new EncounterFailed { encounterId = _enc.encounterId, outcome = outcome });
        }
    }
}
