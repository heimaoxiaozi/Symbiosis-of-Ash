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

    public static class ActorViews
    {
        /// <summary>在角色物体及其子物体上找表现组件。</summary>
        public static IActorView Find(Component owner) =>
            owner != null ? owner.GetComponentInChildren<IActorView>(true) : null;
    }
}
