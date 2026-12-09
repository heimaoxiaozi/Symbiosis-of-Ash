using System;
using System.Collections.Generic;

namespace SOA.Core.Data
{
    /// <summary>配置索引 + 交叉引用校验。加载完 JSON 后必须调用 Validate()，错误在启动时就暴露。</summary>
    public class ConfigDatabase
    {
        public GameConfig Raw { get; }
        readonly Dictionary<string, CompanionDef> _companions = new Dictionary<string, CompanionDef>();
        readonly Dictionary<string, SkillDef> _skills = new Dictionary<string, SkillDef>();
        readonly Dictionary<string, FoodDef> _foods = new Dictionary<string, FoodDef>();
        readonly Dictionary<string, DietGroupDef> _diets = new Dictionary<string, DietGroupDef>();
        readonly Dictionary<string, OrganDef> _organs = new Dictionary<string, OrganDef>();

        public ConfigDatabase(GameConfig config)
        {
            Raw = config ?? throw new ArgumentNullException(nameof(config));
            Index(config.companions, c => c.id, _companions, "companion");
            Index(config.skills, s => s.id, _skills, "skill");
            Index(config.foods, f => f.id, _foods, "food");
            Index(config.dietGroups, d => d.id, _diets, "dietGroup");
            Index(config.organs, o => o.id, _organs, "organ");
        }

        static void Index<T>(List<T> list, Func<T, string> key, Dictionary<string, T> dict, string kind)
        {
            foreach (var item in list)
            {
                var id = key(item);
                if (string.IsNullOrEmpty(id)) throw new ConfigException($"{kind} 缺少 id");
                if (dict.ContainsKey(id)) throw new ConfigException($"{kind} id 重复: {id}");
                dict[id] = item;
            }
        }

        public CompanionDef Companion(string id) => Get(_companions, id, "companion");
        public SkillDef Skill(string id) => Get(_skills, id, "skill");
        public FoodDef Food(string id) => Get(_foods, id, "food");
        public DietGroupDef Diet(string id) => Get(_diets, id, "dietGroup");
        public OrganDef Organ(string id) => Get(_organs, id, "organ");
        public bool HasSkill(string id) => id != null && _skills.ContainsKey(id);

        static T Get<T>(Dictionary<string, T> dict, string id, string kind)
        {
            if (id != null && dict.TryGetValue(id, out var v)) return v;
            throw new ConfigException($"找不到 {kind}: {id}");
        }

        /// <summary>返回全部问题；为空表示通过。</summary>
        public List<string> Validate()
        {
            var errors = new List<string>();
            var rules = Raw.roster;
            foreach (var c in Raw.companions)
            {
                if (c.defaultSkills.Count < 2 || c.defaultSkills.Count > rules.maxLoadoutSlots)
                    errors.Add($"{c.id}: 默认招式需 2~{rules.maxLoadoutSlots} 个，当前 {c.defaultSkills.Count}");
                foreach (var s in c.defaultSkills)
                    if (!_skills.ContainsKey(s)) errors.Add($"{c.id}: 引用了不存在的招式 {s}");
                if (!_diets.ContainsKey(c.dietGroup ?? "")) errors.Add($"{c.id}: 食谱组不存在 {c.dietGroup}");
            }
            foreach (var s in Raw.skills)
            {
                if (s.stages.Count != 3) errors.Add($"{s.id}: 必须配置 初生/成熟/灾厄 三段，当前 {s.stages.Count}");
                if (s.considerations.Count == 0) errors.Add($"{s.id}: 至少需要一个 consideration");
                foreach (var cd in s.considerations)
                    if (cd.max <= cd.min && cd.input != ContextKey.Constant)
                        errors.Add($"{s.id}/{cd.name}: max 必须大于 min");
            }
            foreach (var o in Raw.organs)
                if (!_skills.ContainsKey(o.grantsSkillId ?? "")) errors.Add($"{o.id}: 授予的招式不存在 {o.grantsSkillId}");
            if (rules.activeSlots != 2) errors.Add("roster.activeSlots 按 GDD 应为 2");
            if (rules.activeSlots + rules.baseSlotsMax != 5) errors.Add("总持有上限按 GDD 应为 5");
            return errors;
        }
    }

    public class ConfigException : Exception
    {
        public ConfigException(string msg) : base(msg) { }
    }
}
