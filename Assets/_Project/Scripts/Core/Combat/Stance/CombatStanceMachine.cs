// 战斗架势状态机（纯 C#，不依赖 UnityEngine）。
// NIKKE-like 越肩掩体射击：全队一键在 Aiming（探身射击）/ Cover（背身蹲伏）之间切换。
// Runtime 只负责读输入调用 EnterCover/EnterAiming/Toggle，并把 Stance 表现出来。
namespace SOA.Core.Combat
{
    /// <summary>战斗架势：Aiming=探身向纵深开火；Cover=背身蹲伏躲在掩体后。</summary>
    public enum CombatStance
    {
        Aiming = 0,
        Cover = 1
    }

    /// <summary>全队统一架势状态机。切换时发布 <see cref="StanceChanged"/> 供镜头/HUD/演出订阅。</summary>
    public class CombatStanceMachine
    {
        readonly EventBus _bus;

        public CombatStance Stance { get; private set; } = CombatStance.Aiming;
        public bool InCover => Stance == CombatStance.Cover;
        public bool IsAiming => Stance == CombatStance.Aiming;

        public CombatStanceMachine(EventBus bus = null)
        {
            _bus = bus;
        }

        public void EnterCover() => Set(CombatStance.Cover);
        public void EnterAiming() => Set(CombatStance.Aiming);

        /// <summary>一键切换，返回切换后的架势。</summary>
        public CombatStance Toggle()
        {
            Set(InCover ? CombatStance.Aiming : CombatStance.Cover);
            return Stance;
        }

        void Set(CombatStance next)
        {
            if (next == Stance) return;
            var prev = Stance;
            Stance = next;
            _bus?.Publish(new StanceChanged { from = prev, to = next });
        }
    }
}
