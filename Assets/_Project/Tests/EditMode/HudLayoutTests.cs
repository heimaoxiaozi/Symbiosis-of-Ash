using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace SOA.Tests
{
    /// <summary>
    /// 1080×1920 HUD 布局回归：底部掩体耐久条不得与右下“射击 FIRE”（射击 / 蹲伏合一）按钮重叠。
    /// 直接解析 SandboxSceneBuilder 里的布局常量（场景由它生成）。
    /// </summary>
    public class HudLayoutTests
    {
        static string BuilderSource()
        {
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Assets/_Project/Scripts/Editor/SandboxSceneBuilder.cs"))) d = d.Parent;
            Assert.That(d, Is.Not.Null, "找不到 SandboxSceneBuilder.cs");
            return File.ReadAllText(Path.Combine(d.FullName, "Assets/_Project/Scripts/Editor/SandboxSceneBuilder.cs"));
        }

        static (float x, float y, float w, float h) Rect(string src, string marker)
        {
            int i = src.IndexOf(marker);
            Assert.That(i, Is.GreaterThanOrEqualTo(0), marker);
            var m = Regex.Matches(src.Substring(i, 600), @"new Vector2\((-?[\d.]+)f, (-?[\d.]+)f\)");
            // 依次为 anchorMin, anchorMax, pivot, anchoredPosition, sizeDelta
            float P(int k, int g) => float.Parse(m[k].Groups[g].Value, System.Globalization.CultureInfo.InvariantCulture);
            return (P(3, 1), P(3, 2), P(4, 1), P(4, 2));
        }

        [Test]
        public void CoverBar_DoesNotOverlap_FireButton()
        {
            const float W = 1080f;
            var src = BuilderSource();
            var bar = Rect(src, "\"Mid_CoverDurabilityBar\"");     // 底部居中锚点，pivot (0.5, 0)
            var fire = Rect(src, "\"Btn_BasicAttack\"");           // 右下锚点，pivot (1, 0)：射击 / 蹲伏合一（按住起身）

            float barL = W / 2 + bar.x - bar.w / 2, barR = W / 2 + bar.x + bar.w / 2;
            float barB = bar.y, barT = bar.y + bar.h;
            float fireL = W + fire.x - fire.w;
            Assert.That(barL, Is.GreaterThanOrEqualTo(8f), "掩体条超出左边界");
            bool vOverlapFire = barB < fire.y + fire.h && barT > fire.y;
            if (vOverlapFire) Assert.That(barR, Is.LessThanOrEqualTo(fireL - 8f), "掩体条与射击 FIRE 按钮重叠");
        }

        [Test]
        public void CoverAndFire_AreOneHoldButton()
        {
            var src = BuilderSource();
            Assert.That(src.Contains("\"UI05_CoverBtn\""), Is.False, "蹲伏键已并入射击键（按住起身 / 松手蹲回），不应再单独生成");
            Assert.That(src.Contains("AddComponent<HoldToAimButton>()"), Is.True, "射击键需要挂 HoldToAimButton");
        }
    }
}
