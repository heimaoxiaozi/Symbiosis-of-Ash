using System.Collections.Generic;
using SOA.Runtime;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SOA.EditorTools
{
    /// <summary>
    /// 正式发布包剔除概念图；Development Build 保留，方便测试时看到占位立绘和头像。
    ///
    /// 1) 打包处理场景时（IProcessSceneWithReport），若不是 Development Build，就把场景里
    ///    GameBootstrap.conceptArtRegistry 置空。只改打进包的场景副本，不改磁盘上的场景文件。
    ///    运行时 ConceptArtRegistry.Current 为空，Billboard / HUD 自动回退到程序化剪影占位。
    /// 2) 打包完成后（IPostprocessBuildWithReport）检查包内资源：正式包里出现 Art/Concept/ 下的
    ///    任何文件都判定打包失败，防止以后有人在别处引用了概念图而不自知。
    ///
    /// 需要在正式包里保留概念图时（例如对外演示版），在 Player Settings → Scripting Define Symbols
    /// 加 SOA_KEEP_CONCEPT_ART。
    /// </summary>
    public class StripConceptArtOnRelease : IProcessSceneWithReport, IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        static bool ShouldStrip(BuildReport report)
        {
#if SOA_KEEP_CONCEPT_ART
            return false;
#else
            if (report == null) return false; // 进入 Play 模式时 report 为空：编辑器里不剔除
            return (report.summary.options & BuildOptions.Development) == 0;
#endif
        }

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (!ShouldStrip(report)) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var boot in root.GetComponentsInChildren<GameBootstrap>(true))
                {
                    var so = new SerializedObject(boot);
                    var prop = so.FindProperty("conceptArtRegistry");
                    if (prop == null || prop.objectReferenceValue == null) continue;
                    prop.objectReferenceValue = null;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    Debug.Log($"[SOA] 正式包：已从场景 {scene.name} 的 GameBootstrap 移除 ConceptArtRegistry 引用");
                }
            }
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (!ShouldStrip(report)) return;
            var leaked = new List<string>();
            // 注：packedAssets 在部分构建方式下（如 Addressables / Scriptable Build Pipeline）可能为空。
            foreach (var pack in report.packedAssets)
                foreach (var info in pack.contents)
                    if (info.sourceAssetPath != null && info.sourceAssetPath.StartsWith(ConceptArtImportPolicy.ConceptRoot)
                        && !leaked.Contains(info.sourceAssetPath))
                        leaked.Add(info.sourceAssetPath);

            if (leaked.Count > 0)
                throw new BuildFailedException(
                    "[SOA] 正式包里混入了概念图（只应在 Development Build 中出现）：\n" + string.Join("\n", leaked) +
                    "\n请检查是谁引用了 Art/Concept 下的贴图；确需保留请加 SOA_KEEP_CONCEPT_ART。");
        }
    }
}
