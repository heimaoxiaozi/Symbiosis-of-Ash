using System.IO;
using NUnit.Framework;

namespace SOA.Tests
{
    /// <summary>Unity 6.6 把部分过时 API 的警告当编译错误：脚本里不得再出现这些调用（云端编译检查覆盖不到 Unity 的 Obsolete 标记）。</summary>
    public class ObsoleteApiTests
    {
        [Test]
        public void Scripts_DoNotUseObsoleteUnityApis()
        {
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets/_Project/Scripts"))) d = d.Parent;
            Assert.That(d, Is.Not.Null);
            foreach (var f in Directory.GetFiles(Path.Combine(d.FullName, "Assets/_Project/Scripts"), "*.cs", SearchOption.AllDirectories))
            {
                foreach (var line in File.ReadAllLines(f))
                {
                    var code = line.Trim();
                    if (code.StartsWith("//")) continue;
                    int c = code.IndexOf("//");
                    if (c >= 0) code = code.Substring(0, c);
                    Assert.That(code.Contains("GetInstanceID()"), Is.False, $"{Path.GetFileName(f)}: {line.Trim()}");
                    Assert.That(code.Contains("FindObjectsSortMode"), Is.False, $"{Path.GetFileName(f)}: {line.Trim()}");
                    // 运行时禁止 Shader.Find（打包剔除 → 真机粉色）；编辑器脚本和 ShaderLibrary 自身的兜底除外
                    bool runtime = f.Replace('\\', '/').Contains("/Scripts/Runtime/") && !f.EndsWith("RenderingShaders.cs");
                    if (runtime) Assert.That(code.Contains("Shader.Find("), Is.False, $"{Path.GetFileName(f)}: {line.Trim()}");
                }
            }
        }
    }
}
