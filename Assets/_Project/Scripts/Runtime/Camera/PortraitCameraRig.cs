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
        [SerializeField] Vector3 offset = new Vector3(0f, 9f, -7.5f);
        [SerializeField] float lookAheadDistance = 3.5f;   // 视线落点在主角前方，让主角处于下三分之一
        [SerializeField] float followSmooth = 8f;
        [SerializeField] float lookAheadSmooth = 3f;
        [SerializeField] float fusionZoomOut = 1.15f;      // 融合态拉远，给大体型战甲和特写留空间

        Vector3 _lookAhead;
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
            ZoomTarget = session != null && session.Fusion.State != Core.Combat.FusionState.Charging
                                            && session.Fusion.State != Core.Combat.FusionState.Cooldown ? fusionZoomOut : 1f;
            _zoom = Mathf.Lerp(_zoom, ZoomTarget, Time.unscaledDeltaTime * 2f);

            var forward = Vector3.forward * lookAheadDistance;
            _lookAhead = Vector3.Lerp(_lookAhead, forward, Time.unscaledDeltaTime * lookAheadSmooth);

            var focus = target.position + _lookAhead;
            var desired = target.position + offset * _zoom;

            Vector3 shakeOffset = Vector3.zero;
            if (_shakeTimer > 0f)
            {
                _shakeTimer -= Time.unscaledDeltaTime;
                float decay = _shakeDuration > 0.001f ? Mathf.Clamp01(_shakeTimer / _shakeDuration) : 0f;
                float amp = _shakeIntensity * decay;
                float t = Time.unscaledTime * 38f;
                shakeOffset = new Vector3(
                    (Mathf.PerlinNoise(t, 1.3f) - 0.5f) * 2f * amp,
                    (Mathf.PerlinNoise(4.7f, t) - 0.5f) * 1.4f * amp,
                    0f);
                if (_shakeTimer <= 0f) { _shakeIntensity = 0f; _shakeDuration = 0f; }
            }

            transform.position = Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-followSmooth * Time.unscaledDeltaTime)) + shakeOffset;
            transform.rotation = Quaternion.LookRotation(focus - transform.position, Vector3.up);
        }
    }
}
