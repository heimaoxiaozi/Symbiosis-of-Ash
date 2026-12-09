using SOA.Core.Combat;
using SOA.Core.Data;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 主角：单指移动、点射 / 点击弱点暴击、上下划哨音、融合激活与融合态劈砍。
    /// 规则全部委托给 GameSession，这里只做表现与空间查询。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerActor : MonoBehaviour
    {
        [SerializeField] OneThumbInput input;
        [SerializeField] Camera cam;
        [SerializeField] float moveSpeed = 5f;
        [SerializeField] float shotDamage = 12f;
        [SerializeField] float autoAimRadius = 12f;
        [SerializeField] float whistleDuration = 4f;
        [SerializeField] float slashDamage = 35f;
        [SerializeField] float slashRange = 3f;
        [SerializeField] float slashArcDegrees = 120f;
        [SerializeField] LayerMask tapMask = ~0;

        CharacterController _cc;
        float _whistleTimer;

        public WhistleCommand Whistle { get; private set; } = WhistleCommand.None;
        public float LastHitTime { get; private set; } = -99f;
        public bool UnderAttack => Time.time - LastHitTime < 1.5f;

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (cam == null) cam = Camera.main;
        }

        void OnEnable()
        {
            if (input == null) return;
            input.Tapped += OnTap;
            input.Swiped += OnSwipe;
        }

        void OnDisable()
        {
            if (input == null) return;
            input.Tapped -= OnTap;
            input.Swiped -= OnSwipe;
        }

        void Update()
        {
            if (GameBootstrap.Session == null) return;
            // 竖屏镜头不旋转，屏幕上=世界 +Z，屏幕右=世界 +X
            var m = input != null ? input.Move : Vector2.zero;
            var dir = new Vector3(m.x, 0f, m.y);
            if (dir.sqrMagnitude > 0.01f) transform.forward = dir.normalized;
            _cc.SimpleMove(dir * moveSpeed);

            if (_whistleTimer > 0f && (_whistleTimer -= Time.deltaTime) <= 0f) Whistle = WhistleCommand.None;
        }

        bool Fused
        {
            get
            {
                var s = GameBootstrap.Session;
                return s != null && (s.Fusion.State == FusionState.Armor || s.Fusion.State == FusionState.Overload);
            }
        }

        // ---------------- 输入 ----------------

        void OnTap(Vector2 screenPos)
        {
            var s = GameBootstrap.Session;
            if (s == null) return;

            EnemyActor target = null;
            bool tappedWeakPoint = false;
            if (Physics.Raycast(cam.ScreenPointToRay(screenPos), out var hit, 100f, tapMask, QueryTriggerInteraction.Collide))
            {
                var marker = hit.collider.GetComponentInParent<WeakPointMarker>();
                if (marker != null && marker.Visible) { target = marker.Owner; tappedWeakPoint = true; }
                else target = hit.collider.GetComponentInParent<EnemyActor>();
            }
            if (target == null) target = NearestEnemy(autoAimRadius); // 自动准星
            if (target == null) return;

            float dmg = s.WeakPoints.ResolvePlayerShot(target.Id, shotDamage, tappedWeakPoint, out bool crit);
            DealDamage(target, dmg);
            if (crit) Debug.Log($"[SOA] 弱点暴击 {dmg}"); // TODO(Antigravity): 暴击处决特写
        }

        void OnSwipe(Vector2 dir)
        {
            if (Fused) { Slash(new Vector3(dir.x, 0f, dir.y)); return; }
            if (Mathf.Abs(dir.y) < Mathf.Abs(dir.x)) return;
            Whistle = dir.y > 0f ? WhistleCommand.Focus : WhistleCommand.Recall;
            _whistleTimer = whistleDuration;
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
            float half = slashArcDegrees * 0.5f;
            foreach (var e in EnemyActor.All.ToArray()) // 击杀会把敌人移出列表
            {
                if (!e.IsAlive) continue;
                var to = e.transform.position - transform.position;
                to.y = 0f;
                if (to.magnitude <= slashRange && Vector3.Angle(dir, to) <= half) DealDamage(e, slashDamage);
            }
        }

        public void DealDamage(EnemyActor e, float baseDamage)
        {
            var s = GameBootstrap.Session;
            float dmg = baseDamage * s.Fusion.OutgoingDamageMultiplier;
            e.TakeDamage(dmg);
            s.Fusion.OnDamageDealt(dmg); // 充能 / 超载吸血
        }

        public void ReceiveHit(float damage)
        {
            var s = GameBootstrap.Session;
            if (s == null) return;
            LastHitTime = Time.time;
            s.Fusion.AddGauge(damage * 0.5f);
            var outcome = s.DamagePlayer(damage, out var sacrificed);
            if (outcome == LethalOutcome.SacrificeTriggered)
                Debug.Log($"[SOA] {sacrificed.defId} 舍命替死"); // TODO(Antigravity): 替死演出
            else if (outcome == LethalOutcome.PlayerDown)
                OnPlayerDown();
        }

        void OnPlayerDown()
        {
            // TODO(Antigravity): 掉落行囊拾取点、黑屏、传送到最近篝火
            var s = GameBootstrap.Session;
            s.Fusion.Disengage();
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
    }
}
