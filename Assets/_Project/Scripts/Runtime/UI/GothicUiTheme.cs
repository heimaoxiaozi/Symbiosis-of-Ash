using UnityEngine;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// 暗黑哥特竖屏 UI 配色规范与 uGUI 构建辅助（对齐 UI_Combat_HUD_Spec / UI_Squad / UI_Organ_Grafting 视觉风格）。
    /// 兼容 Unity 2022.3 LTS 与 Unity 6（字体回退 LegacyRuntime.ttf -> Arial.ttf）。
    /// </summary>
    public static class GothicUiTheme
    {
        // 底板：更深的炭黑玻璃感，次要面板略增透明让层级拉开
        public static readonly Color ObsidianBg = new Color(0.05f, 0.045f, 0.055f, 0.93f);
        public static readonly Color PanelBg = new Color(0.09f, 0.075f, 0.085f, 0.90f);
        public static readonly Color CardBg = new Color(0.16f, 0.13f, 0.13f, 0.95f);
        public static readonly Color ParchmentCard = new Color(0.22f, 0.18f, 0.15f, 0.95f);
        public static readonly Color IronBorder = new Color(0.40f, 0.37f, 0.33f, 1f);
        public static readonly Color GoldTrim = new Color(0.80f, 0.66f, 0.36f, 1f);
        public static readonly Color BoneText = new Color(0.91f, 0.86f, 0.77f, 1f);
        public static readonly Color MutedText = new Color(0.60f, 0.55f, 0.50f, 1f);

        public static readonly Color HpCrimson = new Color(0.76f, 0.14f, 0.16f, 1f);
        public static readonly Color HpBuffer = new Color(0.95f, 0.55f, 0.18f, 0.90f);   // 受击延迟缓冲条（赤橙）
        public static readonly Color SanityCyan = new Color(0.20f, 0.72f, 0.75f, 1f);
        public static readonly Color CorrosionPurple = new Color(0.48f, 0.12f, 0.56f, 0.92f);
        public static readonly Color FusionAmber = new Color(0.92f, 0.45f, 0.12f, 1f);
        public static readonly Color OverloadViolet = new Color(0.62f, 0.18f, 0.92f, 1f);
        public static readonly Color ReadyGreen = new Color(0.32f, 0.76f, 0.44f, 1f);
        public static readonly Color WarningAmber = new Color(0.92f, 0.68f, 0.18f, 1f);
        public static readonly Color ErrorCrimson = new Color(0.88f, 0.20f, 0.22f, 1f);

        // 金属描边：冷钢常态 + 就绪时的暖金高亮
        public static readonly Color MetalEdge = new Color(0.56f, 0.58f, 0.62f, 1f);
        public static readonly Color MetalEdgeHot = new Color(0.96f, 0.82f, 0.46f, 1f);
        // 伤害飘字分级：弱点/暴击暖金，高伤赤橙，普通骨白
        public static readonly Color DamageWeak = new Color(1f, 0.84f, 0.40f, 1f);
        public static readonly Color DamageHeavy = new Color(1f, 0.52f, 0.20f, 1f);
        public static readonly Color DamageNormal = new Color(0.95f, 0.88f, 0.72f, 1f);
        public static readonly Color DamageOnPlayer = new Color(0.95f, 0.26f, 0.22f, 1f);

        static Font _cachedFont;

        /// <summary>给已有 Image 套上程序化九宫格金属描边框（深炭黑半透明内底），保留其布局与 Filled 等类型由调用方控制。</summary>
        public static void ApplyEtchedFrame(Image img, int size = 28, int border = 7)
        {
            if (img == null) return;
            ProceduralSpriteBinding.Bind(img, ProceduralSpriteKind.EtchedFrame, size, border); // 运行时也能补回 Sprite
            img.type = Image.Type.Sliced;
            img.color = Color.white; // 描边框已自带配色，避免再被染色
        }

        /// <summary>给填充条（Image.Type.Filled）叠加竖向渐变纹理，叠乘当前颜色得到顶部高光质感。不改变其 fillAmount / 类型。</summary>
        public static void ApplyBarFill(Image img)
        {
            if (img == null) return;
            ProceduralSpriteBinding.Bind(img, ProceduralSpriteKind.BarFill);
        }

        public static Font GetDefaultFont()
        {
            if (_cachedFont != null) return _cachedFont;
            _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_cachedFont == null)
                _cachedFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return _cachedFont;
        }

        public static RectTransform CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            return rt;
        }

        public static Image CreatePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta, Color bg, Color? borderColor = null)
        {
            var rt = CreateRect(name, parent, anchorMin, anchorMax, pivot, anchoredPos, sizeDelta);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = bg;
            if (borderColor.HasValue)
            {
                var outline = rt.gameObject.AddComponent<Outline>();
                outline.effectColor = borderColor.Value;
                outline.effectDistance = new Vector2(2f, -2f);
            }
            return img;
        }

        public static Text CreateText(string name, Transform parent, string content, int fontSize, TextAnchor align, Color color, bool bold = false)
        {
            var rt = CreateRect(name, parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var txt = rt.gameObject.AddComponent<Text>();
            txt.font = GetDefaultFont();
            txt.text = content;
            txt.fontSize = fontSize;
            txt.alignment = align;
            txt.color = color;
            txt.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            txt.raycastTarget = false;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            var sh = rt.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
            sh.effectDistance = new Vector2(1.5f, -1.5f);
            return txt;
        }

        public static Button CreateButton(string name, Transform parent, string label, int fontSize, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta, Color bg, Color border, out Text labelText)
        {
            // 统一深炭黑半透明切角底板（bg 仅作极轻微染色以保留功能色识别），border 作为暗金/金属描边
            var rt = CreateRect(name, parent, anchorMin, anchorMax, pivot, anchoredPos, sizeDelta);
            var img = rt.gameObject.AddComponent<Image>();
            ProceduralSpriteBinding.Bind(img, ProceduralSpriteKind.ButtonFrame, 48, 14, 10); // 运行时也能补回 Sprite
            img.type = Image.Type.Sliced;
            img.color = Color.Lerp(Color.white, bg, 0.18f); // 近白，保留一点功能色倾向

            // 1px 金属/暗金细描边
            var outline = rt.gameObject.AddComponent<Outline>();
            outline.effectColor = border;
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.12f, 1.08f, 1.0f, 1f); // 悬停微亮
            colors.pressedColor = new Color(0.82f, 0.78f, 0.74f, 1f);    // 按下压暗
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.55f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;

            // 按压缩放下沉 + 释放回弹
            img.gameObject.AddComponent<UiButtonPress>();

            // 统一按钮文案：居中、紧凑行距；首行主标题 + 次行副标题共用一个 Text，
            // 保证运行时整体替换（如哨音按钮切换指令）时不会与独立副标题错位。
            labelText = CreateText("Label", img.transform, label, fontSize, TextAnchor.MiddleCenter, BoneText, true);
            labelText.lineSpacing = 0.9f;
            // 按钮文字加一圈深色描边，压在任何底色上都清晰可读
            var labelOutline = labelText.gameObject.AddComponent<Outline>();
            labelOutline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            labelOutline.effectDistance = new Vector2(1.2f, -1.2f);
            return btn;
        }
    }
}
