using System;
using System.IO;
using SOA.Core.Data;
using SOA.Runtime;
using UnityEditor;
using UnityEngine;

namespace SOA.EditorTools
{
    /// <summary>
    /// 按 StreamingAssets/Config/art.json 中带 sprite 字段的条目生成
    /// Assets/_Project/Data/CharacterSpriteRegistry.asset（立绘 + 分部位绑定）。
    /// 由 SOA → Rebuild Concept Art Registry、SOA → Art → Process Character Sprites、SOA → Build Combat Sandbox 自动调用。
    /// </summary>
    public static class CharacterSpriteRegistryBuilder
    {
        public const string SpritesRoot = "Assets/_Project/Art/Sprites";
        static string ArtJsonPath => Path.Combine(Application.streamingAssetsPath, "Config", "art.json");

        [Serializable] class ArtFile { public ArtJson[] art; }
        [Serializable] class ArtJson { public string key; public string sprite; public string weaponSprite; public string projectileSprite; public string coverSprite; public string attackSprite; public bool attackPoseFreeform; public string burstSprite; public string moveSideSprite; public string moveSideMirrorSprite; public string telegraphSprite; public string staggerSprite; public string standbySprite; public string hitVfxSprite; public RigJson rig; }
        [Serializable] class RigJson
        {
            public string locomotion;
            public int baseFacing = 1;
            public float worldHeight = 2f;
            public float hoverHeight;
            public float[] bodyPivot;
            public PartJson head, hand, footL, footR, hip, chest, cape, capeFront;
            public float[] muzzle;
            public float[] holdPoint;
            public float coverScale = 1f;   // 蹲伏整图相对待机图的显示倍率（蹲伏图里人物占画面比例偏小时放大）
        }
        [Serializable] class PartJson { public float[] rect; public float[] pivot; }

        static Texture2D LoadOptional(string key, string field, string rel)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            var path = SpritesRoot + "/" + rel;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null) Debug.LogWarning($"[SOA] {key}.{field} 找不到贴图：{path}（运行时用程序化回退）");
            return tex;
        }

        public static CharacterSpriteRegistry BuildOrUpdate()
        {
            if (!File.Exists(ArtJsonPath)) { Debug.LogError("[SOA] 找不到 " + ArtJsonPath); return null; }
            var file = JsonUtility.FromJson<ArtFile>(File.ReadAllText(ArtJsonPath));

            var path = GameBootstrap.CharacterSpriteRegistryPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var reg = AssetDatabase.LoadAssetAtPath<CharacterSpriteRegistry>(path);
            if (reg == null)
            {
                reg = ScriptableObject.CreateInstance<CharacterSpriteRegistry>();
                AssetDatabase.CreateAsset(reg, path);
            }
            reg.Entries.Clear();

            int missing = 0;
            foreach (var a in file?.art ?? Array.Empty<ArtJson>())
            {
                if (string.IsNullOrEmpty(a.sprite)) continue;
                var texPath = SpritesRoot + "/" + a.sprite;
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                if (tex == null) { missing++; Debug.LogWarning($"[SOA] 立绘 {a.key} 找不到贴图：{texPath}"); }

                var rig = a.rig;
                var loco = Locomotion.Biped;
                if (rig != null && !string.IsNullOrEmpty(rig.locomotion)) Enum.TryParse(rig.locomotion, out loco);
                var e = CharacterSpriteRegistry.DefaultRig(loco, rig != null ? rig.worldHeight : 2f);
                e.key = a.key;
                e.texture = tex;
                if (rig != null)
                {
                    e.baseFacing = rig.baseFacing >= 0 ? 1 : -1;
                    e.hoverHeight = rig.hoverHeight;
                    if (rig.bodyPivot != null && rig.bodyPivot.Length == 2) e.bodyPivot = new Vector2(rig.bodyPivot[0], rig.bodyPivot[1]);
                    e.head = Part(rig.head, e.head);
                    e.hand = Part(rig.hand, e.hand);
                    e.footL = Part(rig.footL, e.footL);
                    e.footR = Part(rig.footR, e.footR);
                    e.coverPoseScale = rig.coverScale > 0.01f ? rig.coverScale : 1f;
                    e.hasHip = rig.hip != null && rig.hip.rect != null && rig.hip.rect.Length == 4;
                    if (e.hasHip) e.hip = Part(rig.hip, e.hip);
                    e.hasChest = rig.chest != null && rig.chest.rect != null && rig.chest.rect.Length == 4;
                    if (e.hasChest) e.chest = Part(rig.chest, e.chest);
                    e.hasCape = rig.cape != null && rig.cape.rect != null && rig.cape.rect.Length == 4;
                    if (e.hasCape) e.cape = Part(rig.cape, e.cape);
                    e.hasCapeFront = rig.capeFront != null && rig.capeFront.rect != null && rig.capeFront.rect.Length == 4;
                    if (e.hasCapeFront) e.capeFront = Part(rig.capeFront, e.capeFront);
                    if (rig.muzzle != null && rig.muzzle.Length == 2) e.muzzle = new Vector2(rig.muzzle[0], rig.muzzle[1]);
                    if (rig.holdPoint != null && rig.holdPoint.Length == 2) e.holdPoint = new Vector2(rig.holdPoint[0], rig.holdPoint[1]);
                }
                // 可选拆件：独立武器 / 飞行物（缺失只警告，不阻断；运行时有程序化回退）
                e.weaponTexture = LoadOptional(a.key, "weaponSprite", a.weaponSprite);
                e.projectileTexture = LoadOptional(a.key, "projectileSprite", a.projectileSprite);
                e.coverTexture = LoadOptional(a.key, "coverSprite", a.coverSprite);
                e.attackTexture = LoadOptional(a.key, "attackSprite", a.attackSprite);
                e.burstTexture = LoadOptional(a.key, "burstSprite", a.burstSprite);
                e.moveSideTexture = LoadOptional(a.key, "moveSideSprite", a.moveSideSprite);
                e.moveSideMirrorTexture = LoadOptional(a.key, "moveSideMirrorSprite", a.moveSideMirrorSprite);
                e.telegraphTexture = LoadOptional(a.key, "telegraphSprite", a.telegraphSprite);
                e.staggerTexture = LoadOptional(a.key, "staggerSprite", a.staggerSprite);
                e.standbyTexture = LoadOptional(a.key, "standbySprite", a.standbySprite);
                e.attackPoseFreeform = a.attackPoseFreeform;
                e.hitVfxTexture = LoadOptional(a.key, "hitVfxSprite", a.hitVfxSprite);
                reg.Entries.Add(e);
            }

            reg.InvalidateCache();
            EditorUtility.SetDirty(reg);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SOA] 立绘注册表已按 art.json 更新：{reg.Entries.Count} 个角色（缺图 {missing}）→ {path}");
            return reg;
        }

        static CharacterSpriteRegistry.Part Part(PartJson p, CharacterSpriteRegistry.Part fallback)
        {
            if (p == null || p.rect == null || p.rect.Length != 4 || p.pivot == null || p.pivot.Length != 2) return fallback;
            return new CharacterSpriteRegistry.Part(new Rect(p.rect[0], p.rect[1], p.rect[2], p.rect[3]), new Vector2(p.pivot[0], p.pivot[1]));
        }
    }
}
