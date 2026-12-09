using UnityEditor;

namespace SOA.EditorTools
{
    /// <summary>
    /// 概念图导入策略：Assets/_Project/Art/Concept/ 下的贴图一律按“占位 / 参考图”导入，
    /// 压低尺寸和内存，避免 29 张 1530×2720 原图以 2048 带 mipmap 的规格进包。
    ///
    /// - 最大边 1024，关闭 mipmap、不可读、压缩；Android / iOS 用 ASTC 6x6。
    /// - 修改本类后要把 GetVersion() 加 1，Unity 会自动按新策略重新导入。
    /// - 正式发布包里是否保留这些图，由 StripConceptArtOnRelease 决定。
    /// </summary>
    public class ConceptArtImportPolicy : AssetPostprocessor
    {
        public const string ConceptRoot = "Assets/_Project/Art/Concept/";
        const int MaxSize = 1024;

        public override uint GetVersion() => 1;

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ConceptRoot)) return;
            var ti = (TextureImporter)assetImporter;

            ti.textureType = TextureImporterType.Default;
            ti.mipmapEnabled = false;
            ti.isReadable = false;
            ti.maxTextureSize = MaxSize;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.npotScale = TextureImporterNPOTScale.None;

            ApplyMobile(ti, "Android");
            ApplyMobile(ti, "iPhone");
        }

        static void ApplyMobile(TextureImporter ti, string platform)
        {
            var s = ti.GetPlatformTextureSettings(platform);
            s.overridden = true;
            s.maxTextureSize = MaxSize;
            s.format = TextureImporterFormat.ASTC_6x6;
            s.textureCompression = TextureImporterCompression.Compressed;
            ti.SetPlatformTextureSettings(s);
        }
    }
}
