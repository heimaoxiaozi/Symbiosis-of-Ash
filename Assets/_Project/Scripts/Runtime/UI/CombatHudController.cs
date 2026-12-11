using System;
using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Data;
using SOA.Core.Narrative;
using UnityEngine;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// 正式暗黑哥特 9:16 竖屏战斗主界面控制器（参照 UI_Combat_HUD_Spec）：
    /// - UI-01 左上角：主角【烬 / Ash】头像框、HP 条、Sanity 条 + sanityMaxPenalty 侵蚀段；
    /// - UI-02 右上角：魂质（Soul Essences）与变异提取物（Mutagenic Extracts）计数器 + 安全屋面板开关；
    /// - 顶部中央：序章五阶段状态横幅（订阅 ProloguePhaseChanged / PrologueCompleted，兼容读档 RestoreAndNotify）；
    /// - UI-03 中央：目标弱点锁定准星（TARGET_CRITICAL）；
    /// - UI-04 / UI-05 左下角：哨音召回/集火按钮、一键蹲伏（Cover）按钮、准星偏转摇杆；
    /// - UI-06 / UI-07 右下角：普攻射击键、Burst 连携大招键（I/II/III → Full Burst）、2 个随行伙伴自动招式（EQUIPPED AUTO-SKILLS）冷却监视槽（纯展示不可点击）。
    /// </summary>
    public class CombatHudController : MonoBehaviour
    {
        [Serializable]
        public class AutoSkillMonitorSlot
        {
            public GameObject root;
            public Text titleText;
            public Text statusText;
            public Image cooldownFill;
            public Image borderGlow;
        }

        [Header("核心场景引用")]
        [SerializeField] PlayerActor player;
        [SerializeField] CompanionAgent[] companions;
        [SerializeField] EncounterRunner encounterRunner;
        [SerializeField] SafehousePanelController safehousePanel;
        [SerializeField] Camera worldCamera;

        [Header("UI-01 主角状态")]
        [SerializeField] Image ashPortraitImage;
        [SerializeField] Image hpFill;
        [SerializeField] Image hpBufferFill; // 受击后的延迟缓冲残影条（位于血条下层）
        [SerializeField] Text hpText;
        [SerializeField] Image sanityFill;
        [SerializeField] RectTransform sanityPenaltyOverlay;
        [SerializeField] Text sanityText;
        [SerializeField] Text corruptionBadgeText;
        [Tooltip("战斗 HUD 是否显示 SAN 条与侵蚀等级徽章。默认关闭：左上状态区只留 HP，视觉重心给首领血条 / 波次 / Burst。\n" +
                 "只影响显示，理智与侵蚀的数据、规则、事件照常运作；打开即恢复原布局。")]
        [SerializeField] bool showSanityAndCorruption = false;

        [Header("UI-02 货币与安全屋切换")]
        [SerializeField] Text soulEssenceText;
        [SerializeField] Text mutagenicExtractText;
        [SerializeField] Button safehouseToggleBtn;

        [Header("顶部序章横幅")]
        [SerializeField] GameObject prologueBannerRoot;
        [SerializeField] Text prologueBannerTitle;
        [SerializeField] Text prologueBannerSub;
        [SerializeField] Button prologueAdvanceDebugBtn;

        [Header("顶部遭遇与波次进度条")]
        [SerializeField] GameObject encounterBarRoot;
        [SerializeField] Text encounterNameText;
        [SerializeField] Text waveProgressText;
        [SerializeField] Button retreatBtn;

        [Header("遗骸行囊（PendingCorpseBag）提示条")]
        [SerializeField] GameObject corpseBagBannerRoot;
        [SerializeField] Text corpseBagBannerText;
        [SerializeField] Button corpseBagReclaimBtn;

        [Header("UI-03 弱点锁定准星")]
        [SerializeField] RectTransform weakPointReticleRoot;
        [SerializeField] Image weakPointReticleRing;
        [SerializeField] Text weakPointCritLabel;
        [SerializeField] Button weakPointTapBtn;

        [Header("UI-04/05 哨音与一键蹲伏")]
        [SerializeField] Button whistleBtn;
        [SerializeField] Text whistleBtnLabel;
        [SerializeField] Button coverBtn;              // 一键全队蹲伏 / 起身（原翻滚键位复用）
        [SerializeField] Image coverStateOverlay;      // 蹲伏时的状态高亮覆盖

        [Header("UI-06/07 Burst 连携 / 普攻 / 伙伴自动招式监视槽")]
        [SerializeField] Button basicAttackBtn;
        [SerializeField] Button burstBtn;
        [SerializeField] Image burstGaugeFill;
        [SerializeField] Image burstRingBorder;
        [SerializeField] Text burstStageLabel;
        [SerializeField] Image[] burstStagePips;       // I / II / III 分阶指示灯（点亮=已触发该段）
        [Header("小队分阶 Burst（每人固定担当 I / II / III，按顺序接力）")]
        [SerializeField] Button[] burstOwnerButtons;   // [0]=I [1]=II [2]=III，担当者由 Core 的 BurstOwnerOf 决定
        [SerializeField] Text[] burstOwnerLabels;
        [SerializeField] Image[] burstOwnerFrames;
        [Header("三角色头像状态槽（与分阶 Burst 按钮同一张卡，下标同为 I / II / III 阶位）")]
        [SerializeField] Image[] burstOwnerPortraits;  // 头像：从正式立绘按 rig.head 截取
        [SerializeField] Image[] burstOwnerRings;      // Burst 充能环（Filled Radial）：轮到的那张卡显示共享能量
        [SerializeField] Image[] burstOwnerHpFills;    // 角色 HP 条
        [SerializeField] GameObject fullBurstBanner;    // Full Burst 增伤状态横幅
        [SerializeField] Text fullBurstBannerText;
        [SerializeField] AutoSkillMonitorSlot[] companionAutoSkillSlots;

        [Header("全队共享掩体血条（CoverState）")]
        [SerializeField] GameObject coverBarRoot;
        [SerializeField] Image coverBarFill;
        [SerializeField] Text coverBarLabel;

        [Header("首领 / 精英敌人血条（上半屏纵深）")]
        [SerializeField] GameObject bossBarRoot;
        [SerializeField] Image bossBarFill;
        [SerializeField] Text bossBarNameText;

        [Header("事件提示条与预警脉冲")]
        [SerializeField] GameObject toastRoot;
        [SerializeField] Text toastText;
        [SerializeField] Image toastBg;
        [SerializeField] Image weakPointPulseOverlay;

        GameSession _session;
        EnemyActor _lockedWeakPointEnemy;
        float _hpBuffer = 1f;
        float _toastTimer;
        float _weakPointPulseTimer;
        AudioSource _alertAudio;
        AudioClip _weakPointClip;
        string _currentPortraitKey;

        /// <summary>
        /// 精简左上状态区：隐藏 SAN 条（含侵蚀扣上限段）与侵蚀等级徽章，并把状态框收矮、HP 条垂直居中。
        /// 纯表现开关（showSanityAndCorruption），不改任何数据与规则；节点只是停用，打开开关即原样恢复。
        /// </summary>
        void ApplyVitalsLayout()
        {
            var sanBg = sanityFill != null ? sanityFill.transform.parent as RectTransform : null;
            var corrBadge = corruptionBadgeText != null ? corruptionBadgeText.transform.parent as RectTransform : null;
            if (sanBg != null) sanBg.gameObject.SetActive(showSanityAndCorruption);
            if (corrBadge != null) corrBadge.gameObject.SetActive(showSanityAndCorruption);
            if (showSanityAndCorruption || hpFill == null) return;

            var hpBg = hpFill.transform.parent as RectTransform;
            var panel = hpBg != null ? hpBg.parent as RectTransform : null;
            // 血条已移到底部“队伍总血量”时不再套左上状态框的精简布局
            if (panel == null || panel.name != "UI01_VitalsSanity") return;
            // 参考图的紧凑状态框：小头像 + 一条短血条（不再横跨半屏），与顶部波次条留出间距
            const float compactHeight = 108f, compactWidth = 372f, portraitSize = 92f, barH = 40f;
            panel.sizeDelta = new Vector2(compactWidth, compactHeight);
            if (ashPortraitImage != null)
            {
                var prt = ashPortraitImage.rectTransform;
                prt.sizeDelta = new Vector2(portraitSize, portraitSize);
                prt.anchoredPosition = new Vector2(8f, 0f);
                foreach (var t in prt.GetComponentsInChildren<Text>(true)) t.fontSize = Mathf.Min(t.fontSize, 22);
            }
            float barX = 8f + portraitSize + 10f;
            hpBg.anchoredPosition = new Vector2(barX, -(compactHeight - barH) * 0.5f);
            hpBg.sizeDelta = new Vector2(-(barX + 12f), barH);
            if (hpText != null) hpText.fontSize = Mathf.Min(hpText.fontSize, 22);
        }

        void Awake()
        {
            if (worldCamera == null) worldCamera = Camera.main;
            ApplyVitalsLayout();
            ApplyProceduralSprites();
            InitAlertAudio();
            WireButtons();
            if (weakPointReticleRoot != null) weakPointReticleRoot.gameObject.SetActive(false);
            if (toastRoot != null) toastRoot.SetActive(false);
            if (weakPointPulseOverlay != null) weakPointPulseOverlay.color = new Color(0.95f, 0.15f, 0.15f, 0f);
        }

        void InitAlertAudio()
        {
            _alertAudio = gameObject.GetComponent<AudioSource>();
            if (_alertAudio == null) _alertAudio = gameObject.AddComponent<AudioSource>();
            _alertAudio.playOnAwake = false;
            _alertAudio.spatialBlend = 0f;
            _alertAudio.volume = 0.25f;

            // 程序化合成简短弱点预警提示音（无需外部音频文件）
            int sr = 22050;
            int samples = sr / 6; // ~0.16s
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Exp(-t * 18f);
                data[i] = (Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * 1320f * t) * 0.4f) * env;
            }
            _weakPointClip = AudioClip.Create("WeakPointPing", samples, 1, sr, false);
            _weakPointClip.SetData(data, 0);
        }

        void ApplyProceduralSprites()
        {
            if (weakPointReticleRing != null)
            {
                var kr = KenneySprites.Get("reticle");                       // Kenney 发光准星（CC0）；缺图回退程序化哥特准星
                if (kr != null) weakPointReticleRing.sprite = kr;
                else if (!RuntimeSpriteFactory.IsUsable(weakPointReticleRing.sprite))
                    weakPointReticleRing.sprite = RuntimeSpriteFactory.GetGothicReticleSprite(512);
            }
            if (burstBtn != null)
            {
                var baseImg = burstBtn.GetComponent<Image>();
                if (baseImg != null && !RuntimeSpriteFactory.IsUsable(baseImg.sprite))
                    baseImg.sprite = RuntimeSpriteFactory.GetCircleSprite(512, 0f);
            }
            if (burstGaugeFill != null && !RuntimeSpriteFactory.IsUsable(burstGaugeFill.sprite))
                burstGaugeFill.sprite = RuntimeSpriteFactory.GetCircleSprite(512, 0f);
            if (burstRingBorder != null && !RuntimeSpriteFactory.IsUsable(burstRingBorder.sprite))
                burstRingBorder.sprite = RuntimeSpriteFactory.GetCircleSprite(512, 0.14f);
        }

        void OnEnable()
        {
            GameBootstrap.SessionReady += BindSession;
            CombatFeedbackBus.CurrencyChanged += RefreshCurrency;
            CombatFeedbackBus.BossEntranceRequested += OnBossEntrance;
            if (GameBootstrap.Session != null) BindSession(GameBootstrap.Session);
        }

        void OnDisable()
        {
            GameBootstrap.SessionReady -= BindSession;
            CombatFeedbackBus.CurrencyChanged -= RefreshCurrency;
            CombatFeedbackBus.BossEntranceRequested -= OnBossEntrance;
            UnbindSession();
        }

        void WireButtons()
        {
            if (safehouseToggleBtn != null)
                safehouseToggleBtn.onClick.AddListener(() => { if (safehousePanel != null) safehousePanel.TogglePanel(); });
            if (whistleBtn != null)
                whistleBtn.onClick.AddListener(() => { if (player != null) player.ToggleWhistle(); });
            if (coverBtn != null)
                coverBtn.onClick.AddListener(() => { if (player != null) player.ToggleCover(); });
            if (basicAttackBtn != null)
                basicAttackBtn.onClick.AddListener(() => { if (player != null) player.TriggerBasicShot(); });
            if (burstBtn != null)
                burstBtn.onClick.AddListener(() => { if (player != null) player.PressFullBurst(); }); // FULL BURST 单键：全队三段齐发
            if (burstOwnerButtons != null)
            {
                for (int i = 0; i < burstOwnerButtons.Length; i++)
                {
                    if (burstOwnerButtons[i] == null) continue;
                    var stage = (BurstStage)(i + 1);
                    burstOwnerButtons[i].onClick.AddListener(() =>
                    {
                        if (player == null || _session == null) return;
                        var owner = _session.BurstOwnerOf(stage); // 点击时再解析：随行编队可能已变化
                        if (owner != null) player.PressBurstBy(owner);
                    });
                }
            }
            if (weakPointTapBtn != null)
                weakPointTapBtn.onClick.AddListener(() =>
                {
                    if (player != null && _lockedWeakPointEnemy != null && _lockedWeakPointEnemy.IsAlive)
                        player.TriggerWeakPointShot(_lockedWeakPointEnemy);
                });
            if (prologueAdvanceDebugBtn != null)
                prologueAdvanceDebugBtn.onClick.AddListener(() =>
                {
                    if (_session != null && !_session.Prologue.Advance())
                        ShowToast("序章已完成：开放世界已解锁", GothicUiTheme.GoldTrim);
                });
            if (retreatBtn != null)
                retreatBtn.onClick.AddListener(() =>
                {
                    if (encounterRunner != null) encounterRunner.TriggerRetreat();
                });
            if (corpseBagReclaimBtn != null)
                corpseBagReclaimBtn.onClick.AddListener(() =>
                {
                    if (_session != null && _session.ReclaimCorpseBag())
                    {
                        RefreshCurrency();
                        ShowToast("已找回遗骸行囊！全部遗落战利品已入账库存", GothicUiTheme.ReadyGreen);
                    }
                });
        }

        void BindSession(GameSession s)
        {
            UnbindSession();
            _session = s;
            if (_session == null) return;

            _session.Bus.Subscribe<ProloguePhaseChanged>(OnProloguePhaseChanged);
            _session.Bus.Subscribe<PrologueCompleted>(OnPrologueCompleted);
            _session.Bus.Subscribe<StanceChanged>(OnStanceChanged);
            _session.Bus.Subscribe<CoverShattered>(OnCoverShattered);
            _session.Bus.Subscribe<CoverTierChanged>(OnCoverTierChanged);
            _session.Bus.Subscribe<BurstStageAdvanced>(OnBurstStageAdvanced);
            _session.Bus.Subscribe<FullBurstTriggered>(OnFullBurstTriggered);
            _session.Bus.Subscribe<WeakPointExposed>(OnWeakPointExposed);
            _session.Bus.Subscribe<SkillEvolved>(OnSkillEvolved);
            _session.Bus.Subscribe<CompanionSacrificed>(OnCompanionSacrificed);
            _session.Bus.Subscribe<PlayerRevived>(OnPlayerRevived);
            _session.Bus.Subscribe<OrganDevoured>(OnOrganDevoured);
            _session.Bus.Subscribe<FeedingRejected>(OnFeedingRejected);
            _session.Bus.Subscribe<WaveStarted>(OnWaveStarted);
            _session.Bus.Subscribe<WaveCleared>(OnWaveCleared);
            _session.Bus.Subscribe<SafehouseReached>(OnSafehouseReached);

            RefreshPrologueBanner(_session.Prologue.Phase);
            RefreshCurrency();
        }

        void UnbindSession()
        {
            if (_session == null) return;
            _session.Bus.Unsubscribe<ProloguePhaseChanged>(OnProloguePhaseChanged);
            _session.Bus.Unsubscribe<PrologueCompleted>(OnPrologueCompleted);
            _session.Bus.Unsubscribe<StanceChanged>(OnStanceChanged);
            _session.Bus.Unsubscribe<CoverShattered>(OnCoverShattered);
            _session.Bus.Unsubscribe<CoverTierChanged>(OnCoverTierChanged);
            _session.Bus.Unsubscribe<BurstStageAdvanced>(OnBurstStageAdvanced);
            _session.Bus.Unsubscribe<FullBurstTriggered>(OnFullBurstTriggered);
            _session.Bus.Unsubscribe<WeakPointExposed>(OnWeakPointExposed);
            _session.Bus.Unsubscribe<SkillEvolved>(OnSkillEvolved);
            _session.Bus.Unsubscribe<CompanionSacrificed>(OnCompanionSacrificed);
            _session.Bus.Unsubscribe<PlayerRevived>(OnPlayerRevived);
            _session.Bus.Unsubscribe<OrganDevoured>(OnOrganDevoured);
            _session.Bus.Unsubscribe<FeedingRejected>(OnFeedingRejected);
            _session.Bus.Unsubscribe<WaveStarted>(OnWaveStarted);
            _session.Bus.Unsubscribe<WaveCleared>(OnWaveCleared);
            _session.Bus.Unsubscribe<SafehouseReached>(OnSafehouseReached);
            _session = null;
        }

        void Update()
        {
            if (_session == null) return;
            UpdateVitals();
            UpdateEncounterProgress();
            UpdateCorpseBagBanner();
            UpdateWhistleAndCover();
            UpdateBurst();
            UpdateCoverBar();
            UpdateBossBar();
            UpdateWaveBarPresentation();
            UpdateCompanionAutoSkillMonitors();
            UpdateWeakPointReticle();

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                if (_toastTimer <= 0f && toastRoot != null) toastRoot.SetActive(false);
            }
            if (_weakPointPulseTimer > 0f && weakPointPulseOverlay != null)
            {
                _weakPointPulseTimer -= Time.unscaledDeltaTime;
                float a = Mathf.Clamp01(_weakPointPulseTimer / 0.45f) * 0.26f;
                weakPointPulseOverlay.color = new Color(0.95f, 0.12f, 0.14f, a);
            }
            SyncAshPortrait();
        }

        void SyncAshPortrait()
        {
            if (ashPortraitImage == null || _session == null) return;
            string desired = "ash";
            if (desired == _currentPortraitKey) return;
            _currentPortraitKey = desired;
            var sp = ConceptArtRegistry.Current != null ? ConceptArtRegistry.Current.GetPortraitSprite(desired) : null;
            ashPortraitImage.sprite = sp;
            ashPortraitImage.color = sp != null ? Color.white : GothicUiTheme.ParchmentCard;
        }

        void UpdateEncounterProgress()
        {
            if (encounterBarRoot == null) return;
            var wc = encounterRunner != null ? encounterRunner.ActiveWaveController : null;
            var def = encounterRunner != null ? encounterRunner.CurrentEncounterDef : null;
            bool visible = wc != null && def != null && wc.State != EncounterState.NotStarted;
            if (encounterBarRoot.activeSelf != visible) encounterBarRoot.SetActive(visible);
            if (!visible) return;

            if (encounterNameText != null && encounterNameText.text != def.nameZh)
                encounterNameText.text = def.nameZh;

            int waveNumKey = Mathf.Clamp(wc.CurrentWaveIndex + 1, 1, Mathf.Max(1, wc.TotalWaves));
            long waveKey = ((long)wc.State << 48) ^ ((long)waveNumKey << 36) ^ ((long)wc.TotalWaves << 28) ^ ((long)wc.AliveInCurrentWave << 16)
                ^ (def.clearCondition == EncounterClearCondition.SurviveDuration ? Mathf.RoundToInt(encounterRunner.RemainingSurviveSeconds() * 10f) : 0);
            if (waveProgressText != null && TextDirty(waveProgressText, waveKey))
            {
                int waveNum = waveNumKey;
                if (def.clearCondition == EncounterClearCondition.SurviveDuration)
                {
                    float remain = encounterRunner.RemainingSurviveSeconds();
                    waveProgressText.text = $"Wave {waveNum}/{wc.TotalWaves}  ·  存活倒计时 {remain:0.0}s  ·  场内 {wc.AliveInCurrentWave} 敌";
                }
                else if (wc.State == EncounterState.AwaitingWave)
                {
                    waveProgressText.text = $"WAVE {waveNum}/{wc.TotalWaves}  ·  增援接近";
                }
                else if (wc.State == EncounterState.Completed)
                {
                    waveProgressText.text = $"Wave {wc.TotalWaves}/{wc.TotalWaves}  ·  遭遇已清空";
                }
                else if (wc.State == EncounterState.Failed)
                {
                    waveProgressText.text = $"Wave {waveNum}/{wc.TotalWaves}  ·  遭遇已中止";
                }
                else
                {
                    waveProgressText.text = $"WAVE {waveNum}/{wc.TotalWaves}  ·  剩余 {wc.AliveInCurrentWave}";
                }
            }

            if (retreatBtn != null)
                retreatBtn.interactable = encounterRunner != null && encounterRunner.IsEncounterActive;
        }

        void UpdateVitals()
        {
            var p = _session.Player;
            float hpRatio = Mathf.Clamp01(p.HpRatio);
            if (hpFill != null) hpFill.fillAmount = hpRatio;
            // 受击延迟缓冲条：回血立即跟上，掉血后缓慢回落，露出一截赤橙残影强调“刚刚掉了多少血”
            if (hpBufferFill != null)
            {
                if (hpRatio >= _hpBuffer) _hpBuffer = hpRatio;
                else _hpBuffer = Mathf.MoveTowards(_hpBuffer, hpRatio, Time.deltaTime * 0.55f);
                hpBufferFill.fillAmount = _hpBuffer;
            }
            // 队伍共享血条：直接显示剩余数值（不显示百分比）
            int hpShown = Mathf.CeilToInt(Mathf.Max(0f, p.hp)), hpMaxShown = Mathf.RoundToInt(p.maxHp);
            if (TextDirty(hpText, (long)hpShown * 100000L + hpMaxShown)) hpText.text = $"队伍总血量 HP: {hpShown} / {hpMaxShown}";

            float baseMax = Mathf.Max(1f, p.baseSanityMax);
            float sanityRatio = Mathf.Clamp01(p.sanity / baseMax);
            float penaltyRatio = Mathf.Clamp01(p.sanityMaxPenalty / baseMax);
            if (sanityFill != null) sanityFill.fillAmount = sanityRatio;
            if (sanityPenaltyOverlay != null)
            {
                // 从理智条右端向左侵蚀的暗紫腐蚀段
                var amin = new Vector2(1f - penaltyRatio, 0f);
                if (sanityPenaltyOverlay.anchorMin != amin)   // 侵蚀值变了才改锚点（原来每帧写 4 个 RectTransform 属性）
                {
                    sanityPenaltyOverlay.anchorMin = amin;
                    sanityPenaltyOverlay.anchorMax = Vector2.one;
                    sanityPenaltyOverlay.offsetMin = Vector2.zero;
                    sanityPenaltyOverlay.offsetMax = Vector2.zero;
                }
                bool penOn = penaltyRatio > 0.001f;
                if (sanityPenaltyOverlay.gameObject.activeSelf != penOn) sanityPenaltyOverlay.gameObject.SetActive(penOn);
            }
            // 理智 / 侵蚀文字：只在显示的整数变化时重建字符串（原来每帧拼 2 个插值字符串）
            int sanShown = Mathf.RoundToInt(p.sanity), sanMaxShown = Mathf.RoundToInt(p.SanityMax), penShown = Mathf.RoundToInt(p.sanityMaxPenalty);
            if (TextDirty(sanityText, ((long)sanShown << 40) ^ ((long)sanMaxShown << 20) ^ (p.sanityMaxPenalty > 0f ? penShown + 1 : 0)))
            {
                string pen = p.sanityMaxPenalty > 0f ? $" (-{p.sanityMaxPenalty:0} 侵蚀)" : "";
                sanityText.text = $"SAN: {p.sanity:0} / {p.SanityMax:0}{pen}";
            }
            if (TextDirty(corruptionBadgeText, p.corruptionLevel))
                corruptionBadgeText.text = $"侵蚀 Lv.{p.corruptionLevel}";
        }

        void UpdateWhistleAndCover()
        {
            if (player == null) return;
            if (whistleBtnLabel != null)
            {
                switch (player.Whistle)
                {
                    case WhistleCommand.Focus:
                        whistleBtnLabel.text = "哨音\n[狂暴集火]";
                        whistleBtnLabel.color = GothicUiTheme.FusionAmber;
                        break;
                    case WhistleCommand.Recall:
                        whistleBtnLabel.text = "哨音\n[撤回护主]";
                        whistleBtnLabel.color = GothicUiTheme.SanityCyan;
                        break;
                    default:
                        whistleBtnLabel.text = "哨音\n(战术指令)";
                        whistleBtnLabel.color = GothicUiTheme.BoneText;
                        break;
                }
            }
            // 蹲伏状态高亮：Cover 时亮起青蓝覆盖，提示“全队已蹲伏”。
            if (coverStateOverlay != null)
            {
                bool inCover = _session.Stance.InCover;
                var c = inCover ? GothicUiTheme.SanityCyan : GothicUiTheme.IronBorder;
                c.a = inCover ? 0.55f : 0f;
                coverStateOverlay.color = c;
            }
        }

        void UpdateBurst()
        {
            var b = _session.Burst;
            float ratio;
            Color ringColor;
            string label;

            switch (b.Stage)
            {
                case BurstStage.None:
                    ratio = Mathf.Clamp01(b.GaugeRatio);
                    bool ready = b.GaugeFull;
                    ringColor = ready ? GothicUiTheme.FusionAmber : GothicUiTheme.IronBorder;
                    int pct = Mathf.RoundToInt(ratio * 100f);
                    label = !TextDirty(burstStageLabel, ready ? 1000L : pct) ? null : ready ? "FULL BURST\nREADY" : $"FULL BURST\n{pct}%";
                    break;
                case BurstStage.Full:
                    ratio = 1f;
                    ringColor = GothicUiTheme.OverloadViolet;
                    int tenths = Mathf.RoundToInt(b.FullBurstRemaining * 10f);
                    label = TextDirty(burstStageLabel, 2000000L + tenths) ? $"FULL BURST\n{tenths / 10}.{tenths % 10}s" : null;
                    break;
                default: // I / II / III（单键齐发时只停留一瞬）
                    ratio = 1f;
                    ringColor = GothicUiTheme.FusionAmber;
                    label = TextDirty(burstStageLabel, 3000000L) ? "FULL BURST\nGO!" : null;
                    break;
            }

            if (burstGaugeFill != null)
            {
                burstGaugeFill.fillAmount = ratio;
                burstGaugeFill.color =
                    b.Stage == BurstStage.Full ? GothicUiTheme.OverloadViolet : GothicUiTheme.FusionAmber;
            }
            if (burstRingBorder != null)
            {
                if (b.Stage == BurstStage.None && b.GaugeFull)
                {
                    float g = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f);
                    burstRingBorder.color = Color.Lerp(GothicUiTheme.FusionAmber, GothicUiTheme.MetalEdgeHot, g);
                }
                else burstRingBorder.color = ringColor;
            }
            if (burstStageLabel != null && label != null) burstStageLabel.text = label;   // 只在显示内容变化时重建字符串
            // 就绪：整颗按钮轻微呼吸放大，提示“可以按了”
            if (burstRingBorder != null)   // 只动外环（按钮本体的按压缩放交给 UiButtonPress）
            {
                bool readyPulse = b.Stage == BurstStage.None && b.GaugeFull;
                float sc = readyPulse ? 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 5f) : 1f;
                var want = new Vector3(sc, sc, 1f);
                if (burstRingBorder.transform.localScale != want) burstRingBorder.transform.localScale = want;   // 未就绪时不再每帧写同一缩放
            }

            // I/II/III 分阶指示灯：已达到的阶位点亮（Full 时三段全亮）。
            if (burstStagePips != null)
            {
                int reached = b.Stage == BurstStage.Full ? 3 : (int)b.Stage; // None=0, I=1, II=2, III=3
                for (int i = 0; i < burstStagePips.Length; i++)
                {
                    if (burstStagePips[i] == null) continue;
                    bool lit = i < reached;
                    burstStagePips[i].color = lit
                        ? (b.Stage == BurstStage.Full ? GothicUiTheme.OverloadViolet : GothicUiTheme.FusionAmber)
                        : GothicUiTheme.IronBorder;
                }
            }

            UpdateBurstOwnerButtons(b);

            // 中间的 Full Burst 横幅停用（挡住首领）：剩余时间改在右下 FULL BURST 键上显示
            if (fullBurstBanner != null && fullBurstBanner.activeSelf) fullBurstBanner.SetActive(false);

        }

        /// <summary>
        /// 三人分阶 Burst 按钮：标签 = 阶位 + 担当者名；轮到该段（能量满起手 / 窗口内衔接）时金色脉动可点，
        /// 已触发的段点亮（Full 时紫色），未轮到或担当者不在小队时置灰不可点。
        /// </summary>
        void UpdateBurstOwnerButtons(BurstController b)
        {
            if (burstOwnerButtons == null) return;
            int reached = b.Stage == BurstStage.Full ? 3 : (int)b.Stage;
            for (int i = 0; i < burstOwnerButtons.Length; i++)
            {
                var stage = (BurstStage)(i + 1);
                string owner = _session.BurstOwnerOf(stage);
                bool canFire = owner != null && _session.CanBurstBy(owner);
                bool done = i < reached;
                var btn = burstOwnerButtons[i];
                if (btn != null && btn.interactable != canFire) btn.interactable = canFire;

                if (burstOwnerLabels != null && i < burstOwnerLabels.Length && burstOwnerLabels[i] != null)
                {
                    if (TextDirty(burstOwnerLabels[i], owner == null ? 0L : owner.GetHashCode() | (1L << 40)))   // 担当者变了才重建
                        burstOwnerLabels[i].text = $"【{BurstOwnerName(owner)}】";
                    burstOwnerLabels[i].color = owner == null ? GothicUiTheme.MutedText
                        : (canFire || done ? GothicUiTheme.BoneText : GothicUiTheme.MutedText);
                }
                UpdateOwnerCard(i, stage, owner, b, canFire, done);

                if (burstOwnerFrames != null && i < burstOwnerFrames.Length && burstOwnerFrames[i] != null)
                {
                    Color c;
                    if (done) c = b.IsFullBurst ? GothicUiTheme.OverloadViolet : GothicUiTheme.FusionAmber;
                    else if (canFire)
                    {
                        float g = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7f);
                        c = Color.Lerp(GothicUiTheme.FusionAmber, GothicUiTheme.MetalEdgeHot, g);
                    }
                    else c = GothicUiTheme.IronBorder;
                    burstOwnerFrames[i].color = c;
                }
            }
        }

        readonly string[] _cardPortraitKeys = new string[3];

        /// <summary>头像 / 充能环 / HP 条。充能环：起手前在 Burst I 卡上显示共享能量，轮到某段时满环脉动，已触发段常亮。</summary>
        void UpdateOwnerCard(int i, BurstStage stage, string owner, BurstController b, bool canFire, bool done)
        {
            if (burstOwnerPortraits != null && i < burstOwnerPortraits.Length && burstOwnerPortraits[i] != null)
            {
                string key = owner == SOA.Core.GameSession.HeroBurstOwnerId ? "ash" : owner;
                if (key != _cardPortraitKeys[i])
                {
                    _cardPortraitKeys[i] = key;
                    var card = PortraitSprites.GetCard(key);
                    var sp = card != null ? card : PortraitSprites.Get(key);
                    burstOwnerPortraits[i].sprite = sp;   // 优先用美术成品方形头像（Resources/Portraits），缺图回退立绘头部截取
                    burstOwnerPortraits[i].color = sp != null ? Color.white : GothicUiTheme.PanelBg;
                }
                // 担当者不在小队：头像压暗
                var pc = burstOwnerPortraits[i].color;
                float tint = owner == null ? 0.35f : 1f;
                if (burstOwnerPortraits[i].sprite != null) burstOwnerPortraits[i].color = new Color(tint, tint, tint, pc.a);
            }

            if (burstOwnerRings != null && i < burstOwnerRings.Length && burstOwnerRings[i] != null)
            {
                var ring = burstOwnerRings[i];
                float fill; Color c;
                if (done) { fill = 1f; c = b.IsFullBurst ? GothicUiTheme.OverloadViolet : GothicUiTheme.FusionAmber; }
                else if (canFire)
                {
                    fill = 1f;
                    float g = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7f);
                    c = Color.Lerp(GothicUiTheme.FusionAmber, GothicUiTheme.MetalEdgeHot, g);
                }
                else if (b.Idle && stage == BurstStage.I) { fill = Mathf.Clamp01(b.GaugeRatio); c = GothicUiTheme.FusionAmber; }
                else { fill = 0f; c = GothicUiTheme.IronBorder; }
                ring.fillAmount = fill;
                ring.color = c;
            }

            if (burstOwnerHpFills != null && i < burstOwnerHpFills.Length && burstOwnerHpFills[i] != null)
            {
                float hp = 0f;
                if (owner == SOA.Core.GameSession.HeroBurstOwnerId) hp = _session.Player.HpRatio;
                else if (owner != null)
                    foreach (var c in _session.Roster.Active)
                        if (c != null && c.defId == owner) { hp = c.maxHp > 0f ? c.hp / c.maxHp : 0f; break; }
                burstOwnerHpFills[i].fillAmount = Mathf.Clamp01(hp);
                burstOwnerHpFills[i].color = hp < 0.3f ? GothicUiTheme.ErrorCrimson : GothicUiTheme.SanityCyan;   // 参考图：卡片 HP 条青色
            }
        }

        string BurstOwnerName(string owner)
        {
            if (owner == null) return "（无人担当）";
            if (owner == SOA.Core.GameSession.HeroBurstOwnerId)
                return _session.CombatTuning.hero != null ? _session.CombatTuning.hero.nameZh : "烬";
            return _session.Db.HasCompanion(owner) ? _session.Db.Companion(owner).nameZh : owner;
        }

        void UpdateCoverBar()
        {
            if (coverBarRoot == null) return;
            var cover = _session.Cover;
            // NIKKE 式：底部横贯掩体耐久条常驻（Aiming / Cover 都显示）
            bool show = true;
            if (coverBarRoot.activeSelf != show) coverBarRoot.SetActive(show);
            if (!show) return;

            if (coverBarFill != null)
            {
                coverBarFill.fillAmount = cover.Ratio;
                // 按耐久分级离散配色：完好青 / 受损琥珀 / 濒破（红 + 呼吸脉冲）/ 碎裂暗红。
                Color baseCol;
                switch (cover.Tier)
                {
                    case CoverTier.Shattered: baseCol = GothicUiTheme.ErrorCrimson; break;
                    case CoverTier.Critical: baseCol = GothicUiTheme.ErrorCrimson; break;
                    case CoverTier.Damaged: baseCol = GothicUiTheme.FusionAmber; break;
                    default: baseCol = GothicUiTheme.SanityCyan; break;
                }
                if (cover.Tier == CoverTier.Critical)
                {
                    // 濒破时填充条做红色呼吸脉冲，色弱也能从亮度变化读出危急。
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f);
                    baseCol = Color.Lerp(baseCol, Color.white, pulse * 0.35f);
                }
                coverBarFill.color = baseCol;
            }
            if (coverBarLabel != null)
            {
                string tierTag;
                switch (cover.Tier)
                {
                    case CoverTier.Shattered: tierTag = "碎裂 · 保护失效"; break;
                    case CoverTier.Critical: tierTag = "濒破"; break;
                    case CoverTier.Damaged: tierTag = "受损"; break;
                    default: tierTag = "完好"; break;
                }
                int durShown = Mathf.RoundToInt(cover.Durability), maxShown = Mathf.RoundToInt(cover.Max);
                if (TextDirty(coverBarLabel, cover.Shattered ? -1L : ((long)cover.Tier << 40) + (long)durShown * 100000L + maxShown))
                    coverBarLabel.text = cover.Shattered
                        ? "掩体碎裂 · 保护失效"
                        : $"掩体耐久 COVER [{tierTag}]: {durShown} / {maxShown}";
            }
        }

        const int BossBarSegments = 5;   // 首领分段血条：5 段（4 条刻度），纯表现，不影响 Core 结算
        bool _bossTicksBuilt;

        /// <summary>在 bossBarFill 上铺等分刻度格（NIKKE 式分段血条）。只建一次，随血条父节点缩放。</summary>
        void EnsureBossBarTicks()
        {
            if (_bossTicksBuilt || bossBarFill == null) return;
            _bossTicksBuilt = true;
            var parent = bossBarFill.rectTransform.parent as RectTransform;
            if (parent == null) return;
            for (int i = 1; i < BossBarSegments; i++)
            {
                var go = new GameObject($"BossTick_{i}", typeof(RectTransform), typeof(Image));
                var rt = (RectTransform)go.transform;
                rt.SetParent(parent, false);
                float x = (float)i / BossBarSegments;
                rt.anchorMin = new Vector2(x, 0f);
                rt.anchorMax = new Vector2(x, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(3f, 0f);
                rt.anchoredPosition = Vector2.zero;
                var img = go.GetComponent<Image>();
                img.color = new Color(0.05f, 0.03f, 0.03f, 0.85f);
                img.raycastTarget = false;
            }
        }

        void UpdateBossBar()
        {
            if (bossBarRoot == null) return;
            // 点 3：仅首领显示顶部（分段）血条；普通怪与精英都不显示头顶/世界血条，保持 9:16 竖屏清爽。
            // 取血量最高的首领作为纵深威胁目标（同屏多首领时）。
            EnemyActor target = null;
            foreach (var e in EnemyActor.All)
            {
                if (e == null || !e.IsAlive || !e.IsBoss) continue;
                if (target == null || e.Hp > target.Hp) target = e;
            }
            bool show = target != null;
            if (bossBarRoot.activeSelf != show) bossBarRoot.SetActive(show);
            if (!show) return;

            if (bossBarFill != null)
            {
                EnsureBossBarTicks();
                bossBarFill.fillAmount = target.HpRatio;
                bossBarFill.color = new Color(0.93f, 0.22f, 0.17f, 1f);   // 参考图：亮红分段血条
            }
            if (bossBarNameText != null && TextDirty(bossBarNameText, (target.MonsterId ?? "").GetHashCode()))   // 换了首领才重建
            {
                string name = (!string.IsNullOrEmpty(target.MonsterId) && _session.Db.HasMonster(target.MonsterId))
                    ? _session.Db.Monster(target.MonsterId).nameZh : "首领";
                bossBarNameText.text = $"BOSS: {name}";
            }
        }

        void UpdateCompanionAutoSkillMonitors()
        {
            if (companionAutoSkillSlots == null) return;
            var active = _session.Roster.Active;
            for (int i = 0; i < companionAutoSkillSlots.Length; i++)
            {
                var slot = companionAutoSkillSlots[i];
                if (slot == null || slot.root == null) continue;
                if (i >= active.Count)
                {
                    slot.root.SetActive(false);
                    continue;
                }

                slot.root.SetActive(true);
                var c = active[i];
                var def = _session.Db.Companion(c.defId);
                var brain = _session.BrainFor(c);
                var agent = (companions != null && i < companions.Length) ? companions[i] : null;

                // 优先展示正在施放的自动招式，否则展示第一槽位自动招式及其冷却进度
                string skillId = (agent != null && !string.IsNullOrEmpty(agent.PendingSkill))
                    ? agent.PendingSkill
                    : (c.loadout.Count > 0 ? c.loadout[0] : null);

                if (string.IsNullOrEmpty(skillId))
                {
                    if (TextDirty(slot.titleText, (def.id ?? "").GetHashCode())) slot.titleText.text = $"{def.nameZh} · 无自动招式";
                    if (TextDirty(slot.statusText, -10)) slot.statusText.text = "待机";   // 字面量分支也走闸门，用负数 key，免得和冷却秒数的 key 混淆
                    if (slot.cooldownFill != null) slot.cooldownFill.fillAmount = 0f;
                    continue;
                }

                var skillDef = _session.Db.Skill(skillId);
                var prog = c.GetSkill(skillId);
                var stageDef = skillDef.stages[(int)(prog != null ? prog.stage : SkillStage.Nascent)];
                float cd = brain.CooldownOf(skillId);
                float maxCd = Mathf.Max(0.1f, stageDef.cooldown);

                if (TextDirty(slot.titleText, ((long)(skillId.GetHashCode()) << 32) ^ (uint)(def.id ?? "").GetHashCode()))   // 招式 / 伙伴变了才重建
                    slot.titleText.text = $"{skillDef.nameZh} ({def.nameZh})";

                bool casting = agent != null && agent.PendingSkill == skillId;
                if (slot.statusText != null)
                {
                    // 同一个 Text 在几种文案间切换：每种文案各用一个 key（字面量用负数），切回来时闸门才会放行
                    if (c.criticallyInjured) { if (TextDirty(slot.statusText, -11)) slot.statusText.text = "重伤休眠"; slot.statusText.color = GothicUiTheme.ErrorCrimson; }
                    else if (casting) { if (TextDirty(slot.statusText, -12)) slot.statusText.text = "自动施放"; slot.statusText.color = GothicUiTheme.FusionAmber; }
                    else if (cd > 0.05f) { if (TextDirty(slot.statusText, Mathf.RoundToInt(cd * 10f))) slot.statusText.text = $"冷却 {cd:0.0}s"; slot.statusText.color = GothicUiTheme.MutedText; }
                    else { if (TextDirty(slot.statusText, -13)) slot.statusText.text = "就绪"; slot.statusText.color = GothicUiTheme.ReadyGreen; }
                }

                if (slot.cooldownFill != null)
                {
                    slot.cooldownFill.fillAmount = cd > 0f ? Mathf.Clamp01(cd / maxCd) : 0f;
                    // 冷却遮罩：深炭黑压暗；就绪时隐去
                    slot.cooldownFill.color = new Color(0.03f, 0.03f, 0.05f, 0.70f);
                }

                if (slot.borderGlow != null)
                {
                    if (casting) slot.borderGlow.color = GothicUiTheme.FusionAmber;
                    else if (cd <= 0.05f)
                    {
                        // 就绪微光：暖金边框脉动
                        float g = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);
                        slot.borderGlow.color = Color.Lerp(GothicUiTheme.GoldTrim, GothicUiTheme.MetalEdgeHot, g);
                    }
                    else slot.borderGlow.color = GothicUiTheme.IronBorder;
                }
            }
        }

        void UpdateWeakPointReticle()
        {
            if (weakPointReticleRoot == null) return;
            _lockedWeakPointEnemy = null;
            foreach (var e in EnemyActor.All)
            {
                if (e != null && e.IsAlive && _session.WeakPoints.IsExposed(e.Id))
                {
                    _lockedWeakPointEnemy = e;
                    break;
                }
            }

            bool show = _lockedWeakPointEnemy != null && worldCamera != null;
            if (weakPointReticleRoot.gameObject.activeSelf != show)
                weakPointReticleRoot.gameObject.SetActive(show);

            if (!show) return;

            var worldTarget = _lockedWeakPointEnemy.transform.position + Vector3.up * (_lockedWeakPointEnemy.IsElite ? 2.0f : 1.2f);
            var sp = worldCamera.WorldToScreenPoint(worldTarget);
            if (sp.z < 0f)
            {
                weakPointReticleRoot.gameObject.SetActive(false);
                return;
            }
            weakPointReticleRoot.position = sp;
            float pulse = 1f + Mathf.Sin(Time.unscaledTime * 8f) * 0.1f;
            weakPointReticleRoot.localScale = Vector3.one * pulse;
            if (weakPointReticleRing != null)
                weakPointReticleRing.transform.Rotate(0f, 0f, -55f * Time.unscaledDeltaTime);
            if (weakPointCritLabel != null && TextDirty(weakPointCritLabel, Mathf.RoundToInt(_session.WeakPoints.critMultiplier * 10f)))
                weakPointCritLabel.text = $"弱点锁定 ×{_session.WeakPoints.critMultiplier:0.0}";
        }

        void UpdateCorpseBagBanner()
        {
            if (corpseBagBannerRoot == null) return;
            var bag = _session.PendingCorpseBag;
            bool show = bag != null && bag.pending;
            if (corpseBagBannerRoot.activeSelf != show) corpseBagBannerRoot.SetActive(show);
            if (!show) return;
            if (TextDirty(corpseBagBannerText, ((long)bag.contents.soulEssence << 20) ^ bag.contents.items.Count))   // 内容变了才重建（场景里已 StripHud，留作护栏）
                corpseBagBannerText.text = $"⚠ 遗骸行囊待取回：魂质 +{bag.contents.soulEssence} · 道具 {bag.contents.items.Count} 种";
        }

        public void RefreshCurrency()
        {
            if (_session == null) return;
            var inv = _session.Inventory;
            int totalItems = 0;
            foreach (var kv in inv.materials) totalItems += kv.Value;
            foreach (var kv in inv.organs) totalItems += kv.Value;
            if (soulEssenceText != null) soulEssenceText.text = inv.soulEssences.ToString("N0");
            if (mutagenicExtractText != null) mutagenicExtractText.text = totalItems.ToString("N0");
        }

        // ---------------- 序章与事件总线回调 ----------------

        void OnProloguePhaseChanged(ProloguePhaseChanged evt)
        {
            RefreshPrologueBanner(evt.to);
            ShowToast($"序章推进：{FormatPrologueTitle(evt.to)}", GothicUiTheme.GoldTrim);
        }

        void OnPrologueCompleted(PrologueCompleted evt)
        {
            RefreshPrologueBanner(evt.finalPhase);
            ShowToast("加油站安全屋篝火已点燃 · 开放世界正式解锁", GothicUiTheme.ReadyGreen);
        }

        void OnStanceChanged(StanceChanged evt)
        {
            if (player != null && player.HoldToAim) return;   // 按住射击模式：起身 / 蹲回非常频繁，看人物姿态即可，不弹提示
            if (evt.to == CombatStance.Cover)
                ShowToast("全队蹲伏 · 掩体承伤中（起身恢复射击）", GothicUiTheme.SanityCyan, 1.6f);
            else
                ShowToast("全队起身 · 探身向纵深压制火力", GothicUiTheme.GoldTrim, 1.4f);
        }

        void OnCoverShattered(CoverShattered evt)
        {
            CombatFeedbackBus.RaiseCameraShake(0.30f, 0.26f);
            ShowToast("掩体碎裂！保护失效，尽快起身或转移", GothicUiTheme.ErrorCrimson);
        }

        // 掩体耐久跨级反馈：进入濒破给边缘红脉冲预警 + 轻微震动与提示；受损/完好回落只提示。
        void OnCoverTierChanged(CoverTierChanged evt)
        {
            switch (evt.to)
            {
                case CoverTier.Critical:
                    _weakPointPulseTimer = Mathf.Max(_weakPointPulseTimer, 0.45f);
                    CombatFeedbackBus.RaiseCameraShake(0.14f, 0.16f);
                    ShowToast("掩体濒破！即将失去保护", GothicUiTheme.ErrorCrimson, 1.4f);
                    break;
                case CoverTier.Damaged:
                    if (evt.from == CoverTier.Intact)
                        ShowToast("掩体受损", GothicUiTheme.FusionAmber, 1.0f);
                    break;
            }
        }

        void OnBurstStageAdvanced(BurstStageAdvanced evt)
        {
            // 连携段推进由右下 Burst 槽 + 角色特写表达，不再弹战场中间的提示条（原文案像调试信息）
        }

        void OnFullBurstTriggered(FullBurstTriggered evt)
        {
            CombatFeedbackBus.RaiseCameraShake(0.42f, 0.35f);
            // 不再弹出战场中间的提示条：由 BurstCutInPresenter 的三人特写演出 + 右下 FULL BURST 键倒计时表达
        }

        void OnWeakPointExposed(WeakPointExposed evt)
        {
            _weakPointPulseTimer = 0.45f;
            if (_alertAudio != null && _weakPointClip != null) _alertAudio.PlayOneShot(_weakPointClip);
            // 紧凑战术提示，短促收起不长期遮挡战场
            ShowToast("弱点暴露 · 锁定射击 / AUTO AIM", GothicUiTheme.ErrorCrimson, 1.6f);
        }
        void OnSkillEvolved(SkillEvolved evt)
        {
            // 只给玩家看显示名与阶段中文名，不露配置 id（如 halo_profane_bolt / Mature）
            string name = null;
            try { name = _session?.Db?.Skill(evt.skillId)?.nameZh; } catch (System.Exception) { }
            if (string.IsNullOrEmpty(name)) return;
            string stage = evt.newStage == SOA.Core.Data.SkillStage.Calamity ? "灾厄" : evt.newStage == SOA.Core.Data.SkillStage.Mature ? "成熟" : "萌芽";
            ShowToast($"招式质变 · {name}【{stage}】", GothicUiTheme.GoldTrim, 1.8f);
        }
        void OnCompanionSacrificed(CompanionSacrificed evt) => ShowToast("伙伴舍命替死！已陷入重伤，请送入安全屋疗养岗", GothicUiTheme.ErrorCrimson);
        void OnPlayerRevived(PlayerRevived evt) => ShowToast($"篝火重塑肉身 · 左臂侵蚀加深 (Lv.{evt.corruptionLevel})", GothicUiTheme.CorrosionPurple);
        void OnOrganDevoured(OrganDevoured evt) => ShowToast($"器官吞噬完成：解锁外观模块 [{evt.visualPartId}]", GothicUiTheme.FusionAmber);
        void OnFeedingRejected(FeedingRejected evt) => ShowToast($"排异反应！禁忌食物 [{evt.foodId}] 导致稳定度下降", GothicUiTheme.ErrorCrimson);
        // 波次切换：不再弹出横跨战场的大提示条，只在顶部紧凑波次条内原位提示（短暂换字 + 描边染色 + 轻微脉冲），随即恢复。
        void OnWaveStarted(WaveStarted evt)
        {
            int total = encounterRunner != null && encounterRunner.ActiveWaveController != null ? encounterRunner.ActiveWaveController.TotalWaves : evt.index + 1;
            if (evt.isBoss) FlashWaveBar($"WAVE {evt.index + 1}/{total}  ·  首领降临", GothicUiTheme.ErrorCrimson, 2.2f);
            else if (evt.isElite) FlashWaveBar($"WAVE {evt.index + 1}/{total}  ·  精英来袭", GothicUiTheme.FusionAmber, 1.8f);
            else FlashWaveBar($"WAVE {evt.index + 1}/{total}  ·  敌群接近", GothicUiTheme.GoldTrim, 1.5f);
        }
        void OnWaveCleared(WaveCleared evt) => FlashWaveBar($"WAVE {evt.index + 1}  ·  已清空", GothicUiTheme.ReadyGreen, 1.2f);

        [Header("波次条（顶部紧凑条带）")]
        [Tooltip("首领血条显示时波次条贴在其下方的 y；无首领时上移贴顶，不留空洞")]
        [SerializeField] float waveBarYWithBoss = -116f;
        [SerializeField] float waveBarYNoBoss = -22f;
        float _waveFlashT, _waveFlashDur;
        string _waveFlashText;
        Color _waveFlashColor;
        Image _waveBarImage;
        RectTransform _waveBarRect;

        void FlashWaveBar(string text, Color accent, float seconds)
        {
            _waveFlashText = text;
            _waveFlashColor = accent;
            _waveFlashDur = _waveFlashT = Mathf.Max(0.3f, seconds);
        }

        /// <summary>波次条：无首领时贴顶、有首领时让到血条下方（平滑移动）；波次切换时原位短提示，脉冲很轻，不挡战场。</summary>
        void UpdateWaveBarPresentation()
        {
            if (encounterBarRoot == null || !encounterBarRoot.activeSelf) return;
            if (_waveBarRect == null) _waveBarRect = encounterBarRoot.transform as RectTransform;
            if (_waveBarImage == null) _waveBarImage = encounterBarRoot.GetComponent<Image>();
            float dt = Time.unscaledDeltaTime;
            if (_waveBarRect != null)
            {
                bool boss = bossBarRoot != null && bossBarRoot.activeSelf;
                var p = _waveBarRect.anchoredPosition;
                float wantY = boss ? waveBarYWithBoss : waveBarYNoBoss;
                p.y = Mathf.Lerp(p.y, wantY, 1f - Mathf.Exp(-10f * dt));
                _waveBarRect.anchoredPosition = p;
            }
            float k = 0f;
            if (_waveFlashT > 0f)
            {
                _waveFlashT -= dt;
                float u = 1f - Mathf.Clamp01(_waveFlashT / Mathf.Max(0.01f, _waveFlashDur));   // 0→1
                // 前 15% 淡入、后 30% 淡出
                k = Mathf.Clamp01(Mathf.Min(u / 0.15f, (1f - u) / 0.3f));
                if (waveProgressText != null && _waveFlashT > 0f)
                {
                    waveProgressText.text = _waveFlashText;
                    waveProgressText.color = Color.Lerp(GothicUiTheme.BoneText, Color.Lerp(_waveFlashColor, Color.white, 0.35f), k);
                }
            }
            else if (waveProgressText != null) waveProgressText.color = GothicUiTheme.BoneText;
            if (_waveBarImage != null) _waveBarImage.color = Color.Lerp(Color.white, _waveFlashColor, 0.55f * k);
            if (_waveBarRect != null)
            {
                float pulse = 1f + 0.05f * k * Mathf.Sin(Mathf.Clamp01(1f - _waveFlashT / Mathf.Max(0.01f, _waveFlashDur)) * Mathf.PI);
                _waveBarRect.localScale = new Vector3(pulse, pulse, 1f);
            }
        }
        void OnSafehouseReached(SafehouseReached evt) => ShowToast($"安全屋前哨解锁！驻守岗已扩建至 {evt.unlockedBaseSlots}/3", GothicUiTheme.ReadyGreen);

        void RefreshPrologueBanner(ProloguePhase phase)
        {
            if (prologueBannerRoot == null) return;
            bool visible = phase != ProloguePhase.NotStarted;
            prologueBannerRoot.SetActive(visible);
            if (!visible) return;
            if (prologueBannerTitle != null) prologueBannerTitle.text = FormatPrologueTitle(phase);
            if (prologueBannerSub != null) prologueBannerSub.text = FormatPrologueSubtitle(phase);
        }

        public static string FormatPrologueTitle(ProloguePhase phase)
        {
            switch (phase)
            {
                case ProloguePhase.Phase1_Escape: return "序章 I · 绝望逃亡";
                case ProloguePhase.Phase2_IronjawAmbush: return "序章 II · 铁证伏击";
                case ProloguePhase.Phase3_FieldRescue: return "序章 III · 荒野救援";
                case ProloguePhase.Phase4_FirstFusion: return "序章 IV · 初次爆裂连携";
                case ProloguePhase.Phase5_GasStationCamp: return "序章 V · 加油站安全屋营地";
                default: return "序章待命";
            }
        }

        public static string FormatPrologueSubtitle(ProloguePhase phase)
        {
            switch (phase)
            {
                case ProloguePhase.Phase1_Escape: return "逃亡 → 铁证伏击 → 荒野救援 → 爆裂连携 → 加油站营地";
                case ProloguePhase.Phase2_IronjawAmbush: return "铁证挣断锁链压制领主 · 抓住红色弱点准星暴击";
                case ProloguePhase.Phase3_FieldRescue: return "拔除钢筋止血结缘 · 与铁证建立血肉共鸣";
                case ProloguePhase.Phase4_FirstFusion: return "尸潮合围 · 蹲伏吃伤蓄能，底部 铁证 I → 泣环 II → 烬 III 接力 Full Burst 突围";
                case ProloguePhase.Phase5_GasStationCamp: return "篝火已点燃 · 开放世界与安全屋编制已解锁";
                default: return "";
            }
        }

        void OnBossEntrance(string monsterId)
        {
            string name = _session != null && !string.IsNullOrEmpty(monsterId) && _session.Db.HasMonster(monsterId)
                ? _session.Db.Monster(monsterId).nameZh : "首领";
            ShowToast($"⚠ 首领降临 · {name}", GothicUiTheme.ErrorCrimson, 2.4f);
            _weakPointPulseTimer = Mathf.Max(_weakPointPulseTimer, 0.6f);   // 屏幕边缘红色脉冲预警
        }

        // HUD 文本只在“显示的数值”变化时才重新拼字符串（原来每帧 5~6 个 $"..." 字符串分配 → 手机上周期性 GC 卡顿）
        // 规则在 Core（SOA.Core.ChangeGate，有单元测试）；这里只多一层 Unity 判空（控件已销毁时不刷新）
        readonly SOA.Core.ChangeGate<Text> _textGate = new SOA.Core.ChangeGate<Text>();
        bool TextDirty(Text t, long key) => t != null && _textGate.Changed(t, key);

        public void ShowToast(string message, Color accentColor) => ShowToast(message, accentColor, 3.2f);

        public void ShowToast(string message, Color accentColor, float duration)
        {
            if (toastRoot == null || toastText == null) return;
            toastRoot.SetActive(true);
            toastText.text = message;
            toastText.color = GothicUiTheme.BoneText;
            if (toastBg != null)
            {
                var bg = Color.Lerp(GothicUiTheme.ObsidianBg, accentColor, 0.25f);
                bg.a = 0.94f;
                toastBg.color = bg;
            }
            _toastTimer = duration;
        }
    }
}
