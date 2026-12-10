using System.Collections.Generic;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 战斗 HUD 角色头像：从正式立绘（CharacterSpriteRegistry，进正式包）按 art.json 的 rig.head 部位框
    /// 截一块正方形作为头像，缓存复用。立绘缺失时回退概念图头像（仅开发包有），再缺就返回 null（由 HUD 显示纯色底）。
    /// </summary>
    public static class PortraitSprites
    {
        static readonly Dictionary<string, Sprite> s_cache = new Dictionary<string, Sprite>();

        /// <summary>头像框相对头部部位框的放大倍数（带一点肩颈，更像 NIKKE 头像槽）。</summary>
        const float HeadPadding = 1.6f;

        static readonly Dictionary<string, Sprite> s_cardCache = new Dictionary<string, Sprite>();

        /// <summary>
        /// 底部队员卡专用方形头像（美术成品半身像）：Resources/Portraits/portrait_{artKey}.png。
        /// 没有返回 null，HUD 回退到从立绘按 rig.head 截取。
        /// </summary>
        public static Sprite GetCard(string artKey)
        {
            if (string.IsNullOrEmpty(artKey)) return null;
            if (s_cardCache.TryGetValue(artKey, out var c) && RuntimeSpriteFactory.IsUsable(c)) return c;
            // 导入为 Sprite（单图）时直接取；万一被导成普通贴图，再按整张图建 Sprite
            Sprite sp = Resources.Load<Sprite>("Portraits/portrait_" + artKey);
            var tex = sp == null ? Resources.Load<Texture2D>("Portraits/portrait_" + artKey) : null;
            if (sp == null && tex != null)
            {
                sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                sp.name = "PortraitCard_" + artKey;
                RuntimeSpriteFactory.Protect(sp);
            }
            if (sp == null) Debug.LogWarning($"[SOA] 缺少队员卡头像 Resources/Portraits/portrait_{artKey}.png，回退立绘头部截取");
            if (sp != null) s_cardCache[artKey] = sp;   // 缺图不缓存，资源导入完成后下一次即可取到
            return sp;
        }

        public static Sprite Get(string artKey)
        {
            if (string.IsNullOrEmpty(artKey)) return null;
            if (s_cache.TryGetValue(artKey, out var cached) && RuntimeSpriteFactory.IsUsable(cached)) return cached;

            Sprite sp = null;
            var reg = CharacterSpriteRegistry.Current;
            if (reg != null && reg.TryGet(artKey, out var e) && e.texture != null)
                sp = CropHead(e.texture, e.head != null ? e.head.rect : new Rect(0.3f, 0.7f, 0.4f, 0.3f), artKey);
            if (sp == null && ConceptArtRegistry.Current != null)
                sp = ConceptArtRegistry.Current.GetPortraitSprite(artKey);

            if (sp != null) s_cache[artKey] = sp;
            return sp;
        }

        static Sprite CropHead(Texture2D tex, Rect headUv, string key)
        {
            float w = tex.width, h = tex.height;
            // 以头部框中心为中心，取正方形（像素空间），夹在贴图范围内
            float cx = (headUv.x + headUv.width * 0.5f) * w;
            float cy = (headUv.y + headUv.height * 0.5f) * h;
            float side = Mathf.Max(headUv.width * w, headUv.height * h) * HeadPadding;
            side = Mathf.Min(side, Mathf.Min(w, h));
            float x0 = Mathf.Clamp(cx - side * 0.5f, 0f, w - side);
            float y0 = Mathf.Clamp(cy - side * 0.5f, 0f, h - side);
            if (side < 4f) return null;
            var sp = Sprite.Create(tex, new Rect(x0, y0, side, side), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sp.name = "Portrait_" + key;
            RuntimeSpriteFactory.Protect(sp);
            return sp;
        }
    }
}
