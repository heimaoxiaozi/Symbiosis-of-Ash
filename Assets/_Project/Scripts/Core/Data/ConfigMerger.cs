using System.Collections.Generic;

namespace SOA.Core.Data
{
    /// <summary>
    /// 配置按文件拆分：rules.json 提供 roster/bonding 规则，其余文件提供内容列表。
    /// 每个文件反序列化成一个“部分” GameConfig，再在这里合并。
    /// Core 不依赖任何 JSON 库：Unity 用 Newtonsoft，外部测试用 System.Text.Json。
    /// </summary>
    public static class ConfigMerger
    {
        public const string RulesFile = "rules.json";
        public static readonly string[] ContentFiles = { "companions.json", "skills.json", "diets.json", "organs.json", "encounters.json", "art.json" };

        public static GameConfig Merge(GameConfig rules, IEnumerable<GameConfig> contentParts)
        {
            var result = new GameConfig
            {
                roster = rules?.roster ?? new RosterRulesDef(),
                bonding = rules?.bonding ?? new BondingRulesDef(),
                settlement = rules?.settlement ?? new SettlementRulesDef(),
                corruption = rules?.corruption ?? new CorruptionRulesDef(),
                combat = rules?.combat ?? new CombatTuningDef(),
            };
            if (rules?.zones != null) result.zones.AddRange(rules.zones);
            foreach (var p in contentParts)
            {
                if (p == null) continue;
                result.zones.AddRange(p.zones);
                result.companions.AddRange(p.companions);
                result.skills.AddRange(p.skills);
                result.foods.AddRange(p.foods);
                result.dietGroups.AddRange(p.dietGroups);
                result.organs.AddRange(p.organs);
                result.monsters.AddRange(p.monsters);
                result.dropTables.AddRange(p.dropTables);
                result.encounters.AddRange(p.encounters);
                result.art.AddRange(p.art);
            }
            return result;
        }
    }
}
