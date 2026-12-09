using SOA.Core.Combat;
using SOA.Core.Data;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 主角【烬 / Ash】：NIKKE-like 越肩掩体射击的玩家端表现与空间查询。
    /// 规则全部委托 GameSession：自动点射向纵深敌群（Aiming 态），一键全队蹲伏切 Cover，
    /// 手动触发 Burst I/II/III → Full Burst。准星拖拽在安全扇形内偏转朝向（不做横向翻转）。
    /// 共生融合（Fusion）已退役，由 Burst 取代。
    /// TODO(Antigravity): 小队下半屏越肩站位与掩体实体、敌人上半屏纵深平面布阵与推进、
    /// 蹲伏/探身的镜头与立绘动作细化，均在场景/表现层打磨。
    /// </summary>
    public class PlayerActor : MonoBehaviour
    {
        [SerializeField] OneThumbInput input;
        [SerializeField] Camera cam;
        [SerializeField] bool enableAutoFire = true;
        [SerializeField] LayerMask tapMask = ~0;

        IActorView _view;

        // 开火 / 索敌 / Burst 充能数值一律读 rules.json 的 combat.fire（红线：Runtime 不写死规则数值）。
        static FireTuningDef Fire =>
            GameBootstrap.Session?.CombatTuning?.fire ?? s_defaultFire;
        static readonly FireTuningDef s_defaultFire = new FireTuningDef();
        float _autoFireTimer;
        float _aimYaw;   // 当前水平偏转角（度），安全扇形内
        float _aimPitch; // 当前垂直偏转角（度）

        public WhistleCommand Whistle { get; private set; } = WhistleCommand.None;
        public float LastHitTime { get; private set; } = -99f;
        public bool UnderAttack => Time.time - LastHitTime < 1.5f;
        public bool InCover => GameBootstrap.Session != null && GameBootstrap.Session.Stance.InCover;
        public float AimYaw => _aimYaw;
        public float AimPitch => _aimPitch;

        void Awake()
        {
            _view = ActorViews.Find(this);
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
            if (input == null) return;
            input.Tapped -= OnTap;
            input.CoverToggleRequested -= ToggleCover;
            input.BurstRequested -= PressBurst;
        }

        void Update()
        {
            var s = GameBootstrap.Session;
            if (s == null) return;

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
                        _autoFireTimer = Fire.autoFireInterval;
                        FireAt(target, s.WeakPoints.IsExposed(target.Id));
                    }
                }
            }
        }

        void UpdateAim(SOA.Core.GameSession s, float dt)
        {
            var aim = s.CombatTuning.aim;
            Vector2 off = input != null ? input.Aim : Vector2.zero;
            var target = AimDeflection.Resolve(off.x, off.y, aim);
            _aimYaw = AimDeflection.ApproachAngle(_aimYaw, target.yawDeg, aim.followSmooth, dt);
            _aimPitch = AimDeflection.ApproachAngle(_aimPitch, target.pitchDeg, aim.followSmooth, dt);
            // 基础朝向为屏幕纵深上方（世界 +Z），在安全扇形内绕竖轴偏转；pitch 作为抬枪角由表现层读取。
            transform.rotation = Quaternion.Euler(0f, _aimYaw, 0f);
            _view?.SetMoveVelocity(Vector3.zero);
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

        /// <summary>一键全队蹲伏 / 起身：Aiming ↔ Cover。</summary>
        public void ToggleCover()
        {
            var s = GameBootstrap.Session;
            if (s == null) return;
            var next = s.Stance.Toggle();
            Debug.Log($"[SOA] 架势: {next}");
        }

        /// <summary>手动触发下一段 Burst：None(能量满)→I→II→III(自动接 Full Burst)。</summary>
        public void PressBurst()
        {
            var s = GameBootstrap.Session;
            if (s == null) return;
            var b = s.Burst;
            BurstStage want;
            switch (b.Stage)
            {
                case BurstStage.None: want = BurstStage.I; break;
                case BurstStage.I: want = BurstStage.II; break;
                case BurstStage.II: want = BurstStage.III; break;
                default: return; // III/Full 期间不接受
            }
            bool ok = b.TryAdvance(want);
            Debug.Log($"[SOA] Burst {want}: {(ok ? "成功" : "失败")}（阶位 {b.Stage}）");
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

            _view?.TriggerAttack(target.transform.position);
            // 后坐力挫动：Full Burst 期间用重击档，否则连射档（参数来自 combat.recoil）。
            CombatFeedbackBus.RaiseRecoil(s.Burst.IsFullBurst);

            float dmg = s.WeakPoints.ResolvePlayerShot(target.Id, Fire.shotDamage, tappedWeakPoint, out bool crit);
            DealDamage(target, dmg, crit);
            CombatFeedbackBus.RaiseShotTracer(transform.position + Vector3.up * 1.1f, target.transform.position + Vector3.up * 1.0f, crit);
            if (crit)
            {
                CombatFeedbackBus.RaiseCameraShake(0.32f, 0.22f);
                CombatFeedbackBus.RaiseHitStop(0.045f);
                Debug.Log($"[SOA] 弱点暴击 {dmg:0}");
            }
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
            // 受击镜头微震：幅度收敛，不晃动 9:16 竖屏视觉锁定（Cover 下尤其克制）。
            CombatFeedbackBus.RaiseCameraShake(s.Stance.InCover ? 0.10f : 0.18f, 0.16f);
            CombatFeedbackBus.RaiseHitStop(0.03f);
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
                if (!e.IsAlive) continue;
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
                if (!e.IsAlive || !s.WeakPoints.IsExposed(e.Id)) continue;
                float d = (e.transform.position - transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }
    }
}
