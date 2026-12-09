using System;
using SOA.Core;

namespace SOA.Runtime
{
    /// <summary>
    /// 订阅 GameSession.Bus 的 BurstStageAdvanced（Burst I/II/III 分段技能触发）。会话可能晚于 Actor 创建、也可能被重建，
    /// 所以在 Update 里反复 Bind：同一个 Bus 只订阅一次，换了 Bus 自动退订旧的。OnDisable 时 Unbind。
    /// </summary>
    public sealed class BurstStageListener
    {
        EventBus _bus;
        Action<BurstStageAdvanced> _handler;

        public void Bind(GameSession session, Action<BurstStageAdvanced> handler)
        {
            if (session == null || handler == null || ReferenceEquals(_bus, session.Bus)) return;
            Unbind();
            _bus = session.Bus;
            _handler = handler;
            _bus.Subscribe(_handler);
        }

        public void Unbind()
        {
            if (_bus != null && _handler != null) _bus.Unsubscribe(_handler);
            _bus = null;
            _handler = null;
        }
    }
}
