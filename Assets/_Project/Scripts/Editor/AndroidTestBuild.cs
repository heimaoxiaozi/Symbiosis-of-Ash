using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SOA.EditorTools
{
    /// <summary>
    /// 一键出 Android 真机测试包：重建战斗沙盒场景 → 核对构建场景 / 竖屏 / 包名 → 输出到固定目录。
    /// 菜单：SOA → Build Android Test APK。输出 D:\Symbiosis of Ash APK\CombatSandbox_test.apk，
    /// 并在同目录写 build_report.txt（状态、大小、耗时、错误）。
    /// </summary>
    public static class AndroidTestBuild
    {
        const string OutputDir = @"D:\Symbiosis of Ash APK";
        const string ApkName = "CombatSandbox_test.apk";
        const string ScenePath = "Assets/_Project/Scenes/CombatSandbox.unity";
        const string FallbackAppId = "com.soa.symbiosisofash";

        [MenuItem("SOA/Build Android Test APK")]
        public static void BuildFromMenu() => Run(rebuildScene: true);

        /// <summary>命令行入口：Unity.exe -batchmode -quit -projectPath ... -executeMethod SOA.EditorTools.AndroidTestBuild.BuildBatch</summary>
        public static void BuildBatch()
        {
            bool ok = Run(rebuildScene: true);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        static bool Run(bool rebuildScene)
        {
            var log = new StringBuilder();
            log.AppendLine($"[SOA APK] {DateTime.Now:yyyy-MM-dd HH:mm:ss}  Unity {Application.unityVersion}");
            string apkPath = Path.Combine(OutputDir, ApkName);
            try
            {
                Directory.CreateDirectory(OutputDir);

                // Android Gradle / SDK 工具不支持含中文等非 ASCII 字符的工程路径：提前给出可操作的提示
                string projectDir = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                if (!IsAscii(projectDir))
                {
                    log.AppendLine("失败：工程路径含非 ASCII 字符（" + projectDir + "），Android 构建工具无法处理。");
                    log.AppendLine("解决：用纯英文路径打开同一个工程，例如在 cmd 运行  mklink /J D:\\SOA_Project \"" + projectDir + "\"  ，再在 Unity Hub 用 D:\\SOA_Project 打开后重试。");
                    return Finish(log, false);
                }

                if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                {
                    log.AppendLine("失败：本机 Unity 未安装 Android Build Support 模块（Unity Hub → 安装 → 添加模块 → Android Build Support，含 OpenJDK 与 SDK/NDK）。");
                    return Finish(log, false);
                }

                // 0) 运行时 Shader 集合 + 变体保留材质（否则真机上立绘 Shader 变体被剔除 → 粉色 / 黑块）
                var shaderSet = RenderPipelineSetup.CreateOrUpdateShaderSet(UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline != null);
                log.AppendLine($"Shader：lit={(shaderSet.lit != null ? shaderSet.lit.name : "null")} unlit={(shaderSet.unlit != null ? shaderSet.unlit.name : "null")} sprite={(shaderSet.sprite != null ? shaderSet.sprite.name : "null")}  变体保留材质 {shaderSet.keepVariants?.Length ?? 0}");

                // 1) 先按当前代码重建沙盒场景与 HUD 预制体（确保最新 HUD / 掩体 / 镜头参数已保存进场景）
                if (rebuildScene)
                {
                    SandboxSceneBuilder.Build();
                    log.AppendLine("场景：已执行 SOA → Build Combat Sandbox 并保存 " + ScenePath);
                }
                if (!File.Exists(ScenePath))
                {
                    log.AppendLine("失败：找不到场景 " + ScenePath);
                    return Finish(log, false);
                }

                // 2) 构建场景列表只放战斗沙盒
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
                log.AppendLine("Build Settings：场景 = " + ScenePath);

                // 3) 竖屏锁定（9:16，UI CanvasScaler 参考分辨率 1080×1920）
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
                PlayerSettings.allowedAutorotateToPortrait = true;
                PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
                PlayerSettings.allowedAutorotateToLandscapeLeft = false;
                PlayerSettings.allowedAutorotateToLandscapeRight = false;
                log.AppendLine("方向：Portrait 锁定（禁止横屏自动旋转）");

                // 4) 包名：未设置时给一个合法的测试包名
                var named = UnityEditor.Build.NamedBuildTarget.Android;
                string appId = PlayerSettings.GetApplicationIdentifier(named);
                if (string.IsNullOrEmpty(appId) || appId.StartsWith("com.DefaultCompany", StringComparison.Ordinal) || appId.StartsWith("com.Company", StringComparison.Ordinal))
                {
                    PlayerSettings.SetApplicationIdentifier(named, FallbackAppId);
                    appId = FallbackAppId;
                }
                log.AppendLine($"包名：{appId}  ScriptingBackend：{PlayerSettings.GetScriptingBackend(named)}  架构：{PlayerSettings.Android.targetArchitectures}");

                EditorUserBuildSettings.buildAppBundle = false;   // 出 .apk，不出 .aab
                AssetDatabase.SaveAssets();

                // 先输出到纯英文临时目录（Gradle 对非 ASCII 输出路径同样不稳），成功后再复制到指定的中文目录
                string tempDir = Path.Combine(Path.GetTempPath(), "SOA_ApkBuild");
                Directory.CreateDirectory(tempDir);
                string tempApk = Path.Combine(tempDir, ApkName);
                if (File.Exists(tempApk)) File.Delete(tempApk);
                var options = new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = tempApk,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = BuildOptions.None
                };
                var report = BuildPipeline.BuildPlayer(options);
                var sum = report.summary;
                log.AppendLine($"结果：{sum.result}  错误 {sum.totalErrors}  警告 {sum.totalWarnings}  耗时 {sum.totalTime:hh\\:mm\\:ss}");
                if (sum.result == BuildResult.Succeeded && File.Exists(tempApk))
                {
                    File.Copy(tempApk, apkPath, true);
                    long bytes = new FileInfo(apkPath).Length;
                    log.AppendLine($"APK：{apkPath}  大小 {bytes / 1048576.0:0.0} MB（{bytes} 字节）");
                    return Finish(log, true);
                }
                foreach (var step in report.steps)
                    foreach (var m in step.messages)
                        if (m.type == LogType.Error || m.type == LogType.Exception)
                            log.AppendLine("  错误：" + m.content);
                return Finish(log, false);
            }
            catch (Exception e)
            {
                log.AppendLine("异常：" + e);
                return Finish(log, false);
            }
        }

        static bool IsAscii(string s)
        {
            foreach (char c in s) if (c > 127) return false;
            return true;
        }

        static bool Finish(StringBuilder log, bool ok)
        {
            log.AppendLine(ok ? "状态：成功" : "状态：失败");
            string text = log.ToString();
            try
            {
                Directory.CreateDirectory(OutputDir);
                File.WriteAllText(Path.Combine(OutputDir, "build_report.txt"), text, new UTF8Encoding(true));
            }
            catch (Exception e) { Debug.LogWarning("[SOA APK] 写报告失败：" + e.Message); }
            if (ok) Debug.Log(text); else Debug.LogError(text);
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("SOA Android 测试包", text, "OK");
            return ok;
        }
    }
}
