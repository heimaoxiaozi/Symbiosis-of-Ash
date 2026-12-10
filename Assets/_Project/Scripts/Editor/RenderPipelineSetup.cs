using System;
using System.IO;
using SOA.Runtime;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SOA.EditorTools
{
    /// <summary>
    /// 菜单 SOA → Setup Render Pipeline (URP)：
    ///   1) 检查 URP 包是否安装（通过反射查类型，所以没装 URP 时本脚本也能编译）；
    ///   2) 找到工程里的 URP Asset，指定给 Graphics 和所有 Quality 等级；
    ///   3) 按当前管线填写 Assets/_Project/Data/RenderingShaders.asset（Lit / Unlit / Sprite）；
    ///   4) 把它挂到已打开场景的 GameBootstrap 上并保存场景。
    /// 没装 URP 时只做 3、4（填内置管线的 Shader），同样能解决“打包后 Shader 被剔除变粉”的问题。
    ///
    /// 另外在打包时（IProcessSceneWithReport）兜底：场景里 GameBootstrap 没挂 RenderingShaders 就自动挂上。
    /// </summary>
    public class RenderPipelineSetup : IProcessSceneWithReport
    {
        const string UrpAssetTypeName =
            "UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime";
        const string UrpFolder = "Assets/_Project/Settings/URP";

        public int callbackOrder => 0;

        [MenuItem("SOA/Setup Render Pipeline (URP)")]
        public static void Setup()
        {
            var urpType = Type.GetType(UrpAssetTypeName);
            RenderPipelineAsset urpAsset = null;

            if (urpType == null)
            {
                EditorUtility.DisplayDialog("SOA 渲染管线",
                    "工程还没有安装 URP。\n\n" +
                    "请在 Window → Package Manager → Unity Registry 中安装 Universal RP，" +
                    "编译完成后再执行一次本菜单。\n\n" +
                    "本次先按内置管线填写 RenderingShaders，打包后不会再因 Shader 被剔除而显示粉色。", "知道了");
            }
            else
            {
                urpAsset = FindUrpAsset(urpType);
                if (urpAsset == null)
                {
                    Directory.CreateDirectory(UrpFolder);
                    AssetDatabase.Refresh();
                    EditorUtility.DisplayDialog("SOA 渲染管线",
                        "URP 已安装，但工程里还没有 URP Asset。\n\n" +
                        "请在 Project 窗口进入 " + UrpFolder + "，右键 → Create → Rendering → " +
                        "URP Asset (with Universal Renderer)，然后再执行一次本菜单。\n\n" +
                        "建议在生成的 Renderer 上把 Rendering Path 设为 Forward+（篝火、鬼火等多点光源）。", "知道了");
                }
                else
                {
                    AssignPipeline(urpAsset);
                }
            }

            var shaders = CreateOrUpdateShaderSet(GraphicsSettings.defaultRenderPipeline != null);
            int wired = WireIntoOpenScenes(shaders);
            Debug.Log($"[SOA] 渲染设置完成：管线 = {(GraphicsSettings.defaultRenderPipeline != null ? GraphicsSettings.defaultRenderPipeline.name : "内置管线")}；" +
                      $"RenderingShaders → lit={Name(shaders.lit)} unlit={Name(shaders.unlit)} sprite={Name(shaders.sprite)}；" +
                      $"已挂到 {wired} 个 GameBootstrap。" +
                      (urpAsset != null ? " 内置材质请用 Window → Rendering → Render Pipeline Converter 转换，或重新执行 SOA → Build Combat Sandbox。" : ""));
        }

        static RenderPipelineAsset FindUrpAsset(Type urpType)
        {
            if (GraphicsSettings.defaultRenderPipeline != null && urpType.IsInstanceOfType(GraphicsSettings.defaultRenderPipeline))
                return GraphicsSettings.defaultRenderPipeline;
            foreach (var guid in AssetDatabase.FindAssets("t:" + urpType.Name))
            {
                var a = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (a != null) return a;
            }
            return null;
        }

        static void AssignPipeline(RenderPipelineAsset asset)
        {
            GraphicsSettings.defaultRenderPipeline = asset;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(current, false);
            AssetDatabase.SaveAssets();
        }

        internal static RenderingShaders CreateOrUpdateShaderSet(bool urp)
        {
            var path = GameBootstrap.RenderingShadersPath;
            var set = AssetDatabase.LoadAssetAtPath<RenderingShaders>(path);
            if (set == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                set = ScriptableObject.CreateInstance<RenderingShaders>();
                AssetDatabase.CreateAsset(set, path);
            }
            set.lit = urp ? Find("Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit") : Find("Standard");
            set.unlit = urp ? Find("Universal Render Pipeline/Unlit") : Find("Unlit/Color", "Standard");
            set.sprite = urp ? Find("Universal Render Pipeline/Unlit", "Sprites/Default") : Find("Sprites/Default");
            set.keepVariants = new[] { CreateVariantKeeper(set) };
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            return set;
        }

        const string VariantKeeperPath = "Assets/_Project/Data/ActorCutout_VariantKeeper.mat";

        /// <summary>
        /// 立绘材质是运行时 new 出来的（ActorMaterialFactory.CreateCutout），打包时没有任何材质资源用到
        /// “Cutout + _EMISSION + 关高光 / 反射”这组关键字，对应 Shader 变体会被剔除，真机上立绘会黑块 / 不剔除透明 / 没有原画亮度。
        /// 这里按同一工厂生成一份材质资源并由 RenderingShaders 引用，保证这组变体进包。
        /// </summary>
        static Material CreateVariantKeeper(RenderingShaders set)
        {
            var prev = RenderingShaders.Current;
            RenderingShaders.Current = set;   // 让工厂用与真机相同的 Shader
            var tmp = ActorMaterialFactory.CreateCutout(null, "ActorCutout_VariantKeeper");
            RenderingShaders.Current = prev;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(VariantKeeperPath);
            if (mat == null)
            {
                AssetDatabase.CreateAsset(tmp, VariantKeeperPath);
                mat = tmp;
            }
            else
            {
                mat.shader = tmp.shader;
                mat.CopyPropertiesFromMaterial(tmp);
                mat.shaderKeywords = tmp.shaderKeywords;
                mat.renderQueue = tmp.renderQueue;
                mat.globalIlluminationFlags = tmp.globalIlluminationFlags;
                UnityEngine.Object.DestroyImmediate(tmp);
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        static int WireIntoOpenScenes(RenderingShaders set)
        {
            int n = 0;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                bool changed = false;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var boot in root.GetComponentsInChildren<GameBootstrap>(true))
                        if (Assign(boot, set)) { changed = true; n++; }
                if (changed)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
            }
            return n;
        }

        static bool Assign(GameBootstrap boot, RenderingShaders set)
        {
            var so = new SerializedObject(boot);
            var prop = so.FindProperty("renderingShaders");
            if (prop == null || prop.objectReferenceValue == set) return false;
            prop.objectReferenceValue = set;
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        // 打包兜底：场景里的 GameBootstrap 没挂 RenderingShaders 时自动挂上（只改打进包的场景副本）。
        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null) return; // 进入 Play 模式时不处理
            var set = AssetDatabase.LoadAssetAtPath<RenderingShaders>(GameBootstrap.RenderingShadersPath);
            foreach (var root in scene.GetRootGameObjects())
                foreach (var boot in root.GetComponentsInChildren<GameBootstrap>(true))
                {
                    var prop = new SerializedObject(boot).FindProperty("renderingShaders");
                    if (prop == null || prop.objectReferenceValue != null) continue;
                    if (set == null)
                    {
                        Debug.LogWarning("[SOA] 缺少 " + GameBootstrap.RenderingShadersPath +
                                         "，运行时 Shader 可能被剔除。请先执行 SOA → Setup Render Pipeline (URP)。");
                        return;
                    }
                    Assign(boot, set);
                }
        }

        static Shader Find(params string[] names)
        {
            foreach (var n in names)
            {
                var s = Shader.Find(n);
                if (s != null) return s;
            }
            return null;
        }

        static string Name(Shader s) => s != null ? s.name : "(无)";
    }
}
