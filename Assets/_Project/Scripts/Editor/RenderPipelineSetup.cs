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
                    int cfxr = ReimportCfxrShaders();
                    if (cfxr > 0) Debug.Log($"[SOA] 已按 URP 重新导入 {cfxr} 个 CFXR 特效 Shader（不重导会显示成紫红色）");
                    int fx = SetupPostProcessing();
                    Debug.Log($"[SOA] URP 后处理：已在 {fx} 个场景里放置全局 Volume（泛光 / 色调映射 / 调色 / 暗角 / 远景景深），并打开镜头后处理。");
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
            // 粒子 / 电弧 / 碎屑 / 氛围光点要“带透明度的贴图”：URP/Unlit 默认是不透明 → 一个个白方块。
            // Sprites/Default（旧版无光照，alpha 混合）在 URP 的通用渲染器里照常渲染，两种管线都用它
            set.sprite = Find("Sprites/Default", "Universal Render Pipeline/Particles/Unlit");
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

        // ======================= URP 后处理（全部走反射：没装 URP 时本脚本照样能编译） =======================

        const string ProfilePath = "Assets/_Project/Settings/URP/SOA_CombatPostFX.asset";
        const string CoreAsm = ", Unity.RenderPipelines.Core.Runtime";
        const string UrpAsm = ", Unity.RenderPipelines.Universal.Runtime";

        /// <summary>
        /// NIKKE 式画面：泛光（枪口火光 / 电光晕开）、Neutral 色调映射、轻微提对比与饱和、暗角、远景高斯景深（敌群之后的街景虚化）。
        /// 生成 VolumeProfile 资源 → 在已打开场景放一个全局 Volume → 主镜头打开 Post Processing。返回处理的场景数。
        /// </summary>
        static int SetupPostProcessing()
        {
            var profileType = Type.GetType("UnityEngine.Rendering.VolumeProfile" + CoreAsm);
            var volumeType = Type.GetType("UnityEngine.Rendering.Volume" + CoreAsm);
            if (profileType == null || volumeType == null) { Debug.LogWarning("[SOA] 找不到 Volume 类型，跳过后处理"); return 0; }

            Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath));
            var profile = AssetDatabase.LoadAssetAtPath(ProfilePath, profileType) as ScriptableObject;
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance(profileType);
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }

            // 光影微调（第二版）：
            //   · 泛光只吃 HDR 亮部（阈值 1.0）：余烬、焚化白热、枪口火光、电光会晕开；白色 UI 字、白发高光不再糊成一片
            //   · 暖色泛光 + 冷暗部暖亮部的分离色调：把立绘和背景统一进“黑日黄昏”的同一种光里，不再像贴上去的
            //   · 对比提高、饱和不再加；暗角带一点焦褐色；细颗粒胶片噪点让画面更脏更有质感
            Override(profile, "Bloom", new (string, object)[] { ("threshold", 1.0f), ("intensity", 1.1f), ("scatter", 0.7f), ("tint", new Color(1f, 0.86f, 0.72f, 1f)), ("highQualityFiltering", false) });
            Override(profile, "Tonemapping", new (string, object)[] { ("mode", "Neutral") });
            Override(profile, "ColorAdjustments", new (string, object)[] { ("postExposure", 0.05f), ("contrast", 18f), ("saturation", 4f), ("colorFilter", new Color(1f, 0.97f, 0.92f, 1f)) });
            Override(profile, "SplitToning", new (string, object)[] { ("shadows", new Color(0.42f, 0.45f, 0.58f, 1f)), ("highlights", new Color(1f, 0.78f, 0.55f, 1f)), ("balance", -15f) });
            Override(profile, "Vignette", new (string, object)[] { ("intensity", 0.34f), ("smoothness", 0.45f), ("color", new Color(0.12f, 0.04f, 0.03f, 1f)) });
            Override(profile, "FilmGrain", new (string, object)[] { ("type", "Thin1"), ("intensity", 0.18f), ("response", 0.8f) });
            // 敌群最远出生约 45m，底图在 90m：45m 之后开始虚化，人物 / 怪物保持清楚
            Override(profile, "DepthOfField", new (string, object)[] { ("mode", "Gaussian"), ("gaussianStart", 48f), ("gaussianEnd", 95f), ("gaussianMaxRadius", 1.2f), ("highQualitySampling", false) });
            EditorUtility.SetDirty(profile);
            // 泛光阈值 1.0 只对 HDR 颜色生效：确保 URP 资源开着 HDR（反射设置，没装 URP 时跳过）
            var rp = GraphicsSettings.defaultRenderPipeline;
            if (rp != null && rp.GetType().GetProperty("supportsHDR") != null)
            {
                Set(rp, "supportsHDR", true);
                EditorUtility.SetDirty(rp);
            }
            AssetDatabase.SaveAssets();

            int n = 0;
            var camDataType = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData" + UrpAsm);
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                Component volume = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    var v = root.GetComponentInChildren(volumeType, true);
                    if (v != null) { volume = v; break; }
                }
                if (volume == null)
                {
                    var go = new GameObject("PostFX Volume");
                    SceneManager.MoveGameObjectToScene(go, scene);
                    volume = go.AddComponent(volumeType);
                }
                Set(volume, "isGlobal", true);
                Set(volume, "sharedProfile", profile);

                foreach (var root in scene.GetRootGameObjects())
                    foreach (var cam in root.GetComponentsInChildren<Camera>(true))
                    {
                        if (camDataType == null) continue;
                        var data = cam.GetComponent(camDataType) ?? cam.gameObject.AddComponent(camDataType);
                        Set(data, "renderPostProcessing", true);
                    }
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                n++;
            }
            return n;
        }

        /// <summary>
        /// CFXR 特效包的 Shader 是 .cfxrshader，由它自己的导入器按“导入当时的渲染管线”生成内置或 URP 版本。
        /// 切换管线后不重新导入，特效就是紫红色（Shader 不支持当前管线）。
        /// </summary>
        internal static int ReimportCfxrShaders()
        {
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("CFXR", new[] { "Assets" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".cfxrshader", StringComparison.OrdinalIgnoreCase)) continue;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                n++;
            }
            return n;
        }

        /// <summary>在 Profile 里取得（没有就加）某个 URP 后处理组件，并按名字设置参数（自动打开 overrideState）。</summary>
        static void Override(ScriptableObject profile, string effect, (string field, object value)[] values)
        {
            var type = Type.GetType("UnityEngine.Rendering.Universal." + effect + UrpAsm);
            if (type == null) { Debug.LogWarning("[SOA] 找不到后处理组件 " + effect); return; }
            var pt = profile.GetType();
            object comp = null;
            var components = pt.GetField("components")?.GetValue(profile) as System.Collections.IList;
            if (components != null)
                foreach (var c in components) if (c != null && c.GetType() == type) { comp = c; break; }
            if (comp == null)
            {
                var add = pt.GetMethod("Add", new[] { typeof(Type), typeof(bool) });
                comp = add?.Invoke(profile, new object[] { type, false });
                if (comp is UnityEngine.Object o) { o.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy; AssetDatabase.AddObjectToAsset(o, profile); }
            }
            if (comp == null) return;
            Set(comp, "active", true);
            foreach (var (field, value) in values)
            {
                var f = type.GetField(field);
                var param = f?.GetValue(comp);
                if (param == null) { Debug.LogWarning($"[SOA] {effect}.{field} 不存在"); continue; }
                var valueProp = param.GetType().GetProperty("value");
                object v = value;
                if (valueProp != null && valueProp.PropertyType.IsEnum && value is string name) v = Enum.Parse(valueProp.PropertyType, name);
                valueProp?.SetValue(param, v);
                param.GetType().GetProperty("overrideState")?.SetValue(param, true);
            }
            if (comp is UnityEngine.Object uo) EditorUtility.SetDirty(uo);
        }

        static void Set(object target, string member, object value)
        {
            var t = target.GetType();
            var p = t.GetProperty(member);
            if (p != null && p.CanWrite) { p.SetValue(target, value); return; }
            var f = t.GetField(member);
            f?.SetValue(target, value);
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
