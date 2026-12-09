using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 红色弱点准星：挂在敌人身上的子物体（放在要害位置，带 Trigger Collider 供点击射线命中）。
    /// 由 Core 的 WeakPointTracker 决定是否显示；只负责可视与点击判定。
    /// </summary>
    public class WeakPointMarker : MonoBehaviour
    {
        [SerializeField] EnemyActor owner;
        [SerializeField] GameObject visual;          // 红色准星 sprite / 特效
        [SerializeField] float pulseSpeed = 8f;
        [SerializeField] float pulseScale = 0.15f;

        public EnemyActor Owner => owner;
        public bool Visible { get; private set; }

        public void BindRuntime(EnemyActor targetOwner, GameObject targetVisual)
        {
            owner = targetOwner;
            visual = targetVisual;
            if (visual != null) _baseScale = visual.transform.localScale;
            SetVisible(false);
        }

        Vector3 _baseScale;

        void Awake()
        {
            if (owner == null) owner = GetComponentInParent<EnemyActor>();
            if (visual != null) _baseScale = visual.transform.localScale;
            SetVisible(false);
        }

        void Update()
        {
            var s = GameBootstrap.Session;
            bool show = s != null && owner != null && owner.IsAlive && s.WeakPoints.IsExposed(owner.Id);
            if (show != Visible) SetVisible(show);
            if (Visible && visual != null)
                visual.transform.localScale = _baseScale * (1f + Mathf.Sin(Time.time * pulseSpeed) * pulseScale);
            if (Visible && Camera.main != null) transform.forward = Camera.main.transform.forward; // 始终面向镜头
        }

        void SetVisible(bool v)
        {
            Visible = v;
            if (visual != null) visual.SetActive(v);
        }
    }
}
