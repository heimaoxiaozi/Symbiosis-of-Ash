using System.Collections.Generic;
using SOA.Core.Data;
using SOA.Core.Roster;

namespace SOA.Core.Bonding
{
    public enum BondAction { BattlefieldRescue, EcologicalFeeding, DuelRecognition }

    public enum FeedOutcome { Preferred, Accepted, Rejected, Neutral, NoStock }

    /// <summary>野外异类的结缘进度（未入队前），按目标单位 id 跟踪。</summary>
    public class BondProgress
    {
        public string wildId;
        public string defId;
        public float resonance;
        public HashSet<BondAction> actionsDone = new HashSet<BondAction>();
    }

    /// <summary>
    /// 非捕捉“三步结缘”：战地救援 / 生态投喂 / 强者决斗，任意组合累计共鸣值达到阈值即结缘。
    /// 无概率、无精灵球——结果完全由玩家行为决定。
    /// </summary>
    public class BondingService
    {
        readonly ConfigDatabase _db;
        readonly Dictionary<string, BondProgress> _progress = new Dictionary<string, BondProgress>();

        public BondingService(ConfigDatabase db) { _db = db; }

        public BondProgress Get(string wildId, string defId)
        {
            if (!_progress.TryGetValue(wildId, out var p))
                _progress[wildId] = p = new BondProgress { wildId = wildId, defId = defId };
            return p;
        }

        /// <summary>返回 true 表示本次行为后已可结缘。</summary>
        public bool Apply(string wildId, string defId, BondAction action, string foodId = null)
        {
            var rules = _db.Raw.bonding;
            var p = Get(wildId, defId);
            switch (action)
            {
                case BondAction.BattlefieldRescue:
                    if (p.actionsDone.Add(action)) p.resonance += rules.rescueGain; // 同一种救援只计一次
                    break;
                case BondAction.DuelRecognition:
                    if (p.actionsDone.Add(action)) p.resonance += rules.duelGain;
                    break;
                case BondAction.EcologicalFeeding:
                    var outcome = Classify(_db.Diet(_db.Companion(defId).dietGroup), _db.Food(foodId));
                    if (outcome == FeedOutcome.Preferred) p.resonance += rules.feedGainPreferred;
                    else if (outcome == FeedOutcome.Accepted) p.resonance += rules.feedGainAccepted;
                    else if (outcome == FeedOutcome.Rejected) p.resonance = System.Math.Max(0f, p.resonance - rules.feedGainPreferred);
                    p.actionsDone.Add(action);
                    break;
            }
            return p.resonance >= rules.resonanceRequired;
        }

        public bool IsReady(string wildId) =>
            _progress.TryGetValue(wildId, out var p) && p.resonance >= _db.Raw.bonding.resonanceRequired;

        /// <summary>完成结缘：生成实例并尝试入队。满员时返回 RosterFull，进度保留，等玩家去放归。</summary>
        public AddResult Complete(string wildId, CompanionRoster roster, string newInstanceId, out CompanionInstance instance)
        {
            instance = null;
            if (!IsReady(wildId)) return AddResult.RosterFull;
            if (roster.IsFull) return AddResult.RosterFull;
            var p = _progress[wildId];
            instance = CompanionInstance.Create(_db.Companion(p.defId), newInstanceId);
            var r = roster.Add(instance);
            if (r != AddResult.RosterFull) _progress.Remove(wildId);
            return r;
        }

        public static FeedOutcome Classify(DietGroupDef diet, FoodDef food)
        {
            foreach (var t in food.tags) if (diet.forbiddenTags.Contains(t)) return FeedOutcome.Rejected; // 禁忌优先
            foreach (var t in food.tags) if (diet.preferredTags.Contains(t)) return FeedOutcome.Preferred;
            foreach (var t in food.tags) if (diet.acceptedTags.Contains(t)) return FeedOutcome.Accepted;
            return FeedOutcome.Neutral;
        }
    }

    /// <summary>已入队伙伴的日常投喂：好感、稳定度、排异。</summary>
    public class FeedingService
    {
        readonly ConfigDatabase _db;
        readonly EventBus _bus;

        public FeedingService(ConfigDatabase db, EventBus bus = null) { _db = db; _bus = bus; }

        public FeedOutcome Feed(CompanionInstance c, string foodId)
        {
            var diet = _db.Diet(_db.Companion(c.defId).dietGroup);
            var food = _db.Food(foodId);
            var outcome = BondingService.Classify(diet, food);
            switch (outcome)
            {
                case FeedOutcome.Preferred:
                    c.ChangeAffinity(diet.preferredAffinity);
                    c.hp = System.Math.Min(c.maxHp, c.hp + food.nutrition);
                    break;
                case FeedOutcome.Accepted:
                    c.ChangeAffinity(diet.acceptedAffinity);
                    c.hp = System.Math.Min(c.maxHp, c.hp + food.nutrition * 0.5f);
                    break;
                case FeedOutcome.Rejected:
                    c.ChangeAffinity(diet.forbiddenAffinityPenalty);
                    c.ChangeStability(diet.forbiddenStabilityPenalty); // 排异反应
                    _bus?.Publish(new FeedingRejected { instanceId = c.instanceId, foodId = foodId });
                    break;
            }
            return outcome;
        }
    }
}
