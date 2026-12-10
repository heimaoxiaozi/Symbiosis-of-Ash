using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace SOA.Tests
{
    /// <summary>
    /// 1080×1920 HUD 布局回归：左下宽幅状态带（队伍总血量 + 掩体耐久）不得与右下两颗单手圆键重叠。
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
        public void StatusBand_DoesNotOverlap_RightThumbButtons()
        {
            const float W = 1080f;
            var src = BuilderSource();
            var band = Rect(src, "\"Bottom_StatusBand\"");    // 左下锚点，pivot (0, 0)
            var fire = Rect(src, "\"Btn_BasicAttack\"");      // 右下锚点，pivot (1, 0)：射击 / 蹲伏单键
            var burst = Rect(src, "\"UI07_BurstButton\"");    // 右下锚点，pivot (1, 0)：FULL BURST 单键

            float bandR = band.x + band.w;
            float fireL = W + fire.x - fire.w, burstL = W + burst.x - burst.w;
            Assert.That(band.x, Is.GreaterThanOrEqualTo(8f), "状态带超出左边界");
            Assert.That(bandR, Is.LessThanOrEqualTo(fireL - 8f), "状态带与射击 / 蹲伏键重叠");
            Assert.That(bandR, Is.LessThanOrEqualTo(burstL - 8f), "状态带与 FULL BURST 键重叠");
            // 两颗圆键上下叠放、互不重叠
            Assert.That(burst.y, Is.GreaterThanOrEqualTo(fire.y + fire.h), "FULL BURST 键应在射击键正上方且不重叠");
            // 状态带垂直居中在两颗圆键之间（用户要求）：带中线 = 射击键顶与 FULL BURST 键底的中点（±12px）
            float gapMid = (fire.y + fire.h + burst.y) * 0.5f;
            Assert.That(band.y + band.h * 0.5f, Is.EqualTo(gapMid).Within(12f), "状态带应位于两颗圆键之间");
        }

        [Test]
        public void CoverAndFire_AreOneToggleButton_AndHpBarsLiveInBand()
        {
            var src = BuilderSource();
            Assert.That(src.Contains("\"UI05_CoverBtn\""), Is.False, "蹲伏键已并入射击键，不应再单独生成");
            Assert.That(src.Contains("AddComponent<HoldToAimButton>()"), Is.True, "射击键需要挂 HoldToAimButton");
            Assert.That(src.Contains("\"Mid_TeamHpBar\", hpSection.transform"), Is.True, "队伍总血量条应位于底部状态带内");
            Assert.That(src.Contains("\"Mid_CoverDurabilityBar\", coverSection.transform"), Is.True, "掩体耐久条应位于底部状态带内");
        }

        [Test]
        public void WaveBar_IsCompactTopStrip_AndWaveEventsDoNotUseToast()
        {
            var src = BuilderSource();
            var bar = Rect(src, "\"Top_EncounterWaveBar\"");   // 顶部居中锚点
            Assert.That(bar.w, Is.LessThanOrEqualTo(420f), "波次条应是紧凑条带");
            Assert.That(bar.h, Is.LessThanOrEqualTo(44f));
            Assert.That(bar.y, Is.GreaterThanOrEqualTo(-130f), "贴近顶部，不进入战场中段");

            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Assets/_Project/Scripts/Runtime/UI/CombatHudController.cs"))) d = d.Parent;
            var hud = File.ReadAllText(Path.Combine(d.FullName, "Assets/_Project/Scripts/Runtime/UI/CombatHudController.cs"));
            var m = Regex.Match(hud, @"void OnWaveStarted\(WaveStarted evt\)[\s\S]*?void OnWaveCleared[^\n]*");
            Assert.That(m.Success, Is.True);
            Assert.That(m.Value, Does.Not.Contain("ShowToast"), "波次提示在顶部条带内原位显示，不再弹出横跨战场的大提示条");
            Assert.That(m.Value, Does.Contain("FlashWaveBar"));
        }

        [Test]
        public void Canvas_MatchesWidth_AndUsesSafeArea()
        {
            var src = BuilderSource();
            Assert.That(src, Does.Contain("scaler.matchWidthOrHeight = 0f;"), "竖屏按宽匹配：细长屏（19.5:9）上左下状态带与右下拇指键不重叠");
            Assert.That(src, Does.Contain("AddComponent<SafeAreaRoot>()"), "HUD 需避开刘海 / 打孔前摄");
        }

        [Test]
        public void FullBurst_UsesCutIn_NotMidScreenBanner()
        {
            // FULL BURST：三人半身特写演出（Resources/BurstCutIn），不再用挡住首领的中间横幅 / 提示条
            var src = BuilderSource();
            Assert.That(src, Does.Contain("AddComponent<BurstCutInPresenter>()"));
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets/_Project/Resources/BurstCutIn"))) d = d.Parent;
            Assert.That(d, Is.Not.Null, "缺少 Resources/BurstCutIn");
            foreach (var key in new[] { "ash", "ironjaw", "weeping_halo" })
                Assert.That(File.Exists(Path.Combine(d.FullName, "Assets/_Project/Resources/BurstCutIn/cutin_" + key + ".png")), Is.True, key);
            var hud = File.ReadAllText(Path.Combine(d.FullName, "Assets/_Project/Scripts/Runtime/UI/CombatHudController.cs"));
            var m = Regex.Match(hud, @"void OnFullBurstTriggered[\s\S]*?\n        }");
            Assert.That(m.Value, Does.Not.Contain("ShowToast"));
        }
    }
}
