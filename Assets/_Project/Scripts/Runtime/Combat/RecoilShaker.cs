using SOA.Core.Combat;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 后坐力挫动表现：订阅 CombatFeedbackBus.RecoilRequested，用 Core 的纯逻辑弹簧-阻尼积分器
    /// （SpringDamper）驱动目标沿后坐轴挫动并回正。连射档 / 重击档参数来自 combat.recoil（阶段A 数据驱动）。
    /// 支持单档触发延迟（recoil.delay）。挂在角色根节点上。
    /// 阶段B 武器解耦：角色有 IWeaponMountView（WeaponPivot）时，弹簧值全额交给 WeaponPivot 沿枪管反向挫动 + 上挑，
    /// 本体（target）只按 bodyTransmission 微幅传导；没有挂点时退回整体挫动。
    /// TODO(Antigravity): 正式接 Spine 后可改为多部位（枪口/肩/头）各挂一个，分轴配不同档位。
    /// </summary>
    public class RecoilShaker : MonoBehaviour
    {
        [SerializeField] Transform target;                                // 被挫动对象（默认自身）
        [SerializeField] Vector3 kickAxisLocal = new Vector3(0f, 0f, -1f); // 后坐方向（朝后，局部空间）
        [Tooltip("有武器挂点时，本体受震传导比例（0 = 本体不动，1 = 与武器同幅）")]
        [Range(0f, 1f)] [SerializeField] float bodyTransmission = 0.18f;

        IWeaponMountView _mount;

        Vector3 _appliedOffset; // 上一帧叠加的挫动位移：只加增量，不覆盖 Actor 自己的站位移动
        SpringState _spring;
        float _stiffness = 120f;
        float _damping = 14f;
        float _pendingImpulse;
        float _delayTimer;
        bool _ready;

        void Awake()
        {
            if (target == null) target = transform;
            _ready = true;
        }

        void OnEnable() => CombatFeedbackBus.RecoilRequested += OnRecoil;
        void OnDisable()
        {
            CombatFeedbackBus.RecoilRequested -= OnRecoil;
            if (target != null) target.localPosition -= _appliedOffset; // 停用时把残余挫动位移还原
            if (_mount != null && _mount.WeaponPivot != null) _mount.SetWeaponRecoil(0f);
            _appliedOffset = Vector3.zero;
            _spring = default;
        }

        void OnRecoil(Transform source, bool heavy)
        {
            // 每个角色各自挫动：只响应自己开的火（source 为空表示全体，例如演出）。
            if (source != null && source != transform) return;
            var s = GameBootstrap.Session;
            if (s == null) return;
            var p = RecoilProfile.Pick(s.CombatTuning, heavy);
            _stiffness = Mathf.Max(0.01f, p.stiffness);
            _damping = Mathf.Max(0f, p.damping);
            if (p.delay > 0f) { _delayTimer = p.delay; _pendingImpulse = p.kickAmplitude; }
            else _spring = SpringDamper.Kick(_spring, p.kickAmplitude);
        }

        void Update()
        {
            if (!_ready) return;
            float dt = Time.deltaTime;

            if (_delayTimer > 0f)
            {
                _delayTimer -= dt;
                if (_delayTimer <= 0f)
                {
                    _spring = SpringDamper.Kick(_spring, _pendingImpulse);
                    _pendingImpulse = 0f;
                }
            }

            _spring = SpringDamper.Step(_spring, 0f, _stiffness, _damping, dt);
            var offset = kickAxisLocal.normalized * _spring.value;
            if (_mount == null) _mount = GetComponentInChildren<IWeaponMountView>(true);
            bool mounted = _mount != null && _mount.WeaponPivot != null;
            if (mounted) _mount.SetWeaponRecoil(_spring.value);          // 武器独立挫动（沿枪管反向 + 上挑）
            if (mounted) offset *= bodyTransmission;                       // 本体只微幅传导
            target.localPosition += offset - _appliedOffset;
            _appliedOffset = offset;
        }
    }
}
