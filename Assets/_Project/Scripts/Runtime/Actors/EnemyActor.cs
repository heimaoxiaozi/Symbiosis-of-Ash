using System.Collections.Generic;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// MVP 敌人：追主角、近身攻击。后续模块化拼接（躯干+头+四肢+寄生器官）在此之上叠加组件。
    /// 所有敌人注册到静态列表，供伙伴感知层查询（MVP 规模下比物理查询更省）。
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

        public int Id { get; private set; }
        public float Hp { get; private set; }
        public float MaxHp => maxHp;
        public bool IsElite => isElite;
        public bool IsAlive => Hp > 0f;
        public float HpRatio => Hp / maxHp;

        /// <summary>被打时记录攻击者，给“主角正在挨打”等感知用。</summary>
        public float LastAttackTime { get; private set; } = -99f;

        PlayerActor _player;
        float _cooldown;

        void OnEnable()
        {
            Id = _nextId++;
            Hp = maxHp;
            All.Add(this);
        }

        void OnDisable() => All.Remove(this);

        void Start() => _player = FindObjectOfType<PlayerActor>();

        void Update()
        {
            if (!IsAlive || _player == null || GameBootstrap.Session == null) return;
            _cooldown -= Time.deltaTime;
            var to = _player.transform.position - transform.position;
            to.y = 0f;
            if (to.magnitude > attackRange)
            {
                transform.position += to.normalized * moveSpeed * Time.deltaTime;
                transform.forward = to.normalized;
            }
            else if (_cooldown <= 0f)
            {
                _cooldown = attackInterval;
                LastAttackTime = Time.time;
                _player.ReceiveHit(attackDamage);
            }
        }

        public void TakeDamage(float amount)
        {
            if (!IsAlive) return;
            Hp = Mathf.Max(0f, Hp - amount);
            if (!IsAlive) Die();
        }

        void Die()
        {
            // TODO(Antigravity): 处决/血肉崩坏演出、掉落器官与素材
            gameObject.SetActive(false);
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
