using System.Text;
using SOA.Core.Combat;
using SOA.Core.Data;
using UnityEngine;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// 竖屏战斗结算摘要面板：
    /// 展示胜负/撤退状态、实际获得魂质（grantedRewards.soulEssence）、道具与活性器官列表、
    /// 理智/腐蚀变化、安全屋前哨解锁提示（safehouseAdvanced），以及“下一场遭遇 / 重试 / 返回安全屋”按钮。
    /// </summary>
    public class BattleSettlementPanelController : MonoBehaviour
    {
        [Header("外部引用")]
        [SerializeField] OneThumbInput inputSystem;
        [SerializeField] EncounterRunner encounterRunner;
        [SerializeField] SafehousePanelController safehousePanel;

        [Header("UI 节点")]
        [SerializeField] GameObject panelRoot;
        [SerializeField] Image headerBannerBg;
        [SerializeField] Text outcomeTitleText;
        [SerializeField] Text encounterNameText;
        [SerializeField] Text rewardsSummaryText;
        [SerializeField] Text vitalsDeltaText;
        [SerializeField] GameObject safehouseUnlockBanner;
        [SerializeField] Text safehouseUnlockText;

        [Header("操作按钮")]
        [SerializeField] Button nextEncounterBtn;
        [SerializeField] Button retryBtn;
        [SerializeField] Button returnSafehouseBtn;

        void Awake()
        {
            if (panelRoot != null) panelRoot.SetActive(false);
            if (safehouseUnlockBanner != null) safehouseUnlockBanner.SetActive(false);

            if (nextEncounterBtn != null)
                nextEncounterBtn.onClick.AddListener(() =>
                {
                    Hide();
                    if (encounterRunner != null) encounterRunner.StartNextEncounter();
                });

            if (retryBtn != null)
                retryBtn.onClick.AddListener(() =>
                {
                    Hide();
                    if (encounterRunner != null) encounterRunner.RetryCurrentEncounter();
                });

            if (returnSafehouseBtn != null)
                returnSafehouseBtn.onClick.AddListener(() =>
                {
                    Hide();
                    var s = GameBootstrap.Session;
                    if (s != null && s.Player.IsDead) s.Player.hp = s.Player.maxHp;
                    if (safehousePanel != null) safehousePanel.SetOpen(true);
                });
        }

        public void Show(EncounterDef enc, BattleSettlementResult result, bool corpseBagOverwritten = false)
        {
            if (result == null) return;
            if (panelRoot != null) panelRoot.SetActive(true);
            if (inputSystem != null) inputSystem.InputBlocked = true;

            // 1. 胜负 / 撤退标题与色调
            Color accent;
            string title;
            switch (result.outcome)
            {
                case EncounterOutcome.Victory:
                    accent = GothicUiTheme.ReadyGreen;
                    title = "VICTORY · 遭遇清空";
                    break;
                case EncounterOutcome.Retreat:
                    accent = GothicUiTheme.WarningAmber;
                    title = "RETREAT · 战术撤退";
                    break;
                default:
                    accent = GothicUiTheme.ErrorCrimson;
                    title = "WIPE · 战败重塑";
                    break;
            }

            if (outcomeTitleText != null)
            {
                outcomeTitleText.text = title;
                outcomeTitleText.color = accent;
            }
            if (headerBannerBg != null)
            {
                var bg = Color.Lerp(GothicUiTheme.ObsidianBg, accent, 0.25f);
                bg.a = 0.96f;
                headerBannerBg.color = bg;
            }
            if (encounterNameText != null)
                encounterNameText.text = enc != null ? $"{enc.nameZh} ({enc.encounterId})" : "";

            // 2. 魂质与道具/器官列表
            if (rewardsSummaryText != null)
            {
                var sb = new StringBuilder();
                int grantedSouls = result.grantedRewards != null ? result.grantedRewards.soulEssence : 0;
                int rolledSouls = result.rolledRewards != null ? result.rolledRewards.soulEssence : 0;
                sb.AppendLine($"实际获得魂质 (Soul Essence)：+{grantedSouls}");
                if (result.outcome == EncounterOutcome.Wipe)
                {
                    if (corpseBagOverwritten)
                        sb.AppendLine("<color=#ff4d4d>⚠ 再次团灭：先前的旧遗骸行囊已被覆盖湮灭！当前掉落已生成新的遗骸行囊。</color>");
                    else
                        sb.AppendLine("<color=#f0b840>⚠ 本场掉落已转为【遗骸行囊】待取回，可在 HUD 提示条或安全屋 MAP/BAG 找回。</color>");
                }
                else if (rolledSouls > grantedSouls)
                    sb.AppendLine($"<color=#b59a7a>（本场掉落总计 {rolledSouls}，折损部分遗落于战场）</color>");

                sb.AppendLine();
                sb.AppendLine("获得道具与活性器官：");
                if (result.grantedRewards == null || result.grantedRewards.items.Count == 0)
                {
                    sb.AppendLine("  · 无入账道具 / 器官");
                }
                else
                {
                    foreach (var stack in result.grantedRewards.items)
                        sb.AppendLine($"  · [{FormatDropKind(stack.kind)}] {ResolveItemName(stack)} ×{stack.amount}");
                }
                rewardsSummaryText.text = sb.ToString();
            }

            // 3. 理智与腐蚀变化
            if (vitalsDeltaText != null)
            {
                var sb = new StringBuilder();
                sb.Append($"理智变化：{FormatSigned(result.sanityDelta)}");
                if (result.sanityMaxPenaltyDelta != 0f)
                    sb.Append($"   |   理智上限侵蚀：-{result.sanityMaxPenaltyDelta:0}");
                if (result.corruptionDelta != 0)
                    sb.Append($"   |   左臂腐蚀：{FormatSigned(result.corruptionDelta)}");
                var s = GameBootstrap.Session;
                if (s != null)
                    sb.Append($"\n当前状态：SAN {s.Player.sanity:0}/{s.Player.SanityMax:0} · 侵蚀 Lv.{s.Player.corruptionLevel}");
                vitalsDeltaText.text = sb.ToString();
            }

            // 4. 安全屋前哨解锁提示
            if (safehouseUnlockBanner != null)
            {
                safehouseUnlockBanner.SetActive(result.safehouseAdvanced);
                if (result.safehouseAdvanced && safehouseUnlockText != null)
                {
                    int unlocked = GameBootstrap.Session != null ? GameBootstrap.Session.Roster.UnlockedBaseSlots : 0;
                    safehouseUnlockText.text = $"★ 安全屋前哨解锁：营地已扩建新驻守岗（当前已解锁 {unlocked}/3 岗）";
                }
            }
        }

        public void Hide()
        {
            if (panelRoot != null) panelRoot.SetActive(false);
            if (inputSystem != null) inputSystem.InputBlocked = false;
        }

        static string FormatSigned(float v) => v > 0f ? $"+{v:0.#}" : $"{v:0.#}";

        static string FormatDropKind(DropKind kind)
        {
            switch (kind)
            {
                case DropKind.Organ: return "活性器官";
                case DropKind.Food: return "生态食物";
                case DropKind.Material: return "变异素材";
                default: return kind.ToString();
            }
        }

        static string ResolveItemName(DropStack stack)
        {
            var s = GameBootstrap.Session;
            if (s == null || string.IsNullOrEmpty(stack.itemId)) return stack.itemId;
            try
            {
                if (stack.kind == DropKind.Organ) return s.Db.Organ(stack.itemId).nameZh;
                if (stack.kind == DropKind.Food || stack.kind == DropKind.Material) return s.Db.Food(stack.itemId).nameZh;
            }
            catch
            {
                // 回退显示原始 itemId
            }
            return stack.itemId;
        }
    }
}
