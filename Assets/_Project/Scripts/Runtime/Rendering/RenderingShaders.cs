using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 运行时动态创建材质用到的 Shader 集合（Assets/_Project/Data/RenderingShaders.asset）。
    ///
    /// 为什么不直接 Shader.Find：没有被任何资源引用的 Shader 会在打包时被剔除，
    /// 真机上 Shader.Find 返回 null，物体显示成粉色。这个资源由场景里的 GameBootstrap 引用，
    /// 里面的 Shader 因此一定会进包。
    ///
    /// 内容由菜单 SOA → Setup Render Pipeline (URP) 按当前渲染管线自动填写；
    /// 运行时通过 ShaderLibrary 取用，缺失时才回退 Shader.Find（只在编辑器里可靠）。
    /// </summary>
    [CreateAssetMenu(menuName = "SOA/Rendering Shaders", fileName = "RenderingShaders")]
    public class RenderingShaders : ScriptableObject
    {
        [Tooltip("受光的立绘卡片（URP: Universal Render Pipeline/Lit；内置管线: Standard）")]
        public Shader lit;
        [Tooltip("不受光的纯色部件、地面标记（URP: Universal Render Pipeline/Unlit；内置管线: Unlit/Color）")]
        public Shader unlit;
        [Tooltip("飘字 / 粒子 / 电弧等带透明度的贴图：两种管线都用 Sprites/Default（URP/Unlit 默认不透明，会变白方块）")]
        public Shader sprite;
        [Tooltip("变体保留材质：与运行时立绘材质同一组关键字（Cutout + 自发光 + 关高光 / 反射），被本资源引用后打包不会剔除这些 Shader 变体")]
        public Material[] keepVariants;

        public static RenderingShaders Current { get; set; }
    }

    /// <summary>运行时取 Shader 的统一入口，代替散落各处的 Shader.Find。</summary>
    public static class ShaderLibrary
    {
        static bool s_warned;

        public static Shader Lit => Pick(RenderingShaders.Current != null ? RenderingShaders.Current.lit : null,
            "Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit", "Standard");

        public static Shader Unlit => Pick(RenderingShaders.Current != null ? RenderingShaders.Current.unlit : null,
            "Universal Render Pipeline/Unlit", "Unlit/Color", "Standard");

        public static Shader Sprite => Pick(RenderingShaders.Current != null ? RenderingShaders.Current.sprite : null,
            "Sprites/Default", "Universal Render Pipeline/Particles/Unlit");

        static Shader Pick(Shader assigned, params string[] fallbacks)
        {
            if (assigned != null) return assigned;
            if (!s_warned && !Application.isEditor)
            {
                s_warned = true;
                Debug.LogWarning("[SOA] RenderingShaders 未配置，回退 Shader.Find（打包后可能找不到 Shader 而显示粉色）。" +
                                 "请在编辑器执行 SOA → Setup Render Pipeline (URP)。");
            }
            foreach (var name in fallbacks)
            {
                var s = Shader.Find(name);
                if (s != null) return s;
            }
            return null;
        }
    }
}
