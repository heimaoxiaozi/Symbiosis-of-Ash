using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace SOA.Tests
{
    /// <summary>
    /// Unity .meta 守门：Assets 下每个文件 / 文件夹都必须有 .meta，不能有孤儿 .meta，GUID 不能重复。
    /// 云端会话跑不了 Unity，新建资源时必须自己写 .meta（见 CLAUDE.md），否则每台机器各生成一个 GUID。
    /// </summary>
    public class MetaFilesTests
    {
        static string FindAssets()
        {
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null)
            {
                var p = Path.Combine(d.FullName, "Assets");
                if (Directory.Exists(Path.Combine(p, "_Project"))) return p;
                d = d.Parent;
            }
            Assert.Ignore("未找到 Assets 目录（非仓库环境）");
            return null;
        }

        static bool Hidden(string name) => name.StartsWith(".") || name.EndsWith("~");

        static IEnumerable<string> Walk(string dir)
        {
            foreach (var f in Directory.GetFiles(dir))
                if (!Hidden(Path.GetFileName(f))) yield return f;
            foreach (var sub in Directory.GetDirectories(dir))
            {
                if (Hidden(Path.GetFileName(sub))) continue;
                yield return sub;
                foreach (var x in Walk(sub)) yield return x;
            }
        }

        [Test]
        public void EveryAsset_HasMeta_AndNoOrphanMeta()
        {
            var root = FindAssets();
            var missing = new List<string>();
            var orphan = new List<string>();
            foreach (var p in Walk(root))
            {
                if (p.EndsWith(".meta"))
                {
                    var target = p.Substring(0, p.Length - 5);
                    if (!File.Exists(target) && !Directory.Exists(target)) orphan.Add(p);
                }
                else if (!File.Exists(p + ".meta")) missing.Add(p);
            }
            Assert.That(missing, Is.Empty, "缺少 .meta:\n" + string.Join("\n", missing));
            Assert.That(orphan, Is.Empty, "孤儿 .meta（对应资源已不存在）:\n" + string.Join("\n", orphan));
        }

        [Test]
        public void MetaGuids_AreUnique()
        {
            var root = FindAssets();
            var seen = new Dictionary<string, string>();
            var dup = new List<string>();
            foreach (var p in Walk(root))
            {
                if (!p.EndsWith(".meta")) continue;
                foreach (var line in File.ReadLines(p))
                {
                    if (!line.StartsWith("guid:")) continue;
                    var guid = line.Substring(5).Trim();
                    if (seen.TryGetValue(guid, out var other)) dup.Add($"{guid}: {other} ↔ {p}");
                    else seen[guid] = p;
                    break;
                }
            }
            Assert.That(dup, Is.Empty, "GUID 重复:\n" + string.Join("\n", dup));
        }
    }
}
