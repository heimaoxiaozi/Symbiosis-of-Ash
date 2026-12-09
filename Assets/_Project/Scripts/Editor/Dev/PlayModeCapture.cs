using System.IO;
using UnityEditor;
using UnityEngine;

namespace SOA.EditorTools
{
    /// <summary>开发用：SOA → Dev → Play And Capture。进入 Play，等待 3 秒后把 Game 视图（含 HUD）存成 PNG 到 项目/Screenshots/，然后退出 Play。</summary>
    public static class PlayModeCapture
    {
        const string Key = "SOA.PlayModeCapture.Pending";
        static double s_t0;
        static int s_step;

        [MenuItem("SOA/Dev/Play And Capture")]
        public static void Run()
        {
            SessionState.SetBool(Key, true);
            if (!EditorApplication.isPlaying) EditorApplication.isPlaying = true;
        }

        [MenuItem("SOA/Dev/Probe Character Sprites")]
        public static void Probe()
        {
            foreach (var f in Directory.GetFiles("Assets/_Project/Art/Sprites/Characters", "*.png"))
            {
                var p = f.Replace('\\', '/');
                var sb = new System.Text.StringBuilder();
                sb.Append("[Probe] ").Append(p).Append(" main=").Append(AssetDatabase.GetMainAssetTypeAtPath(p));
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(p)) sb.Append(" | ").Append(o == null ? "null" : o.GetType().Name + ":" + o.name);
                sb.Append(" tex=").Append(AssetDatabase.LoadAssetAtPath<Texture2D>(p) != null);
                var imp = AssetImporter.GetAtPath(p) as TextureImporter;
                if (imp != null) sb.Append(" type=").Append(imp.textureType).Append(" mode=").Append(imp.spriteImportMode);
                Debug.Log(sb.ToString());
            }
        }

        [InitializeOnLoadMethod]
        static void Hook()
        {
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
                { s_t0 = EditorApplication.timeSinceStartup; s_step = 0; EditorApplication.update += Tick; }
            };
        }

        static void Tick()
        {
            double t = EditorApplication.timeSinceStartup - s_t0;
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots");
            if (s_step == 0 && t > 3.0)
            {
                Directory.CreateDirectory(dir);
                string p = Path.Combine(dir, "play_capture.png");
                ScreenCapture.CaptureScreenshot(p, 2);
                Debug.Log("[PlayModeCapture] 截图 → " + p + "  Game 视图尺寸 " + Screen.width + "x" + Screen.height);
                s_step = 1;
            }
            else if (s_step == 1 && t > 5.0)
            {
                EditorApplication.update -= Tick;
                SessionState.SetBool(Key, false);
                EditorApplication.isPlaying = false;
            }
        }
    }
}
