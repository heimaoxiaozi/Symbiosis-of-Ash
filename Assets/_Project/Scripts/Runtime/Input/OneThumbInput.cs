using System;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 单手（单指）输入解析：
    ///   按住拖动 → 浮动摇杆移动
    ///   短按（点）→ 射击 / 点击弱点准星
    ///   快速上划 → 狂暴集火哨音；快速下划 → 撤回护主哨音
    ///   融合装甲态下，快速划屏任意方向 → 劈砍（由 PlayerActor 根据融合状态解释）
    /// 编辑器中用鼠标模拟。MVP 用旧 Input API，项目 Active Input Handling 需设为 Both 或 Old。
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

        public event Action<Vector2> Tapped;          // 屏幕坐标
        public event Action<Vector2> Swiped;          // 归一化方向（屏幕空间）
        public Vector2 Move { get; private set; }     // -1..1，屏幕空间 x=右 y=上
        public bool IsDragging { get; private set; }
        public Vector2 JoystickOrigin { get; private set; }

        bool _down;
        Vector2 _start;
        float _startTime;

        void Update()
        {
            bool isDown, began, ended;
            Vector2 pos;
            ReadPointer(out isDown, out began, out ended, out pos);
            float h = Screen.height;

            if (began)
            {
                _down = true;
                _start = pos;
                _startTime = Time.unscaledTime;
                IsDragging = false;
                JoystickOrigin = pos;
            }

            if (_down && isDown)
            {
                var delta = pos - _start;
                if (!IsDragging && delta.magnitude > dragDeadZone * h && Time.unscaledTime - _startTime > swipeMaxTime)
                    IsDragging = true; // 慢速移动 = 摇杆，快速移动 = 划屏
                if (IsDragging)
                {
                    var v = (pos - JoystickOrigin) / (joystickRadius * h);
                    if (v.magnitude > 1f)
                    {
                        // 浮动摇杆：手指拖过半径时原点跟随
                        JoystickOrigin = pos - v.normalized * joystickRadius * h;
                        v = v.normalized;
                    }
                    Move = v;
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
                Move = Vector2.zero;
            }
        }

        static void ReadPointer(out bool isDown, out bool began, out bool ended, out Vector2 pos)
        {
            if (Input.touchCount > 0)
            {
                var t = Input.GetTouch(0);
                pos = t.position;
                began = t.phase == TouchPhase.Began;
                ended = t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled;
                isDown = !ended;
                return;
            }
            pos = Input.mousePosition;
            began = Input.GetMouseButtonDown(0);
            ended = Input.GetMouseButtonUp(0);
            isDown = Input.GetMouseButton(0);
        }
    }
}
