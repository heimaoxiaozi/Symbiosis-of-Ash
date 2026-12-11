using UnityEditor;

namespace SOA.EditorTools
{
    /// <summary>
    /// 立绘注册表自动重建：改了 art.json（部位绑定 / 胸部 / 披风 / 姿态图）或注册表结构升级后，
    /// 不再需要手动点 SOA → Rebuild Concept Art Registry —— 漏点就会出现“配了但游戏里不动”。
    /// </summary>
    [InitializeOnLoad]
    public class ArtConfigAutoRebuild : AssetPostprocessor
    {
        const string ArtJson = "Assets/StreamingAssets/Config/art.json";
        // 注册表 Entry 结构有新增字段（如 hasChest / hasCape）时 +1，编译后自动重建一次
        const int SchemaVersion = 3;
        const string PrefKey = "SOA.CharacterSpriteRegistry.Schema";

        static ArtConfigAutoRebuild()
        {
            if (EditorPrefs.GetInt(PrefKey, 0) >= SchemaVersion) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                ConceptArtRegistryBuilder.BuildOrUpdate();
                EditorPrefs.SetInt(PrefKey, SchemaVersion);
            };
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (var p in imported)
            {
                if (p != ArtJson) continue;
                EditorApplication.delayCall += () => ConceptArtRegistryBuilder.BuildOrUpdate();
                return;
            }
        }
    }
}
