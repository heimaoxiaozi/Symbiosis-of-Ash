using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace SOA.Tests
{
    /// <summary>音效资源回归：Sfx.cs 里登记的每个文件都必须在 Resources/Audio 下存在（含 .meta），否则运行时静默无声。</summary>
    public class AudioAssetsTests
    {
        static string Root()
        {
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets/_Project/Resources/Audio"))) d = d.Parent;
            Assert.That(d, Is.Not.Null, "找不到 Resources/Audio");
            return d.FullName;
        }

        [Test]
        public void EveryRegisteredSfxHasWavAndMeta()
        {
            var root = Root();
            var src = File.ReadAllText(Path.Combine(root, "Assets/_Project/Scripts/Runtime/Combat/Sfx.cs"));
            var files = Regex.Matches(src, "\"(sfx_[a-z_]+)\"");
            Assert.That(files.Count, Is.GreaterThanOrEqualTo(15));
            foreach (Match m in files)
            {
                var wav = Path.Combine(root, "Assets/_Project/Resources/Audio", m.Groups[1].Value + ".wav");
                Assert.That(File.Exists(wav), Is.True, wav);
                Assert.That(File.Exists(wav + ".meta"), Is.True, wav + ".meta");
                Assert.That(new FileInfo(wav).Length, Is.GreaterThan(1000), wav);
            }
        }

        [Test]
        public void SandboxSceneHasSfxAndListener()
        {
            var src = File.ReadAllText(Path.Combine(Root(), "Assets/_Project/Scripts/Editor/SandboxSceneBuilder.cs"));
            StringAssert.Contains("AddComponent<Sfx>()", src);
            StringAssert.Contains("AddComponent<AudioListener>()", src);
        }
    }
}
