using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SOA.Runtime
{
    /// <summary>
    /// 单手（单指）输入解析（阶段B：Aim Only，战斗中不再自由走位）：
    ///
    ///   ┌────────────────────┐
    ///   │   手势区（上方）     │  点击 → 射击 / 点弱点准星
    ///   │                    │  快速竖划：下划 = 一键全队蹲伏 / 起身；上划 = 交给下一段担当者触发 Burst
    ///   ├────────────────────┤  ← joystickZoneRatio（安全区高度的比例，默认 40%）
    ///   │   准星区（下方）     │  按下即出现浮动准星摇杆，拖拽量 = 准星偏移（-1..1），
    ///   │                    │  由 Core 的 AimDeflection 换算到安全扇形（±35° / ±20°）并平滑偏转角色；不产生位移
    ///   └────────────────────┘
    ///
    /// 一根手指按下时落在哪个区，整个按住过程都归那个区，不会中途换区。
    /// 另外：左下 uGUI 虚拟摇杆（VirtualJoystickWidget → SetVirtualAim）、WASD（调准星）、C（蹲伏）、Space/B（Burst）照常可用；
    /// 落在 uGUI 或 DebugHud 按钮上的触点一律忽略。
    /// MVP 仍使用旧版 Input API（Project Settings → Active Input Handling 需为 Input Manager 或 Both）。
    /// </summary>
    public class OneThumbInput : MonoBehaviour
    {
        [Header("分区")]
        [Tooltip("摇杆区占安全区高度的比例（从下往上）")]
        [Range(0.2f, 0.7f)]
        [SerializeField] float joystickZoneRatio = 0.4f;

        [Header("摇杆（相对屏幕高度）")]
        [Tooltip("超过此位移立刻开始拖动准星")]
        [SerializeField] float dragDeadZone = 0.012f;
        [Tooltip("摇杆满幅半径")]
        [SerializeField] float joystickRadius = 0.08f;

        [Header("点击")]
        [SerializeField] float tapMaxTime = 0.25f;
        [Tooltip("点击允许的最大位移（相对屏幕高度）")]
        [SerializeField] float tapMaxMove = 0.02f;

        [Header("划屏（只在手势区识别）")]
        [Tooltip("最小位移（相对屏幕高度）")]
        [SerializeField] float swipeMinDistance = 0.06f;
        [Tooltip("最小平均速度（屏幕高度 / 秒）")]
        [SerializeField] float swipeMinSpeed = 1.2f;
        [SerializeField] float swipeMaxTime = 0.35f;

        public event Action<Vector2> Tapped;          // 屏幕坐标：点射向纵深敌怪 / 点弱点
        public event Action<Vector2> Swiped;          // 归一化方向（屏幕空间）
        public event Action CoverToggleRequested;     // 一键全队蹲伏 / 起身（Aiming ↔ Cover）
        public event Action BurstRequested;           // 触发下一段 Burst（I→II→III→Full）

        /// <summary>准星拖拽偏移（-1..1，屏幕空间 x=右 y=上），只驱动安全扇形内的准星偏转，不产生角色位移。</summary>
        public Vector2 Aim { get; private set; }
        public bool IsDragging { get; private set; }  // 准星区手指正在拖拽
        public Vector2 JoystickOrigin { get; private set; }
        public bool InputBlocked { get; set; }

        /// <summary>摇杆区的屏幕矩形（像素，原点左下），供 HUD 画提示或调试。</summary>
        public Rect JoystickZone
        {
            get
            {
                var safe = Screen.safeArea;
                return new Rect(safe.xMin, safe.yMin, safe.width, safe.height * joystickZoneRatio);
            }
        }

        class Pointer
        {
            public bool joystick;     // 按下时落在摇杆区
            public bool moving;       // 已超过死区（摇杆手指）
            public Vector2 start;
            public Vector2 origin;    // 浮动摇杆原点
            public float startTime;
        }

        const int MouseId = -1;
        readonly Dictionary<int, Pointer> _pointers = new Dictionary<int, Pointer>();
        readonly List<int> _ended = new List<int>();
        Vector2 _dragAim;
        Vector2 _virtualStickAim;

        /// <summary>左下 uGUI 虚拟摇杆写入的准星偏移。</summary>
        public void SetVirtualAim(Vector2 stick)
        {
            _virtualStickAim = Vector2.ClampMagnitude(stick, 1f);
        }

        void Update()
        {
            if (InputBlocked)
            {
                _pointers.Clear();
                IsDragging = false;
                _dragAim = Vector2.zero;
                Aim = Vector2.zero;
                return;
            }

            // 编辑器 / PC 键盘辅助（WASD 调准星）
            Vector2 kb = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            if (kb.sqrMagnitude > 1f) kb.Normalize();
            // 键盘辅助：C = 一键蹲伏/起身；Space / B = 触发下一段 Burst。
            if (Input.GetKeyDown(KeyCode.C)) CoverToggleRequested?.Invoke();
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.B))
                BurstRequested?.Invoke();

            if (Input.touchCount > 0)
            {
                for (int i = 0; i < Input.touchCount; i++)
                {
                    var t = Input.GetTouch(i);
                    bool ended = t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled;
                    Handle(t.fingerId, t.position, t.phase == TouchPhase.Began, ended);
                }
            }
            else
            {
                bool began = Input.GetMouseButtonDown(0);
                bool ended = Input.GetMouseButtonUp(0);
                if (began || ended || Input.GetMouseButton(0))
                    Handle(MouseId, Input.mousePosition, began, ended);
            }

            // 计算当前准星偏移：取第一根正在拖拽的准星区手指
            _dragAim = Vector2.zero;
            IsDragging = false;
            foreach (var kv in _pointers)
            {
                var p = kv.Value;
                if (!p.joystick || !p.moving) continue;
                IsDragging = true;
                JoystickOrigin = p.origin;
                _dragAim = _lastStick.TryGetValue(kv.Key, out var v) ? v : Vector2.zero;
                break;
            }

            foreach (var id in _ended) { _pointers.Remove(id); _lastStick.Remove(id); }
            _ended.Clear();

            // 合并：uGUI 虚拟摇杆 > 分区浮动准星 > 键盘
            if (_virtualStickAim.sqrMagnitude > 0.001f) Aim = _virtualStickAim;
            else if (_dragAim.sqrMagnitude > 0.001f) Aim = _dragAim;
            else Aim = kb;
        }

        readonly Dictionary<int, Vector2> _lastStick = new Dictionary<int, Vector2>();

        void Handle(int id, Vector2 pos, bool began, bool ended)
        {
            float h = Mathf.Max(1f, Screen.height);

            if (began)
            {
                if (IsPointerBlocked(id, pos)) return; // 点在 UI 上：整个触点都不处理
                _pointers[id] = new Pointer
                {
                    joystick = JoystickZone.Contains(pos),
                    start = pos,
                    origin = pos,
                    startTime = Time.unscaledTime,
                };
            }

            if (!_pointers.TryGetValue(id, out var p)) return;

            if (p.joystick)
            {
                var fromStart = pos - p.start;
                if (!p.moving && fromStart.magnitude > dragDeadZone * h) p.moving = true; // 无时间判定，立即开始拖准星
                if (p.moving)
                {
                    var v = (pos - p.origin) / (joystickRadius * h);
                    if (v.magnitude > 1f)
                    {
                        p.origin = pos - v.normalized * joystickRadius * h; // 浮动摇杆：原点跟随手指
                        v = v.normalized;
                    }
                    _lastStick[id] = v;
                }
            }

            if (!ended) return;
            _ended.Add(id);

            float dt = Time.unscaledTime - p.startTime;
            var delta = pos - p.start;
            float dist = delta.magnitude;

            if (dt <= tapMaxTime && dist < tapMaxMove * h && !p.moving)
            {
                Tapped?.Invoke(pos);
                return;
            }
            if (!p.joystick && dt <= swipeMaxTime && dist >= swipeMinDistance * h
                && dist / Mathf.Max(dt, 0.0001f) >= swipeMinSpeed * h)
            {
                var ndir = delta / dist;
                Swiped?.Invoke(ndir);
                // 手势区竖向快划：下划 = 一键蹲伏切 Cover；上划 = 交给下一段担当者触发 Burst。
                if (Mathf.Abs(ndir.y) >= Mathf.Abs(ndir.x))
                {
                    if (ndir.y < 0f) CoverToggleRequested?.Invoke();
                    else BurstRequested?.Invoke();
                }
            }
        }

        static bool IsPointerBlocked(int pointerId, Vector2 screenPos)
        {
            if (DebugHud.BlocksPointer(screenPos)) return true;
            if (EventSystem.current == null) return false;
            return pointerId >= 0
                ? EventSystem.current.IsPointerOverGameObject(pointerId)
                : EventSystem.current.IsPointerOverGameObject();
        }
    }
}
