using UnityEngine;
using UnityEngine.UI;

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

        [Header("画面层次（NIKKE 式：远景虚化压暗，人物跳出来）")]
        [Tooltip("远景景深：开局把底图逐级减半下采样一次（只做一次，不占每帧开销），放大显示 = 柔和虚化")]
        [SerializeField] bool depthBlur = true;
        [Tooltip("虚化强度：底图缩到原来的 1/N 再放大（2 = 轻微，4 = 明显，8 = 很糊）")]
        [Range(2, 8)] [SerializeField] int blurDownsample = 3;
        [Tooltip("远景再压暗 / 偏冷一点，和前景暖色人物拉开层次")]
        [SerializeField] Color depthTint = new Color(0.82f, 0.84f, 0.9f, 1f);
        [Tooltip("屏幕暗角（四周压暗，视线集中到中间的人物和敌群）")]
        [SerializeField] bool vignette = true;
        [Range(0f, 1f)] [SerializeField] float vignetteStrength = 0.6f;
        [Tooltip("调色：画面上方冷暗（远处烟尘），下方暖（火光 / 前景）")]
        [SerializeField] bool colorGrade = true;
        [SerializeField] Color gradeTop = new Color(0.04f, 0.06f, 0.12f, 0.32f);
        [SerializeField] Color gradeBottom = new Color(0.4f, 0.14f, 0.03f, 0.14f);
        [Tooltip("调色 / 暗角画布的排序：要低于战斗 HUD（10），在 3D 画面之上")]
        [SerializeField] int atmosphereSortingOrder = 5;

        SpriteRenderer _sr;
        bool _blurred;
        static Sprite s_vignette, s_grade;

        void Awake()
        {
            _sr = GetComponent<SpriteRenderer>();
            _sr.sortingLayerName = "Background";
            _sr.sortingOrder = -1000;
            _sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _sr.receiveShadows = false;
            _sr.color = depthBlur ? tint * depthTint : tint;
        }

        void Start()
        {
            // 切到 URP 后由后处理 Volume 做真正的景深 / 暗角（SOA → Setup Render Pipeline (URP)），这里的替代做法自动让位，避免叠两层
            bool srp = UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline != null;
            if (srp && depthBlur) { depthBlur = false; _sr.color = tint; }
            if (srp) vignette = false;
            if (depthBlur) ApplyDepthBlur();
            if (vignette || colorGrade) BuildAtmosphere();
        }

        /// <summary>远景景深：逐级减半下采样（双线性 = 2×2 盒式平均）到 1/N，读回成小图再放大显示。只在开局做一次。</summary>
        void ApplyDepthBlur()
        {
            var sp = _sr != null ? _sr.sprite : null;
            if (_blurred || sp == null || sp.texture == null) return;
            var src = sp.texture;
            if ((int)sp.rect.width != src.width || (int)sp.rect.height != src.height) return;   // 图集子图不处理
            int target = Mathf.Max(32, src.width / Mathf.Max(2, blurDownsample));
            int w = src.width, h = src.height;
            Texture cur = src;
            RenderTexture last = null;
            while (w / 2 >= target)
            {
                w /= 2; h /= 2;
                var rt = RenderTexture.GetTemporary(w, h, 0);
                rt.filterMode = FilterMode.Bilinear;
                Graphics.Blit(cur, rt);
                if (last != null) RenderTexture.ReleaseTemporary(last);
                last = rt; cur = rt;
            }
            if (last == null) return;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = src.name + "_dof", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var prevActive = RenderTexture.active;
            RenderTexture.active = last;
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply(false, true);
            RenderTexture.active = prevActive;
            RenderTexture.ReleaseTemporary(last);
            var pivot = new Vector2(sp.pivot.x / sp.rect.width, sp.pivot.y / sp.rect.height);
            _sr.sprite = Sprite.Create(tex, new Rect(0, 0, w, h), pivot, sp.pixelsPerUnit * w / sp.rect.width);   // 世界尺寸不变
            _blurred = true;
        }

        /// <summary>屏幕暗角 + 上冷下暖调色：一张全屏 Overlay 画布（在 HUD 之下），贴图程序生成，不用自定义 Shader。</summary>
        void BuildAtmosphere()
        {
            var go = new GameObject("ScreenAtmosphere");
            go.transform.SetParent(transform.parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = atmosphereSortingOrder;
            if (colorGrade) FullScreenImage(go.transform, "Grade", GradeSprite(), Color.white);
            if (vignette) FullScreenImage(go.transform, "Vignette", VignetteSprite(), new Color(0f, 0f, 0f, vignetteStrength));
        }

        static void FullScreenImage(Transform parent, string name, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
        }

        static Sprite VignetteSprite()
        {
            if (s_vignette != null) return s_vignette;
            const int N = 128;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "Vignette", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                float d = Mathf.Sqrt(u * u * 0.85f + v * v * 1.15f);          // 竖屏：上下压得多一点
                float a = Mathf.Clamp01((d - 0.55f) / 0.75f);
                a = a * a * (3f - 2f * a);
                px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return s_vignette = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        }

        Sprite GradeSprite()
        {
            if (s_grade != null) return s_grade;
            const int N = 64;
            var tex = new Texture2D(1, N, TextureFormat.RGBA32, false) { name = "Grade", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[N];
            for (int y = 0; y < N; y++)
            {
                float t = (float)y / (N - 1);                                   // 0 = 底，1 = 顶
                // 中段（人物所在）几乎不染色：两端各自渐出
                float top = Mathf.Clamp01((t - 0.45f) / 0.55f), bottom = Mathf.Clamp01((0.35f - t) / 0.35f);
                var c = Color.clear;
                if (top > 0f) c = new Color(gradeTop.r, gradeTop.g, gradeTop.b, gradeTop.a * top * top);
                else if (bottom > 0f) c = new Color(gradeBottom.r, gradeBottom.g, gradeBottom.b, gradeBottom.a * bottom);
                px[y] = c;
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return s_grade = Sprite.Create(tex, new Rect(0, 0, 1, N), new Vector2(0.5f, 0.5f), 100f);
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
