using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 9:16 竖屏越肩镜头：主角位于画面下三分之一，前方纵深留给敌群与 2.5D 景深层。
    /// 镜头只跟随位置，不随主角转向（竖屏下转镜头容易晕），由移动方向决定前瞻偏移。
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
        public float ZoomTarget { get; set; } = 1f;

        public void SetTarget(Transform t) => target = t;

        void LateUpdate()
        {
            if (target == null) return;
            var session = GameBootstrap.Session;
            ZoomTarget = session != null && session.Fusion.State != Core.Combat.FusionState.Charging
                                            && session.Fusion.State != Core.Combat.FusionState.Cooldown ? fusionZoomOut : 1f;
            _zoom = Mathf.Lerp(_zoom, ZoomTarget, Time.deltaTime * 2f);

            var forward = Vector3.forward * lookAheadDistance;
            _lookAhead = Vector3.Lerp(_lookAhead, forward, Time.deltaTime * lookAheadSmooth);

            var focus = target.position + _lookAhead;
            var desired = target.position + offset * _zoom;
            transform.position = Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-followSmooth * Time.deltaTime));
            transform.rotation = Quaternion.LookRotation(focus - transform.position, Vector3.up);
        }
    }
}
