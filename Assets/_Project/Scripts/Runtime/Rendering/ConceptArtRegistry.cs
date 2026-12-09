using System;
using System.Collections.Generic;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 29 张概念图纹理与裁切映射注册表（保存在 Assets/_Project/Data/ConceptArtRegistry.asset，不放入 Resources）。
    /// 运行时为 2.5D Billboard 立绘与 HUD / 安全屋头像框提供优先加载的正式概念图纹理；
    /// 若某条目缺图或未配置，安全返回 false/null 并自动回退到程序化剪影占位，保证零报错。
    /// </summary>
    [CreateAssetMenu(menuName = "SOA/Concept Art Registry", fileName = "ConceptArtRegistry")]
    public class ConceptArtRegistry : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public string key;
            public Texture2D texture;
            [Tooltip("2.5D Billboard 裁切区域（归一化 UV 0..1）")]
            public Rect billboardCrop = new Rect(0f, 0f, 1f, 1f);
            [Tooltip("头像框裁切区域（归一化 UV 0..1）")]
            public Rect portraitCrop = new Rect(0.15f, 0.45f, 0.7f, 0.5f);
        }

        public static ConceptArtRegistry Current { get; set; }

        [SerializeField] List<Entry> entries = new List<Entry>();

        Dictionary<string, Entry> _lookup;
        readonly Dictionary<string, Sprite> _portraitSpriteCache = new Dictionary<string, Sprite>();

        public List<Entry> Entries => entries;

        void EnsureLookup()
        {
            if (_lookup != null) return;
            _lookup = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in entries)
            {
                if (e != null && !string.IsNullOrEmpty(e.key))
                    _lookup[e.key] = e;
            }
        }

        public void InvalidateCache()
        {
            _lookup = null;
            _portraitSpriteCache.Clear();
        }

        public bool TryGetBillboard(string key, out Texture2D texture, out Rect uvCrop)
        {
            texture = null;
            uvCrop = new Rect(0f, 0f, 1f, 1f);
            if (string.IsNullOrEmpty(key)) return false;
            EnsureLookup();
            if (!_lookup.TryGetValue(key, out var e) || e.texture == null) return false;
            texture = e.texture;
            uvCrop = SanitizeRect(e.billboardCrop);
            return true;
        }

        public Sprite GetPortraitSprite(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (_portraitSpriteCache.TryGetValue(key, out var cached) && cached != null) return cached;

            EnsureLookup();
            if (!_lookup.TryGetValue(key, out var e) || e.texture == null) return null;

            var tex = e.texture;
            var r = SanitizeRect(e.portraitCrop);
            var pixelRect = new Rect(
                Mathf.Floor(r.x * tex.width),
                Mathf.Floor(r.y * tex.height),
                Mathf.Max(2f, Mathf.Floor(r.width * tex.width)),
                Mathf.Max(2f, Mathf.Floor(r.height * tex.height)));

            // 严防越界
            pixelRect.x = Mathf.Clamp(pixelRect.x, 0f, tex.width - 2f);
            pixelRect.y = Mathf.Clamp(pixelRect.y, 0f, tex.height - 2f);
            pixelRect.width = Mathf.Clamp(pixelRect.width, 2f, tex.width - pixelRect.x);
            pixelRect.height = Mathf.Clamp(pixelRect.height, 2f, tex.height - pixelRect.y);

            var sp = Sprite.Create(tex, pixelRect, new Vector2(0.5f, 0.5f), 100f);
            sp.name = "Portrait_" + key;
            _portraitSpriteCache[key] = sp;
            return sp;
        }

        static Rect SanitizeRect(Rect r)
        {
            float x = Mathf.Clamp01(r.x);
            float y = Mathf.Clamp01(r.y);
            float w = Mathf.Clamp(r.width <= 0.01f ? 1f : r.width, 0.05f, 1f - x);
            float h = Mathf.Clamp(r.height <= 0.01f ? 1f : r.height, 0.05f, 1f - y);
            return new Rect(x, y, w, h);
        }
    }
}
