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

    /// <summary>
    /// 可选的武器挂点接口（阶段B，角色本体与武器 / 飞行物解耦）：
    ///   Root → BodySprite（本体）+ WeaponPivot（武器 / 发射轴心，随准星偏转、独立后坐）→ HandPivot → MuzzlePoint（枪口 / 挥击 / 抛掷起点）
    /// WeaponPresenter / RecoilShaker / ChakramProjectile 只通过它取挂点，换成 Spine 时另写实现即可。
    /// </summary>
    public interface IWeaponMountView
    {
        Transform WeaponPivot { get; }
        Transform MuzzlePoint { get; }
        /// <summary>飞行物拆件贴图（如荆棘环刃），未配置时为 null，由调用方程序化回退。</summary>
        Texture2D ProjectileTexture { get; }
        /// <summary>立绘世界高度（米），用于按体型缩放特效 / 飞行物。</summary>
        float WorldHeight { get; }
        /// <summary>TriggerAttack 后到“挥击命中 / 出手”瞬间的延迟（蓄力 + 挥击，秒）。</summary>
        float AttackImpactDelay { get; }
        /// <summary>武器后坐位移（米，弹簧阻尼的当前值），沿枪管反向挫动 WeaponPivot 并略微上挑。</summary>
        void SetWeaponRecoil(float kick);
        /// <summary>命中爆裂特效贴图（如 vfx_purple_lightning_burst），未配置时为 null。</summary>
        Texture2D HitVfxTexture { get; }
        /// <summary>
        /// 投掷类：武器已离手（飞行物在空中）。true → 本体切到空手出手姿态（attackSprite）；false → 恢复持械待机（sprite）。
        /// Cover 姿态优先级更高；没有对应姿态图时只记录状态、不换图。
        /// </summary>
        void SetHandEmpty(bool empty);
        /// <summary>短时姿态脉冲：Attack = 开火 / 挥击姿态（如 ash_fire），Burst = 爆发过载姿态（如 ash_burst_overload）。缺图自动降级。</summary>
        void PulsePose(ActorPose pose, float seconds);
        /// <summary>待机图里持握武器的位置（投掷物回旋落点，回到这里后切回持械待机图，位置与大小无缝衔接）。</summary>
        Transform HoldPoint { get; }
        /// <summary>每次出手（一发子弹 / 一次砸击 / 一次投掷）臀部晃一下，节奏与武器攻击频率一致。strength：连射≈0.6，重击≈1.4。</summary>
        void AttackBeat(float strength);
    }

    /// <summary>前景掩体遮挡：CoverLineFitter 每帧告诉角色“墙顶挡到你身高的多少”，角色据此决定 Cover 下沉深度。</summary>
    public interface ICoverOcclusionView
    {
        void SetCoverOcclusion(float occlusionRatio, float peekRatio);
        /// <summary>直接指定 Cover 下沉比例（占身高）。掩体在小队身后时为 0：脚底贴地，靠蹲伏姿态图 + 缩放藏身，不往地面里沉。</summary>
        void SetCoverSink(float sinkRatio);
    }

    /// <summary>可由武器表现临时请求的姿态整图。</summary>
    public enum ActorPose
    {
        Attack = 1,
        Burst = 2,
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
