using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// WeaponFx 的统一驱动器：每帧推进所有在播特效（代替每个特效一个协程）；也仍可作为协程宿主。
    /// 运行时按需创建，隐藏且不随场景保存；随场景销毁时丢弃在播特效（与协程随宿主停止一致）。
    /// </summary>
    [AddComponentMenu("")]
    public class WeaponFxRunner : MonoBehaviour
    {
        void Awake() => gameObject.hideFlags = HideFlags.DontSave;
        void Update() => WeaponFx.Tick();
        void OnDestroy() => WeaponFx.OnRunnerDestroyed(this);
    }
}
