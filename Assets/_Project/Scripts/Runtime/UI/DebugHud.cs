using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 调参用 HUD（OnGUI，仅编辑器与 Development Build）：主角状态、融合状态、每只伙伴的 Utility 得分与冷却。
    /// 底部两个按钮：融合 / 解除。
    ///
    /// OnGUI 属于 IMGUI，EventSystem 感知不到，所以按钮区域通过 BlocksPointer 告诉 OneThumbInput，
    /// 点按钮时不会再被当成一次点射。正式包里本组件不绘制任何内容。
    /// </summary>
    public class DebugHud : MonoBehaviour
    {
        [SerializeField] PlayerActor player;
        [SerializeField] CompanionAgent[] companions;
        [SerializeField] EncounterRunner encounter;
        [SerializeField] bool showAiScores = true;
        [Tooltip("沙盒调试按钮与信息面板。默认隐藏，保持战斗画面干净；Play 时按 F1 切换")]
        [SerializeField] bool showSandboxTools = false;

        readonly StringBuilder _sb = new StringBuilder();
        GUIStyle _style;
        GUIStyle _btnStyle;
        bool _infoCollapsed;

        // 上一帧 OnGUI 画出的按钮区域（GUI 坐标：原点左上）。OnGUI 在 Update 之后执行，
        // 输入脚本在 Update 里只能拿到上一帧的区域，按钮位置固定，足够用。
        static readonly List<Rect> s_blockingRects = new List<Rect>();

        /// <summary>屏幕坐标（原点左下）是否落在调试按钮上。</summary>
        public static bool BlocksPointer(Vector2 screenPos)
        {
            if (s_blockingRects.Count == 0) return false;
            var gui = new Vector2(screenPos.x, Screen.height - screenPos.y); // y 翻转
            foreach (var r in s_blockingRects) if (r.Contains(gui)) return true;
            return false;
        }

        void OnDisable() => s_blockingRects.Clear();

        void OnGUI()
        {
            // 正式包不绘制（编辑器与 Development Build 中 Debug.isDebugBuild 为 true）。
            // 不再用已弃用的 DEVELOPMENT_BUILD 宏（Unity 6 警告 UAC0009）
            if (!Debug.isDebugBuild) return;
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.F1)
            {
                showSandboxTools = !showSandboxTools;
                Event.current.Use();
            }
            if (!showSandboxTools)
            {
                if (Event.current.type == EventType.Layout) s_blockingRects.Clear(); // 隐藏时不拦截触点
                return;
            }
            if (Event.current.type == EventType.Layout) s_blockingRects.Clear();
            var s = GameBootstrap.Session;
            if (s == null) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Screen.height * 0.016f), richText = true };
                _style.normal.textColor = Color.white;
            }
            if (_btnStyle == null)
                _btnStyle = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(Screen.height * 0.015f) };

            DrawSandboxButtons();
            if (_infoCollapsed) return;

            _sb.Clear();
            _sb.AppendLine($"<b>HP</b> {s.Player.hp:0}/{s.Player.maxHp:0}   理智上限 {s.Player.SanityMax:0}   侵蚀 {s.Player.corruptionLevel}");
            _sb.AppendLine($"<b>架势</b> {s.Stance.Stance}  掩体 {s.Cover.Durability:0}/{s.Cover.Max:0}{(s.Cover.Shattered ? " 【碎裂】" : "")}");
            _sb.AppendLine($"<b>Burst</b> {s.Burst.Stage}  能量 {s.Burst.Gauge:0}  {(s.Burst.IsFullBurst ? $"Full {s.Burst.FullBurstRemaining:0.0}s" : $"窗口 {s.Burst.WindowRemaining:0.0}s")}");
            if (player != null) _sb.AppendLine($"<b>哨音</b> {player.Whistle}");
            _sb.AppendLine($"<b>编制</b> {s.Roster.Count}/{s.Roster.Capacity}");

            if (showAiScores && companions != null)
            {
                foreach (var c in companions)
                {
                    if (c == null || c.Data == null) continue;
                    var d = c.Data;
                    _sb.AppendLine($"<color=#ff6666>{d.defId}</color> HP {d.hp:0}/{d.maxHp:0} 好感 {d.affinity:0} 稳定 {d.geneStability:0} {(d.criticallyInjured ? "【重伤】" : "")}");
                    _sb.AppendLine($"   → {c.PendingSkill ?? "跟随"}");
                    foreach (var id in d.loadout)
                    {
                        var p = d.GetSkill(id);
                        float cd = c.Brain.CooldownOf(id);
                        _sb.AppendLine($"   {id} [{p.stage}] {(cd > 0 ? $"CD {cd:0.0}" : "")}");
                    }
                }
            }

            float w = Screen.width * 0.9f;
            GUI.Label(new Rect(Screen.width * 0.05f, Screen.height * 0.09f, w, Screen.height * 0.5f), _sb.ToString(), _style);
        }

        /// <summary>沙盒便捷调试：右侧 Burst 连携/一键蹲伏、左上信息与 AI 开关、左下波次与状态控制。进 Unity 6.6 可直接点按验证。</summary>
        void DrawSandboxButtons()
        {
            // 右侧：Burst 连携 / 一键蹲伏
            float bw = Screen.width * 0.28f, bh = Screen.height * 0.06f;
            if (SandboxButton(new Rect(Screen.width - bw - 20, Screen.height - bh * 2.4f, bw, bh), "Burst 连携") && player != null) player.PressBurst();
            if (SandboxButton(new Rect(Screen.width - bw - 20, Screen.height - bh * 1.2f, bw, bh), "蹲伏 / 起身") && player != null) player.ToggleCover();

            // 左上：信息 / AI 得分开关
            float tw = Screen.width * 0.2f, th = Screen.height * 0.045f;
            float tx = Screen.width * 0.05f, ty = Screen.height * 0.03f;
            if (SandboxButton(new Rect(tx, ty, tw, th), _infoCollapsed ? "▸ 信息(关)" : "▾ 信息(开)")) _infoCollapsed = !_infoCollapsed;
            if (SandboxButton(new Rect(tx + tw + 8, ty, tw, th), showAiScores ? "AI得分·开" : "AI得分·关")) showAiScores = !showAiScores;

            // 左下：波次与状态控制
            float lw = Screen.width * 0.26f, lh = Screen.height * 0.052f, gap = Screen.height * 0.01f;
            float lx = 20f, ly = Screen.height - lh;
            string[] labels = { "团灭(测试)", "撤退", "下一遭遇", "重开遭遇", "清当前波", "满血复位" };
            for (int i = 0; i < labels.Length; i++)
            {
                var r = new Rect(lx, ly - i * (lh + gap), lw, lh);
                if (!SandboxButton(r, labels[i])) continue;
                switch (i)
                {
                    case 0: encounter?.TriggerWipe(); break;
                    case 1: encounter?.TriggerRetreat(); break;
                    case 2: encounter?.StartNextEncounter(); break;
                    case 3: encounter?.RetryCurrentEncounter(); break;
                    case 4: ClearCurrentWave(); break;
                    case 5: HealAndReset(); break;
                }
            }
        }

        /// <summary>登记点击区域（供 OneThumbInput 屏蔽误触）并绘制按钮。</summary>
        bool SandboxButton(Rect r, string label)
        {
            if (Event.current.type == EventType.Layout) { s_blockingRects.Add(r); return false; }
            return GUI.Button(r, label, _btnStyle);
        }

        /// <summary>秒清当前存活敌人（走正常伤害管线，正确触发清波、掉落与结算）。</summary>
        static void ClearCurrentWave()
        {
            var alive = EnemyActor.All.ToArray();
            foreach (var e in alive)
                if (e != null && e.IsAlive) e.TakeDamage(e.MaxHp * 10f, false);
        }

        /// <summary>主角回满血并复位到出生点（配合重开遭遇快速验证）。</summary>
        void HealAndReset()
        {
            var s = GameBootstrap.Session;
            if (s != null) s.Player.hp = s.Player.maxHp;
            if (player != null) player.transform.position = new Vector3(0f, 0.05f, 0f);
        }
    }
}
