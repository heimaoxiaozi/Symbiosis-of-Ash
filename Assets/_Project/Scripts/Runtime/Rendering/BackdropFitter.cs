using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 9:16 纵深战场底图（env_ruins_battleground）：一张正对镜头的远景 SpriteRenderer，放在镜头前方远处（默认 90m，
    /// 远在敌群出生点之后），每帧铺满视锥并把底图的“灭点”对齐镜头地平线 —— 画里的街道纵深与 3D 地面（y=0）上
    /// 怪物的行进路线、掩体线在同一条透视里，看起来是“走在画里的街道上”。
    /// 渲染层级：Sorting Layer = Background（最底层）；同时它离镜头最远，深度测试也保证在怪物 / 掩体 / 角色 / 特效之后。
    /// 纯表现，不参与规则；缺图时保持空（镜头底色兜底）。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public class BackdropFitter : MonoBehaviour
    {
        [Tooltip("底图离镜头的距离（米）：要大于最远敌人出生纵深，小于镜头 far clip")]
        [SerializeField] float distance = 90f;
        [Tooltip("底图里街道灭点的 UV 高度（0 = 底边，1 = 顶边）。灭点会对齐到镜头地平线")]
        [Range(0.2f, 0.8f)] [SerializeField] float vanishingPointV = 0.45f;
        [Tooltip("铺满视锥后的额外放大（防镜头震动露边）")]
        [SerializeField] float overscan = 1.06f;
        [Tooltip("底图整体色调：略压冷灰、偏暖一点，与火光 / 角色原画的暖色统一")]
        [SerializeField] Color tint = new Color(1f, 0.96f, 0.9f, 1f);   // 底图本身已做对比 / 暖调分级，这里只轻微暖化（原 0.92/0.84 会压暗发闷）

        SpriteRenderer _sr;

        void Awake()
        {
            _sr = GetComponent<SpriteRenderer>();
            _sr.sortingLayerName = "Background";
            _sr.sortingOrder = -1000;
            _sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _sr.receiveShadows = false;
            _sr.color = tint;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null || _sr == null || _sr.sprite == null) return;
            var ct = cam.transform;
            float d = Mathf.Min(distance, cam.farClipPlane * 0.9f);

            // 视锥在距离 d 处的宽高
            float viewH = 2f * d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float viewW = viewH * cam.aspect;

            // 地平线在画面里的高度（视口 0~1）：镜头位置沿水平前方无限远的点
            var flat = Vector3.ProjectOnPlane(ct.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            float horizonV = cam.WorldToViewportPoint(ct.position + flat.normalized * 1000f).y;

            // 先按铺满算缩放，再算让灭点落在地平线所需的上下平移；平移会露边，所以按平移量再放大一次
            var native = _sr.sprite.bounds.size;
            float scale = Mathf.Max(viewW / native.x, viewH / native.y) * overscan;
            float shift = 0f;
            for (int i = 0; i < 2; i++)
            {
                float imgH = native.y * scale;
                // 底图中心在视口 0.5；灭点在 0.5 + (vp - 0.5) * imgH / viewH
                float vpV = 0.5f + (vanishingPointV - 0.5f) * imgH / viewH;
                shift = (horizonV - vpV) * viewH;            // 世界单位，沿镜头 up
                float need = (viewH + 2f * Mathf.Abs(shift)) / native.y * overscan;
                scale = Mathf.Max(scale, need);
            }

            transform.SetPositionAndRotation(ct.position + ct.forward * d + ct.up * shift, ct.rotation);
            transform.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
