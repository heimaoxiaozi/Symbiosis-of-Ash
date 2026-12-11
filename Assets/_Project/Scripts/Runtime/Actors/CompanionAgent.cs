using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Combat.UtilityAI;
using SOA.Core.Data;
using SOA.Core.Roster;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 伙伴的场景代理：感知层（填 CombatContext）+ 执行层（单武器自动攻击、自动招式、动画触发）。
    /// 决策完全交给 Core 的 UtilityBrain（阶段B 降级为辅助）。
    ///
    /// 阶段B（Aim Only / 站桩）：伙伴在主角两侧后方的掩体站位不走位追敌；
    /// 单武器按 companions.json 的 weapon.attackInterval 向纵深最近的敌人自动攻击（泣环 = 紫电环刃，铁证 = 熔渣战锤重击）；
    /// 自动招式 Decide → Execute（向前纵深释放，不再走到射程内）→ CommitSkill。Cover 态全员蹲伏，不攻击也不放招。
    /// </summary>
    public class CompanionAgent : MonoBehaviour
    {
        public enum FormationSide { Left = -1, Right = 1 }

        [SerializeField] int activeSlotIndex;          // 对应 Roster.Active[0/1]
        [SerializeField] FormationSide side = FormationSide.Left;
        [SerializeField] Vector2 formationOffset = new Vector2(1.8f, -1.2f); // 竖屏三角站位：主角在前，伙伴两侧后方
        [SerializeField] float perceptionRadius = 15f;
        [SerializeField] float ownerThreatRadius = 4f;
        [SerializeField] float selfCrowdRadius = 4f;
        [SerializeField] float decisionInterval = 0.25f;
        [SerializeField] Animator animator;            // 可选：Spine/2D 骨骼动画桥接，trigger 名 = skillId

        PlayerActor _owner;
        IActorView _view;
        IActorView View => _view ?? (_view = ActorViews.Find(this));
        CompanionInstance _data;
        UtilityBrain _brain;
        readonly CombatContext _ctx = new CombatContext();
        float _decisionTimer;
        string _pendingSkill;
        EnemyActor _pendingTarget;
        float _moveSpeed = 5f;
        float _weaponTimer;
        WeaponDef _weapon;   // 单武器聚焦（不换枪），绑定随行槽时从配置读取

        public CompanionInstance Data => _data;
        public UtilityBrain Brain => _brain;
        public string PendingSkill => _pendingSkill;
        public EnemyActor PendingTarget => _pendingTarget;

        Renderer[] _renderers;
        bool _visible = true;

        void Start()
        {
            _owner = FindAnyObjectByType<PlayerActor>();
            _renderers = GetComponentsInChildren<Renderer>(true);
        }

        void SetVisible(bool v)
        {
            if (v == _visible || _renderers == null) return;
            _visible = v;
            foreach (var r in _renderers) r.enabled = v;
        }

        void Update()
        {
            var s = GameBootstrap.Session;
            if (s == null || _owner == null) return;
            _burstSkill.Bind(s, OnBurstStage);
            bool bound = Bind(s);
            SetVisible(bound); // 随行槽为空时隐藏（不禁用物体，否则之后无法重新绑定）
            if (!bound) return;
            FollowOwner(); // 只负责就位到掩体站位（主角站桩，伙伴到位后即静止）
            // 全队共用同一 Aiming/Cover 与准星：蹲伏一起下沉缩入掩体线，探身一起随准星偏转
            (View as ICombatPoseView)?.SetCombatPose(s.Stance.InCover, _owner.AimNormalized.x, _owner.AimNormalized.y);
            if (!_data.CanFight) return;
            if (s.Stance.InCover) return; // 全队蹲伏：不攻击、不放招

            UpdateWeapon(s);

            _decisionTimer -= Time.deltaTime;
            if (_pendingSkill == null && _decisionTimer <= 0f)
            {
                _decisionTimer = decisionInterval;
                Think(s);
            }

            if (_pendingSkill != null) Pursue(s);
        }

        // ---------------- 单武器自动攻击 ----------------

        void UpdateWeapon(Core.GameSession s)
        {
            if (_weapon == null) return;
            _weaponTimer -= Time.deltaTime;
            if (_weaponTimer > 0f) return;
            var presenter = Presenter;
            if (presenter.Busy) return;                 // 环刃还在空中 / 战锤还没落地：等它
            var target = _owner.NearestEnemy(s.CombatTuning.fire.autoAimRadius);
            if (target == null) return;

            float dmg = WeaponRules.BaseShotDamage(s.CombatTuning.fire, _weapon);
            // 泣环：空手挥掷 → 独立环刃弧线飞出、命中、回旋收回；铁证：火箭筒开火 → 火箭飞到目标爆炸，溅射周围。
            // 伤害在“真正命中”时经 DealDamage 结算（统一 Full Burst 增伤与 Burst 充能）。
            bool fired = presenter.Attack(target, s.Burst.IsFullBurst, false,
                hit => { if (hit != null && _owner != null) _owner.DealDamage(hit, dmg); },
                (e, mul) => { if (e != null && _owner != null) _owner.DealDamage(e, dmg * mul); });   // 火箭爆炸溅射
            if (fired) _weaponTimer = _weapon.attackInterval * s.Burst.AttackIntervalScale; // Full Burst 攻速提升
        }

        readonly BurstStageListener _burstSkill = new BurstStageListener();

        /// <summary>场上启用中的伙伴（CoverLineFitter 等表现层用，免去 FindObjectsByType 全场扫描）。</summary>
        public static readonly System.Collections.Generic.List<CompanionAgent> Active = new System.Collections.Generic.List<CompanionAgent>();

        void OnEnable() { if (!Active.Contains(this)) Active.Add(this); CombatFeedbackBus.SquadHitRequested += OnSquadHit; }

        // 小队挨打时队友也一起受击泛白 / 错位回弹（原来只有主角抖，旁边两人毫无反应）
        void OnSquadHit(float severity) => View?.TriggerHit();

        void OnDisable() { Active.Remove(this); _burstSkill.Unbind(); CombatFeedbackBus.SquadHitRequested -= OnSquadHit; }

        /// <summary>伙伴担当的 Burst 段（铁证 I 破盾重击 / 泣环 II 紫电环刃群控爆裂）：数值走 Core BurstSkillRules。</summary>
        void OnBurstStage(BurstStageAdvanced evt)
        {
            var s = GameBootstrap.Session;
            if (s == null || _owner == null || _data == null || _weapon == null || !_data.CanFight || s.Stance.InCover) return;
            if (s.BurstStageOf(_data.defId) != evt.to) return;
            var target = _owner.NearestEnemy(s.CombatTuning.fire.autoAimRadius);
            if (target == null) return;
            var plan = BurstSkillRules.Plan(evt.to, s.CombatTuning.burst, WeaponRules.BurstBaseDamage(s.CombatTuning.fire, _weapon));
            Presenter.BurstStrike(plan, target, e => { if (_owner != null) _owner.ApplyBurstHit(e, plan); });
        }

        WeaponPresenter _presenter;
        WeaponPresenter Presenter
        {
            get
            {
                if (_presenter == null)
                {
                    _presenter = GetComponent<WeaponPresenter>();
                    if (_presenter == null) _presenter = gameObject.AddComponent<WeaponPresenter>(); // 兜底
                }
                if (_presenter.Weapon != _weapon) _presenter.Bind(_weapon);
                return _presenter;
            }
        }

        bool Bind(Core.GameSession s)
        {
            var active = s.Roster.Active;
            if (activeSlotIndex >= active.Count) return false;
            if (_data != active[activeSlotIndex])
            {
                _data = active[activeSlotIndex];
                _brain = s.BrainFor(_data);
                _moveSpeed = s.Db.Companion(_data.defId).moveSpeed;
                _weapon = s.Db.Companion(_data.defId).weapon;
                _weaponTimer = _weapon != null ? _weapon.attackInterval * 0.5f : 0f; // 错开主角首发
                _pendingSkill = null;
                var view = View;
                if (view != null)
                {
                    view.Initialize(_data.defId);
                    if (view is BillboardSpriteView sv) sv.BindCompanionInstance(_data.instanceId, _data.visualParts);
                    else if (view is Billboard25D bb) bb.BindCompanionInstance(_data.instanceId, _data.visualParts);
                }
            }
            return true;
        }

        // ---------------- 感知 + 决策 ----------------

        void Think(Core.GameSession s)
        {
            EnemyActor bestTarget = null;
            float bestScore = 0f;
            foreach (var e in EnemyActor.All)
            {
                if (!e.IsTargetable) continue;
                if ((e.transform.position - transform.position).sqrMagnitude > perceptionRadius * perceptionRadius) continue;
                Fill(s, e);
                float score = _brain.BestScore(_ctx);
                if (score > bestScore) { bestScore = score; bestTarget = e; }
            }
            if (bestTarget == null) return;

            Fill(s, bestTarget);
            var d = _brain.Decide(_ctx);
            if (d.skillId == null) return;
            _pendingSkill = d.skillId;
            _pendingTarget = bestTarget;
        }

        void Fill(Core.GameSession s, EnemyActor e)
        {
            _ctx.Reset();
            _ctx.targetId = e.Id;
            var ownerPos = _owner.transform.position;
            _ctx.Set(ContextKey.DistanceToTarget, Vector3.Distance(transform.position, e.transform.position))
                .Set(ContextKey.EnemiesNearSelf, EnemyActor.CountNear(transform.position, selfCrowdRadius))
                .Set(ContextKey.EnemiesNearOwner, EnemyActor.CountNear(ownerPos, ownerThreatRadius))
                .Set(ContextKey.OwnerHpRatio, s.Player.HpRatio)
                .Set(ContextKey.SelfHpRatio, _data.hp / _data.maxHp)
                .Set(ContextKey.TargetHpRatio, e.HpRatio)
                .Set(ContextKey.TargetIsElite, e.IsElite)
                .Set(ContextKey.TargetWeakPointExposed, s.WeakPoints.IsExposed(e.Id))
                .Set(ContextKey.OwnerUnderAttack, _owner.UnderAttack)
                .WithWhistle(_owner.Whistle);
            s.Party.FillContext(_data.instanceId, _ctx);
        }

        // ---------------- 执行 ----------------

        void Pursue(Core.GameSession s)
        {
            var def = s.Db.Skill(_pendingSkill);
            bool selfCast = def.category == SkillCategory.Protect;
            if (!selfCast && (_pendingTarget == null || !_pendingTarget.IsAlive)) { _pendingSkill = null; return; }

            if (!selfCast)
            {
                // 站桩：不再走到射程内，直接向前纵深对目标释放。
                var to = _pendingTarget.transform.position - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.0001f) transform.forward = to.normalized;
            }
            Execute(s, def);
        }

        void Execute(Core.GameSession s, SkillDef def)
        {
            var prog = _data.GetSkill(def.id);
            var stage = def.stages[(int)(prog != null ? prog.stage : SkillStage.Nascent)];
            float dmg = s.Db.Companion(_data.defId).baseAttack * stage.power;
            View?.TriggerAttack(_pendingTarget != null ? _pendingTarget.transform.position : _owner.transform.position);

            if (def.category == SkillCategory.Protect)
            {
                // MVP：护盾近似为回血；正式实现应加护盾层与反伤（extraEffect）
                s.Player.Heal(dmg * 2f);
            }
            else if (def.aoeRadius > 0f)
            {
                var center = _pendingTarget.transform.position;
                foreach (var e in EnemyActor.All.ToArray()) // TakeDamage 可能触发死亡并移出列表
                    if (e.IsAlive && Vector3.Distance(e.transform.position, center) <= def.aoeRadius)
                        e.TakeDamage(dmg * 0.6f);
            }
            else
            {
                _pendingTarget.TakeDamage(dmg);
            }

            if (animator != null) animator.SetTrigger(def.id);
            s.ExecuteCompanionSkill(_data, def.id, _pendingTarget != null ? _pendingTarget.Id : -1);
            s.Burst.AddGauge(s.CombatTuning.fire.burstGainOnCompanionSkill); // 伙伴施放技能为全队 Burst 槽充能（combat.fire）
            _pendingSkill = null;
            _pendingTarget = null;
        }

        void FollowOwner()
        {
            var o = _owner.transform;
            var slot = o.position + new Vector3(formationOffset.x * (int)side, 0f, formationOffset.y);
            if ((slot - transform.position).sqrMagnitude > 0.25f) MoveTowards(slot);
        }

        void MoveTowards(Vector3 p)
        {
            var to = p - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.0001f) return;
            float speed = _owner.Whistle == WhistleCommand.Recall ? _moveSpeed * 1.4f : _moveSpeed;
            transform.position += to.normalized * Mathf.Min(speed * Time.deltaTime, to.magnitude);
            transform.forward = to.normalized;
            View?.SetMoveVelocity(to.normalized * speed);
        }
    }
}
