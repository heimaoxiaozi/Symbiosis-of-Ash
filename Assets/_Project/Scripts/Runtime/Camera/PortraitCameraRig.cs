using System.Collections;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 9:16 竖屏越肩镜头：主角位于画面下三分之一，前方纵深留给敌群与 2.5D 景深层。
    /// 支持暴击/首领登场微震（Camera Shake）与受击顿帧（Hit-Stop）。
    /// </summary>
    public class PortraitCameraRig : MonoBehaviour
    {
        [SerializeField] Transform target;
        // NIKKE 式超低机位越肩近景：机位在小队正后方、略高于头顶，视线平视向纵深远景，
        // 让三人落在下半屏（约 21%~38% 屏高，掩体线挡住下半身），敌人居中纵深。
        [SerializeField] Vector3 offset = new Vector3(0f, 3.15f, -5.6f);
        [SerializeField] float lookAheadDistance = 18f;    // 视线落点在小队前方纵深
        [Tooltip("视线落点离地高度：越高镜头越平视（超低机位越肩）")]
        [SerializeField] float lookAtHeight = -0.5f;
        [SerializeField] float followSmooth = 8f;
        [SerializeField] float lookAheadSmooth = 3f;
        [Tooltip("Cover 蹲伏时镜头轻微下压的比例（稳健、不大幅晃动竖屏）")]
        [SerializeField] float coverDip = 0f;   // 原 0.06：蹲伏时整机前推，近处掩体在画面里明显上下移动，默认关闭
        [Header("镜头稳定（掩体不跟着晃）")]
        [Tooltip("跟随死区（米）：主角根节点的后坐 / 受击微动在死区内不带动镜头")]
        [SerializeField] float followDeadZone = 0.6f;
        [Tooltip("低于该强度的震屏请求直接忽略（开火 / 挥锤 / 命中等日常反馈只让角色自己动）")]
        [SerializeField] float minShakeIntensity = 0.4f;
        [Tooltip("震屏改为镜头微转（度 / 单位强度）：整屏同步位移，没有近大远小的视差，掩体不会相对远景抖")]
        [SerializeField] float shakeDegreesPerIntensity = 0.9f;

        Vector3 _lookAhead;
        Vector3 _anchor, _basePos;
        bool _anchored;
        float _zoom = 1f;
        float _shakeTimer;
        float _shakeDuration;
        float _shakeIntensity;
        Coroutine _hitStopRoutine;

        public float ZoomTarget { get; set; } = 1f;

        public void SetTarget(Transform t) => target = t;

        void OnEnable()
        {
            CombatFeedbackBus.CameraShakeRequested += OnCameraShake;
            CombatFeedbackBus.HitStopRequested += OnHitStop;
        }

        void OnDisable()
        {
            CombatFeedbackBus.CameraShakeRequested -= OnCameraShake;
            CombatFeedbackBus.HitStopRequested -= OnHitStop;
            if (_hitStopRoutine != null)
            {
                StopCoroutine(_hitStopRoutine);
                _hitStopRoutine = null;
                Time.timeScale = 1f;
            }
        }

        void OnCameraShake(float intensity, float duration)
        {
            if (intensity < minShakeIntensity) return;
            _shakeIntensity = Mathf.Max(_shakeIntensity, intensity);
            _shakeDuration = Mathf.Max(_shakeDuration, duration);
            _shakeTimer = Mathf.Max(_shakeTimer, duration);
        }

        void OnHitStop(float duration)
        {
            if (duration <= 0f || !gameObject.activeInHierarchy) return;
            if (_hitStopRoutine != null) StopCoroutine(_hitStopRoutine);
            _hitStopRoutine = StartCoroutine(HitStopCoroutine(Mathf.Min(duration, 0.12f)));
        }

        IEnumerator HitStopCoroutine(float duration)
        {
            Time.timeScale = 0.08f;
            yield return new WaitForSecondsRealtime(duration);
            Time.timeScale = 1f;
            _hitStopRoutine = null;
        }

        void LateUpdate()
        {
            if (target == null) return;
            var session = GameBootstrap.Session;
            // Cover 蹲伏：镜头轻微下压收紧（稳健）；Aiming：常规越肩取景。
            ZoomTarget = session != null && session.Stance.InCover ? 1f - coverDip : 1f;
            _zoom = Mathf.Lerp(_zoom, ZoomTarget, Time.unscaledDeltaTime * 2f);

            var forward = Vector3.forward * lookAheadDistance + Vector3.up * lookAtHeight;
            _lookAhead = Vector3.Lerp(_lookAhead, forward, Time.unscaledDeltaTime * lookAheadSmooth);

            // 跟随锚点：只在主角真正移位（超出死区）时才挪，后坐力 / 受击传导到根节点的微动不再带动镜头
            var tp = target.position;
            if (!_anchored) { _anchor = tp; _basePos = tp + offset * _zoom; _anchored = true; }
            var delta = tp - _anchor;
            if (delta.magnitude > followDeadZone) _anchor = tp - delta.normalized * followDeadZone;

            var focus = _anchor + _lookAhead;
            var desired = _anchor + offset * _zoom;

            Vector3 shakeEuler = Vector3.zero;
            if (_shakeTimer > 0f)
            {
                _shakeTimer -= Time.unscaledDeltaTime;
                float decay = _shakeDuration > 0.001f ? Mathf.Clamp01(_shakeTimer / _shakeDuration) : 0f;
                float amp = _shakeIntensity * decay;
                float t = Time.unscaledTime * 38f;
                float deg = amp * shakeDegreesPerIntensity;
                shakeEuler = new Vector3(
                    (Mathf.PerlinNoise(4.7f, t) - 0.5f) * 1.4f * deg,
                    (Mathf.PerlinNoise(t, 1.3f) - 0.5f) * 2f * deg,
                    0f);
                if (_shakeTimer <= 0f) { _shakeIntensity = 0f; _shakeDuration = 0f; }
            }

            // 平滑位置单独保存：旧实现把震屏位移直接叠进 transform.position，下一帧再从“被震歪的位置”插值，
            // 震动残留成镜头漂移（视频里掩体整体错位 3px 不回来就是它）
            _basePos = Vector3.Lerp(_basePos, desired, 1f - Mathf.Exp(-followSmooth * Time.unscaledDeltaTime));
            transform.position = _basePos;
            transform.rotation = Quaternion.LookRotation(focus - _basePos, Vector3.up) * Quaternion.Euler(shakeEuler);
        }
    }
}
