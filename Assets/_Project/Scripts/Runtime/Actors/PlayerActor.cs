using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Data;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 主角【烬 / Ash】：NIKKE-like 越肩掩体射击的玩家端表现与空间查询。
    /// 规则全部委托 GameSession：自动点射向纵深敌群（Aiming 态），一键全队蹲伏切 Cover，
    /// 小队分阶接力触发 Burst（铁证 I → 泣环 II → 烬 III → Full Burst）。
    /// Aim Only：战斗中站桩不走位，拖拽只控制准星在安全扇形内偏转朝向（不做横向翻转）。
    /// 共生融合（Fusion）已退役，由 Burst 取代。
    /// TODO(Antigravity): 小队下半屏越肩站位与掩体实体、敌人上半屏纵深平面布阵与推进、
    /// 蹲伏/探身的镜头与立绘动作细化，均在场景/表现层打磨。
    /// </summary>
    public class PlayerActor : MonoBehaviour
    {
        [SerializeField] OneThumbInput input;
        [SerializeField] Camera cam;
        [SerializeField] bool enableAutoFire = true;
        [Tooltip("NIKKE 式按住射击：默认蹲在掩体后（Cover），按住射击键起身探出并开火，松手蹲回。\n关闭则回到旧的“蹲伏键切换”模式")]
        [SerializeField] bool holdToAim = false;   // 默认：自动攻击 + 射击 / 蹲伏一键切换（不需要按住）
        [Tooltip("发动 Burst 时即便没按住也起身多久（秒），让连携技能能打出去")]
        [SerializeField] float burstStandSeconds = 2.5f;
        bool _holding, _latched, _stanceInit;
        float _standUntil = -1f;
        public bool HoldToAim => holdToAim;
        [SerializeField] LayerMask tapMask = ~0;

        IActorView _view;
        WeaponPresenter _weapon;

        // 开火 / 索敌 / Burst 充能数值一律读 rules.json 的 combat.fire（红线：Runtime 不写死规则数值）。
        static FireTuningDef Fire =>
            GameBootstrap.Session?.CombatTuning?.fire ?? s_defaultFire;
        static readonly FireTuningDef s_defaultFire = new FireTuningDef();
        // 主角单武器（战损突击步枪）：攻击间隔 / 伤害倍率 / 后坐力档位读 rules.json 的 combat.hero.weapon。
        static WeaponDef HeroWeapon =>
            GameBootstrap.Session?.CombatTuning?.hero?.weapon ?? s_defaultWeapon;
        static readonly WeaponDef s_defaultWeapon = new WeaponDef();
        float _autoFireTimer;
        float _lastCritFeedback = -1f;
        float _aimYaw;   // 当前水平偏转角（度），安全扇形内
        float _aimPitch; // 当前垂直偏转角（度）

        public WhistleCommand Whistle { get; private set; } = WhistleCommand.None;
        public float LastHitTime { get; private set; } = -99f;
        public bool UnderAttack => Time.time - LastHitTime < 1.5f;
        public bool InCover => GameBootstrap.Session != null && GameBootstrap.Session.Stance.InCover;
        public float AimYaw => _aimYaw;
        public float AimPitch => _aimPitch;
        /// <summary>准星偏移（yaw/maxYaw, pitch/maxPitch，-1..1，已平滑）：伙伴立绘共用同一准星跟随。</summary>
        public Vector2 AimNormalized { get; private set; }

        void Awake()
        {
            _view = ActorViews.Find(this);
            _weapon = GetComponent<WeaponPresenter>();
            if (_weapon == null) _weapon = gameObject.AddComponent<WeaponPresenter>(); // 兜底：场景里漏挂也能出手
            if (cam == null) cam = Camera.main;
        }

        void OnEnable()
        {
            if (input == null) return;
            input.Tapped += OnTap;
            input.CoverToggleRequested += ToggleCover;
            input.BurstRequested += PressBurst;
        }

        void OnDisable()
        {
            _burstSkill.Unbind();
            if (input == null) return;
            input.Tapped -= OnTap;
            input.CoverToggleRequested -= ToggleCover;
            input.BurstRequested -= PressBurst;
        }

        void Update()
        {
            var s = GameBootstrap.Session;
            if (s == null) return;
            _burstSkill.Bind(s, OnBurstStage);

            // 按住射击模式：开局蹲在掩体后；没按住、也不在 Burst 起身窗口内时自动蹲回
            if (holdToAim)
            {
                if (!_stanceInit) { _stanceInit = true; if (!_holding && !_latched) s.Stance.EnterCover(); }
                bool wantUp = _holding || _latched || Time.time < _standUntil;
                if (wantUp && s.Stance.InCover) s.Stance.EnterAiming();
                else if (!wantUp && !s.Stance.InCover) s.Stance.EnterCover();
            }

            // 准星拖拽 → 安全扇形内偏转朝向（不做横向翻转）。
            UpdateAim(s, Time.deltaTime);

            // 自动点射：Aiming 态、未屏蔽输入、纵深有敌怪时按节奏向远景开火；Cover 态不开火。
            if (enableAutoFire && !s.Stance.InCover && (input == null || !input.InputBlocked))
            {
                _autoFireTimer -= Time.deltaTime;
                if (_autoFireTimer <= 0f)
                {
                    var target = FindWeakPointTarget(Fire.autoAimRadius) ?? NearestEnemy(Fire.autoAimRadius);
                    if (target != null)
                    {
                        _autoFireTimer = HeroWeapon.attackInterval * s.Burst.AttackIntervalScale; // Full Burst 攻速提升
                        FireAt(target, s.WeakPoints.IsExposed(target.Id));
                    }
                }
            }
        }

        void UpdateAim(SOA.Core.GameSession s, float dt)
        {
            var aim = s.CombatTuning.aim;
            // Cover：背靠掩体收枪，准星回中、武器不偏转（与 Aiming 职责互斥）；Aiming：安全扇形 ±maxYaw / ±maxPitch 内偏转
            Vector2 off = input != null && !s.Stance.InCover ? input.Aim : Vector2.zero;
            var target = AimDeflection.Resolve(off.x, off.y, aim);
            _aimYaw = AimDeflection.ApproachAngle(_aimYaw, target.yawDeg, aim.followSmooth, dt);
            _aimPitch = AimDeflection.ApproachAngle(_aimPitch, target.pitchDeg, aim.followSmooth, dt);
            // 基础朝向为屏幕纵深上方（世界 +Z），在安全扇形内绕竖轴偏转；pitch 作为抬枪角由表现层读取。
            transform.rotation = Quaternion.Euler(0f, _aimYaw, 0f);
            _view?.SetMoveVelocity(Vector3.zero);
            AimNormalized = new Vector2(
                aim.maxYawDeg > 0f ? _aimYaw / aim.maxYawDeg : 0f,
                aim.maxPitchDeg > 0f ? _aimPitch / aim.maxPitchDeg : 0f);
            // 越肩姿态：Cover 下沉压暗 / Aiming 探身，立绘随准星水平位移与微倾（表现层可选接口）
            (_view as ICombatPoseView)?.SetCombatPose(s.Stance.InCover, AimNormalized.x, AimNormalized.y);
        }

        // ---------------- 输入与 UI 按钮接口 ----------------

        public void TriggerBasicShot()
        {
            var s = GameBootstrap.Session;
            if (s == null || s.Stance.InCover) return;
            var target = FindWeakPointTarget(Fire.autoAimRadius) ?? NearestEnemy(Fire.autoAimRadius);
            if (target == null) return;
            FireAt(target, s.WeakPoints.IsExposed(target.Id));
        }

        public void TriggerWeakPointShot(EnemyActor target)
        {
            var s = GameBootstrap.Session;
            if (s == null || target == null || !target.IsAlive) return;
            FireAt(target, true);
        }

        /// <summary>按住射击键：全队起身探出掩体，立即补一发，之后由自动开火接管。</summary>
        public void BeginHoldAim()
        {
            _holding = true;
            var s = GameBootstrap.Session;
            if (s == null) return;
            if (s.Stance.InCover) s.Stance.EnterAiming();
            TriggerBasicShot();
        }

        /// <summary>松开射击键：蹲回掩体（Burst 起身窗口内延后到窗口结束）。</summary>
        public void EndHoldAim() => _holding = false;

        /// <summary>一键全队蹲伏 / 起身：Aiming ↔ Cover。按住射击模式下 = 锁定起身 / 解除（键盘 C、下划手势）。</summary>
        public void ToggleCover()
        {
            var s = GameBootstrap.Session;
            if (s == null) return;
            if (holdToAim) { _latched = !_latched; return; }
            var next = s.Stance.Toggle();
            Debug.Log($"[SOA] 架势: {next}");
        }

        /// <summary>快捷键 / 上划：交给“下一段”的担当者触发（铁证 I → 泣环 II → 烬 III → Full Burst）。</summary>
        public void PressBurst() => PressFullBurst();

        /// <summary>
        /// 单键 FULL BURST：能量满时一次按下，铁证 I → 泣环 II → 烬 III 同帧接连触发（全队齐发各自爆发技），进入 Full Burst，能量清零。
        /// 规则仍走 Core 的 BurstController（逐段 TryAdvance，窗口与条件不变），这里只是把三段在同一次点击里连续提交。
        /// 蹲伏中按下会先起身（爆发技在掩体后打不出去）。
        /// </summary>
        public bool PressFullBurst()
        {
            var s = GameBootstrap.Session;
            if (s == null || !s.Burst.Idle || !s.Burst.GaugeFull) return false;
            if (s.Stance.InCover) { _latched = holdToAim ? _latched : false; s.Stance.EnterAiming(); }
            StandForBurst(s);
            int fired = 0;
            for (int i = 0; i < 3 && s.TryBurstNext(); i++) fired++;
            Debug.Log($"[SOA] FULL BURST：连续触发 {fired} 段，当前阶位 {s.Burst.Stage}");
            return fired > 0;
        }

        /// <summary>旧的逐段触发（保留给调试 / 分阶按钮）。</summary>
        public void PressBurstStep()
        {
            var s = GameBootstrap.Session;
            if (s == null) return;
            var want = s.Burst.NextStage;
            StandForBurst(s);
            bool ok = s.TryBurstNext();
            Debug.Log($"[SOA] Burst {want}（{s.BurstOwnerOf(want) ?? "无人担当"}）: {(ok ? "成功" : "失败")}，当前阶位 {s.Burst.Stage}");
        }

        /// <summary>HUD 分阶按钮：由指定角色（"hero" 或伙伴 defId）接力触发自己担当的那一段。</summary>
        public bool PressBurstBy(string ownerId)
        {
            var s = GameBootstrap.Session;
            if (s == null) return false;
            StandForBurst(s);
            bool ok = s.TryBurstBy(ownerId);
            Debug.Log($"[SOA] {ownerId} 触发 Burst {s.BurstStageOf(ownerId)}: {(ok ? "成功" : "失败")}，当前阶位 {s.Burst.Stage}");
            return ok;
        }

        /// <summary>Burst 需要起身才能打出（WeaponPresenter 在 Cover 中不出手）：按住射击模式下临时起身一个窗口。</summary>
        void StandForBurst(SOA.Core.GameSession s)
        {
            if (!holdToAim) return;
            _standUntil = Time.time + burstStandSeconds;
            if (s.Stance.InCover) s.Stance.EnterAiming();
        }

        public void ToggleWhistle()
        {
            var next = Whistle == WhistleCommand.Focus ? WhistleCommand.Recall : WhistleCommand.Focus;
            TriggerWhistle(next);
        }

        public void TriggerWhistle(WhistleCommand cmd) => Whistle = cmd;

        void OnTap(Vector2 screenPos)
        {
            var s = GameBootstrap.Session;
            if (s == null || s.Stance.InCover) return;

            EnemyActor target = null;
            bool tappedWeakPoint = false;
            if (cam != null && Physics.Raycast(cam.ScreenPointToRay(screenPos), out var hit, 100f, tapMask, QueryTriggerInteraction.Collide))
            {
                var marker = hit.collider.GetComponentInParent<WeakPointMarker>();
                if (marker != null && marker.Visible) { target = marker.Owner; tappedWeakPoint = true; }
                else target = hit.collider.GetComponentInParent<EnemyActor>();
            }
            if (target == null) target = NearestEnemy(Fire.autoAimRadius);
            if (target == null) return;

            FireAt(target, tappedWeakPoint);
        }

        void FireAt(EnemyActor target, bool tappedWeakPoint)
        {
            var s = GameBootstrap.Session;
            if (s == null || target == null || !target.IsAlive) return;

            float dmg = s.WeakPoints.ResolvePlayerShot(target.Id, WeaponRules.BaseShotDamage(Fire, HeroWeapon), tappedWeakPoint, out bool crit);
            // 战损突击步枪：WeaponPivot 已随准星偏转；枪口焰 / 抛壳 / 弹道从 MuzzlePoint 飞出，
            // RecoilShaker 让 WeaponPivot 沿枪管挫动（连射档，Full Burst 走 heavy），本体只微幅传导。
            if (_weapon.Weapon == null) _weapon.Bind(HeroWeapon);
            _weapon.Attack(target, s.Burst.IsFullBurst, crit, hit => { if (hit != null) DealDamage(hit, dmg, crit); });
            // 高射速下暴击很密：镜头震动 / 顿帧限频，否则画面一直卡顿抖动
            if (crit && Time.unscaledTime - _lastCritFeedback > 0.35f)
            {
                _lastCritFeedback = Time.unscaledTime;
                CombatFeedbackBus.RaiseCameraShake(0.32f, 0.22f);
                CombatFeedbackBus.RaiseHitStop(0.045f);
                Debug.Log($"[SOA] 弱点暴击 {dmg:0}");
            }
        }

        readonly BurstStageListener _burstSkill = new BurstStageListener();

        /// <summary>烬担当的 Burst 段（默认 III 全速爆发）：按 Core 计划连射，伤害经 DealDamage 统一结算。</summary>
        void OnBurstStage(BurstStageAdvanced evt)
        {
            var s = GameBootstrap.Session;
            if (s == null || s.Stance.InCover || s.BurstStageOf(Core.GameSession.HeroBurstOwnerId) != evt.to) return;
            var target = NearestEnemy(Fire.autoAimRadius);
            if (target == null) return;
            if (_weapon.Weapon == null) _weapon.Bind(HeroWeapon);
            var plan = BurstSkillRules.Plan(evt.to, s.CombatTuning.burst, WeaponRules.BurstBaseDamage(Fire, HeroWeapon));
            _weapon.BurstStrike(plan, target, e => ApplyBurstHit(e, plan));
        }

        /// <summary>Burst 分段技能命中结算（三名担当者共用）：伤害 + 破盾暴露弱点。</summary>
        public void ApplyBurstHit(EnemyActor e, BurstStrikePlan plan)
        {
            var s = GameBootstrap.Session;
            if (e == null || !e.IsAlive || s == null) return;
            if (plan.exposeSeconds > 0f) s.WeakPoints.Expose(e.Id, plan.exposeSeconds);
            DealDamage(e, plan.damagePerHit, plan.stage == BurstStage.I);
        }

        public void DealDamage(EnemyActor e, float baseDamage, bool isCritical = false)
        {
            var s = GameBootstrap.Session;
            float dmg = baseDamage * s.Burst.OutgoingDamageMultiplier; // Full Burst 期间全队增伤
            e.TakeDamage(dmg, isCritical);
            s.Burst.AddGauge(dmg * Fire.burstGainOnDealt); // 开火为 Burst 槽充能
        }

        public void ReceiveHit(float damage)
        {
            var s = GameBootstrap.Session;
            if (s == null) return;
            LastHitTime = Time.time;
            _view?.TriggerHit();
            // 受击震动只作用于受击者自身（BillboardSpriteView 的整体微抖 + 微后坐），不再震镜头：
            // 镜头一震，近处掩体相对远景的视差位移最大，看起来像“人挨打、掩体跟着抖”。掩体只在自身耐久下降时抖。
            CombatFeedbackBus.RaiseHitStop(0.03f);
            CombatFeedbackBus.RaiseSquadHit(damage / 40f);   // 屏幕红边 + 全队一抖 + 掩体泛红：不用盯血条也知道挨打了
            s.Burst.AddGauge(damage * Fire.burstGainOnHit);
            CombatFeedbackBus.RaiseDamagePopup(transform.position + Vector3.up * 1.8f, damage, false, true);
            var outcome = s.DamagePlayer(damage, out var sacrificed); // Cover 态由掩体血条承伤
            if (outcome == LethalOutcome.SacrificeTriggered)
                Debug.Log($"[SOA] {sacrificed.defId} 舍命替死");
            else if (outcome == LethalOutcome.PlayerDown)
                OnPlayerDown();
        }

        void OnPlayerDown()
        {
            var s = GameBootstrap.Session;
            var runner = FindAnyObjectByType<EncounterRunner>();
            if (runner != null && runner.IsEncounterActive)
            {
                runner.TriggerWipe();
                return;
            }
            s.Death.ReviveAtCampfire(s.Player, "camp_gas_station");
        }

        public EnemyActor NearestEnemy(float radius)
        {
            EnemyActor best = null;
            float bestD = radius * radius;
            foreach (var e in EnemyActor.All)
            {
                if (!e.IsTargetable) continue;
                float d = (e.transform.position - transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }

        public EnemyActor FindWeakPointTarget(float radius)
        {
            var s = GameBootstrap.Session;
            if (s == null) return null;
            EnemyActor best = null;
            float bestD = radius * radius;
            foreach (var e in EnemyActor.All)
            {
                if (!e.IsTargetable || !s.WeakPoints.IsExposed(e.Id)) continue;
                float d = (e.transform.position - transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }
    }
}
