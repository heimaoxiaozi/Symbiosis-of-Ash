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
        public static readonly Color ObsidianBg = new Color(0.07f, 0.055f, 0.065f, 0.92f);
        public static readonly Color PanelBg = new Color(0.11f, 0.09f, 0.10f, 0.94f);
        public static readonly Color CardBg = new Color(0.16f, 0.13f, 0.13f, 0.95f);
        public static readonly Color ParchmentCard = new Color(0.22f, 0.18f, 0.15f, 0.95f);
        public static readonly Color IronBorder = new Color(0.36f, 0.30f, 0.27f, 1f);
        public static readonly Color GoldTrim = new Color(0.78f, 0.64f, 0.34f, 1f);
        public static readonly Color BoneText = new Color(0.91f, 0.86f, 0.77f, 1f);
        public static readonly Color MutedText = new Color(0.66f, 0.60f, 0.54f, 1f);

        public static readonly Color HpCrimson = new Color(0.76f, 0.14f, 0.16f, 1f);
        public static readonly Color SanityCyan = new Color(0.20f, 0.72f, 0.75f, 1f);
        public static readonly Color CorrosionPurple = new Color(0.48f, 0.12f, 0.56f, 0.92f);
        public static readonly Color FusionAmber = new Color(0.92f, 0.45f, 0.12f, 1f);
        public static readonly Color OverloadViolet = new Color(0.62f, 0.18f, 0.92f, 1f);
        public static readonly Color ReadyGreen = new Color(0.32f, 0.76f, 0.44f, 1f);
        public static readonly Color WarningAmber = new Color(0.92f, 0.68f, 0.18f, 1f);
        public static readonly Color ErrorCrimson = new Color(0.88f, 0.20f, 0.22f, 1f);

        static Font _cachedFont;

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
            var img = CreatePanel(name, parent, anchorMin, anchorMax, pivot, anchoredPos, sizeDelta, bg, border);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.15f, 1.1f, 1.05f, 1f);
            colors.pressedColor = new Color(0.8f, 0.75f, 0.72f, 1f);
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.65f);
            btn.colors = colors;

            labelText = CreateText("Label", img.transform, label, fontSize, TextAnchor.MiddleCenter, BoneText, true);
            return btn;
        }
    }
}
