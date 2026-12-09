using System.Text;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 调参用 HUD（OnGUI，仅开发版）：主角状态、融合状态、每只伙伴的 Utility 得分与冷却。
    /// 底部两个按钮：融合 / 解除。正式 UI 由 Antigravity 用 uGUI 替换。
    /// </summary>
    public class DebugHud : MonoBehaviour
    {
        [SerializeField] PlayerActor player;
        [SerializeField] CompanionAgent[] companions;
        [SerializeField] bool showAiScores = true;

        readonly StringBuilder _sb = new StringBuilder();
        GUIStyle _style;

        void OnGUI()
        {
            var s = GameBootstrap.Session;
            if (s == null) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Screen.height * 0.016f), richText = true };
                _style.normal.textColor = Color.white;
            }

            _sb.Clear();
            _sb.AppendLine($"<b>HP</b> {s.Player.hp:0}/{s.Player.maxHp:0}   理智上限 {s.Player.SanityMax:0}   侵蚀 {s.Player.corruptionLevel}");
            _sb.AppendLine($"<b>融合</b> {s.Fusion.State}  能量 {s.Fusion.Gauge:0}  计时 {s.Fusion.StateTimer:0.0}");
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
            GUI.Label(new Rect(Screen.width * 0.05f, Screen.height * 0.03f, w, Screen.height * 0.5f), _sb.ToString(), _style);

            float bw = Screen.width * 0.28f, bh = Screen.height * 0.06f;
            if (GUI.Button(new Rect(Screen.width - bw - 20, Screen.height - bh * 2.4f, bw, bh), "融合 / 超载") && player != null) player.PressFusion();
            if (GUI.Button(new Rect(Screen.width - bw - 20, Screen.height - bh * 1.2f, bw, bh), "解除") && player != null) player.PressDisengage();
        }
    }
}
