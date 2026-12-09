using UnityEngine;
using UnityEngine.EventSystems;

namespace SOA.Runtime
{
    /// <summary>
    /// 左下角暗黑哥特虚拟摇杆（UI-05）：
    /// 拖拽控制主角移动，双击摇杆盘面可触发翻滚闪避。
    /// </summary>
    public class VirtualJoystickWidget : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        [SerializeField] OneThumbInput inputTarget;
        [SerializeField] RectTransform outerRing;
        [SerializeField] RectTransform knob;
        [SerializeField] float maxRadius = 72f;
        [SerializeField] float doubleTapRollWindow = 0.28f;

        float _lastTapTime = -10f;
        bool _active;

        UnityEngine.UI.Image _knobImg;
        Color _knobIdleColor = new Color(1f, 1f, 1f, 1f);
        float _knobScale = 1f;

        void Awake()
        {
            if (outerRing != null)
            {
                var img = outerRing.GetComponent<UnityEngine.UI.Image>();
                // 外盘：带外圈刻度 + 内侧暗纹的刻度盘，提升质感
                if (img != null && !RuntimeSpriteFactory.IsUsable(img.sprite)) img.sprite = RuntimeSpriteFactory.GetJoystickDialSprite(256);
            }
            if (knob != null)
            {
                _knobImg = knob.GetComponent<UnityEngine.UI.Image>();
                if (_knobImg != null)
                {
                    if (!RuntimeSpriteFactory.IsUsable(_knobImg.sprite)) _knobImg.sprite = RuntimeSpriteFactory.GetCircleSprite(256, 0f);
                    _knobIdleColor = _knobImg.color;
                }
                knob.localScale = Vector3.one;
            }
        }

        void Update()
        {
            if (knob == null) return;
            // 按住拖动时中心摇杆轻微放大 + 暖金高亮，松开平滑回弹
            float target = _active ? 1.18f : 1f;
            _knobScale = Mathf.MoveTowards(_knobScale, target, Time.unscaledDeltaTime * 6f);
            knob.localScale = new Vector3(_knobScale, _knobScale, 1f);
            if (_knobImg != null)
            {
                Color hot = Color.Lerp(_knobIdleColor, GothicUiTheme.MetalEdgeHot, 0.55f);
                _knobImg.color = Color.Lerp(_knobIdleColor, hot, (_knobScale - 1f) / 0.18f);
            }
        }

        public void Bind(OneThumbInput input, RectTransform outer, RectTransform handle)
        {
            inputTarget = input;
            outerRing = outer;
            knob = handle;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _active = true;
            if (Time.unscaledTime - _lastTapTime <= doubleTapRollWindow)
            {
                if (inputTarget != null) inputTarget.RequestRoll();
            }
            _lastTapTime = Time.unscaledTime;
            UpdateStick(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_active) return;
            UpdateStick(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _active = false;
            if (knob != null) knob.anchoredPosition = Vector2.zero;
            if (inputTarget != null) inputTarget.SetVirtualMove(Vector2.zero);
        }

        void UpdateStick(PointerEventData eventData)
        {
            if (outerRing == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    outerRing, eventData.position, eventData.pressEventCamera, out var localPoint))
                return;

            var clamped = Vector2.ClampMagnitude(localPoint, maxRadius);
            if (knob != null) knob.anchoredPosition = clamped;
            if (inputTarget != null)
            {
                Vector2 norm = maxRadius > 0.01f ? clamped / maxRadius : Vector2.zero;
                inputTarget.SetVirtualMove(norm);
            }
        }
    }
}
