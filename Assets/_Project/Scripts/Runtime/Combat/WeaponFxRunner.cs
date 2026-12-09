using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>WeaponFx / ChakramProjectile 的协程宿主：运行时按需创建，隐藏且不随场景保存。</summary>
    [AddComponentMenu("")]
    public class WeaponFxRunner : MonoBehaviour
    {
        void Awake() => gameObject.hideFlags = HideFlags.DontSave;
    }
}
