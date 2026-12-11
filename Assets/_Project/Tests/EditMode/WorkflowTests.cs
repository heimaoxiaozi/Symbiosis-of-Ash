using System.IO;
using NUnit.Framework;

namespace SOA.Tests
{
    /// <summary>
    /// CI 约定检查：通往 main 只保留“PR 测试通过后自动合并”一条路径，
    /// 且流水线跑的是 NUnitLite 版 CoreTests（dotnet run，返回码非 0 即失败）。
    /// </summary>
    public class WorkflowTests
    {
        static string FindWorkflowsDir()
        {
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null)
            {
                var p = Path.Combine(d.FullName, ".github", "workflows");
                if (Directory.Exists(p)) return p;
                d = d.Parent;
            }
            Assert.Ignore("未找到 .github/workflows（非仓库环境）");
            return null;
        }

        [Test]
        public void AutoMerge_RunsNUnitLiteCoreTests()
        {
            var text = File.ReadAllText(Path.Combine(FindWorkflowsDir(), "auto-merge.yml"));
            Assert.That(text, Does.Contain("dotnet run --project tools/CoreTests"), "CI 必须用 NUnitLite 方式跑 CoreTests");
            Assert.That(text, Does.Not.Contain("dotnet test tools/CoreTests"), "CoreTests 已不是 dotnet test 项目");
            Assert.That(text, Does.Contain("pull_request"));
        }

        [Test]
        public void AutoMerge_RunsUnityCompileCheck_BeforeMerge()
        {
            var text = File.ReadAllText(Path.Combine(FindWorkflowsDir(), "auto-merge.yml"));
            int check = text.IndexOf("dotnet run --project tools/UnityCompileCheck", System.StringComparison.Ordinal);
            int merge = text.IndexOf("gh pr merge", System.StringComparison.Ordinal);
            Assert.That(check, Is.GreaterThan(0), "CI 必须跑仿 Unity 编译检查，防止编译红字合进 main");
            Assert.That(check, Is.LessThan(merge), "编译检查必须在自动合并之前");
        }

        [Test]
        public void DirectSyncToMain_IsRemoved()
        {
            var dir = FindWorkflowsDir();
            Assert.That(File.Exists(Path.Combine(dir, "direct-sync-main.yml")), Is.False,
                "direct-sync-main.yml 已废弃：推分支直接合并进 main 会绕过 PR 与分支保护");
        }
    }
}
