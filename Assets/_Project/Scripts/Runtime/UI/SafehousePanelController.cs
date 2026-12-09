using System.Collections.Generic;
using System.IO;
using System.Text;
using SOA.Core;
using SOA.Core.Bonding;
using SOA.Core.Combat;
using SOA.Core.Data;
using SOA.Core.Roster;
using SOA.Core.Save;
using UnityEngine;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// 安全屋 / 战前编队与器官吞噬面板（参照 UI_Squad_ActiveSquad_Screen 与 UI_Organ_Grafting_Ritual）：
    /// - 编队页（SQUAD）：2+3 槽位管理 + EQUIPPED AUTO-SKILLS 2 槽自动招式替换；
    /// - 器官吞噬页（EVOLVE / MUTATE）：活性器官吞噬、生态投喂、实时基因稳定度/排异风险条、三步结缘印记进度；
    /// - 存读档调试栏：SaveSystem.ToJson / SaveSystem.LoadFromJson + SaveLoadResult（区分 Errors 与 Warnings）反馈条 + 读档后 Prologue.RestoreAndNotify。
    /// </summary>
    public class SafehousePanelController : MonoBehaviour
    {
        [Header("外部引用")]
        [SerializeField] OneThumbInput inputSystem;
        [SerializeField] CombatHudController combatHud;
        [SerializeField] EncounterRunner encounterRunner;
        [SerializeField] GameObject panelRoot;

        [Header("顶部页签与关闭")]
        [SerializeField] Button squadTabBtn;
        [SerializeField] Button mutateTabBtn;
        [SerializeField] Button mapBagTabBtn;
        [SerializeField] Button closeBtn;
        [SerializeField] GameObject squadTabRoot;
        [SerializeField] GameObject mutateTabRoot;
        [SerializeField] GameObject mapBagTabRoot;

        [Header("SQUAD 页容器")]
        [SerializeField] RectTransform activeSlotsContainer;
        [SerializeField] RectTransform baseSlotsContainer;
        [SerializeField] Text autoSkillsHeaderText;
        [SerializeField] RectTransform autoSkillsContainer;
        [SerializeField] Button unlockBaseSlotBtn;

        [Header("EVOLVE / MUTATE 页容器")]
        [SerializeField] Image targetCompanionPortrait;
        [SerializeField] Text targetCompanionTitle;
        [SerializeField] Button prevCompanionBtn;
        [SerializeField] Button nextCompanionBtn;
        [SerializeField] Image stabilityFillBar;
        [SerializeField] Text stabilityRiskText;
        [SerializeField] RectTransform organsListContainer;
        [SerializeField] RectTransform foodsListContainer;
        [SerializeField] Text bondingProgressText;
        [SerializeField] Button bondRescueBtn;
        [SerializeField] Button bondFeedBtn;
        [SerializeField] Button bondDuelBtn;
        [SerializeField] Button bondCompleteBtn;

        [Header("MAP / BAG 行囊与区域选关容器")]
        [SerializeField] Text bagSummaryText;
        [SerializeField] Text corpseBagStatusText;
        [SerializeField] Button reclaimCorpseBagBtn;
        [SerializeField] RectTransform encounterSelectContainer;

        [Header("存读档与 SaveLoadResult 反馈条")]
        [SerializeField] Button saveJsonBtn;
        [SerializeField] Button loadJsonBtn;
        [SerializeField] Button testWarningLoadBtn;
        [SerializeField] Button testErrorLoadBtn;
        [SerializeField] GameObject saveBannerRoot;
        [SerializeField] Image saveBannerBg;
        [SerializeField] Text saveBannerText;

        const string WildBondId = "wild_abyssal_01";
        const string WildBondDefId = "abyssal_executioner";

        GameSession _session;
        bool _isOpen;
        int _selectedCompanionIndex;
        int _editingAutoSkillSlot;
        string _savePath;

        void Awake()
        {
            _savePath = Path.Combine(Application.persistentDataPath, "soa_sandbox_save.json");
            WireButtons();
            if (panelRoot != null) panelRoot.SetActive(false);
            if (saveBannerRoot != null) saveBannerRoot.SetActive(false);
        }

        void OnEnable()
        {
            GameBootstrap.SessionReady += BindSession;
            if (GameBootstrap.Session != null) BindSession(GameBootstrap.Session);
        }

        void OnDisable()
        {
            GameBootstrap.SessionReady -= BindSession;
        }

        void BindSession(GameSession s)
        {
            _session = s;
            if (_isOpen) RefreshAll();
        }

        void WireButtons()
        {
            if (closeBtn != null) closeBtn.onClick.AddListener(() => SetOpen(false));
            if (squadTabBtn != null) squadTabBtn.onClick.AddListener(() => ShowTab(0));
            if (mutateTabBtn != null) mutateTabBtn.onClick.AddListener(() => ShowTab(1));
            if (mapBagTabBtn != null) mapBagTabBtn.onClick.AddListener(() => ShowTab(2));

            if (unlockBaseSlotBtn != null)
                unlockBaseSlotBtn.onClick.AddListener(() =>
                {
                    if (_session == null) return;
                    if (_session.Roster.UnlockBaseSlot()) ShowSaveBanner("营地扩建成功：已解锁新驻守岗", GothicUiTheme.ReadyGreen);
                    else ShowSaveBanner("驻守岗已全部解锁（3/3）", GothicUiTheme.MutedText);
                    RefreshAll();
                });

            if (prevCompanionBtn != null) prevCompanionBtn.onClick.AddListener(() => CycleSelectedCompanion(-1));
            if (nextCompanionBtn != null) nextCompanionBtn.onClick.AddListener(() => CycleSelectedCompanion(1));

            if (bondRescueBtn != null) bondRescueBtn.onClick.AddListener(() => DoBondAction(BondAction.BattlefieldRescue));
            if (bondFeedBtn != null) bondFeedBtn.onClick.AddListener(() => DoBondAction(BondAction.EcologicalFeeding));
            if (bondDuelBtn != null) bondDuelBtn.onClick.AddListener(() => DoBondAction(BondAction.DuelRecognition));
            if (bondCompleteBtn != null) bondCompleteBtn.onClick.AddListener(DoBondComplete);
            if (reclaimCorpseBagBtn != null) reclaimCorpseBagBtn.onClick.AddListener(OnReclaimCorpseBag);

            if (saveJsonBtn != null) saveJsonBtn.onClick.AddListener(OnSaveJson);
            if (loadJsonBtn != null) loadJsonBtn.onClick.AddListener(OnLoadJson);
            if (testWarningLoadBtn != null) testWarningLoadBtn.onClick.AddListener(OnTestWarningLoad);
            if (testErrorLoadBtn != null) testErrorLoadBtn.onClick.AddListener(OnTestErrorLoad);
        }

        public void TogglePanel() => SetOpen(!_isOpen);

        public void SetOpen(bool open)
        {
            _isOpen = open;
            if (panelRoot != null) panelRoot.SetActive(open);
            if (inputSystem != null) inputSystem.InputBlocked = open;
            if (open)
            {
                ShowTab(0);
                RefreshAll();
            }
        }

        void ShowTab(int tabIndex)
        {
            if (squadTabRoot != null) squadTabRoot.SetActive(tabIndex == 0);
            if (mutateTabRoot != null) mutateTabRoot.SetActive(tabIndex == 1);
            if (mapBagTabRoot != null) mapBagTabRoot.SetActive(tabIndex == 2);
            RefreshAll();
        }

        List<CompanionInstance> GetAllCompanions()
        {
            var list = new List<CompanionInstance>();
            if (_session == null) return list;
            foreach (var c in _session.Roster.All()) list.Add(c);
            return list;
        }

        CompanionInstance GetSelectedCompanion()
        {
            var all = GetAllCompanions();
            if (all.Count == 0) return null;
            _selectedCompanionIndex = Mathf.Clamp(_selectedCompanionIndex, 0, all.Count - 1);
            return all[_selectedCompanionIndex];
        }

        void CycleSelectedCompanion(int delta)
        {
            var all = GetAllCompanions();
            if (all.Count == 0) return;
            _selectedCompanionIndex = (_selectedCompanionIndex + delta + all.Count) % all.Count;
            RefreshAll();
        }

        public void RefreshAll()
        {
            if (_session == null) return;
            RefreshSquadTab();
            RefreshMutateTab();
            RefreshMapBagTab();
        }

        // ======================= SQUAD 页 =======================

        void RefreshSquadTab()
        {
            if (activeSlotsContainer == null || baseSlotsContainer == null) return;
            ClearChildren(activeSlotsContainer);
            ClearChildren(baseSlotsContainer);

            var r = _session.Roster;
            var selected = GetSelectedCompanion();

            // 2 个出战随行槽位
            for (int i = 0; i < r.ActiveSlots; i++)
            {
                int slotIdx = i;
                var c = i < r.Active.Count ? r.Active[i] : null;
                bool isSel = c != null && c == selected;
                bool isFusionPartner = c != null && _session.Fusion.Partner == c;

                string label = c == null
                    ? $"[出战槽 {i + 1}] 空位"
                    : $"{_session.Db.Companion(c.defId).nameZh} · 阶位 {c.tier}\nHP {c.hp:0}/{c.maxHp:0} | 稳定 {c.geneStability:0}%{(isFusionPartner ? " ★融合对象" : "")}";

                var btn = GothicUiTheme.CreateButton(
                    $"ActiveSlot_{i}", activeSlotsContainer, label, 22,
                    Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 88f),
                    isSel ? GothicUiTheme.ParchmentCard : GothicUiTheme.CardBg,
                    isSel ? GothicUiTheme.GoldTrim : GothicUiTheme.IronBorder,
                    out _);
                AddLayoutHeight(btn.gameObject, 88f);
                btn.onClick.AddListener(() =>
                {
                    if (c == null) return;
                    var all = GetAllCompanions();
                    _selectedCompanionIndex = all.IndexOf(c);
                    _session.SelectFusionPartner(c);
                    RefreshAll();
                });
            }

            // 3 个安全屋驻守槽位
            for (int i = 0; i < r.BaseSlotsMax; i++)
            {
                int baseIdx = i;
                bool unlocked = i < r.UnlockedBaseSlots;
                string roleName = FormatBaseRole(r.BaseSlotRole(i));
                var c = unlocked ? r.GetBaseSlot(i) : null;

                string label;
                if (!unlocked) label = $"[驻守岗 {i + 1} · {roleName}] 未解锁（点击扩建解锁）";
                else if (c == null) label = $"[驻守岗 {i + 1} · {roleName}] 空闲（点击将随行末位调入留守）";
                else label = $"[{roleName}] {_session.Db.Companion(c.defId).nameZh} HP {c.hp:0}/{c.maxHp:0} {(c.criticallyInjured ? "【重伤】" : "")}\n点击换入随行 / 疗养";

                var btn = GothicUiTheme.CreateButton(
                    $"BaseSlot_{i}", baseSlotsContainer, label, 20,
                    Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 74f),
                    unlocked ? GothicUiTheme.CardBg : GothicUiTheme.ObsidianBg,
                    unlocked ? GothicUiTheme.IronBorder : new Color(0.22f, 0.2f, 0.2f, 1f),
                    out _);
                AddLayoutHeight(btn.gameObject, 74f);
                btn.onClick.AddListener(() =>
                {
                    if (!unlocked) return;
                    if (c == null)
                    {
                        if (r.Active.Count > 1)
                            r.SwapActiveWithBase(r.Active.Count - 1, baseIdx);
                    }
                    else
                    {
                        if (r.BaseSlotRole(baseIdx) == "infirmary" && c.criticallyInjured)
                        {
                            Infirmary.Treat(c, 5f, 30f);
                            ShowSaveBanner($"疗养岗救治 {_session.Db.Companion(c.defId).nameZh}：HP {c.hp:0}/{c.maxHp:0}", GothicUiTheme.ReadyGreen);
                        }
                        else if (r.Active.Count < r.ActiveSlots)
                        {
                            r.MoveBaseToActive(baseIdx);
                        }
                        else
                        {
                            r.SwapActiveWithBase(0, baseIdx);
                        }
                    }
                    RefreshAll();
                });
            }

            // EQUIPPED AUTO-SKILLS（2 个随行伙伴自动招式槽位更换）
            if (autoSkillsContainer == null) return;
            ClearChildren(autoSkillsContainer);
            if (selected == null)
            {
                if (autoSkillsHeaderText != null) autoSkillsHeaderText.text = "EQUIPPED AUTO-SKILLS (无选中伙伴)";
                return;
            }

            var compDef = _session.Db.Companion(selected.defId);
            if (autoSkillsHeaderText != null)
                autoSkillsHeaderText.text = $"EQUIPPED AUTO-SKILLS · {compDef.nameZh}（AI 自动释放，点槽位可替换）";

            int displaySlots = Mathf.Min(2, Mathf.Max(1, selected.loadout.Count));
            for (int i = 0; i < displaySlots; i++)
            {
                int slotIdx = i;
                string skId = i < selected.loadout.Count ? selected.loadout[i] : "";
                var skDef = !string.IsNullOrEmpty(skId) ? _session.Db.Skill(skId) : null;
                var prog = !string.IsNullOrEmpty(skId) ? selected.GetSkill(skId) : null;
                bool editing = _editingAutoSkillSlot == slotIdx;

                string txt = skDef != null
                    ? $"[AUTO-SKILL 槽 {i + 1}] {skDef.nameZh} ({skDef.category}) · {prog?.stage}"
                    : $"[AUTO-SKILL 槽 {i + 1}] 未装备";

                var btn = GothicUiTheme.CreateButton(
                    $"EquippedAuto_{i}", autoSkillsContainer, txt, 20,
                    Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 58f),
                    editing ? GothicUiTheme.ParchmentCard : GothicUiTheme.CardBg,
                    editing ? GothicUiTheme.GoldTrim : GothicUiTheme.IronBorder,
                    out _);
                AddLayoutHeight(btn.gameObject, 58f);
                btn.onClick.AddListener(() =>
                {
                    _editingAutoSkillSlot = slotIdx;
                    RefreshAll();
                });
            }

            // 已学会的全部自动招式候选列表（点击换入当前选中的槽位）
            foreach (var sp in selected.skills)
            {
                var skDef = _session.Db.Skill(sp.skillId);
                bool alreadyInSlot = selected.loadout.Contains(sp.skillId);
                string btnLabel = $"已学会：{skDef.nameZh} [{sp.stage}] {(alreadyInSlot ? "（已装备）" : $"→ 换入槽 {_editingAutoSkillSlot + 1}")}";
                var btn = GothicUiTheme.CreateButton(
                    $"Learned_{sp.skillId}", autoSkillsContainer, btnLabel, 18,
                    Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 48f),
                    alreadyInSlot ? GothicUiTheme.ObsidianBg : GothicUiTheme.CardBg,
                    GothicUiTheme.IronBorder,
                    out _);
                AddLayoutHeight(btn.gameObject, 48f);
                btn.onClick.AddListener(() =>
                {
                    ReplaceAutoSkillInSlot(selected, _editingAutoSkillSlot, sp.skillId);
                    RefreshAll();
                });
            }
        }

        void ReplaceAutoSkillInSlot(CompanionInstance c, int slotIndex, string newSkillId)
        {
            if (c == null || _session == null) return;
            var next = new List<string>(c.loadout);
            int existingIdx = next.IndexOf(newSkillId);
            if (slotIndex < next.Count)
            {
                if (existingIdx >= 0 && existingIdx != slotIndex)
                {
                    // 互换顺序
                    string tmp = next[slotIndex];
                    next[slotIndex] = newSkillId;
                    next[existingIdx] = tmp;
                }
                else
                {
                    next[slotIndex] = newSkillId;
                }
            }
            else if (existingIdx < 0)
            {
                next.Add(newSkillId);
            }

            if (c.TrySetLoadout(next, _session.Db.Raw.roster.maxLoadoutSlots))
                ShowSaveBanner($"已更新自动招式链：{string.Join(" / ", next)}", GothicUiTheme.GoldTrim);
        }

        // ======================= EVOLVE / MUTATE 页 =======================

        void RefreshMutateTab()
        {
            var c = GetSelectedCompanion();
            if (c == null)
            {
                if (targetCompanionTitle != null) targetCompanionTitle.text = "无可用伙伴";
                return;
            }

            var def = _session.Db.Companion(c.defId);
            if (targetCompanionTitle != null)
                targetCompanionTitle.text = $"{def.nameZh} ({def.nameEn}) · 阶位 {c.tier} | 好感 {c.affinity:0}";
            if (targetCompanionPortrait != null)
            {
                var sp = ConceptArtRegistry.Current != null ? ConceptArtRegistry.Current.GetPortraitSprite(c.defId) : null;
                targetCompanionPortrait.sprite = sp;
                targetCompanionPortrait.color = sp != null ? Color.white : GothicUiTheme.ParchmentCard;
            }

            // 基因稳定度 / 排异风险条
            float stabRatio = Mathf.Clamp01(c.geneStability / CompanionInstance.MaxStability);
            float riskPct = 100f - stabRatio * 100f;
            if (stabilityFillBar != null)
            {
                stabilityFillBar.fillAmount = stabRatio;
                stabilityFillBar.color = riskPct >= 60f ? GothicUiTheme.ErrorCrimson
                    : (riskPct >= 30f ? GothicUiTheme.WarningAmber : GothicUiTheme.ReadyGreen);
            }
            if (stabilityRiskText != null)
            {
                string state = riskPct >= 60f ? "高危 UNSTABLE" : (riskPct >= 30f ? "警戒 CAUTION" : "稳定 STABLE");
                stabilityRiskText.text = $"基因稳定度 {c.geneStability:0}%  |  排异风险值 {riskPct:0}% ({state})";
            }

            // 背包领主活性器官列表（接入真实库存 Inventory.OrganCount 与 DevourOrganFromBackpack / NoStock）
            if (organsListContainer != null)
            {
                ClearChildren(organsListContainer);
                foreach (var organ in _session.Db.Raw.organs)
                {
                    int stock = _session.Inventory.OrganCount(organ.id);
                    var check = stock < 1 ? DevourResult.NoStock : c.CanDevour(organ);
                    string statusTag = check == DevourResult.Ok ? $"库存 {stock} · 可吞噬 (-{organ.stabilityCost:0}% 稳定)"
                        : check == DevourResult.NoStock ? "库存 0 · 器官库存不足"
                        : $"库存 {stock} · {check}";
                    string txt = $"[器官] {organ.nameZh} → 授予 {organ.grantsSkillId}\n需求阶位 {organ.requiredTier} | {statusTag}";
                    var btn = GothicUiTheme.CreateButton(
                        $"Organ_{organ.id}", organsListContainer, txt, 19,
                        Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 64f),
                        check == DevourResult.Ok ? GothicUiTheme.ParchmentCard : GothicUiTheme.ObsidianBg,
                        check == DevourResult.Ok ? GothicUiTheme.FusionAmber : GothicUiTheme.IronBorder,
                        out _);
                    AddLayoutHeight(btn.gameObject, 64f);
                    var organId = organ.id;
                    var organName = organ.nameZh;
                    btn.onClick.AddListener(() =>
                    {
                        var r = _session.DevourOrganFromBackpack(c, organId);
                        if (r == DevourResult.Ok)
                        {
                            CombatFeedbackBus.RaiseCurrencyChanged();
                            ShowSaveBanner($"吞噬成功：{organName}！已消耗库存 1，解锁新自动招式与外观部件", GothicUiTheme.ReadyGreen);
                        }
                        else if (r == DevourResult.NoStock)
                        {
                            ShowSaveBanner($"器官库存不足：{organName}（击败对应首领或找回遗骸行囊后可获取）", GothicUiTheme.ErrorCrimson);
                        }
                        else
                        {
                            ShowSaveBanner($"无法吞噬 {organName}：{r}（器官已保留在行囊中）", GothicUiTheme.WarningAmber);
                        }
                        RefreshAll();
                    });
                }
            }

            // 生态投喂列表（接入真实库存 Inventory.MaterialCount 与 FeedCompanionFromInventory / NoStock）
            if (foodsListContainer != null)
            {
                ClearChildren(foodsListContainer);
                var diet = _session.Db.Diet(def.dietGroup);
                int shown = 0;
                foreach (var food in _session.Db.Raw.foods)
                {
                    if (shown++ >= 6) break;
                    int stock = _session.Inventory.MaterialCount(food.id);
                    var outcome = BondingService.Classify(diet, food);
                    string tag = outcome == FeedOutcome.Preferred ? "喜好"
                        : outcome == FeedOutcome.Rejected ? "禁忌排异!"
                        : outcome == FeedOutcome.Accepted ? "接受" : "中性";
                    Color border = stock <= 0 ? GothicUiTheme.IronBorder
                        : outcome == FeedOutcome.Preferred ? GothicUiTheme.ReadyGreen
                        : outcome == FeedOutcome.Rejected ? GothicUiTheme.ErrorCrimson : GothicUiTheme.IronBorder;

                    var btn = GothicUiTheme.CreateButton(
                        $"Food_{food.id}", foodsListContainer, $"投喂 {food.nameZh} [{tag}]  ·  库存 {stock}", 18,
                        Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 48f),
                        stock > 0 ? GothicUiTheme.CardBg : GothicUiTheme.ObsidianBg, border, out _);
                    AddLayoutHeight(btn.gameObject, 48f);
                    var foodId = food.id;
                    var foodName = food.nameZh;
                    btn.onClick.AddListener(() =>
                    {
                        var res = _session.FeedCompanionFromInventory(c, foodId);
                        if (res == FeedOutcome.NoStock)
                        {
                            ShowSaveBanner($"材料/食物库存不足：{foodName}（当前库存 0）", GothicUiTheme.ErrorCrimson);
                        }
                        else
                        {
                            CombatFeedbackBus.RaiseCurrencyChanged();
                            Color col = res == FeedOutcome.Rejected ? GothicUiTheme.ErrorCrimson : GothicUiTheme.ReadyGreen;
                            ShowSaveBanner($"投喂 {foodName} → {res}（好感 {c.affinity:0} / 稳定 {c.geneStability:0}% / 剩余库存 {_session.Inventory.MaterialCount(foodId)}）", col);
                        }
                        RefreshAll();
                    });
                }
            }

            // 三步结缘印记进度（战地救援 / 生态投喂 / 强者决斗）
            var bp = _session.Bonding.Get(WildBondId, WildBondDefId);
            float req = _session.Db.Raw.bonding.resonanceRequired;
            if (bondingProgressText != null)
            {
                string s1 = bp.actionsDone.Contains(BondAction.BattlefieldRescue) ? "✓" : "○";
                string s2 = bp.actionsDone.Contains(BondAction.EcologicalFeeding) ? "✓" : "○";
                string s3 = bp.actionsDone.Contains(BondAction.DuelRecognition) ? "✓" : "○";
                bondingProgressText.text = $"三步结缘印记（目标：无常煞）共鸣 {bp.resonance:0}/{req:0}\n[{s1} 战地救援]   [{s2} 生态投喂]   [{s3} 强者决斗]";
            }
            if (bondCompleteBtn != null)
                bondCompleteBtn.interactable = _session.Bonding.IsReady(WildBondId);
        }

        void DoBondAction(BondAction action)
        {
            if (_session == null) return;
            string foodId = action == BondAction.EcologicalFeeding ? "funeral_incense" : null;
            bool ready = _session.Bonding.Apply(WildBondId, WildBondDefId, action, foodId);
            ShowSaveBanner(ready ? "三步结缘共鸣已满！可点击【缔结血契入队】" : $"已推进结缘仪式：{action}", GothicUiTheme.GoldTrim);
            RefreshAll();
        }

        void DoBondComplete()
        {
            if (_session == null) return;
            var res = _session.Bonding.Complete(WildBondId, _session.Roster, _session.NewInstanceId(), out var inst);
            if (res == AddResult.RosterFull)
                ShowSaveBanner("编制已满（请先扩建驻守岗或放归旧伙伴），结缘进度已保留", GothicUiTheme.WarningAmber);
            else
                ShowSaveBanner($"结缘成功！{inst.defId} 已加入（{res}）", GothicUiTheme.ReadyGreen);
            RefreshAll();
        }

        // ======================= MAP / BAG 行囊、跑尸取回与遭遇选关页 =======================

        void RefreshMapBagTab()
        {
            if (_session == null) return;
            var inv = _session.Inventory;
            if (bagSummaryText != null)
            {
                int totalItems = 0;
                foreach (var kv in inv.materials) totalItems += kv.Value;
                foreach (var kv in inv.organs) totalItems += kv.Value;

                var sb = new StringBuilder();
                sb.AppendLine($"魂质 (Soul Essences)：{inv.soulEssences:N0}    |    行囊物品总计：{totalItems:N0}");
                sb.AppendLine("真实库存（PlayerInventory）：");
                int listed = 0;
                foreach (var kv in inv.organs)
                {
                    if (kv.Value <= 0) continue;
                    sb.AppendLine($"  · [活性器官] {ResolveOrganName(kv.Key)} ×{kv.Value}");
                    listed++;
                }
                foreach (var kv in inv.materials)
                {
                    if (kv.Value <= 0) continue;
                    sb.AppendLine($"  · [材料/食物] {ResolveFoodName(kv.Key)} ×{kv.Value}");
                    listed++;
                }
                if (listed == 0)
                    sb.AppendLine("  · 行囊暂无材料与活性器官（通关遭遇后自动入账）");
                bagSummaryText.text = sb.ToString();
            }

            // 遗骸行囊（PendingCorpseBag）状态与找回按钮
            var bag = _session.PendingCorpseBag;
            if (corpseBagStatusText != null)
            {
                if (bag.pending)
                {
                    string encName = ResolveEncounterName(bag.encounterId);
                    corpseBagStatusText.text = $"⚠ 遗骸行囊待取回（{encName}）：魂质 +{bag.contents.soulEssence}，道具 {bag.contents.items.Count} 种";
                    corpseBagStatusText.color = GothicUiTheme.WarningAmber;
                }
                else
                {
                    corpseBagStatusText.text = "遗骸行囊：当前无待取回遗物";
                    corpseBagStatusText.color = GothicUiTheme.MutedText;
                }
            }
            if (reclaimCorpseBagBtn != null)
                reclaimCorpseBagBtn.interactable = bag.pending;

            if (encounterSelectContainer == null) return;
            ClearChildren(encounterSelectContainer);
            foreach (var enc in _session.Db.Raw.encounters)
            {
                bool cleared = _session.World.IsEncounterCleared(enc.encounterId);
                bool zoneUnlocked = _session.World.IsZoneUnlocked(enc.zoneId);
                bool outpostLit = _session.World.unlockedSafehouses.Contains(enc.encounterId);

                string cond = enc.clearCondition == EncounterClearCondition.SurviveDuration
                    ? $"存活 {enc.clearDuration:0}s"
                    : (enc.clearCondition == EncounterClearCondition.BossDefeated ? "击败首领" : "清空波次");
                string clearTag = cleared ? " [已通关 ✓]" : " [未通关]";
                string zoneTag = zoneUnlocked ? "区域已解锁" : "区域未解锁(调试可入)";
                string outpostTag = enc.isSafehouseOutpost ? (outpostLit ? " ★前哨已点亮" : " ★安全屋前哨") : "";
                string btnText = $"{enc.nameZh}{clearTag}{outpostTag}\n波次 {enc.waves.Count} | {cond} | {zoneTag} → [出战]";

                var btn = GothicUiTheme.CreateButton(
                    $"Deploy_{enc.encounterId}", encounterSelectContainer, btnText, 19,
                    Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 82f),
                    cleared ? GothicUiTheme.ParchmentCard : (zoneUnlocked ? GothicUiTheme.CardBg : GothicUiTheme.ObsidianBg),
                    cleared ? GothicUiTheme.ReadyGreen : (zoneUnlocked ? GothicUiTheme.GoldTrim : GothicUiTheme.IronBorder),
                    out _);
                AddLayoutHeight(btn.gameObject, 82f);
                string targetEncId = enc.encounterId;
                btn.onClick.AddListener(() =>
                {
                    SetOpen(false);
                    if (encounterRunner != null) encounterRunner.StartEncounter(targetEncId);
                });
            }
        }

        void OnReclaimCorpseBag()
        {
            if (_session == null) return;
            if (_session.ReclaimCorpseBag())
            {
                CombatFeedbackBus.RaiseCurrencyChanged();
                ShowSaveBanner("已成功找回遗骸行囊！遗落的魂质与战利品已全部并入库存", GothicUiTheme.ReadyGreen);
            }
            else
            {
                ShowSaveBanner("当前没有待取回的遗骸行囊", GothicUiTheme.MutedText);
            }
            RefreshAll();
        }

        string ResolveEncounterName(string encId)
        {
            if (string.IsNullOrEmpty(encId)) return "未知区域";
            try { return _session.Db.Encounter(encId).nameZh; }
            catch { return encId; }
        }

        string ResolveOrganName(string id)
        {
            try { return _session.Db.Organ(id).nameZh; }
            catch { return id; }
        }

        string ResolveFoodName(string id)
        {
            try { return _session.Db.Food(id).nameZh; }
            catch { return id; }
        }

        // ======================= 存档与校验反馈 =======================

        void OnSaveJson()
        {
            if (_session == null) return;
            string json = SaveSystem.ToJson(_session, true);
            File.WriteAllText(_savePath, json, Encoding.UTF8);
            ShowSaveBanner($"存档成功（{json.Length} bytes）→ {_savePath}", GothicUiTheme.ReadyGreen);
        }

        void OnLoadJson()
        {
            if (_session == null) return;
            if (!File.Exists(_savePath))
            {
                ShowSaveBanner("尚未找到本地存档文件，请先点击【保存存档】", GothicUiTheme.WarningAmber);
                return;
            }
            string json = File.ReadAllText(_savePath, Encoding.UTF8);
            ApplyLoadJson(json);
        }

        void OnTestWarningLoad()
        {
            if (_session == null) return;
            // 构造一份含局部脏数据（未知生态区）的存档 JSON，用于验证 Warning 隔离恢复提示条
            string json = SaveSystem.ToJson(_session, false).Replace("\"zone1_rust_overpass\"", "\"zone_corrupted_test\"");
            ApplyLoadJson(json);
        }

        void OnTestErrorLoad()
        {
            if (_session == null) return;
            // 构造一份致命损坏的 JSON，用于验证 Error 拒绝覆盖提示条
            ApplyLoadJson("{\"version\": 999, \"corrupted\": true}");
        }

        void ApplyLoadJson(string json)
        {
            var result = SaveSystem.LoadFromJson(json, _session, _session.Db);
            if (!result.Loaded || result.HasErrors)
            {
                var errs = result.Errors;
                var sb = new StringBuilder();
                sb.Append($"读档失败 [Errors: {errs.Count}]（已保护当前会话未被覆盖）：");
                for (int i = 0; i < Mathf.Min(2, errs.Count); i++)
                    sb.Append($" ({errs[i].Code}) {errs[i].Message};");
                ShowSaveBanner(sb.ToString(), GothicUiTheme.ErrorCrimson);
                return;
            }

            // 读档成功后通过 RestoreAndNotify 同步序章横幅与开放世界解锁监听者
            _session.Prologue.RestoreAndNotify(_session.Prologue.Phase);
            if (combatHud != null) combatHud.RefreshCurrency();

            var warns = result.Warnings;
            if (warns.Count > 0)
            {
                var sb = new StringBuilder();
                sb.Append($"读档完成 [Warnings: {warns.Count}]（脏数据已隔离跳过）：");
                for (int i = 0; i < Mathf.Min(2, warns.Count); i++)
                    sb.Append($" ({warns[i].Code}) {warns[i].Message};");
                ShowSaveBanner(sb.ToString(), GothicUiTheme.WarningAmber);
            }
            else
            {
                ShowSaveBanner("读档校验通过 [Errors: 0 / Warnings: 0]，状态与序章阶段已同步恢复", GothicUiTheme.ReadyGreen);
            }
            RefreshAll();
        }

        void ShowSaveBanner(string msg, Color color)
        {
            if (saveBannerRoot != null) saveBannerRoot.SetActive(true);
            if (saveBannerText != null) saveBannerText.text = msg;
            if (saveBannerBg != null)
            {
                var bg = Color.Lerp(GothicUiTheme.ObsidianBg, color, 0.35f);
                bg.a = 0.96f;
                saveBannerBg.color = bg;
            }
            Debug.Log("[SOA SaveUI] " + msg);
        }

        static string FormatBaseRole(string role)
        {
            switch (role)
            {
                case "perimeter": return "外围警戒岗";
                case "secretion": return "素材分泌岗";
                case "infirmary": return "伤病疗养岗";
                default: return role;
            }
        }

        static void ClearChildren(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }

        static void AddLayoutHeight(GameObject go, float height)
        {
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
        }
    }
}
