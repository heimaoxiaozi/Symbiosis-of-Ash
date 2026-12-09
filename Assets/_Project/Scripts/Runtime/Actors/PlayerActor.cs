using SOA.Core.Combat;
using SOA.Core.Data;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 主角【烬 / Ash】：单指移动与翻滚、自动瞄准/弱点点射、上下划哨音、融合激活与融合态劈砍。
    /// 规则全部委托给 GameSession，这里只做表现与空间查询。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerActor : MonoBehaviour
    {
        [SerializeField] OneThumbInput input;
        [SerializeField] Camera cam;
        [SerializeField] float moveSpeed = 5.5f;
        [SerializeField] float rollSpeed = 13f;
        [SerializeField] float rollDuration = 0.24f;
        [SerializeField] float rollCooldown = 0.85f;
        [SerializeField] float shotDamage = 18f;
        [SerializeField] float autoAimRadius = 14f;
        [SerializeField] float autoFireInterval = 0.65f;
        [SerializeField] bool enableAutoFire = true;
        [SerializeField] float whistleDuration = 4f;
        [SerializeField] float slashDamage = 42f;
        [SerializeField] float slashRange = 3.5f;
        [SerializeField] float slashArcDegrees = 120f;
        [SerializeField] LayerMask tapMask = ~0;

        CharacterController _cc;
        IActorView _view;
        float _whistleTimer;
        float _rollTimer;
        float _rollCdTimer;
        Vector3 _rollDir = Vector3.forward;
        float _autoFireTimer;
        string _activeVisualKey = "ash";

        public WhistleCommand Whistle { get; private set; } = WhistleCommand.None;
        public float LastHitTime { get; private set; } = -99f;
        public bool UnderAttack => Time.time - LastHitTime < 1.5f;
        public bool IsRolling => _rollTimer > 0f;
        public float RollCooldownRatio => rollCooldown <= 0f ? 0f : Mathf.Clamp01(_rollCdTimer / rollCooldown);

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _view = ActorViews.Find(this);
            if (cam == null) cam = Camera.main;
        }

        void OnEnable()
        {
            if (input == null) return;
            input.Tapped += OnTap;
            input.Swiped += OnSwipe;
            input.RollRequested += TriggerRoll;
        }

        void OnDisable()
        {
            if (input == null) return;
            input.Tapped -= OnTap;
            input.Swiped -= OnSwipe;
            input.RollRequested -= TriggerRoll;
        }

        void Update()
        {
            if (GameBootstrap.Session == null) return;

            if (_rollCdTimer > 0f) _rollCdTimer = Mathf.Max(0f, _rollCdTimer - Time.deltaTime);

            // 竖屏镜头不旋转，屏幕上=世界 +Z，屏幕右=世界 +X
            var m = input != null ? input.Move : Vector2.zero;
            var dir = new Vector3(m.x, 0f, m.y);

            if (_rollTimer > 0f)
            {
                _rollTimer -= Time.deltaTime;
                _cc.SimpleMove(_rollDir * rollSpeed);
                _view?.SetMoveVelocity(_rollDir * rollSpeed);
            }
            else
            {
                if (dir.sqrMagnitude > 0.01f) transform.forward = dir.normalized;
                _cc.SimpleMove(dir * moveSpeed);
                _view?.SetMoveVelocity(dir * moveSpeed);
            }

            if (_whistleTimer > 0f && (_whistleTimer -= Time.deltaTime) <= 0f)
                Whistle = WhistleCommand.None;

            SyncFusionVisual();

            // 自动瞄准普攻（非融合态、非输入屏蔽、周围有敌怪时自动节奏点射）
            if (enableAutoFire && !Fused && (input == null || !input.InputBlocked))
            {
                _autoFireTimer -= Time.deltaTime;
                if (_autoFireTimer <= 0f)
                {
                    var target = NearestEnemy(autoAimRadius);
                    if (target != null)
                    {
                        _autoFireTimer = autoFireInterval;
                        FireAt(target, false);
                    }
                }
            }
        }

        bool Fused
        {
            get
            {
                var s = GameBootstrap.Session;
                return s != null && (s.Fusion.State == FusionState.Armor || s.Fusion.State == FusionState.Overload);
            }
        }

        // ---------------- 输入与 UI 按钮接口 ----------------

        public void TriggerRoll()
        {
            if (_rollTimer > 0f || _rollCdTimer > 0f) return;
            var m = input != null ? input.Move : Vector2.zero;
            _rollDir = m.sqrMagnitude > 0.04f ? new Vector3(m.x, 0f, m.y).normalized : transform.forward;
            if (_rollDir.sqrMagnitude < 0.01f) _rollDir = Vector3.forward;
            transform.forward = _rollDir;
            _rollTimer = rollDuration;
            _rollCdTimer = rollCooldown;
        }

        public void TriggerBasicShot()
        {
            var s = GameBootstrap.Session;
            if (s == null) return;
            if (Fused)
            {
                Slash(transform.forward);
                return;
            }
            var target = FindWeakPointTarget(autoAimRadius) ?? NearestEnemy(autoAimRadius);
            if (target == null) return;
            bool hasWeakPoint = s.WeakPoints.IsExposed(target.Id);
            FireAt(target, hasWeakPoint);
        }

        public void TriggerWeakPointShot(EnemyActor target)
        {
            var s = GameBootstrap.Session;
            if (s == null || target == null || !target.IsAlive) return;
            FireAt(target, true);
        }

        public void ToggleWhistle()
        {
            var next = Whistle == WhistleCommand.Focus ? WhistleCommand.Recall : WhistleCommand.Focus;
            TriggerWhistle(next);
        }

        public void TriggerWhistle(WhistleCommand cmd)
        {
            Whistle = cmd;
            _whistleTimer = cmd == WhistleCommand.None ? 0f : whistleDuration;
        }

        void OnTap(Vector2 screenPos)
        {
            var s = GameBootstrap.Session;
            if (s == null) return;

            if (Fused)
            {
                Slash(transform.forward);
                return;
            }

            EnemyActor target = null;
            bool tappedWeakPoint = false;
            if (cam != null && Physics.Raycast(cam.ScreenPointToRay(screenPos), out var hit, 100f, tapMask, QueryTriggerInteraction.Collide))
            {
                var marker = hit.collider.GetComponentInParent<WeakPointMarker>();
                if (marker != null && marker.Visible) { target = marker.Owner; tappedWeakPoint = true; }
                else target = hit.collider.GetComponentInParent<EnemyActor>();
            }
            if (target == null) target = NearestEnemy(autoAimRadius);
            if (target == null) return;

            FireAt(target, tappedWeakPoint);
        }

        void FireAt(EnemyActor target, bool tappedWeakPoint)
        {
            var s = GameBootstrap.Session;
            if (s == null || target == null || !target.IsAlive) return;

            _view?.TriggerAttack(target.transform.position);
            var to = target.transform.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.01f) transform.forward = to.normalized;

            float dmg = s.WeakPoints.ResolvePlayerShot(target.Id, shotDamage, tappedWeakPoint, out bool crit);
            DealDamage(target, dmg, crit);
            CombatFeedbackBus.RaiseShotTracer(transform.position + Vector3.up * 1.1f, target.transform.position + Vector3.up * 1.0f, crit);
            if (crit)
            {
                CombatFeedbackBus.RaiseCameraShake(0.32f, 0.22f);
                CombatFeedbackBus.RaiseHitStop(0.045f);
                Debug.Log($"[SOA] 弱点暴击 {dmg:0}");
            }
        }

        void SyncFusionVisual()
        {
            if (_view == null) return;
            var s = GameBootstrap.Session;
            string desired = "ash";
            if (s != null && Fused && s.Fusion.Partner != null)
                desired = "fusion_" + s.Fusion.Partner.defId;
            if (desired != _activeVisualKey)
            {
                _activeVisualKey = desired;
                _view.Initialize(desired);
            }
        }

        void OnSwipe(Vector2 dir)
        {
            if (Fused) { Slash(new Vector3(dir.x, 0f, dir.y)); return; }
            if (Mathf.Abs(dir.y) < Mathf.Abs(dir.x)) return;
            TriggerWhistle(dir.y > 0f ? WhistleCommand.Focus : WhistleCommand.Recall);
        }

        /// <summary>UI 融合按钮调用：首次=外骨骼装甲化，装甲中再按=极限超载。</summary>
        public void PressFusion()
        {
            var s = GameBootstrap.Session;
            if (s == null) return;
            var r = s.Fusion.Activate();
            Debug.Log($"[SOA] 融合: {r}");
        }

        public void PressDisengage() => GameBootstrap.Session?.Fusion.Disengage();

        // ---------------- 战斗 ----------------

        void Slash(Vector3 dir)
        {
            if (dir.sqrMagnitude < 0.01f) return;
            transform.forward = dir.normalized;
            _view?.TriggerAttack(transform.position + dir.normalized * 2f);
            float half = slashArcDegrees * 0.5f;
            foreach (var e in EnemyActor.All.ToArray())
            {
                if (!e.IsAlive) continue;
                var to = e.transform.position - transform.position;
                to.y = 0f;
                if (to.magnitude <= slashRange && Vector3.Angle(dir, to) <= half) DealDamage(e, slashDamage, false);
            }
        }

        public void DealDamage(EnemyActor e, float baseDamage, bool isCritical = false)
        {
            var s = GameBootstrap.Session;
            float dmg = baseDamage * s.Fusion.OutgoingDamageMultiplier;
            e.TakeDamage(dmg, isCritical);
            s.Fusion.OnDamageDealt(dmg); // 充能 / 超载吸血
        }

        public void ReceiveHit(float damage)
        {
            var s = GameBootstrap.Session;
            if (s == null || IsRolling) return; // 翻滚短暂无敌帧
            LastHitTime = Time.time;
            _view?.TriggerHit();
            // 主角受击镜头微震：幅度收敛，只给“挨了一下”的顿挫，不晃动竖屏视觉锁定
            CombatFeedbackBus.RaiseCameraShake(0.18f, 0.16f);
            CombatFeedbackBus.RaiseHitStop(0.03f);
            s.Fusion.AddGauge(damage * 0.5f);
            CombatFeedbackBus.RaiseDamagePopup(transform.position + Vector3.up * 1.8f, damage, false, true);
            var outcome = s.DamagePlayer(damage, out var sacrificed);
            if (outcome == LethalOutcome.SacrificeTriggered)
                Debug.Log($"[SOA] {sacrificed.defId} 舍命替死");
            else if (outcome == LethalOutcome.PlayerDown)
                OnPlayerDown();
        }

        void OnPlayerDown()
        {
            var s = GameBootstrap.Session;
            s.Fusion.Disengage();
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
