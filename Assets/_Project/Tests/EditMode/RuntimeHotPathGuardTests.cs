using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace SOA.Tests
{
    /// <summary>
    /// 表现层热路径的回归护栏（源码扫描；Runtime 依赖 Unity，CoreTests 里跑不了，规则本身的单元测试见 FxDriverCoreTests）：
    /// 防止以后有人把“统一驱动 / 对象池 / 值变才重建”改回每帧分配的写法。改动这些文件时如果这里失败，先读 docs/AUDIT_2026-12-11.md。
    /// </summary>
    public class RuntimeHotPathGuardTests
    {
        static string Runtime(string rel)
        {
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets/_Project/Scripts"))) d = d.Parent;
            Assert.That(d, Is.Not.Null);
            return File.ReadAllText(Path.Combine(d.FullName, "Assets/_Project/Scripts/Runtime", rel));
        }

        /// <summary>去掉 // 注释，免得注释里提到的旧写法误报。</summary>
        static string Code(string text) => string.Join("\n", text.Split('\n').Select(l => { int c = l.IndexOf("//"); return c >= 0 ? l.Substring(0, c) : l; }));

        [Test]
        public void WeaponFx_UsesUnifiedDriver_NotOneCoroutinePerEffect()
        {
            var code = Code(Runtime("Combat/WeaponFx.cs"));
            Assert.That(code, Does.Not.Contain("StartCoroutine("), "特效不要再一个协程一个：走 FxItem + FrameStepList 统一驱动");
            Assert.That(code, Does.Not.Contain("IEnumerator"), "特效不要再一个协程一个：走 FxItem + FrameStepList 统一驱动");
            Assert.That(code, Does.Contain("FrameStepList<FxItem>"));
            Assert.That(code, Does.Contain("RecyclePool<SpriteRenderer>"));
            Assert.That(code, Does.Contain("RecyclePool<LineRenderer>"), "电弧线条要复用，不要每道电弧 new GameObject");
            Assert.That(Regex.IsMatch(code, @"new\s+GameObject\(""ElectricArc""\)") && !code.Contains("static LineRenderer CreateArcLine"), Is.False);
            Assert.That(Code(Runtime("Combat/WeaponFxRunner.cs")), Does.Contain("WeaponFx.Tick()"), "驱动器每帧推进特效");
        }

        [Test]
        public void DamagePopups_ArePooled()
        {
            var spawner = Code(Runtime("UI/DamageNumberSpawner.cs"));
            Assert.That(spawner, Does.Contain("RecyclePool<FloatingDamageText>"), "伤害数字要走对象池");
            int rent = spawner.IndexOf("Pool.Rent(", System.StringComparison.Ordinal);
            int inst = spawner.IndexOf("Instantiate(prefab", System.StringComparison.Ordinal);
            Assert.That(rent, Is.GreaterThan(0));
            Assert.That(inst < 0 || rent < inst, Is.True, "先从池里取，池空才 Instantiate");
            Assert.That(spawner, Does.Not.Contain("RemoveAll("), "RemoveAll(lambda) 闭包每个数字分配一次");

            var popup = Code(Runtime("UI/FloatingDamageText.cs"));
            Assert.That(popup, Does.Not.Contain("SetActive(false)"), "只隐藏不回收会泄漏：投影到镜头后方时要回池");
            Assert.That(Regex.Matches(popup, @"Destroy\(gameObject\)").Count, Is.EqualTo(1), "只有无池时的兜底 Destroy");
            Assert.That(popup, Does.Contain("_screenAnchored = false"), "池化复用必须复位上一次的屏幕锚定状态");
        }

        [Test]
        public void Hud_FormattedText_OnlyRebuiltWhenValueChanges()
        {
            var raw = Runtime("UI/CombatHudController.cs");
            var code = Code(raw);
            Assert.That(code, Does.Contain("ChangeGate<Text>"), "HUD 文字闸门用 Core 的 ChangeGate");
            Assert.That(code, Does.Not.Contain("Dictionary<Text, long>"));
            var lines = code.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (!Regex.IsMatch(lines[i], @"\.text\s*=\s*\$""")) continue;
                Assert.That(IsGuarded(lines, i), Is.True, $"CombatHudController 第 {i + 1} 行每帧拼字符串，需要先过 TextDirty：{lines[i].Trim()}");
            }
        }

        /// <summary>
        /// 这一行是否受 TextDirty 控制：本行或紧邻的单行 if 头含 TextDirty，或者任何一层外围代码块的条件头含 TextDirty（到方法头为止）。
        /// </summary>
        static bool IsGuarded(string[] lines, int i)
        {
            if (lines[i].Contains("TextDirty(")) return true;
            var prev = i > 0 ? lines[i - 1].Trim() : "";
            if (prev.Contains("TextDirty(") && !prev.EndsWith(";") && !prev.EndsWith("}")) return true;   // 单行 if 头
            int depth = 0;
            for (int j = i - 1; j >= 0; j--)
            {
                var l = lines[j];
                for (int k = l.Length - 1; k >= 0; k--)
                {
                    if (l[k] == '}') depth++;
                    else if (l[k] == '{')
                    {
                        if (depth > 0) { depth--; continue; }
                        // 到达一层外围代码块的左括号：它的条件头在本行或上一行
                        var header = l.Substring(0, k) + " " + (j > 0 ? lines[j - 1] : "");
                        if (header.Contains("TextDirty(")) return true;
                        if (Regex.IsMatch(header, @"\b(void|bool|class)\s+\w+\s*\(") || header.Contains("class ")) return false;   // 到方法头还没找到
                    }
                }
            }
            return false;
        }
    }
}
