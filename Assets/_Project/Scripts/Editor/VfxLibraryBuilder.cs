using System.Collections.Generic;
using System.IO;
using SOA.Runtime;
using UnityEditor;
using UnityEngine;

namespace SOA.EditorTools
{
    /// <summary>
    /// 菜单 SOA → Rebuild VFX Library：按名字在已导入的素材包里找预制体，写进 Assets/_Project/Data/VfxLibrary.asset，
    /// 并挂到当前场景的 GameBootstrap。素材包没导入时对应键留空，运行时自动回退程序化特效。
    /// </summary>
    public static class VfxLibraryBuilder
    {
        public const string AssetPath = "Assets/_Project/Data/VfxLibrary.asset";

        // 用途 → (候选预制体名, 世界缩放, 最短间隔)。名字来自 Cartoon FX Remaster Free。
        static readonly (VfxKey key, string[] names, float scale, float interval, Color tint)[] Map =
        {
            // 尺寸按实机录屏收过一轮：原来的黄圈 / 紫色烟环 / 首领爆炸云都太大，盖住半个屏幕
            (VfxKey.RifleHit,     new[] { "CFXR3 Hit Light B (Air)", "CFXR Hit D 3D (Yellow)" }, 0.35f, 0.06f, Color.white),
            (VfxKey.RifleCrit,    new[] { "CFXR Hit A (Red)" },                                  0.7f, 0.15f, Color.white),
            (VfxKey.ChakramHit,   new[] { "CFXR3 Hit Electric C (Air)", "CFXR Electrified 3" },  0.8f, 0.1f, new Color(0.78f, 0.45f, 1f, 1f)),
            (VfxKey.HammerSwing,  new[] { "CFXR3 Hit Fire B (Air)" },                            0.9f, 0.1f, Color.white),
            (VfxKey.HammerImpact, new[] { "CFXR3 Fire Explosion B", "CFXR3 Hit Fire B (Air)" },  1.0f, 0.1f, Color.white),   // 战锤命中：火焰爆炸
            (VfxKey.BurstAsh,     new[] { "CFXR3 Hit Fire B (Air)" },                            0.6f, 0.05f, Color.white),
            (VfxKey.BurstIronjaw, new[] { "CFXR3 Hit Fire B (Air)" },                            0.8f, 0.05f, Color.white),
            (VfxKey.BurstHalo,    new[] { "CFXR3 Hit Electric C (Air)" },                        0.7f, 0.05f, new Color(0.78f, 0.45f, 1f, 1f)),
            (VfxKey.BossSlam,     new[] { "CFXR2 Ground Hit", "CFXR Explosion 1" },              1.4f, 0.2f, Color.white),
            (VfxKey.MonsterDeath, new[] { "CFXR Magic Poof", "CFXR3 Hit Misc F Smoke" },         0.6f, 0.05f, Color.white),
            // 血腥向（用户要求“血腥点”）：小队被打中 / 首领爪击 / 怪物死亡
            (VfxKey.BloodSplash,  new[] { "CFXR2 Blood Shape Splash", "CFXR2 Blood (Directional)" }, 0.9f, 0.06f, Color.white),
            (VfxKey.BloodSpray,   new[] { "CFXR2 Blood (Directional)", "CFXR2 Blood Shape Splash" }, 1.0f, 0.06f, Color.white),
            (VfxKey.ClawRend,     new[] { "CFXR4 Sword Hit PLAIN (Cross)", "CFXR Hit A (Red)" },     1.1f, 0.1f, new Color(0.85f, 0.08f, 0.06f, 1f)),
            (VfxKey.CoverHit,     new[] { "CFXR3 Hit Misc F Smoke", "CFXR3 Hit Misc A" },        0.8f, 0.12f, Color.white),
        };

        /// <summary>
        /// 素材包里的旧版序列化资源（如 CFXR 的 Mesh .asset 是 Mesh v9，Unity 6.6 最低要求 v10）会每次导入都报黄色警告。
        /// 用 Unity 自带的 ForceReserializeAssets 按当前版本重新存一遍，警告即消失；只改素材包目录，不动项目自己的资源。
        /// </summary>
        [MenuItem("SOA/Upgrade Imported Asset Packs")]
        public static void UpgradeImportedPacks()
        {
            var paths = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("", new[] { "Assets/JMO Assets" }))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (!AssetDatabase.IsValidFolder(p)) paths.Add(p);
            }
            if (paths.Count == 0) { Debug.Log("[SOA] 没找到 Assets/JMO Assets，跳过"); return; }
            AssetDatabase.ForceReserializeAssets(paths, ForceReserializeAssetsOptions.ReserializeAssetsAndMetadata);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SOA] 已按当前 Unity 版本重新保存素材包 {paths.Count} 个文件（旧版序列化警告会消失）");
        }

        [MenuItem("SOA/Rebuild VFX Library")]
        public static void RebuildMenu()
        {
            var lib = Rebuild();
            int n = 0; foreach (var e in lib.entries) if (e.prefab != null) n++;
            Debug.Log($"[SOA] VFX 特效库已更新：{n}/{Map.Length} 个用途找到素材 → {AssetPath}（缺的会回退程序化特效）");
        }

        /// <summary>重建特效库资源并挂到场景里的 GameBootstrap（场景构建 / 出 APK 前会自动调用）。</summary>
        public static VfxLibrary Rebuild()
        {
            var prefabs = new Dictionary<string, GameObject>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith("Assets/_Project/")) continue;
                var name = Path.GetFileNameWithoutExtension(path);
                if (!prefabs.ContainsKey(name)) prefabs[name] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }

            var lib = AssetDatabase.LoadAssetAtPath<VfxLibrary>(AssetPath);
            if (lib == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(AssetPath));
                lib = ScriptableObject.CreateInstance<VfxLibrary>();
                AssetDatabase.CreateAsset(lib, AssetPath);
            }
            var list = new List<VfxLibrary.Entry>();
            foreach (var m in Map)
            {
                GameObject found = null;
                foreach (var n in m.names) if (prefabs.TryGetValue(n, out found) && found != null) break;
                list.Add(new VfxLibrary.Entry { key = m.key, prefab = found, scale = m.scale, minInterval = m.interval, tint = m.tint });
            }
            lib.entries = list.ToArray();
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();

            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.IsValid())
            foreach (var root in scene.GetRootGameObjects())
            foreach (var boot in root.GetComponentsInChildren<GameBootstrap>(true))
            {
                var so = new SerializedObject(boot);
                var prop = so.FindProperty("vfxLibrary");
                if (prop == null) continue;
                prop.objectReferenceValue = lib;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(boot);
            }
            return lib;
        }
    }
}
