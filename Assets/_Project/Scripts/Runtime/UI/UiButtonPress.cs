using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// 按钮按压交互反馈（纯表现层，与 UnityEngine.UI.Button 共存，不改按钮逻辑）：
    /// 按下时轻微缩放下沉 + 可选边框高亮；释放 / 移出后平滑回弹。
    /// 由 GothicUiTheme.CreateButton 统一挂载，保证全界面按钮一致的按压手感。
    /// </summary>
    [DisallowMultipleComponent]
    public class UiButtonPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField] float pressedScale = 0.94f;
        [SerializeField] float restoreSpeed = 14f;
        [Tooltip("可选：按下时点亮的边框 / 描边图形")]
        [SerializeField] Graphic highlightTarget;
        [SerializeField] Color highlightColor = new Color(0.96f, 0.82f, 0.46f, 1f);

        RectTransform _rt;
        Color _highlightIdle;
        bool _hasHighlight;
        bool _pressed;
        float _scale = 1f;

        void Awake()
        {
            _rt = GetComponent<RectTransform>();
            CaptureHighlightIdle();
        }

        /// <summary>构建期可选绑定一个按下时点亮的边框图形。</summary>
        public void Bind(Graphic highlight)
        {
            highlightTarget = highlight;
            CaptureHighlightIdle();
        }

        void CaptureHighlightIdle()
        {
            _hasHighlight = highlightTarget != null;
            if (_hasHighlight) _highlightIdle = highlightTarget.color;
        }

        public void OnPointerDown(PointerEventData eventData) => SetPressed(true);
        public void OnPointerUp(PointerEventData eventData) => SetPressed(false);
        public void OnPointerExit(PointerEventData eventData) => SetPressed(false);

        [Tooltip("按下时播放的按键音（Kenney UI Pack，CC0）")]
        [SerializeField] bool clickSound = true;
        float _vel;   // 弹簧速度：松手时回弹过头一点再收住，比线性回位有手感

        /// <summary>外部触发一次“弹一下”（如 FULL BURST 充满时）：strength 0.1 ≈ 放大 10% 再回弹。</summary>
        public void Punch(float strength) { _vel += strength * 18f; }

        void SetPressed(bool value)
        {
            if (value && !_pressed && clickSound) Sfx.Play(SfxId.UiClick, 0.55f);
            _pressed = value;
            if (_hasHighlight)
                highlightTarget.color = value ? highlightColor : _highlightIdle;
        }

        void Update()
        {
            if (_rt == null) return;
            float target = _pressed ? pressedScale : 1f;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            // 欠阻尼弹簧（刚度 ~ restoreSpeed²，阻尼比 ~0.45）：按下快速压下，松开回弹过头约 4% 再稳住
            float k = restoreSpeed * restoreSpeed * 2.2f, c = 2f * 0.45f * Mathf.Sqrt(k);
            _vel += (-(_scale - target) * k - _vel * c) * dt;
            _scale += _vel * dt;
            _rt.localScale = new Vector3(_scale, _scale, 1f);
        }
    }
}
