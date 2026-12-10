using UnityEngine;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// 竖屏 HUD 的真机适配（挂在 HUD Canvas 上）：
    /// 1) CanvasScaler 按屏幕比例自动选匹配轴：比 9:16 更细长（19.5:9 等）时按宽匹配，
    ///    横向布局恒为 1080 参考单位，左下状态带与右下拇指键不会因为屏幕变高而互相挤压重叠；更宽的屏幕按高匹配。
    /// 2) 把非全屏的 HUD 元素收进一个按 Screen.safeArea 摆放的容器：顶部避开刘海 / 打孔前摄，底部避开手势条。
    ///    全屏铺满的面板（结算 / 安全屋 / 受击泛红）留在 Canvas 根节点，仍然铺满整屏。
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public class SafeAreaRoot : MonoBehaviour
    {
        [Tooltip("顶部最少留白（占屏高比例）：系统没报告刘海 / 打孔时也给前置摄像头让出位置")]
        [Range(0f, 0.1f)] [SerializeField] float minTopInset = 0.045f;
        [Tooltip("底部最少留白（占屏高比例）：手势条")]
        [Range(0f, 0.05f)] [SerializeField] float minBottomInset = 0.012f;
        [SerializeField] Vector2 referenceResolution = new Vector2(1080f, 1920f);

        RectTransform _safe;
        Rect _appliedArea;
        Vector2Int _appliedScreen;
        CanvasScaler _scaler;

        public RectTransform SafeContainer => _safe;

        void Awake()
        {
            _scaler = GetComponent<CanvasScaler>();
            var go = new GameObject("SafeArea", typeof(RectTransform));
            _safe = go.GetComponent<RectTransform>();
            _safe.SetParent(transform, false);
            _safe.SetAsFirstSibling();   // HUD 在下层，全屏面板仍盖在上面
            _safe.anchorMin = Vector2.zero;
            _safe.anchorMax = Vector2.one;
            _safe.offsetMin = Vector2.zero;
            _safe.offsetMax = Vector2.zero;

            var move = new System.Collections.Generic.List<Transform>();
            foreach (Transform child in transform)
            {
                if (child == _safe) continue;
                var rt = child as RectTransform;
                if (rt == null) continue;
                bool fullScreen = rt.anchorMin == Vector2.zero && rt.anchorMax == Vector2.one;
                if (!fullScreen) move.Add(child);
            }
            foreach (var c in move) c.SetParent(_safe, false);   // 锚点 / 偏移原样保留，只是参照系换成安全区
            Apply();
        }

        void Update()
        {
            if (Screen.safeArea != _appliedArea || Screen.width != _appliedScreen.x || Screen.height != _appliedScreen.y) Apply();
        }

        void Apply()
        {
            float w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
            if (_scaler != null && _scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize)
            {
                bool taller = h / w >= referenceResolution.y / referenceResolution.x - 0.001f;
                _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                _scaler.matchWidthOrHeight = taller ? 0f : 1f;
            }

            var a = Screen.safeArea;
            float top = Mathf.Max(h - a.yMax, h * minTopInset);
            float bottom = Mathf.Max(a.yMin, h * minBottomInset);
            _safe.anchorMin = new Vector2(a.xMin / w, bottom / h);
            _safe.anchorMax = new Vector2(a.xMax / w, (h - top) / h);
            _safe.offsetMin = Vector2.zero;
            _safe.offsetMax = Vector2.zero;
            _appliedArea = a;
            _appliedScreen = new Vector2Int(Screen.width, Screen.height);
        }
    }
}
