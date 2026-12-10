using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// “射击 / 蹲伏”合一键。默认（PlayerActor.holdToAim = false）：点一下在 射击（Aiming，自动攻击）↔ 蹲伏（Cover）之间切换，
    /// 按钮文字与颜色显示当前状态；holdToAim = true 时为按住起身、松手蹲回。
    /// 只读输入并转交 PlayerActor（规则状态在 Core 的 CombatStanceMachine），自身不写任何规则。
    /// </summary>
    [DisallowMultipleComponent]
    public class HoldToAimButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField] PlayerActor player;
        [Tooltip("按钮文字：蹲伏中 / 射击中两种状态切换")]
        [SerializeField] Text label;
        [Tooltip("状态高亮层（射击中亮起金色，蹲伏中暗青）")]
        [SerializeField] Image stateOverlay;

        bool _down;

        public void Configure(PlayerActor p, Text l, Image overlay)
        {
            player = p; label = l; stateOverlay = overlay;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (_down) return;
            _down = true;
            if (player == null) player = FindAnyObjectByType<PlayerActor>();
            if (player == null) return;
            if (player.HoldToAim) player.BeginHoldAim();
            else player.ToggleCover();
        }

        public void OnPointerUp(PointerEventData e) => Release();
        public void OnPointerExit(PointerEventData e) { if (_down && e.pointerPress == gameObject) Release(); }
        void OnDisable() => Release();

        void Release()
        {
            if (!_down) return;
            _down = false;
            if (player != null && player.HoldToAim) player.EndHoldAim();
        }

        void Update()
        {
            var s = GameBootstrap.Session;
            bool aiming = s != null && !s.Stance.InCover;
            bool hold = player != null && player.HoldToAim;
            if (label != null) label.text = aiming ? "射击\nFIRE" : (hold ? "按住射击\nHOLD FIRE" : "蹲伏\nCOVER");
            if (stateOverlay != null)
            {
                var c = aiming ? GothicUiTheme.FusionAmber : GothicUiTheme.SanityCyan;
                c.a = aiming ? 0.55f : 0.18f;
                stateOverlay.color = c;
            }
        }
    }
}
