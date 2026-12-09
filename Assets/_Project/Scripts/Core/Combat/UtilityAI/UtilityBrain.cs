using System.Collections.Generic;
using SOA.Core.Data;
using SOA.Core.Roster;

namespace SOA.Core.Combat.UtilityAI
{
    public struct SkillScore
    {
        public string skillId;
        public float score;
        public bool onCooldown;
    }

    public class Decision
    {
        /// <summary>null 表示没有招式值得放 → Runtime 执行默认行为（跟随主角 / 普攻）。</summary>
        public string skillId;
        public float score;
        public SkillStage stage;
        public SkillStageDef stageDef;
        public readonly List<SkillScore> debugScores = new List<SkillScore>();
    }

    /// <summary>
    /// 伙伴自动招式 Utility AI。
    /// 每个招式得分 = weight × Π(考量曲线) × 补偿系数 × 哨音类别修正。
    /// 冷却由大脑自己管理，Runtime 每帧调用 Tick(dt)，在需要时调用 Decide()。
    /// </summary>
    public class UtilityBrain
    {
        public float minScoreToAct = 0.05f;

        readonly ConfigDatabase _db;
        readonly CompanionInstance _self;
        readonly Dictionary<string, float> _cooldowns = new Dictionary<string, float>();
        readonly Decision _decision = new Decision();

        public CompanionInstance Self => _self;

        public UtilityBrain(ConfigDatabase db, CompanionInstance self)
        {
            _db = db;
            _self = self;
        }

        public void Tick(float dt)
        {
            if (_cooldowns.Count == 0) return;
            var keys = new List<string>(_cooldowns.Keys);
            foreach (var k in keys)
            {
                var v = _cooldowns[k] - dt;
                if (v <= 0f) _cooldowns.Remove(k); else _cooldowns[k] = v;
            }
        }

        public float CooldownOf(string skillId) => _cooldowns.TryGetValue(skillId, out var v) ? v : 0f;

        /// <summary>
        /// 对一个目标上下文做决策。多目标时 Runtime 对每个候选目标调用 Score() 取最高者。
        /// </summary>
        public Decision Decide(CombatContext ctx)
        {
            _decision.skillId = null;
            _decision.score = 0f;
            _decision.stageDef = null;
            _decision.debugScores.Clear();

            foreach (var skillId in _self.loadout)
            {
                var def = _db.Skill(skillId);
                bool cd = _cooldowns.ContainsKey(skillId);
                float s = cd ? 0f : ScoreSkill(def, ctx);
                _decision.debugScores.Add(new SkillScore { skillId = skillId, score = s, onCooldown = cd });
                if (s > _decision.score)
                {
                    _decision.score = s;
                    _decision.skillId = skillId;
                }
            }

            if (_decision.score < minScoreToAct) _decision.skillId = null;
            if (_decision.skillId != null)
            {
                var prog = _self.GetSkill(_decision.skillId);
                _decision.stage = prog != null ? prog.stage : SkillStage.Nascent;
                _decision.stageDef = _db.Skill(_decision.skillId).stages[(int)_decision.stage];
            }
            return _decision;
        }

        /// <summary>只算最高分（用于多目标比较），不改冷却。</summary>
        public float BestScore(CombatContext ctx)
        {
            float best = 0f;
            foreach (var skillId in _self.loadout)
            {
                if (_cooldowns.ContainsKey(skillId)) continue;
                var s = ScoreSkill(_db.Skill(skillId), ctx);
                if (s > best) best = s;
            }
            return best;
        }

        /// <summary>招式真正释放时调用：进入冷却、累计熟练度，可能质变。</summary>
        public bool CommitSkill(string skillId, EventBus bus = null)
        {
            var def = _db.Skill(skillId);
            var prog = _self.GetSkill(skillId);
            var stage = prog != null ? prog.stage : SkillStage.Nascent;
            _cooldowns[skillId] = def.stages[(int)stage].cooldown;
            bool evolved = _self.RecordSkillUse(def);
            if (evolved) bus?.Publish(new SkillEvolved { instanceId = _self.instanceId, skillId = skillId, newStage = _self.GetSkill(skillId).stage });
            return evolved;
        }

        public static float ScoreSkill(SkillDef def, CombatContext ctx)
        {
            int n = def.considerations.Count;
            if (n == 0) return 0f;
            float score = 1f;
            foreach (var c in def.considerations)
            {
                float x = ResponseCurve.Normalize(ctx[c.input], c.min, c.max);
                score *= ResponseCurve.Evaluate(c.curve, x);
                if (score <= 0f) return 0f;
            }
            // 补偿系数（Dave Mark）：抵消考量数量越多乘积越小的偏差
            float mod = 1f - 1f / n;
            float makeUp = (1f - score) * mod;
            score += makeUp * score;

            return score * def.weight * WhistleModifier(def.category, ctx.whistle);
        }

        /// <summary>主角哨音对招式类别的全局修正：上划集火、下划护主。</summary>
        public static float WhistleModifier(SkillCategory cat, WhistleCommand cmd)
        {
            switch (cmd)
            {
                case WhistleCommand.Focus:
                    return cat == SkillCategory.Engage || cat == SkillCategory.Execute ? 1.5f
                         : cat == SkillCategory.Protect ? 0.5f : 1f;
                case WhistleCommand.Recall:
                    return cat == SkillCategory.Protect ? 2f
                         : cat == SkillCategory.Engage ? 0.2f : 1f;
                default:
                    return 1f;
            }
        }
    }

    /// <summary>
    /// 双伙伴连携协调器：一只伙伴放出 comboStarter 招式后，另一只在窗口期内
    /// PartnerSkillJustUsed=1，配置表可借此给“追击类”招式加分。
    /// </summary>
    public class PartyCoordinator
    {
        public float comboWindow = 1.5f;
        readonly Dictionary<string, float> _comboOpenUntil = new Dictionary<string, float>();
        float _time;

        public void Tick(float dt) => _time += dt;

        public void NotifySkillUsed(string casterInstanceId, SkillDef def, IEnumerable<CompanionInstance> party)
        {
            if (!def.comboStarter) return;
            foreach (var c in party)
                if (c.instanceId != casterInstanceId) _comboOpenUntil[c.instanceId] = _time + comboWindow;
        }

        public bool ComboOpenFor(string instanceId) =>
            _comboOpenUntil.TryGetValue(instanceId, out var until) && _time <= until;

        public void FillContext(string instanceId, CombatContext ctx) =>
            ctx.Set(ContextKey.PartnerSkillJustUsed, ComboOpenFor(instanceId));
    }
}
