using SOA.Core.Combat.UtilityAI;
using SOA.Core.Data;
using SOA.Core.Roster;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 伙伴的场景代理：感知层（填 CombatContext）+ 执行层（移动、出招、动画触发）。
    /// 决策完全交给 Core 的 UtilityBrain。
    ///
    /// 出招流程：Decide → 记住 pendingSkill → 走到招式射程内 → Execute（伤害/效果）→ CommitSkill（冷却/熟练度/连携/弱点）。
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
            bool bound = Bind(s);
            SetVisible(bound); // 随行槽为空时隐藏（不禁用物体，否则之后无法重新绑定）
            if (!bound) return;
            if (!_data.CanFight) { FollowOwner(); return; }

            // 融合中：本伙伴化作战甲，隐藏本体
            if (s.Fusion.Partner == _data && (s.Fusion.State == Core.Combat.FusionState.Armor || s.Fusion.State == Core.Combat.FusionState.Overload))
            {
                transform.position = _owner.transform.position;
                return;
            }

            _decisionTimer -= Time.deltaTime;
            if (_pendingSkill == null && _decisionTimer <= 0f)
            {
                _decisionTimer = decisionInterval;
                Think(s);
            }

            if (_pendingSkill != null) Pursue(s);
            else FollowOwner();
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
                if (!e.IsAlive) continue;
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
                var to = _pendingTarget.transform.position - transform.position;
                to.y = 0f;
                if (to.magnitude > def.range)
                {
                    MoveTowards(_pendingTarget.transform.position);
                    return;
                }
                transform.forward = to.normalized;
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
            s.Fusion.AddGauge(4f);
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
