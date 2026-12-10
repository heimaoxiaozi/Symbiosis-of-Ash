using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 角色材质与地面贴花：
    /// - 立绘用受光、Alpha 剔除、双面渲染的材质，并开启自发光通道用于受击泛白；
    /// - 脚底投影和阵营底圈用运行时生成的径向渐变 Sprite（透明，两种渲染管线通用）。
    /// Shader 一律取自 ShaderLibrary（被场景引用，打包不会被剔除）。
    /// </summary>
    public static class ActorMaterialFactory
    {
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int MainTex = Shader.PropertyToID("_MainTex");
        public static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        public static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap");

        public static Material CreateCutout(Texture2D texture, string name, float cutoff = 0.45f)
        {
            var shader = ShaderLibrary.Lit;
            var m = new Material(shader) { name = name };
            if (m.HasProperty(BaseMap)) m.SetTexture(BaseMap, texture);
            if (m.HasProperty(MainTex)) m.SetTexture(MainTex, texture);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);

            // Alpha 剔除（URP Lit: _AlphaClip / _Cutoff；内置 Standard: _Mode=1 Cutout）
            if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 1f);
            if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", cutoff);
            m.EnableKeyword("_ALPHATEST_ON");
            if (shader != null && shader.name == "Standard")
            {
                m.SetFloat("_Mode", 1f);
                m.renderQueue = 2450;
            }
            else
            {
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }

            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f); // 双面
            // 2D 原画不要 3D 高光与环境反射：URP Lit 默认会叠加天空环境反射 + 镜面高光，
            // 在整张立绘上铺一层灰白“雾”（发浅发灰的根因之一），全部关掉
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0f);
            if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 0f);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (m.HasProperty("_GlossyReflections")) m.SetFloat("_GlossyReflections", 0f);
            m.EnableKeyword("_GLOSSYREFLECTIONS_OFF");

            // 自发光通道 = 立绘本身：BillboardSpriteView 用它做“原画还原底色”（artFidelity）+ 受击泛白脉冲
            if (m.HasProperty(EmissionColor))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor(EmissionColor, Color.black);
                // 自发光乘以立绘本身：受击是“把立绘提亮”，而不是整块刷成纯白，纹理与结构细节保留
                if (m.HasProperty(EmissionMap)) m.SetTexture(EmissionMap, texture);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            return m;
        }

        static Sprite s_shadow;
        static Sprite s_ring;

        /// <summary>柔和的黑色椭圆投影（中心不透明度约 55%，向外渐隐）。</summary>
        public static Sprite BlobShadow => RuntimeSpriteFactory.IsUsable(s_shadow) ? s_shadow : (s_shadow = Radial("BlobShadow", 0f, 1f, 0.55f, Color.black));

        /// <summary>阵营底圈（白色圆环，由 SpriteRenderer.color 着色）。</summary>
        public static Sprite FactionRing => RuntimeSpriteFactory.IsUsable(s_ring) ? s_ring : (s_ring = Radial("FactionRing", 0.62f, 0.92f, 1f, Color.white));

        /// <summary>径向渐变：inner~outer（0~1 半径）之间的环带最亮，向两侧平滑衰减。inner=0 时为实心圆。</summary>
        static Sprite Radial(string name, float inner, float outer, float peakAlpha, Color color)
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            };
            var px = new Color32[size * size];
            float mid = (inner + outer) * 0.5f;
            float half = Mathf.Max(0.0001f, (outer - inner) * 0.5f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a;
                if (inner <= 0f) a = 1f - RuntimeSpriteFactory.Smoothstep(0.2f, 1f, r);               // 实心：中心实、边缘柔
                else a = 1f - RuntimeSpriteFactory.Smoothstep(0f, 1f, Mathf.Abs(r - mid) / half);     // 环带
                if (r > 1f) a = 0f;
                var c = color; c.a = a * peakAlpha;
                px[y * size + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            RuntimeSpriteFactory.Protect(sp);
            return sp;
        }
    }
}
