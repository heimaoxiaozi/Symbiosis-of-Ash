using System.IO;
using NUnit.Framework;

namespace SOA.Tests
{
    /// <summary>Kenney 素材回归：KenneySprites / HudSkin 按名字取用的贴图都要在 Resources/KenneyUI 下（含 .meta），且边框图配了九宫格边距。</summary>
    public class KenneyAssetsTests
    {
        static string Dir()
        {
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets/_Project/Resources/KenneyUI"))) d = d.Parent;
            Assert.That(d, Is.Not.Null, "找不到 Resources/KenneyUI");
            return Path.Combine(d.FullName, "Assets/_Project/Resources/KenneyUI");
        }

        [Test]
        public void AllReferencedSprites_Exist_WithSpriteMeta()
        {
            var dir = Dir();
            var names = new[] { "ui_frame", "btn_circle", "btn_highlight", "icon_crosshair", "icon_shield", "icon_burst", "reticle",
                                "puff_0", "puff_5", "flash_0", "flash_2", "smoke_0", "smoke_2" };
            foreach (var n in names)
            {
                var png = Path.Combine(dir, n + ".png");
                Assert.That(File.Exists(png), Is.True, png);
                Assert.That(File.ReadAllText(png + ".meta"), Does.Contain("textureType: 8"), n + " 需按 Sprite 导入");
            }
            Assert.That(File.ReadAllText(Path.Combine(dir, "ui_frame.png.meta")), Does.Contain("spriteBorder: {x: 28, y: 28, z: 28, w: 28}"));
        }
    }
}
