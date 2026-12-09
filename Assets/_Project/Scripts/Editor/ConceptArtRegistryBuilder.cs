using System;
using System.IO;
using SOA.Runtime;
using UnityEditor;
using UnityEngine;

namespace SOA.EditorTools
{
    /// <summary>
    /// 编辑器工具：读取 StreamingAssets/Config/art.json（“图片资产 ↔ 配置 id”的唯一来源），
    /// 生成 / 更新 Assets/_Project/Data/ConceptArtRegistry.asset，供 2.5D Billboard 与 HUD / 安全屋头像框使用。
    ///
    /// 改映射、改裁切、加新图：只改 art.json，再点菜单 SOA → Rebuild Concept Art Registry。
    /// 不要在这里手写 key（以前手写映射导致图和配置 id 对不上）。
    /// art.json 的交叉校验（key 是否存在、裁切是否合法、文件是否存在）由 CoreTests 负责。
    /// </summary>
    public static class ConceptArtRegistryBuilder
    {
        public const string RegistryAssetPath = "Assets/_Project/Data/ConceptArtRegistry.asset";
        public const string ConceptRoot = "Assets/_Project/Art/Concept";
        static string ArtJsonPath => Path.Combine(Application.streamingAssetsPath, "Config", "art.json");

        // JsonUtility 镜像结构（Editor 不依赖 Newtonsoft；kind 以字符串读取，仅用于日志）
        [Serializable] class ArtFile { public ArtJson[] art; }
        [Serializable] class ArtJson
        {
            public string key;
            public string kind;
            public string concept;
            public float[] billboardCrop;
            public float[] portraitCrop;
        }

        [MenuItem("SOA/Rebuild Concept Art Registry")]
        public static ConceptArtRegistry BuildOrUpdate()
        {
            if (!File.Exists(ArtJsonPath))
            {
                Debug.LogError("[SOA] 找不到 " + ArtJsonPath);
                return null;
            }
            var file = JsonUtility.FromJson<ArtFile>(File.ReadAllText(ArtJsonPath));
            if (file?.art == null || file.art.Length == 0)
            {
                Debug.LogError("[SOA] art.json 没有任何条目");
                return null;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(RegistryAssetPath));
            var registry = AssetDatabase.LoadAssetAtPath<ConceptArtRegistry>(RegistryAssetPath);
            if (registry == null)
            {
                registry = ScriptableObject.CreateInstance<ConceptArtRegistry>();
                AssetDatabase.CreateAsset(registry, RegistryAssetPath);
            }

            registry.Entries.Clear();
            int missing = 0;
            foreach (var a in file.art)
            {
                string fullPath = ConceptRoot + "/" + a.concept;
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(fullPath);
                if (tex == null)
                {
                    missing++;
                    Debug.LogWarning($"[SOA] art.json 条目 {a.key}（{a.kind}）找不到贴图：{fullPath}");
                }
                registry.Entries.Add(new ConceptArtRegistry.Entry
                {
                    key = a.key,
                    texture = tex,
                    billboardCrop = ToRect(a.billboardCrop, new Rect(0f, 0f, 1f, 1f)),
                    portraitCrop = ToRect(a.portraitCrop, new Rect(0.15f, 0.45f, 0.7f, 0.5f)),
                });
            }

            registry.InvalidateCache();
            EditorUtility.SetDirty(registry);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SOA] 概念图注册表已按 art.json 更新：{registry.Entries.Count} 条映射（缺图 {missing}）→ {RegistryAssetPath}");
            CharacterSpriteRegistryBuilder.BuildOrUpdate(); // 同一份 art.json 里的立绘与部位绑定
            return registry;
        }

        static Rect ToRect(float[] r, Rect fallback) =>
            r != null && r.Length == 4 ? new Rect(r[0], r[1], r[2], r[3]) : fallback;
    }
}
