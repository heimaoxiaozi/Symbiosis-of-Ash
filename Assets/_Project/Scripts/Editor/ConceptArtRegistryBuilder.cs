using System.IO;
using SOA.Runtime;
using UnityEditor;
using UnityEngine;

namespace SOA.EditorTools
{
    /// <summary>
    /// 编辑器工具：自动扫描 Assets/_Project/Art/Concept/ 下的 29 张概念图并生成/更新
    /// Assets/_Project/Data/ConceptArtRegistry.asset，供 2.5D Billboard 与 HUD/安全屋头像框使用。
    /// </summary>
    public static class ConceptArtRegistryBuilder
    {
        public const string RegistryAssetPath = "Assets/_Project/Data/ConceptArtRegistry.asset";
        const string ConceptRoot = "Assets/_Project/Art/Concept";

        [MenuItem("SOA/Rebuild Concept Art Registry")]
        public static ConceptArtRegistry BuildOrUpdate()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RegistryAssetPath));
            var registry = AssetDatabase.LoadAssetAtPath<ConceptArtRegistry>(RegistryAssetPath);
            if (registry == null)
            {
                registry = ScriptableObject.CreateInstance<ConceptArtRegistry>();
                AssetDatabase.CreateAsset(registry, RegistryAssetPath);
            }

            registry.Entries.Clear();

            // 1. 主角与 5 只伙伴（Characters）
            Add(registry, "ash", "Characters/Char_Protagonist_Ash.jpeg",
                new Rect(0.08f, 0.04f, 0.84f, 0.92f), new Rect(0.26f, 0.56f, 0.48f, 0.36f));
            Add(registry, "ironjaw", "Characters/Char_Comp01_Ironjaw.jpeg",
                new Rect(0.05f, 0.08f, 0.90f, 0.84f), new Rect(0.12f, 0.42f, 0.48f, 0.44f));
            Add(registry, "weeping_halo", "Characters/Char_Comp02_WeepingHalo.jpeg",
                new Rect(0.06f, 0.06f, 0.88f, 0.88f), new Rect(0.28f, 0.56f, 0.44f, 0.36f));
            Add(registry, "abyssal_executioner", "Characters/Char_Comp03_WuchangSha.jpeg",
                new Rect(0.08f, 0.06f, 0.84f, 0.88f), new Rect(0.28f, 0.56f, 0.44f, 0.36f));
            Add(registry, "hellforge", "Characters/Char_Comp04_Hellforge.jpeg",
                new Rect(0.06f, 0.06f, 0.88f, 0.88f), new Rect(0.26f, 0.54f, 0.48f, 0.38f));
            Add(registry, "void_eclipse", "Characters/Char_Comp05_VoidEclipse.jpeg",
                new Rect(0.06f, 0.06f, 0.88f, 0.88f), new Rect(0.26f, 0.54f, 0.48f, 0.38f));

            // 2. 融合形态（Fusion）
            Add(registry, "fusion_ironjaw", "Characters/Fusion_Form01_Exoskeleton.jpeg",
                new Rect(0.08f, 0.04f, 0.84f, 0.92f), new Rect(0.26f, 0.56f, 0.48f, 0.36f));
            Add(registry, "fusion_weeping_halo", "Characters/Fusion_Form02_SeraphicVoid.jpeg",
                new Rect(0.06f, 0.04f, 0.88f, 0.92f), new Rect(0.26f, 0.56f, 0.48f, 0.36f));
            Add(registry, "fusion_abyssal_executioner", "Characters/Fusion_Form03_OverloadAbyss.jpeg",
                new Rect(0.06f, 0.04f, 0.88f, 0.92f), new Rect(0.26f, 0.56f, 0.48f, 0.36f));

            // 3. 五区首领（Bosses；一区与三区合图按左右半幅裁切）
            Add(registry, "boss_rust_tyrant", "Enemies_Bosses/Boss_Sector01_03_Butcher_Conductor.jpeg",
                new Rect(0.02f, 0.06f, 0.47f, 0.88f), new Rect(0.08f, 0.52f, 0.35f, 0.38f));
            Add(registry, "boss_spore_bishop", "Enemies_Bosses/Boss_Sector02_BlightedArchbishop.jpeg",
                new Rect(0.06f, 0.06f, 0.88f, 0.88f), new Rect(0.25f, 0.52f, 0.50f, 0.38f));
            Add(registry, "boss_subway_warden", "Enemies_Bosses/Boss_Sector01_03_Butcher_Conductor.jpeg",
                new Rect(0.51f, 0.06f, 0.47f, 0.88f), new Rect(0.57f, 0.52f, 0.35f, 0.38f));
            Add(registry, "boss_foundry_colossus", "Enemies_Bosses/Boss_Sector04_SlagReaper.jpeg",
                new Rect(0.06f, 0.06f, 0.88f, 0.88f), new Rect(0.25f, 0.52f, 0.50f, 0.38f));
            Add(registry, "boss_black_sun_herald", "Enemies_Bosses/Boss_Sector05_VoidHarbinger.jpeg",
                new Rect(0.06f, 0.06f, 0.88f, 0.88f), new Rect(0.25f, 0.52f, 0.50f, 0.38f));
            Add(registry, "boss_mother_hive", "Enemies_Bosses/Boss_Sector05_MotherHiveEmpress.jpeg",
                new Rect(0.06f, 0.06f, 0.88f, 0.88f), new Rect(0.25f, 0.52f, 0.50f, 0.38f));

            // 4. 五区普通与精锐敌怪（按图鉴 3x2 网格裁切单怪）
            Add(registry, "mob_rust_ghoul", "Enemies_Bosses/Enemy_Bestiary_Common_Sectors1_2.jpeg",
                new Rect(0.02f, 0.50f, 0.32f, 0.46f), new Rect(0.04f, 0.58f, 0.28f, 0.34f));
            Add(registry, "mob_rust_brute", "Enemies_Bosses/Enemy_Modular_ScavengerDemon_Parts.jpeg",
                new Rect(0.04f, 0.14f, 0.46f, 0.74f), new Rect(0.10f, 0.46f, 0.34f, 0.38f));
            Add(registry, "mob_spore_wretch", "Enemies_Bosses/Enemy_Bestiary_Common_Sectors1_2.jpeg",
                new Rect(0.34f, 0.50f, 0.32f, 0.46f), new Rect(0.36f, 0.58f, 0.28f, 0.34f));
            Add(registry, "mob_spore_zealot", "Enemies_Bosses/Enemy_Bestiary_Common_Sectors1_2.jpeg",
                new Rect(0.66f, 0.50f, 0.32f, 0.46f), new Rect(0.68f, 0.58f, 0.28f, 0.34f));
            Add(registry, "mob_subway_shade", "Enemies_Bosses/Enemy_Bestiary_Common_Sectors1_2.jpeg",
                new Rect(0.02f, 0.04f, 0.32f, 0.45f), new Rect(0.04f, 0.12f, 0.28f, 0.34f));
            Add(registry, "mob_subway_reaver", "Enemies_Bosses/Enemy_Bestiary_Elite_Sectors3_5.jpeg",
                new Rect(0.02f, 0.50f, 0.32f, 0.46f), new Rect(0.04f, 0.58f, 0.28f, 0.34f));
            Add(registry, "mob_foundry_drone", "Enemies_Bosses/Enemy_Bestiary_Common_Sectors1_2.jpeg",
                new Rect(0.34f, 0.04f, 0.32f, 0.45f), new Rect(0.36f, 0.12f, 0.28f, 0.34f));
            Add(registry, "mob_foundry_golem", "Enemies_Bosses/Enemy_Bestiary_Elite_Sectors3_5.jpeg",
                new Rect(0.34f, 0.50f, 0.32f, 0.46f), new Rect(0.36f, 0.58f, 0.28f, 0.34f));
            Add(registry, "mob_spire_acolyte", "Enemies_Bosses/Enemy_Bestiary_Common_Sectors1_2.jpeg",
                new Rect(0.66f, 0.04f, 0.32f, 0.45f), new Rect(0.68f, 0.12f, 0.28f, 0.34f));
            Add(registry, "mob_spire_herald", "Enemies_Bosses/Enemy_Bestiary_Elite_Sectors3_5.jpeg",
                new Rect(0.66f, 0.50f, 0.32f, 0.46f), new Rect(0.68f, 0.58f, 0.28f, 0.34f));

            // 5. 五大生态区与安全屋环境图（供 MAP / BAG 预览）
            Add(registry, "zone1_rust_overpass", "Environments/Env_Sector01_RuinedStreet.jpeg",
                new Rect(0f, 0f, 1f, 1f), new Rect(0f, 0.2f, 1f, 0.6f));
            Add(registry, "zone2_spore_cathedral", "Environments/Env_Sector02_BlightedCathedral.jpeg",
                new Rect(0f, 0f, 1f, 1f), new Rect(0f, 0.2f, 1f, 0.6f));
            Add(registry, "zone3_subway_underworld", "Environments/Env_Sector03_SubwayAbyss.jpeg",
                new Rect(0f, 0f, 1f, 1f), new Rect(0f, 0.2f, 1f, 0.6f));
            Add(registry, "zone4_acid_foundry", "Environments/Env_Sector04_HeavyFoundry.jpeg",
                new Rect(0f, 0f, 1f, 1f), new Rect(0f, 0.2f, 1f, 0.6f));
            Add(registry, "zone5_black_sun_spire", "Environments/Env_Sector05_MotherHive.jpeg",
                new Rect(0f, 0f, 1f, 1f), new Rect(0f, 0.2f, 1f, 0.6f));
            Add(registry, "camp_gas_station", "Environments/Env_Safestation_Campfire.jpeg",
                new Rect(0f, 0f, 1f, 1f), new Rect(0f, 0.2f, 1f, 0.6f));

            registry.InvalidateCache();
            EditorUtility.SetDirty(registry);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SOA] 概念图注册表已更新：{registry.Entries.Count} 条映射 → {RegistryAssetPath}");
            return registry;
        }

        static void Add(ConceptArtRegistry reg, string key, string relativePath, Rect billboardCrop, Rect portraitCrop)
        {
            string fullPath = ConceptRoot + "/" + relativePath;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(fullPath);
            reg.Entries.Add(new ConceptArtRegistry.Entry
            {
                key = key,
                texture = tex,
                billboardCrop = billboardCrop,
                portraitCrop = portraitCrop
            });
        }
    }
}
