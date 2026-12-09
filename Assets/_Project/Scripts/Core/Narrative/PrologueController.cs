namespace SOA.Core.Narrative
{
    /// <summary>
    /// 序章 3 分钟“黄金序章”的阶段（见 GDD 二.2）。线性推进，不可跳段、不可回退。
    ///   Phase1_Escape        0:00–0:45 绝望逃亡
    ///   Phase2_IronjawAmbush 0:45–1:45 铁颚挣链暴露领主弱点
    ///   Phase3_FieldRescue   1:45–2:10 拔钢筋战地救援、结缘铁颚
    ///   Phase4_FirstFusion   2:10–2:30 尸潮合围触发首次常规外骨骼共生融合
    ///   Phase5_GasStationCamp 2:30–3:00 撤入废弃加油站安全屋点燃篝火，正式解锁开放世界
    /// </summary>
    public enum ProloguePhase
    {
        NotStarted = 0,
        Phase1_Escape = 1,
        Phase2_IronjawAmbush = 2,
        Phase3_FieldRescue = 3,
        Phase4_FirstFusion = 4,
        Phase5_GasStationCamp = 5
    }

    /// <summary>
    /// 序章流程状态机（纯 C#）。Core 只负责推进阶段并通过 <see cref="EventBus"/> 广播
    /// <see cref="ProloguePhaseChanged"/>；具体演出（插画、配音、镜头、尸潮刷怪、篝火）
    /// 由 Runtime/剧情脚本订阅事件实现，不反向侵入战斗代码。
    /// 进入最后一个阶段（加油站篝火）时额外广播 <see cref="PrologueCompleted"/> 表示开放世界解锁。
    /// </summary>
    public class PrologueController
    {
        const ProloguePhase First = ProloguePhase.Phase1_Escape;
        const ProloguePhase Last = ProloguePhase.Phase5_GasStationCamp;

        readonly EventBus _bus;

        public ProloguePhase Phase { get; private set; } = ProloguePhase.NotStarted;
        public bool IsStarted => Phase != ProloguePhase.NotStarted;
        public bool IsComplete => Phase == Last;

        public PrologueController(EventBus bus = null)
        {
            _bus = bus;
        }

        /// <summary>开场：进入 Phase1。重复调用无效（返回 false）。</summary>
        public bool Begin()
        {
            if (Phase != ProloguePhase.NotStarted) return false;
            Transition(First);
            return true;
        }

        /// <summary>推进到下一阶段；尚未开始则等价于 Begin()，已到最后阶段返回 false。</summary>
        public bool Advance()
        {
            if (Phase == ProloguePhase.NotStarted) return Begin();
            if (Phase >= Last) return false;
            Transition(Phase + 1);
            return true;
        }

        /// <summary>
        /// 幂等推进：仅当当前正处于 <paramref name="expected"/> 阶段时才前进。
        /// 供“同一触发条件可能被多次满足”的订阅者安全调用，避免连跳。
        /// </summary>
        public bool AdvanceFrom(ProloguePhase expected)
        {
            return Phase == expected && Advance();
        }

        void Transition(ProloguePhase next)
        {
            var prev = Phase;
            Phase = next;
            _bus?.Publish(new ProloguePhaseChanged { from = prev, to = next });
            if (next == Last) _bus?.Publish(new PrologueCompleted { finalPhase = next });
        }

        /// <summary>存档恢复专用：直接设置阶段，不广播事件。</summary>
        public void RestorePhase(ProloguePhase phase)
        {
            Phase = phase;
        }

        /// <summary>
        /// 存档恢复并按需通知：<paramref name="notify"/> 为 false 时等价于静默 <see cref="RestorePhase(ProloguePhase)"/>；
        /// 为 true 时发布 <see cref="ProloguePhaseChanged"/>（from = 旧阶段, to = 恢复后的阶段），
        /// 若恢复到最后阶段（加油站篝火）则额外发布 <see cref="PrologueCompleted"/>，
        /// 让读档后需要同步表现层 / 安全屋解锁的监听者不漏事件。
        /// </summary>
        public void RestorePhase(ProloguePhase phase, bool notify)
        {
            var prev = Phase;
            Phase = phase;
            if (!notify) return;
            _bus?.Publish(new ProloguePhaseChanged { from = prev, to = phase });
            if (phase == Last) _bus?.Publish(new PrologueCompleted { finalPhase = phase });
        }

        /// <summary>读档后广播恢复后的阶段事件（含到达最后阶段时的 PrologueCompleted）。</summary>
        public void RestoreAndNotify(ProloguePhase phase) => RestorePhase(phase, true);
    }
}
