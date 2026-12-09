using System.Collections.Generic;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 程序化暗黑哥特风贴图/Sprite 与 2.5D 法线贴图工厂。
    /// 用于在正式 Spine/切图资产导入前，为 uGUI 边框、圆盘摇杆、弱点准星及 2.5D 纸片人提供可直接响应 URP 光照的清晰视觉。
    /// </summary>
    public static class RuntimeSpriteFactory
    {
        static readonly Dictionary<string, Sprite> _spriteCache = new Dictionary<string, Sprite>();
        static readonly Dictionary<string, Texture2D> _normalCache = new Dictionary<string, Texture2D>();

        public static Sprite GetSolidSprite()
        {
            return GetOrCreate("solid", 4, 4, (x, y, w, h) => Color.white);
        }

        public static Sprite GetCircleSprite(int size = 128, float ringThickness = 0f)
        {
            string key = $"circle_{size}_{ringThickness:0.00}";
            return GetOrCreate(key, size, size, (x, y, w, h) =>
            {
                float nx = (x + 0.5f) / w * 2f - 1f;
                float ny = (y + 0.5f) / h * 2f - 1f;
                float d = Mathf.Sqrt(nx * nx + ny * ny);
                if (d > 1f) return Color.clear;
                float outerAlpha = Mathf.Clamp01((1f - d) * (size * 0.12f));
                if (ringThickness > 0f)
                {
                    float inner = 1f - ringThickness;
                    if (d < inner) return Color.clear;
                    float innerAlpha = Mathf.Clamp01((d - inner) * (size * 0.12f));
                    return new Color(1f, 1f, 1f, Mathf.Min(outerAlpha, innerAlpha));
                }
                return new Color(1f, 1f, 1f, outerAlpha);
            });
        }

        public static Sprite GetGothicReticleSprite(int size = 128)
        {
            return GetOrCreate("gothic_reticle", size, size, (x, y, w, h) =>
            {
                float nx = (x + 0.5f) / w * 2f - 1f;
                float ny = (y + 0.5f) / h * 2f - 1f;
                float d = Mathf.Sqrt(nx * nx + ny * ny);
                float a = 0f;

                // 外环与内环
                if (Mathf.Abs(d - 0.82f) < 0.055f) a = 1f;
                if (Mathf.Abs(d - 0.42f) < 0.045f) a = Mathf.Max(a, 0.9f);
                // 中心红点
                if (d < 0.1f) a = 1f;
                // 十字哥特尖刺
                if ((Mathf.Abs(nx) < 0.045f && Mathf.Abs(ny) > 0.25f && Mathf.Abs(ny) < 0.98f) ||
                    (Mathf.Abs(ny) < 0.045f && Mathf.Abs(nx) > 0.25f && Mathf.Abs(nx) < 0.98f))
                    a = Mathf.Max(a, 0.95f);
                // 对角菱形尖角
                float manhattan = Mathf.Abs(nx) + Mathf.Abs(ny);
                if (Mathf.Abs(manhattan - 1.15f) < 0.06f && d > 0.55f) a = Mathf.Max(a, 0.7f);

                return a > 0f ? new Color(1f, 1f, 1f, a) : Color.clear;
            });
        }

        /// <summary>
        /// 生成 2.5D 纸片人剪影贴图（带基础暗黑哥特轮廓与高亮边）以及配套切线空间法线贴图，
        /// 使其在 URP 3D 场景中能对冷月光与暖篝火产生明暗过渡与阴影。
        /// </summary>
        public static Texture2D CreateCharacterCutoutTexture(string id, Color bodyColor, Color accentColor, Color eyeColor, bool isQuadruped, bool isWinged, out Texture2D normalMap)
        {
            int w = 128;
            int h = 128;
            var albedo = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = $"Tex25D_{id}",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float[,] heightField = new float[w, h];
            var pixels = new Color[w * h];

            for (int y = 0; y < h; y++)
            {
                float ny = (y + 0.5f) / h; // 0 bottom .. 1 top
                for (int x = 0; x < w; x++)
                {
                    float nx = (x + 0.5f) / w * 2f - 1f; // -1..1
                    float mask = EvaluateSilhouette(nx, ny, isQuadruped, isWinged, out bool isEye, out bool isArmorTrim);
                    if (mask <= 0.01f)
                    {
                        pixels[y * w + x] = Color.clear;
                        heightField[x, y] = 0f;
                        continue;
                    }

                    // 简易凹凸高度场：中心鼓起，边缘压暗形成哥特粗描边
                    float edge = Mathf.Clamp01(mask * 3.5f);
                    float dome = Mathf.Clamp01(1f - Mathf.Abs(nx) * 1.1f) * Mathf.Sin(ny * Mathf.PI);
                    heightField[x, y] = Mathf.Clamp01(0.25f + dome * 0.75f);

                    Color c = Color.Lerp(bodyColor * 0.35f, bodyColor, edge);
                    if (isArmorTrim) c = Color.Lerp(c, accentColor, 0.75f);
                    if (isEye) c = eyeColor;
                    // 底部压暗接地
                    c *= Mathf.Lerp(0.65f, 1.05f, ny);
                    c.a = Mathf.Clamp01(mask * 8f);
                    pixels[y * w + x] = c;
                }
            }

            albedo.SetPixels(pixels);
            albedo.Apply();

            if (!_normalCache.TryGetValue(id, out normalMap) || normalMap == null)
            {
                normalMap = BuildNormalMap(id, heightField, w, h, 2.8f);
                _normalCache[id] = normalMap;
            }
            return albedo;
        }

        static float EvaluateSilhouette(float nx, float ny, bool isQuadruped, bool isWinged, out bool isEye, out bool isArmorTrim)
        {
            isEye = false;
            isArmorTrim = false;
            float ax = Mathf.Abs(nx);

            if (isQuadruped)
            {
                // 猎犬/重甲野兽轮廓（铁颚）：宽厚脊背 + 尖刺肩甲 + 四足 + 颅骨
                float torso = 1f - Mathf.Sqrt(Mathf.Pow(nx / 0.58f, 2f) + Mathf.Pow((ny - 0.52f) / 0.24f, 2f));
                float head = 1f - Mathf.Sqrt(Mathf.Pow((nx + 0.42f) / 0.26f, 2f) + Mathf.Pow((ny - 0.68f) / 0.20f, 2f));
                float legs = (ny < 0.42f && ny > 0.04f && (Mathf.Abs(ax - 0.32f) < 0.11f || Mathf.Abs(ax - 0.14f) < 0.08f)) ? 0.6f : 0f;
                float spikes = (ny > 0.72f && ny < 0.88f && ax < 0.4f && Mathf.Sin(nx * 24f) > 0.2f) ? 0.55f : 0f;
                float m = Mathf.Max(torso, Mathf.Max(head, Mathf.Max(legs, spikes)));
                if (m > 0f && ny > 0.62f && ny < 0.73f && nx < -0.35f && nx > -0.52f) isEye = true;
                if (m > 0f && (spikes > 0f || (ny > 0.54f && ny < 0.72f && ax < 0.35f))) isArmorTrim = true;
                return Mathf.Max(0f, m);
            }

            if (isWinged)
            {
                // 堕落炽天使轮廓（泣环）：修长长袍 + 六翼羽翼 + 荆棘光环
                float robe = (ny > 0.08f && ny < 0.72f && ax < Mathf.Lerp(0.30f, 0.14f, ny)) ? 0.7f : 0f;
                float hood = 1f - Mathf.Sqrt(Mathf.Pow(nx / 0.16f, 2f) + Mathf.Pow((ny - 0.76f) / 0.14f, 2f));
                float wingBand = (ny > 0.36f && ny < 0.88f && ax > 0.12f && ax < 0.94f && Mathf.Abs(ny - (0.52f + ax * 0.28f)) < 0.16f) ? 0.6f : 0f;
                float haloD = Mathf.Sqrt(nx * nx + Mathf.Pow(ny - 0.84f, 2f));
                float halo = Mathf.Abs(haloD - 0.19f) < 0.025f ? 0.8f : 0f;
                float m = Mathf.Max(robe, Mathf.Max(hood, Mathf.Max(wingBand, halo)));
                if (halo > 0f || wingBand > 0f) isArmorTrim = true;
                if (ny > 0.74f && ny < 0.79f && ax < 0.07f) isEye = true;
                return Mathf.Max(0f, m);
            }

            // 人形轮廓（主角阿什 / 敌人食腐魔 / 领主）
            float body = (ny > 0.34f && ny < 0.74f && ax < Mathf.Lerp(0.20f, 0.30f, (ny - 0.34f) / 0.4f)) ? 0.75f : 0f;
            float headCircle = 1f - Mathf.Sqrt(Mathf.Pow(nx / 0.16f, 2f) + Mathf.Pow((ny - 0.82f) / 0.13f, 2f));
            float leftLeg = (ny >= 0.04f && ny <= 0.38f && Mathf.Abs(nx + 0.12f) < 0.09f) ? 0.65f : 0f;
            float rightLeg = (ny >= 0.04f && ny <= 0.38f && Mathf.Abs(nx - 0.12f) < 0.09f) ? 0.65f : 0f;
            float arms = (ny > 0.42f && ny < 0.70f && ax >= 0.24f && ax <= 0.44f) ? 0.55f : 0f;
            float res = Mathf.Max(body, Mathf.Max(headCircle, Mathf.Max(leftLeg, Mathf.Max(rightLeg, arms))));
            if (ny > 0.81f && ny < 0.85f && Mathf.Abs(ax - 0.055f) < 0.028f) isEye = true;
            if (arms > 0f && nx < -0.24f) isArmorTrim = true; // 异变左臂高亮
            return Mathf.Max(0f, res);
        }

        static Texture2D BuildNormalMap(string id, float[,] hField, int w, int h, float strength)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
            {
                name = $"Nrm25D_{id}",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var cols = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                int ym = Mathf.Max(0, y - 1);
                int yp = Mathf.Min(h - 1, y + 1);
                for (int x = 0; x < w; x++)
                {
                    int xm = Mathf.Max(0, x - 1);
                    int xp = Mathf.Min(w - 1, x + 1);
                    float dx = (hField[xp, y] - hField[xm, y]) * strength;
                    float dy = (hField[x, yp] - hField[x, ym]) * strength;
                    var n = new Vector3(-dx, -dy, 1f).normalized;
                    cols[y * w + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }
            tex.SetPixels(cols);
            tex.Apply();
            return tex;
        }

        static Sprite GetOrCreate(string key, int w, int h, System.Func<int, int, int, int, Color> pixelFn)
        {
            if (_spriteCache.TryGetValue(key, out var cached) && cached != null) return cached;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "ProcSprite_" + key,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var cols = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    cols[y * w + x] = pixelFn(x, y, w, h);
            tex.SetPixels(cols);
            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            sp.name = "Sprite_" + key;
            _spriteCache[key] = sp;
            return sp;
        }
    }
}
