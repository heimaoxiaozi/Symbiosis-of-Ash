using SOA.Core.Combat;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 后坐力挫动表现：订阅 CombatFeedbackBus.RecoilRequested，用 Core 的纯逻辑弹簧-阻尼积分器
    /// （SpringDamper）驱动目标沿后坐轴挫动并回正。连射档 / 重击档参数来自 combat.recoil（阶段A 数据驱动）。
    /// 支持单档触发延迟（recoil.delay）。挂在枪口/肩部/视图根，默认作用于自身 localPosition。
    /// TODO(Antigravity): 正式接 Spine 后可改为多部位（枪口/肩/头）各挂一个，分轴配不同档位。
    /// </summary>
    public class RecoilShaker : MonoBehaviour
    {
        [SerializeField] Transform target;                                // 被挫动对象（默认自身）
        [SerializeField] Vector3 kickAxisLocal = new Vector3(0f, 0f, -1f); // 后坐方向（朝后，局部空间）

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
            target.localPosition += offset - _appliedOffset;
            _appliedOffset = offset;
        }
    }
}
