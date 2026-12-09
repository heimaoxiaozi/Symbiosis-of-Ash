using System.Collections.Generic;
using SOA.Core.Roster;

namespace SOA.Core.Combat
{
    /// <summary>红色弱点准星：伙伴特定招式命中后暴露，主角点击弱点造成暴击。</summary>
    public class WeakPointTracker
    {
        public float critMultiplier = 3f;
        readonly Dictionary<int, float> _exposed = new Dictionary<int, float>();
        readonly EventBus _bus;

        public WeakPointTracker(EventBus bus = null) { _bus = bus; }

        public void Expose(int targetId, float duration)
        {
            _exposed.TryGetValue(targetId, out var cur);
            _exposed[targetId] = System.Math.Max(cur, duration);
            _bus?.Publish(new WeakPointExposed { targetId = targetId, duration = duration });
        }

        public bool IsExposed(int targetId) => _exposed.ContainsKey(targetId);

        public void Tick(float dt)
        {
            if (_exposed.Count == 0) return;
            foreach (var k in new List<int>(_exposed.Keys))
            {
                var v = _exposed[k] - dt;
                if (v <= 0f) _exposed.Remove(k); else _exposed[k] = v;
            }
        }

        /// <summary>主角射击结算。tappedWeakPoint = 玩家是否点中了弱点准星。暴击后弱点消耗掉。</summary>
        public float ResolvePlayerShot(int targetId, float baseDamage, bool tappedWeakPoint, out bool crit)
        {
            crit = tappedWeakPoint && _exposed.Remove(targetId);
            return crit ? baseDamage * critMultiplier : baseDamage;
        }
    }

    public enum LethalOutcome { NotLethal, SacrificeTriggered, PlayerDown }

    /// <summary>致命伤判定：舍命替死 → 篝火重塑。</summary>
    public class DeathRules
    {
        public float sacrificeAffinityThreshold = 40f;
        public float sanityPenaltyPerDeath = 15f;

        readonly EventBus _bus;
        public DeathRules(EventBus bus = null) { _bus = bus; }

        /// <summary>
        /// 所有打到主角身上的伤害都走这里。返回实际结果；替死时伤害被伙伴吞下，伙伴陷入重伤。
        /// 替死优先选好感最高、仍可战斗的随行伙伴。
        /// </summary>
        public LethalOutcome ApplyDamageToPlayer(PlayerVitals player, float damage, IReadOnlyList<CompanionInstance> activeParty, out CompanionInstance sacrificed)
        {
            sacrificed = null;
            if (damage < player.hp)
            {
                player.hp -= damage;
                return LethalOutcome.NotLethal;
            }

            CompanionInstance best = null;
            foreach (var c in activeParty)
                if (c.CanFight && c.affinity >= sacrificeAffinityThreshold && (best == null || c.affinity > best.affinity))
                    best = c;

            if (best != null)
            {
                best.criticallyInjured = true;
                best.hp = 1f;
                player.hp = System.Math.Max(1f, player.hp); // 伤害完全被挡下
                sacrificed = best;
                _bus?.Publish(new CompanionSacrificed { instanceId = best.instanceId });
                return LethalOutcome.SacrificeTriggered;
            }

            player.hp = 0f;
            return LethalOutcome.PlayerDown;
        }

        /// <summary>左臂原液在篝火重塑肉身：侵蚀加深、理智上限暂降、满血复活。掉落行囊由 Runtime 生成拾取点。</summary>
        public void ReviveAtCampfire(PlayerVitals player, string campfireId)
        {
            player.corruptionLevel++;
            player.sanityMaxPenalty += sanityPenaltyPerDeath;
            player.sanity = System.Math.Min(player.sanity, player.SanityMax);
            player.hp = player.maxHp;
            _bus?.Publish(new PlayerRevived { campfireId = campfireId, corruptionLevel = player.corruptionLevel });
        }
    }

    /// <summary>安全屋伤病疗养岗：重伤伙伴放入疗养槽后随时间恢复。</summary>
    public static class Infirmary
    {
        public static void Treat(CompanionInstance c, float dt, float healPerSec)
        {
            if (c == null) return;
            c.hp = System.Math.Min(c.maxHp, c.hp + healPerSec * dt);
            if (c.criticallyInjured && c.hp >= c.maxHp * 0.5f) c.criticallyInjured = false;
        }
    }
}
