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

        /// <summary>
        /// Sprite 能否正常显示：对象还在，且底层贴图没被卸载。
        /// 只判 sprite == null 不够——切场景 / 进 Play 时 UnloadUnusedAssets 可能把内存贴图销毁，
        /// Sprite 壳子还在但 texture 为空，Image 就画成纯色直角矩形（准星红方块、摇杆灰底方框）。
        /// </summary>
        /// <summary>
        /// GLSL 语义的 smoothstep(edge0, edge1, x)：x ≤ edge0 → 0，x ≥ edge1 → 1，中间 Hermite 平滑。
        /// 注意 Unity 的 Mathf.SmoothStep(from, to, t) 是“在 from 与 to 之间按 t 插值”，参数含义完全不同；
        /// 误用它会让圆形几乎全透明、刻度盘/准星变成实心方块（实机摇杆灰底方框、准星红方块的根因）。
        /// </summary>
        public static float Smoothstep(float edge0, float edge1, float x)
        {
            if (Mathf.Approximately(edge0, edge1)) return x < edge0 ? 0f : 1f;
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        public static bool IsUsable(Sprite s) => s != null && s.texture != null;

        /// <summary>程序化贴图不是资源，标记为不被 UnloadUnusedAssets 卸载。</summary>
        public static void Protect(Sprite s)
        {
            if (s == null) return;
            s.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            if (s.texture != null) s.texture.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        }

        public static Sprite GetSolidSprite()
        {
            return GetOrCreate("solid", 4, 4, (x, y, w, h) => Color.white);
        }

        public static Sprite GetCircleSprite(int size = 512, float ringThickness = 0f)
        {
            string key = $"circle_{size}_{ringThickness:0.00}";
            return GetOrCreate(key, size, size, (x, y, w, h) =>
            {
                float nx = (x + 0.5f) / w * 2f - 1f;
                float ny = (y + 0.5f) / h * 2f - 1f;
                float d = Mathf.Sqrt(nx * nx + ny * ny);
                float px = 2f / size;                 // 一个像素对应的归一化半径
                float aa = 1.5f * px;                  // ~1.5px 边缘抗锯齿，分辨率无关
                float outerAlpha = 1f - Smoothstep(1f - aa, 1f, d);
                if (outerAlpha <= 0f) return Color.clear;
                if (ringThickness > 0f)
                {
                    float inner = 1f - ringThickness;
                    float innerAlpha = Smoothstep(inner - aa, inner + aa, d);
                    return new Color(1f, 1f, 1f, Mathf.Min(outerAlpha, innerAlpha));
                }
                return new Color(1f, 1f, 1f, outerAlpha);
            });
        }

        public static Sprite GetGothicReticleSprite(int size = 512)
        {
            return GetOrCreate("gothic_reticle_" + size, size, size, (x, y, w, h) =>
            {
                float nx = (x + 0.5f) / w * 2f - 1f;
                float ny = (y + 0.5f) / h * 2f - 1f;
                float d = Mathf.Sqrt(nx * nx + ny * ny);
                float aa = 1.5f * (2f / size);
                float a = 0f;

                // 外环与内环（平滑环带）
                a = Mathf.Max(a, SmoothBand(d, 0.82f, 0.050f, aa));
                a = Mathf.Max(a, 0.9f * SmoothBand(d, 0.42f, 0.040f, aa));
                // 中心红点（柔边实心）
                a = Mathf.Max(a, 1f - Smoothstep(0.08f, 0.10f, d));
                // 十字哥特尖刺（细边抗锯齿）
                float barV = SmoothBand(nx, 0f, 0.040f, aa) * Window(Mathf.Abs(ny), 0.25f, 0.98f, aa);
                float barH = SmoothBand(ny, 0f, 0.040f, aa) * Window(Mathf.Abs(nx), 0.25f, 0.98f, aa);
                a = Mathf.Max(a, 0.95f * Mathf.Max(barV, barH));
                // 对角菱形尖角
                float manhattan = Mathf.Abs(nx) + Mathf.Abs(ny);
                if (d > 0.55f) a = Mathf.Max(a, 0.7f * SmoothBand(manhattan, 1.15f, 0.055f, aa));

                return a > 0f ? new Color(1f, 1f, 1f, a) : Color.clear;
            });
        }

        /// <summary>平滑环带：到 center 的距离在 halfWidth 内为 1，向外 feather 范围线性抗锯齿衰减到 0。</summary>
        static float SmoothBand(float value, float center, float halfWidth, float feather)
        {
            return 1f - Smoothstep(halfWidth, halfWidth + feather, Mathf.Abs(value - center));
        }

        /// <summary>区间窗（lo..hi 内为 1，两端 feather 抗锯齿）。</summary>
        static float Window(float value, float lo, float hi, float feather)
        {
            return Smoothstep(lo - feather, lo + feather, value) * (1f - Smoothstep(hi - feather, hi + feather, value));
        }

        /// <summary>
        /// 九宫格蚀日金属描边框：深炭黑半透明内底 + 斜面金属描边（上/左高光、下/右压暗、最外一圈暗线）。
        /// 配合 <see cref="UnityEngine.UI.Image.Type.Sliced"/> 使用，任意尺寸拉伸都保持描边锐利。
        /// </summary>
        public static Sprite GetEtchedFrameSprite(int size = 28, int border = 7)
        {
            string key = $"etchframe_{size}_{border}";
            if (_spriteCache.TryGetValue(key, out var cached) && IsUsable(cached)) return cached;

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ProcFrame_" + key,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var fill = new Color(0.055f, 0.05f, 0.065f, 0.82f);   // 深炭黑半透明
            var hi = new Color(0.70f, 0.66f, 0.52f, 1f);          // 暗金高光
            var sh = new Color(0.14f, 0.12f, 0.12f, 1f);          // 斜面压暗
            var rim = new Color(0.02f, 0.02f, 0.03f, 1f);         // 最外描边
            var cols = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int dl = x, dr = size - 1 - x, db = y, dt = size - 1 - y;
                    int d = Mathf.Min(Mathf.Min(dl, dr), Mathf.Min(db, dt));
                    Color col;
                    if (d == 0) col = rim;
                    else if (d < border)
                    {
                        bool nearTopLeft = Mathf.Min(dl, dt) <= Mathf.Min(dr, db); // 近上/左 → 高光
                        col = Color.Lerp(nearTopLeft ? hi : sh, fill, (d - 1) / (float)Mathf.Max(1, border - 1) * 0.6f);
                    }
                    else col = fill;
                    cols[y * size + x] = col;
                }
            tex.SetPixels(cols);
            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            sp.name = "Sprite_" + key;
            Protect(sp);
            _spriteCache[key] = sp;
            return sp;
        }

        /// <summary>
        /// 九宫格按钮底板：深炭黑半透明内底 + 四角 45° 切角 + 1px 暗金/金属细描边 + 内侧顶部微高光。
        /// 配合 <see cref="UnityEngine.UI.Image.Type.Sliced"/>，任意按钮尺寸都保持切角与描边锐利，消除纯色方框感。
        /// </summary>
        public static Sprite GetButtonFrameSprite(int size = 48, int border = 14, int chamfer = 10)
        {
            string key = $"btnframe_{size}_{border}_{chamfer}";
            if (_spriteCache.TryGetValue(key, out var cached) && IsUsable(cached)) return cached;

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ProcBtn_" + key,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var fill = new Color(0.065f, 0.06f, 0.072f, 0.82f);  // 深炭黑半透明底
            var edge = new Color(0.50f, 0.48f, 0.42f, 1f);       // 金属描边
            var edgeHi = new Color(0.74f, 0.66f, 0.50f, 1f);     // 上/左暗金高光
            var rim = new Color(0.02f, 0.02f, 0.03f, 1f);        // 最外暗线
            var cols = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int dl = x, dr = size - 1 - x, db = y, dt = size - 1 - y;
                    int edgeDist = Mathf.Min(Mathf.Min(dl, dr), Mathf.Min(db, dt));
                    int cmin = Mathf.Min(Mathf.Min(dl + db, dl + dt), Mathf.Min(dr + db, dr + dt)); // 到最近切角的曼哈顿距离
                    Color col;
                    if (cmin < chamfer) { cols[y * size + x] = Color.clear; continue; } // 切角外透明
                    if (edgeDist == 0 || cmin == chamfer) col = rim;                     // 直边 / 斜切最外描边
                    else if (edgeDist < 2 || cmin < chamfer + 2)
                    {
                        bool topLeft = Mathf.Min(dl, dt) <= Mathf.Min(dr, db);
                        col = topLeft ? edgeHi : edge;                                   // 1px 金属描边斜面
                    }
                    else
                    {
                        col = fill;
                        if (dt < border) col = Color.Lerp(col, edgeHi, (1f - (float)dt / border) * 0.12f); // 内侧顶部微高光
                    }
                    cols[y * size + x] = col;
                }
            tex.SetPixels(cols);
            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            sp.name = "Sprite_" + key;
            Protect(sp);
            _spriteCache[key] = sp;
            return sp;
        }

        /// <summary>竖向渐变条填充：顶部亮、底部压暗，叠加 Image.color 后得到带高光的质感血条/状态条。</summary>
        public static Sprite GetBarFillSprite()
        {
            return GetOrCreate("barfill", 4, 32, (x, y, w, h) =>
            {
                float ny = (y + 0.5f) / h;                    // 0 底 .. 1 顶
                float v = Mathf.Lerp(0.70f, 1f, ny);
                return new Color(v, v, v, 1f);
            });
        }

        /// <summary>摇杆刻度盘：外环 + 每 45° 一道刻度 + 内侧淡环，中心透明。边缘抗锯齿。</summary>
        public static Sprite GetJoystickDialSprite(int size = 512)
        {
            return GetOrCreate("joydial_" + size, size, size, (x, y, w, h) =>
            {
                float cx = w * 0.5f, cy = h * 0.5f, outer = w * 0.48f;
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy, r = Mathf.Sqrt(dx * dx + dy * dy) / outer; // 归一化到外环半径
                float aa = 1.5f * (2f / size);
                // 外环（平滑环带）
                float a = 0.9f * SmoothBand(r, 0.90f, 0.10f, aa);
                // 内侧淡环
                a = Mathf.Max(a, 0.22f * SmoothBand(r, 0.74f, 0.06f, aa));
                // 每 45° 一道刻度
                float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                float snap = Mathf.Abs(Mathf.DeltaAngle(ang, Mathf.Round(ang / 45f) * 45f));
                float tick = (1f - Smoothstep(3f, 5f, snap)) * Window(r, 0.60f, 1.0f, aa);
                a = Mathf.Max(a, 0.95f * tick);
                return a > 0f ? new Color(1f, 1f, 1f, a) : Color.clear;
            });
        }

        /// <summary>柔边径向光晕（就绪/脉动微光）。</summary>
        public static Sprite GetSoftGlowSprite(int size = 96)
        {
            return GetOrCreate("softglow_" + size, size, size, (x, y, w, h) =>
            {
                float nx = (x + 0.5f) / w * 2f - 1f, ny = (y + 0.5f) / h * 2f - 1f;
                float d = Mathf.Sqrt(nx * nx + ny * ny);
                float a = Mathf.Clamp01(1f - d);
                return new Color(1f, 1f, 1f, a * a);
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
            if (_spriteCache.TryGetValue(key, out var cached) && IsUsable(cached)) return cached;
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
            Protect(sp);
            _spriteCache[key] = sp;
            return sp;
        }
    }
}
