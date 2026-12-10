using System;
using System.Collections.Generic;
using SOA.Core.Data;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// MVP 敌人：追主角、近身攻击、受击闪白与飘字反馈、死亡掉落魂质与变异提取物。
    /// 所有敌人注册到静态列表，供伙伴感知层查询。
    /// </summary>
    public class EnemyActor : MonoBehaviour
    {
        public static readonly List<EnemyActor> All = new List<EnemyActor>();
        static int _nextId = 1;

        [SerializeField] float maxHp = 120f;
        [SerializeField] bool isElite;
        [SerializeField] float moveSpeed = 2.5f;
        [SerializeField] float attackRange = 1.6f;
        [SerializeField] float attackDamage = 12f;
        [SerializeField] float attackInterval = 1.4f;
        [SerializeField] int soulReward = 35;

        public int Id { get; private set; }
        public float Hp { get; private set; }
        public float MaxHp => maxHp;
        public bool IsElite => isElite;
        public bool IsBoss { get; private set; }
        public string MonsterId { get; private set; }
        public bool IsAlive => Hp > 0f;
        public float HpRatio => maxHp <= 0f ? 0f : Hp / maxHp;

        Action<EnemyActor> _onKilled;
        bool _managedByEncounter;

        public void ConfigureFromMonster(MonsterDef def, bool waveElite, bool waveBoss, Action<EnemyActor> onKilled)
        {
            if (def != null)
            {
                MonsterId = def.id;
                maxHp = Mathf.Max(1f, def.baseHp);
                attackDamage = Mathf.Max(1f, def.baseAttack);
                IsBoss = def.rank == MonsterRank.Boss || waveBoss;
                isElite = IsBoss || def.rank == MonsterRank.Elite || waveElite;
                moveSpeed = IsBoss ? 2.1f : (isElite ? 2.5f : 2.9f);
                attackRange = IsBoss ? 2.6f : (isElite ? 2.0f : 1.6f);
            }
            Hp = maxHp;
            _onKilled = onKilled;
            _managedByEncounter = true;
        }

        /// <summary>被打时记录攻击者，给“主角正在挨打”等感知用。</summary>
        public float LastAttackTime { get; private set; } = -99f;

        PlayerActor _player;
        float _cooldown;
        float _flashTimer;
        IActorView _view;
        Renderer[] _renderers;
        Color[] _baseColors;

        void OnEnable()
        {
            Id = _nextId++;
            Hp = maxHp;
            All.Add(this);
        }

        void OnDisable() => All.Remove(this);

        void Start()
        {
            _player = FindAnyObjectByType<PlayerActor>();
            _view = ActorViews.Find(this);
            _renderers = GetComponentsInChildren<Renderer>(true);
            _baseColors = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null && _renderers[i].sharedMaterial != null && _renderers[i].sharedMaterial.HasProperty("_Color"))
                    _baseColors[i] = _renderers[i].sharedMaterial.color;
                else
                    _baseColors[i] = Color.white;
            }
        }

        void Update()
        {
            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.deltaTime;
                if (_flashTimer <= 0f) RestoreTint();
            }

            if (!IsAlive || _player == null || GameBootstrap.Session == null) return;
            _cooldown -= Time.deltaTime;
            var to = _player.transform.position - transform.position;
            to.y = 0f;
            if (to.magnitude > attackRange)
            {
                transform.position += to.normalized * moveSpeed * Time.deltaTime;
                transform.forward = to.normalized;
                _view?.SetMoveVelocity(to.normalized * moveSpeed);
            }
            else if (_cooldown <= 0f)
            {
                _cooldown = attackInterval;
                LastAttackTime = Time.time;
                _view?.TriggerAttack(_player.transform.position);
                // 攻击姿态整图（art.json attackSprite，如 enemy_crawler_attack）；没有攻击图时无事发生
                (_view as IWeaponMountView)?.PulsePose(ActorPose.Attack, Mathf.Clamp(attackInterval * 0.4f, 0.35f, 0.7f));
                _player.ReceiveHit(attackDamage);
            }
        }

        public void TakeDamage(float amount, bool isCritical = false)
        {
            if (!IsAlive) return;
            Hp = Mathf.Max(0f, Hp - amount);

            // 视觉受击反馈：飘字 + 闪红/闪白 + 轻微击退
            CombatFeedbackBus.RaiseDamagePopup(
                transform.position + Vector3.up * (isElite ? 2.6f : 1.7f),
                amount,
                isCritical,
                false);
            TriggerHitFlash(isCritical);
            if (_player != null)
            {
                var push = (transform.position - _player.transform.position);
                push.y = 0f;
                if (push.sqrMagnitude > 0.01f)
                    transform.position += push.normalized * (isCritical ? 0.35f : 0.14f);
            }

            if (!IsAlive) Die();
        }

        void TriggerHitFlash(bool critical)
        {
            _flashTimer = critical ? 0.16f : 0.09f;
            if (_view != null)
            {
                var viewFlash = critical ? new Color(1f, 0.35f, 0.25f) : Color.white;
                if (_view is BillboardSpriteView sv) sv.Flash(viewFlash, _flashTimer);
                else if (_view is Billboard25D bb) bb.Flash(viewFlash, _flashTimer);
                else _view.TriggerHit();
                return;
            }
            if (_renderers == null) return;
            var flashCol = critical ? new Color(1f, 0.25f, 0.2f) : Color.white;
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null || r.GetComponentInParent<WeakPointMarker>() != null) continue;
                if (r.material != null && r.material.HasProperty("_Color")) r.material.color = flashCol;
            }
        }

        void RestoreTint()
        {
            if (_view != null) return;
            if (_renderers == null || _baseColors == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null || r.GetComponentInParent<WeakPointMarker>() != null) continue;
                if (r.material != null && r.material.HasProperty("_Color")) r.material.color = _baseColors[i];
            }
        }

        void Die()
        {
            // 击杀 / 处决镜头微震：按体型收敛，杂兵几乎只是一顿，精英/首领略强，始终不破坏竖屏阅读
            if (IsBoss) { CombatFeedbackBus.RaiseCameraShake(0.5f, 0.4f); CombatFeedbackBus.RaiseHitStop(0.06f); }
            else if (isElite) { CombatFeedbackBus.RaiseCameraShake(0.28f, 0.2f); CombatFeedbackBus.RaiseHitStop(0.035f); }
            else CombatFeedbackBus.RaiseCameraShake(0.14f, 0.18f);

            if (!_managedByEncounter)
            {
                var s = GameBootstrap.Session;
                if (s != null)
                {
                    int souls = soulReward > 0 ? soulReward : (isElite ? 250 : 35);
                    s.Inventory.AddSoul(souls);
                    CombatFeedbackBus.RaiseCurrencyChanged();
                }
            }
            var cb = _onKilled;
            _onKilled = null;
            gameObject.SetActive(false);
            cb?.Invoke(this);
        }

        static void AddWorldCounter(Core.GameSession s, string key, int delta)
        {
            s.World.flags.TryGetValue(key, out int cur);
            s.World.flags[key] = cur + delta;
        }

        public static int CountNear(Vector3 pos, float radius)
        {
            int n = 0;
            float r2 = radius * radius;
            foreach (var e in All) if (e.IsAlive && (e.transform.position - pos).sqrMagnitude <= r2) n++;
            return n;
        }
    }
}
