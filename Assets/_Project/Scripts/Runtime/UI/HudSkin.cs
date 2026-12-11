using UnityEngine;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// 战斗 HUD 换皮（Kenney CC0 素材，纯表现，按节点名找控件，不改布局与逻辑）：
    ///   · 面板（底部状态带 / 提示条 / 顶部波次条）外套一圈暗金雕花九宫格边框
    ///   · BURST 键：哥特“蚀日”菱形印记（Resources/HudButtons，tools/HudArt/gen_buttons.py 生成）——
    ///     深色底板 + 从下往上灌的能量填充 + 蚀日水印 + 玻璃高光 + 金属框（HUD 按状态染色）+ 就绪 / 爆发时外发光
    ///   · 蹲伏 / 射击键：哥特铆钉盾牌——深钢底板 + 状态内衬（青 = 蹲伏、金 = 射击）+ 金属框 + 半透明图标水印（盾牌 ↔ 准星）
    /// 缺图时退回 Kenney 圆键（再缺则保持原样）。
    /// </summary>
    public class HudSkin : MonoBehaviour
    {
        [SerializeField] Color frameTint = new Color(0.86f, 0.68f, 0.38f, 0.95f);   // 暗金
        [SerializeField] float iconAlpha = 0.22f;

        Image _fireIcon, _burstHighlight, _coverGlow;
        Sprite _crosshair, _shield;
        bool _applied;

        /// <summary>BURST 键已换成菱形印记：HudJuice 据此不再旋转外框，光晕改用菱形发光图。</summary>
        public static bool AngularBurst { get; private set; }
        public static Sprite BurstGlowSprite { get; private set; }

        static Sprite Art(string name) => Resources.Load<Sprite>("HudButtons/" + name);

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
            if (_coverGlow != null)
            {
                float a = s.Stance.InCover ? 0.55f + 0.2f * Mathf.Sin(Time.unscaledTime * 3f) : 0f;   // 蹲在掩体后：盾牌泛微光
                var c = _coverGlow.color;
                c.a = Mathf.MoveTowards(c.a, a, Time.unscaledDeltaTime * 3f);
                _coverGlow.color = c;
            }
        }

        static void DropProcedural(Component c)
        {
            // 程序化贴图绑定会在 Awake / 重新启用时把贴图改回圆形：换皮后停用它
            if (c == null) return;
            var b = c.GetComponent<ProceduralSpriteBinding>();
            if (b != null) b.enabled = false;
        }

        static void Stretch(RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset); rt.offsetMax = new Vector2(-inset, -inset);
            rt.localRotation = Quaternion.identity;
        }

        static void SetSprite(Image img, Sprite sp, Color c)
        {
            DropProcedural(img);
            img.sprite = sp;
            img.type = Image.Type.Simple;
            img.preserveAspect = false;
            img.color = c;
        }

        /// <summary>BURST 键：菱形蚀日印记。返回 false 表示缺图，走旧皮肤。</summary>
        bool SkinBurst(Transform burst)
        {
            Sprite body = Art("burst_body"), fill = Art("burst_fill"), frame = Art("burst_frame"),
                   sigil = Art("burst_sigil"), gloss = Art("burst_gloss"), glow = Art("burst_glow");
            if (body == null || fill == null || frame == null) return false;
            var rt = (RectTransform)burst;
            rt.sizeDelta = new Vector2(212f, 212f);                       // 菱形面积约为同尺寸圆的 64%：放大一点，点击区不缩水
            var baseImg = burst.GetComponent<Image>();
            if (baseImg != null) SetSprite(baseImg, body, Color.white);
            var label = Find(burst, "BurstStageLabel");
            var fillImg = Find(burst, "BurstGaugeFill")?.GetComponent<Image>();
            if (fillImg != null)
            {
                DropProcedural(fillImg);
                fillImg.sprite = fill;
                fillImg.type = Image.Type.Filled;
                fillImg.fillMethod = Image.FillMethod.Vertical;          // 能量从下往上灌满菱形
                fillImg.fillOrigin = (int)Image.OriginVertical.Bottom;
                Stretch(fillImg.rectTransform);
            }
            var sg = sigil != null ? AddChildImage(burst, "BurstSigil", sigil, new Color(1f, 0.9f, 0.75f, 0.28f), false, Vector2.zero, true) : null;
            var gl = gloss != null ? AddChildImage(burst, "BurstGloss", gloss, Color.white, false, Vector2.zero, true) : null;
            var ring = Find(burst, "BurstRing")?.GetComponent<Image>();
            if (ring != null)
            {
                SetSprite(ring, frame, ring.color);                       // 颜色由 CombatHudController 按状态染（铁灰 / 琥珀 / 金 / 紫）
                Stretch(ring.rectTransform);
            }
            if (glow != null)
            {
                _burstHighlight = AddChildImage(burst, "BurstHighlight", glow, new Color(1f, 0.85f, 0.45f, 0f), true, Vector2.zero, true);
                Stretch(_burstHighlight.rectTransform, -16f);
            }
            // 层级（自下而上）：外发光 → [底板 = 自身] → 能量填充 → 蚀日水印 → 玻璃高光 → 金属框 → 文字
            Order(_burstHighlight, fillImg, sg, gl, ring, label);
            BurstGlowSprite = glow;
            AngularBurst = true;
            return true;
        }

        /// <summary>
        /// 两个键换皮后尺寸不同（菱形 212、盾牌 192），而它们都以右下角为锚点：右边对齐会让中心线错开。
        /// 这里把 BURST 键挪到与蹲伏键同一条竖直中心线上（只改 x，不动上下间距）。
        /// </summary>
        static void AlignCenterX(RectTransform target, RectTransform reference)
        {
            if (target.parent != reference.parent) return;
            float refCenter = reference.anchoredPosition.x + (0.5f - reference.pivot.x) * reference.sizeDelta.x;
            var p = target.anchoredPosition;
            p.x = refCenter - (0.5f - target.pivot.x) * target.sizeDelta.x;
            target.anchoredPosition = p;
        }

        /// <summary>按给定顺序排到最后（null 跳过）：先给的在下层。</summary>
        static void Order(params Component[] items)
        {
            foreach (var c in items) if (c != null) c.transform.SetAsLastSibling();
        }

        /// <summary>蹲伏 / 射击键：铆钉盾牌。返回 false 表示缺图，走旧皮肤。</summary>
        bool SkinCover(Transform fire)
        {
            Sprite body = Art("cover_body"), inner = Art("cover_inner"), frame = Art("cover_frame"), glow = Art("cover_glow");
            if (body == null || inner == null || frame == null) return false;
            var rt = (RectTransform)fire;
            rt.sizeDelta = new Vector2(192f, 216f);                       // 盾牌比例 456:512
            var baseImg = fire.GetComponent<Image>();
            if (baseImg != null) SetSprite(baseImg, body, Color.white);
            var ring = Find(fire, "RoundRing")?.GetComponent<Image>();
            if (ring != null) { SetSprite(ring, frame, ring.color); Stretch(ring.rectTransform); }
            var overlay = Find(fire, "AimStateOverlay")?.GetComponent<Image>();
            if (overlay != null) { SetSprite(overlay, inner, overlay.color); Stretch(overlay.rectTransform); }   // 颜色由 HoldToAimButton 按姿态染
            if (glow != null)
            {
                _coverGlow = AddChildImage(fire, "CoverGlow", glow, new Color(0.55f, 0.95f, 1f, 0f), true, Vector2.zero, true);
                Stretch(_coverGlow.rectTransform, -14f);
            }
            return true;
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

            _crosshair = KenneySprites.Get("icon_crosshair");
            _shield = KenneySprites.Get("icon_shield");
            var circle = KenneySprites.Get("btn_circle");

            var fire = Find(transform, "Btn_BasicAttack");
            if (fire != null)
            {
                bool gothic = SkinCover(fire);
                var size = ((RectTransform)fire).sizeDelta;
                if (!gothic && circle != null) AddChildImage(fire, "KenneyButtonBase", circle, Color.white, true, size, false);
                if (gothic || circle != null)
                {
                    _fireIcon = AddChildImage(fire, "KenneyIcon", _shield, new Color(1f, 1f, 1f, gothic ? 0.16f : iconAlpha), false, size * (gothic ? 0.5f : 0.62f), false);
                    if (gothic) ((RectTransform)_fireIcon.transform).anchoredPosition = new Vector2(0f, size.y * 0.04f);
                    var lbl = fire.GetComponentInChildren<Text>(true);
                    if (gothic)   // 层级（自下而上）：微光 → [底板 = 自身] → 姿态内衬 → 图标水印 → 金属框 → 文字
                        Order(_coverGlow, Find(fire, "AimStateOverlay"), _fireIcon, Find(fire, "RoundRing"), lbl);
                    else _fireIcon.transform.SetSiblingIndex(Mathf.Max(0, (lbl != null ? lbl.transform.GetSiblingIndex() : fire.childCount)));
                }
            }

            var burst = Find(transform, "UI07_BurstButton");
            bool gothicBurst = burst != null && SkinBurst(burst);
            if (gothicBurst && fire != null) AlignCenterX((RectTransform)burst, (RectTransform)fire);
            if (burst != null && !gothicBurst && circle != null)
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
