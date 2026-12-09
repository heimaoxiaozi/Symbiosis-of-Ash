using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SOA.Runtime
{
    /// <summary>
    /// 单手（单指）输入解析：
    ///   按住拖动 / 左下虚拟摇杆 / WASD → 移动
    ///   短按（点）→ 射击 / 点击弱点准星
    ///   快速上划 → 狂暴集火哨音；快速下划 → 撤回护主哨音
    ///   双击屏幕或按空格/翻滚按钮 → 翻滚闪避
    ///   融合装甲态下，快速划屏任意方向 → 劈砍（由 PlayerActor 根据融合状态解释）
    /// 自动屏蔽落在 uGUI 上的点击，避免点击按钮时误触发点射。
    /// </summary>
    public class OneThumbInput : MonoBehaviour
    {
        [Tooltip("按下后移动超过此像素才算拖动（相对屏幕高度的比例）")]
        [SerializeField] float dragDeadZone = 0.02f;
        [Tooltip("摇杆满幅半径（相对屏幕高度）")]
        [SerializeField] float joystickRadius = 0.08f;
        [SerializeField] float tapMaxTime = 0.22f;
        [SerializeField] float swipeMaxTime = 0.3f;
        [Tooltip("划屏最小距离（相对屏幕高度）")]
        [SerializeField] float swipeMinDistance = 0.08f;
        [Tooltip("拖动触发前的等待阈值（秒），设为较低值让竖屏拖拽更跟手")]
        [SerializeField] float dragStartDelay = 0.14f;

        public event Action<Vector2> Tapped;          // 屏幕坐标
        public event Action<Vector2> Swiped;          // 归一化方向（屏幕空间）
        public event Action RollRequested;            // 翻滚/闪避请求

        public Vector2 Move { get; private set; }     // -1..1，屏幕空间 x=右 y=上
        public bool IsDragging { get; private set; }
        public Vector2 JoystickOrigin { get; private set; }
        public bool InputBlocked { get; set; }

        bool _down;
        Vector2 _start;
        float _startTime;
        Vector2 _dragMove;
        Vector2 _virtualStickMove;

        public void SetVirtualMove(Vector2 stick)
        {
            _virtualStickMove = Vector2.ClampMagnitude(stick, 1f);
        }

        public void RequestRoll()
        {
            if (InputBlocked) return;
            RollRequested?.Invoke();
        }

        void Update()
        {
            if (InputBlocked)
            {
                _down = false;
                IsDragging = false;
                _dragMove = Vector2.zero;
                Move = Vector2.zero;
                return;
            }

            // 编辑器/PC 键盘辅助（WASD 移动 + 空格翻滚）
            Vector2 kb = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            if (kb.sqrMagnitude > 1f) kb.Normalize();
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.LeftShift))
                RollRequested?.Invoke();

            bool isDown, began, ended;
            int pointerId;
            Vector2 pos;
            ReadPointer(out isDown, out began, out ended, out pos, out pointerId);
            float h = Mathf.Max(1f, Screen.height);

            if (began)
            {
                if (IsPointerOverUi(pointerId))
                {
                    _down = false;
                }
                else
                {
                    _down = true;
                    _start = pos;
                    _startTime = Time.unscaledTime;
                    IsDragging = false;
                    JoystickOrigin = pos;
                }
            }

            if (_down && isDown)
            {
                var delta = pos - _start;
                if (!IsDragging && delta.magnitude > dragDeadZone * h && Time.unscaledTime - _startTime > dragStartDelay)
                    IsDragging = true; // 拖动 = 浮动摇杆，快速划过松手 = 划屏
                if (IsDragging)
                {
                    var v = (pos - JoystickOrigin) / (joystickRadius * h);
                    if (v.magnitude > 1f)
                    {
                        JoystickOrigin = pos - v.normalized * joystickRadius * h;
                        v = v.normalized;
                    }
                    _dragMove = v;
                }
            }

            if (_down && ended)
            {
                float dt = Time.unscaledTime - _startTime;
                var delta = pos - _start;
                if (!IsDragging)
                {
                    if (dt <= tapMaxTime && delta.magnitude < dragDeadZone * h) Tapped?.Invoke(pos);
                    else if (dt <= swipeMaxTime && delta.magnitude >= swipeMinDistance * h) Swiped?.Invoke(delta.normalized);
                }
                _down = false;
                IsDragging = false;
                _dragMove = Vector2.zero;
            }

            // 合并虚拟摇杆 > 浮动拖拽 > 键盘输入
            if (_virtualStickMove.sqrMagnitude > 0.001f) Move = _virtualStickMove;
            else if (_dragMove.sqrMagnitude > 0.001f) Move = _dragMove;
            else Move = kb;
        }

        static bool IsPointerOverUi(int pointerId)
        {
            if (EventSystem.current == null) return false;
            return pointerId >= 0
                ? EventSystem.current.IsPointerOverGameObject(pointerId)
                : EventSystem.current.IsPointerOverGameObject();
        }

        static void ReadPointer(out bool isDown, out bool began, out bool ended, out Vector2 pos, out int pointerId)
        {
            if (Input.touchCount > 0)
            {
                var t = Input.GetTouch(0);
                pos = t.position;
                pointerId = t.fingerId;
                began = t.phase == TouchPhase.Began;
                ended = t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled;
                isDown = !ended;
                return;
            }
            pos = Input.mousePosition;
            pointerId = -1;
            began = Input.GetMouseButtonDown(0);
            ended = Input.GetMouseButtonUp(0);
            isDown = Input.GetMouseButton(0);
        }
    }
}
