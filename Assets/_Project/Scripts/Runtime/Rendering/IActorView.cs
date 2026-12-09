using UnityEngine;

namespace SOA.Runtime
{
    public enum ActorFaction { Hero, Companion, Enemy }

    /// <summary>
    /// 角色表现层接口：PlayerActor / CompanionAgent / EnemyActor 只通过它驱动外观，
    /// 不关心背后是 2.5D 立绘蒙皮（BillboardSpriteView）、旧版概念卡片（Billboard25D），
    /// 还是将来的 Spine 骨骼。接入 Spine 时新写一个实现本接口的组件即可，Actor 和 Core 都不用改。
    /// </summary>
    public interface IActorView
    {
        /// <summary>按 art.json 的 key 加载外观（可重复调用，例如融合时切换外观）。</summary>
        void Initialize(string artKey);

        /// <summary>每帧传入世界空间移动速度（米/秒），驱动步频、颠簸、前倾和朝向。</summary>
        void SetMoveVelocity(Vector3 velocity);

        /// <summary>播放一次攻击：蓄力 → 挥击 / 扑咬 → 回位，并转向目标。</summary>
        void TriggerAttack(Vector3 targetPos);

        /// <summary>受击：短暂泛白闪烁 + 各部位错位回弹。</summary>
        void TriggerHit();

        /// <summary>设置水平朝向：&gt;0 面向镜头右侧，&lt;0 面向左侧。</summary>
        void SetFacing(float dirX);
    }

    /// <summary>
    /// 可选的越肩战斗姿态接口（阶段B，NIKKE-like）：Actor 每帧推送 Aiming/Cover 与准星偏移，
    /// 表现层据此做“蹲伏下沉缩入掩体线 + 压暗缩放”与“准星跟随的水平位移 / 微倾”。
    /// 不放进 IActorView，以免旧实现（Billboard25D）被迫跟改；调用方 (view as ICombatPoseView)?.SetCombatPose(...)。
    /// 将来有独立蹲伏立绘 / Spine 时，换实现即可，Actor 不用改。
    /// </summary>
    public interface ICombatPoseView
    {
        /// <param name="inCover">true = Cover（全队蹲伏），false = Aiming（探身）</param>
        /// <param name="aimX">准星水平偏移 -1..1（= 当前 yaw / maxYaw，已由 Core 平滑）</param>
        /// <param name="aimY">准星垂直偏移 -1..1（= 当前 pitch / maxPitch）</param>
        void SetCombatPose(bool inCover, float aimX, float aimY);
    }

    /// <summary>角色动画语义状态（供 Spine 2D 等骨骼实现选择动画片段 / 状态机）。</summary>
    public enum ActorAnimState { Idle, Move, Attack, Hit, Hover }

    /// <summary>
    /// 可选的只读动画意图接口（Spine 2D 对接预留的清晰接口）：
    /// IActorView 负责“驱动”（加载 / 移动 / 攻击 / 受击 / 朝向），本接口负责“读态”——
    /// 将来写 Spine 实现时，可据 CurrentAnimState / LocomotionBlend / IsHover 把语义状态映射到骨骼动画状态机，
    /// 不依赖 BillboardSpriteView 的程序化细节。调用方按需 (view as IActorAnimationIntents)?.CurrentAnimState。
    /// BillboardSpriteView 已提供一份把程序化动效映射到这些语义态的默认实现。
    /// </summary>
    public interface IActorAnimationIntents
    {
        /// <summary>当前语义动画态。</summary>
        ActorAnimState CurrentAnimState { get; }
        /// <summary>移动混合：0 待机 .. 1 满速，用于 Idle/Move 过渡。</summary>
        float LocomotionBlend { get; }
        /// <summary>是否悬浮姿态（决定使用 Hover 还是 Idle/Move 基础态）。</summary>
        bool IsHover { get; }
    }

    public static class ActorViews
    {
        /// <summary>在角色物体及其子物体上找表现组件。</summary>
        public static IActorView Find(Component owner) =>
            owner != null ? owner.GetComponentInChildren<IActorView>(true) : null;
    }
}
