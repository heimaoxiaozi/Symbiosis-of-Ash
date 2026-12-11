using UnityEngine;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// 小队 / 掩体挨打时屏幕四周泛红一闪（NIKKE 式受击提示），强度随伤害。
    /// 只订阅 CombatFeedbackBus.SquadHitRequested，纯表现；贴图程序生成，不用自定义 Shader。
    /// 画布在 HUD 之下（sortingOrder 低于 HUD），不挡按键点击（raycastTarget = false）。
    /// </summary>
    public class DamageEdgeFlash : MonoBehaviour
    {
        [SerializeField] Color color = new Color(0.85f, 0.06f, 0.04f, 1f);
        [Tooltip("最轻一下的不透明度")]
        [SerializeField] float minAlpha = 0.28f;
        [Tooltip("最重一下的不透明度")]
        [SerializeField] float maxAlpha = 0.7f;
        [Tooltip("淡出时间（秒）")]
        [SerializeField] float fadeSeconds = 0.45f;
        [SerializeField] int sortingOrder = 8;

        static Sprite s_edge;
        Image _img;
        float _alpha;

        void OnEnable() => CombatFeedbackBus.SquadHitRequested += OnHit;
        void OnDisable() => CombatFeedbackBus.SquadHitRequested -= OnHit;

        void OnHit(float severity)
        {
            if (_img == null) Build();
            _alpha = Mathf.Max(_alpha, Mathf.Lerp(minAlpha, maxAlpha, severity));
            if (!_img.enabled) _img.enabled = true;
        }

        void Update()
        {
            if (_img == null || !_img.enabled) return;
            _alpha = Mathf.MoveTowards(_alpha, 0f, Time.unscaledDeltaTime * maxAlpha / Mathf.Max(0.05f, fadeSeconds));
            var c = color; c.a = _alpha;
            _img.color = c;
            if (_alpha <= 0f) _img.enabled = false;   // 不闪时整张图不参与绘制
        }

        void Build()
        {
            var go = new GameObject("DamageEdgeFlash");
            go.transform.SetParent(transform, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var imgGo = new GameObject("Edge", typeof(RectTransform));
            imgGo.transform.SetParent(go.transform, false);
            var rt = (RectTransform)imgGo.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            _img = imgGo.AddComponent<Image>();
            _img.sprite = EdgeSprite();
            _img.raycastTarget = false;
            _img.enabled = false;
        }

        /// <summary>中间全透明、越靠屏幕边缘越红的渐变（四边都有，角落最浓）。</summary>
        static Sprite EdgeSprite()
        {
            if (s_edge != null) return s_edge;
            const int N = 128;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "DamageEdge", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = Mathf.Abs((x + 0.5f) / N * 2f - 1f), v = Mathf.Abs((y + 0.5f) / N * 2f - 1f);
                float eu = Mathf.Clamp01((u - 0.62f) / 0.38f), ev = Mathf.Clamp01((v - 0.72f) / 0.28f);   // 竖屏：左右边缘留得宽一点
                float a = 1f - (1f - eu * eu) * (1f - ev * ev);
                px[y * N + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return s_edge = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
