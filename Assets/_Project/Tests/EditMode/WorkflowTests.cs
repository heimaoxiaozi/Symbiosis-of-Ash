using System.Diagnostics;
using System.IO;
using NUnit.Framework;

namespace SOA.Tests
{
    /// <summary>direct-sync-main.yml 的并发防丢提交约定与重试脚本语法检查。</summary>
    public class WorkflowTests
    {
        static string FindWorkflow()
        {
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null)
            {
                var p = Path.Combine(d.FullName, ".github", "workflows", "direct-sync-main.yml");
                if (File.Exists(p)) return p;
                d = d.Parent;
            }
            Assert.Ignore("未找到 .github/workflows/direct-sync-main.yml");
            return null;
        }

        [Test]
        public void DirectSync_HasNoGlobalConcurrencyGroup()
        {
            var text = File.ReadAllText(FindWorkflow());
            // 不得再出现会挤掉排队 pending 的 concurrency 键（注释里的说明不含冒号，不会误判）。
            Assert.That(text, Does.Not.Contain("concurrency:"));
        }

        [Test]
        public void DirectSync_HasRetryLoop_AndSafeMergeDelete()
        {
            var text = File.ReadAllText(FindWorkflow());
            Assert.That(text, Does.Contain("for attempt in 1 2 3 4 5"), "缺少最多 5 次的重试循环");
            Assert.That(text, Does.Contain("git fetch origin main"), "每轮须重拉最新 main");
            Assert.That(text, Does.Contain("git merge --no-ff --no-edit"), "须在最新 main 上合并");
            Assert.That(text, Does.Contain("git merge --abort"), "真实冲突须中止");
            Assert.That(text, Does.Contain("git push origin main"));
            Assert.That(text, Does.Contain("git push origin --delete"), "成功后才删除分支");
            Assert.That(text, Does.Contain("RANDOM % 4"), "缺少 1~4 秒随机退避");
        }

        [Test]
        public void DirectSync_RetryScript_PassesBashSyntaxCheck()
        {
            if (!File.Exists("/bin/bash")) Assert.Ignore("无 /bin/bash，跳过脚本语法检查");
            var text = File.ReadAllText(FindWorkflow());
            int idx = text.IndexOf("set -euo pipefail", System.StringComparison.Ordinal);
            Assert.That(idx, Is.GreaterThan(-1), "未找到 run 脚本起点");
            var script = text.Substring(idx); // run 块是文件最后一段；YAML 缩进对 bash -n 无影响

            var tmp = Path.GetTempFileName();
            File.WriteAllText(tmp, script);
            try
            {
                var psi = new ProcessStartInfo("/bin/bash", "-n \"" + tmp + "\"")
                {
                    RedirectStandardError = true,
                    UseShellExecute = false,
                };
                using (var proc = Process.Start(psi))
                {
                    string err = proc.StandardError.ReadToEnd();
                    proc.WaitForExit();
                    Assert.That(proc.ExitCode, Is.EqualTo(0), "bash -n 语法检查失败:\n" + err);
                }
            }
            finally
            {
                File.Delete(tmp);
            }
        }
    }
}
