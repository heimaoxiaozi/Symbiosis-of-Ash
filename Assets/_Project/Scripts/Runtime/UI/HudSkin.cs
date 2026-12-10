using UnityEngine;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// 战斗 HUD 换皮（Kenney CC0 素材，纯表现，按节点名找控件，不改布局与逻辑）：
    ///   · 面板（底部状态带 / 提示条 / 顶部波次条）外套一圈暗金雕花九宫格边框
    ///   · 射击 / 蹲伏键、FULL BURST 键：深色圆键底 + 半透明图标水印（准星 ↔ 盾牌随姿态切换、爆发）
    ///   · FULL BURST 充满 / 进行中：键外圈亮起高光环
    /// 缺图（Resources/KenneyUI 不存在）时什么都不做，保持原样。
    /// </summary>
    public class HudSkin : MonoBehaviour
    {
        [SerializeField] Color frameTint = new Color(0.86f, 0.68f, 0.38f, 0.95f);   // 暗金
        [SerializeField] float iconAlpha = 0.22f;

        Image _fireIcon, _burstHighlight;
        Sprite _crosshair, _shield;
        bool _applied;

        void Update()
        {
            if (!_applied) { _applied = true; Apply(); }
            var s = GameBootstrap.Session;
            if (s == null) return;
            if (_fireIcon != null)
            {
                var want = s.Stance.InCover ? _crosshair : _shield;        // 蹲着时键上是“射击”→ 准星；站着时是“蹲伏”→ 盾牌
                if (want != null && _fireIcon.sprite != want) _fireIcon.sprite = want;
            }
            if (_burstHighlight != null)
            {
                bool full = s.Burst.IsFullBurst, ready = s.Burst.GaugeFull && !full;
                float a = ready ? 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f) : full ? 1f : 0f;
                var c = _burstHighlight.color;
                c.a = Mathf.MoveTowards(c.a, a, Time.unscaledDeltaTime * 4f);
                _burstHighlight.color = c;
            }
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        static Image AddChildImage(Transform parent, string name, Sprite sprite, Color c, bool first, Vector2 sizeDelta, bool stretch)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            if (first) rt.SetAsFirstSibling(); else rt.SetAsLastSibling();
            if (stretch) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = -sizeDelta * 0.5f; rt.offsetMax = sizeDelta * 0.5f; }
            else { rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.sizeDelta = sizeDelta; }
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        void Apply()
        {
            var frame = KenneySprites.Get("ui_frame");
            if (frame != null)
            {
                foreach (var n in new[] { "Bottom_StatusBand", "EventToastBanner", "Top_EncounterWaveBar" })
                {
                    var t = Find(transform, n);
                    if (t == null) continue;
                    var img = AddChildImage(t, "KenneyFrame", frame, frameTint, false, new Vector2(14f, 14f), true);
                    img.type = Image.Type.Sliced;                 // 九宫格：边角雕花不随面板拉伸变形
                    img.pixelsPerUnitMultiplier = 1.6f;           // 边框细一点，别压住血条文字
                }
            }

            var circle = KenneySprites.Get("btn_circle");
            _crosshair = KenneySprites.Get("icon_crosshair");
            _shield = KenneySprites.Get("icon_shield");
            var fire = Find(transform, "Btn_BasicAttack");
            if (fire != null && circle != null)
            {
                var size = ((RectTransform)fire).sizeDelta;
                AddChildImage(fire, "KenneyButtonBase", circle, Color.white, true, size, false);
                _fireIcon = AddChildImage(fire, "KenneyIcon", _shield, new Color(1f, 1f, 1f, iconAlpha), false, size * 0.62f, false);
                _fireIcon.transform.SetSiblingIndex(1);           // 在底圆之上、文字之下
            }
            var burst = Find(transform, "UI07_BurstButton");
            if (burst != null && circle != null)
            {
                var size = ((RectTransform)burst).sizeDelta;
                var hl = KenneySprites.Get("btn_highlight");
                if (hl != null)
                {
                    _burstHighlight = AddChildImage(burst, "KenneyHighlight", hl, new Color(1f, 1f, 1f, 0f), false, size * 1.12f, false);
                    _burstHighlight.transform.SetAsFirstSibling();
                }
                var icon = KenneySprites.Get("icon_burst");
                if (icon != null)
                {
                    var ic = AddChildImage(burst, "KenneyIcon", icon, new Color(1f, 0.85f, 0.6f, iconAlpha), false, size * 0.55f, false);
                    ic.transform.SetSiblingIndex(Mathf.Min(2, burst.childCount - 1));
                }
            }
        }
    }
}
