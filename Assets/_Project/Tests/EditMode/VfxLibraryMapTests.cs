using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace SOA.Tests
{
    /// <summary>成品特效映射回归：VfxKey 的每个用途都在 VfxLibraryBuilder 里配了候选素材（漏配 = 永远回退程序化特效）。</summary>
    public class VfxLibraryMapTests
    {
        [Test]
        public void EveryVfxKey_HasCandidatePrefab()
        {
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets/_Project/Scripts"))) d = d.Parent;
            Assert.That(d, Is.Not.Null);
            string lib = File.ReadAllText(Path.Combine(d.FullName, "Assets/_Project/Scripts/Runtime/Rendering/VfxLibrary.cs"));
            string builder = File.ReadAllText(Path.Combine(d.FullName, "Assets/_Project/Scripts/Editor/VfxLibraryBuilder.cs"));
            var enumBody = Regex.Match(lib, @"enum VfxKey\s*\{([^}]*)\}").Groups[1].Value;
            var keys = enumBody.Split(new[] { ',', ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            Assert.That(keys.Length, Is.GreaterThanOrEqualTo(8));
            foreach (var k in keys)
                Assert.That(Regex.IsMatch(builder, @"\(VfxKey\." + k + @",\s*new\[\]\s*\{\s*""CFXR"), Is.True, k);
        }
    }
}
