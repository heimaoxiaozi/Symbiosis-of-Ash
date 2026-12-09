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
        readonly Dictionary<string, MonsterDef> _monsters = new Dictionary<string, MonsterDef>();
        readonly Dictionary<string, DropTableDef> _dropTables = new Dictionary<string, DropTableDef>();
        readonly Dictionary<string, EncounterDef> _encounters = new Dictionary<string, EncounterDef>();

        public ConfigDatabase(GameConfig config)
        {
            Raw = config ?? throw new ArgumentNullException(nameof(config));
            Index(config.companions, c => c.id, _companions, "companion");
            Index(config.skills, s => s.id, _skills, "skill");
            Index(config.foods, f => f.id, _foods, "food");
            Index(config.dietGroups, d => d.id, _diets, "dietGroup");
            Index(config.organs, o => o.id, _organs, "organ");
            Index(config.monsters, m => m.id, _monsters, "monster");
            Index(config.dropTables, t => t.id, _dropTables, "dropTable");
            Index(config.encounters, e => e.encounterId, _encounters, "encounter");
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
        public MonsterDef Monster(string id) => Get(_monsters, id, "monster");
        public DropTableDef DropTable(string id) => Get(_dropTables, id, "dropTable");
        public EncounterDef Encounter(string id) => Get(_encounters, id, "encounter");
        public bool HasSkill(string id) => id != null && _skills.ContainsKey(id);
        public bool HasFood(string id) => id != null && _foods.ContainsKey(id);
        public bool HasOrgan(string id) => id != null && _organs.ContainsKey(id);
        public bool HasMonster(string id) => id != null && _monsters.ContainsKey(id);
        public bool HasDropTable(string id) => id != null && _dropTables.ContainsKey(id);
        public bool HasEncounter(string id) => id != null && _encounters.ContainsKey(id);

        /// <summary>配置里出现过的合法生态区集合（由各伙伴 homeZone 汇总，覆盖五大分区）。</summary>
        public HashSet<string> KnownZones()
        {
            var zones = new HashSet<string>();
            foreach (var c in Raw.companions)
                if (!string.IsNullOrEmpty(c.homeZone)) zones.Add(c.homeZone);
            return zones;
        }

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

            ValidateDropTables(errors);
            ValidateMonsters(errors);
            ValidateEncounters(errors);
            return errors;
        }

        void ValidateDropTables(List<string> errors)
        {
            foreach (var t in Raw.dropTables)
            {
                if (t.weightedRolls < 0) errors.Add($"dropTable {t.id}: weightedRolls 不能为负");
                if (t.weightedRolls > 0 && t.weighted.Count == 0)
                    errors.Add($"dropTable {t.id}: weightedRolls>0 但 weighted 池为空");
                foreach (var e in t.guaranteed) ValidateDropEntry(t.id, "guaranteed", e, false, errors);
                foreach (var e in t.weighted) ValidateDropEntry(t.id, "weighted", e, true, errors);
            }
        }

        void ValidateDropEntry(string tableId, string pool, DropEntryDef e, bool weighted, List<string> errors)
        {
            if (e.min < 0 || e.max < e.min) errors.Add($"dropTable {tableId}/{pool}: 数量区间非法 [{e.min},{e.max}]");
            if (!weighted && (e.chance < 0f || e.chance > 1f)) errors.Add($"dropTable {tableId}/{pool}: chance 必须在 0~1，当前 {e.chance}");
            if (weighted && e.weight <= 0f) errors.Add($"dropTable {tableId}/weighted: weight 必须为正，当前 {e.weight}");
            switch (e.kind)
            {
                case DropKind.SoulEssence: break; // 魂质货币不引用 itemId
                case DropKind.Food:
                case DropKind.Material:
                    if (!_foods.ContainsKey(e.itemId ?? "")) errors.Add($"dropTable {tableId}/{pool}: 引用了不存在的材料/食物 {e.itemId}");
                    break;
                case DropKind.Organ:
                    if (!_organs.ContainsKey(e.itemId ?? "")) errors.Add($"dropTable {tableId}/{pool}: 引用了不存在的器官 {e.itemId}");
                    break;
            }
        }

        void ValidateMonsters(List<string> errors)
        {
            foreach (var m in Raw.monsters)
            {
                if (m.baseHp <= 0f) errors.Add($"monster {m.id}: baseHp 必须为正");
                if (!string.IsNullOrEmpty(m.dropTableId) && !_dropTables.ContainsKey(m.dropTableId))
                    errors.Add($"monster {m.id}: 引用了不存在的掉落表 {m.dropTableId}");
            }
        }

        void ValidateEncounters(List<string> errors)
        {
            var zones = KnownZones();
            foreach (var enc in Raw.encounters)
            {
                if (string.IsNullOrEmpty(enc.encounterId)) { errors.Add("encounter 缺少 encounterId"); continue; }
                if (!zones.Contains(enc.zoneId ?? ""))
                    errors.Add($"encounter {enc.encounterId}: zoneId 不在已知生态区内 {enc.zoneId}");
                if (enc.waves.Count == 0)
                    errors.Add($"encounter {enc.encounterId}: 至少需要一波敌人");
                if (enc.clearCondition == EncounterClearCondition.SurviveDuration && enc.clearDuration <= 0f)
                    errors.Add($"encounter {enc.encounterId}: SurviveDuration 需要正的 clearDuration");
                if (enc.clearCondition == EncounterClearCondition.BossDefeated)
                {
                    bool hasBoss = false;
                    foreach (var w in enc.waves) if (w.isBoss) { hasBoss = true; break; }
                    if (!hasBoss) errors.Add($"encounter {enc.encounterId}: BossDefeated 条件但没有任何首领波");
                }
                if (!string.IsNullOrEmpty(enc.completionDropTableId) && !_dropTables.ContainsKey(enc.completionDropTableId))
                    errors.Add($"encounter {enc.encounterId}: 引用了不存在的完成奖励掉落表 {enc.completionDropTableId}");

                var seenWave = new HashSet<string>();
                foreach (var w in enc.waves)
                {
                    if (!string.IsNullOrEmpty(w.waveId) && !seenWave.Add(w.waveId))
                        errors.Add($"encounter {enc.encounterId}: 波次 id 重复 {w.waveId}");
                    if (w.monsters.Count == 0)
                        errors.Add($"encounter {enc.encounterId}/{w.waveId}: 波次没有任何怪物");
                    if (w.trigger == WaveTrigger.AfterDelay && w.spawnDelay <= 0f)
                        errors.Add($"encounter {enc.encounterId}/{w.waveId}: AfterDelay 需要正的 spawnDelay");
                    foreach (var wm in w.monsters)
                    {
                        if (wm.count < 1) errors.Add($"encounter {enc.encounterId}/{w.waveId}: 怪物数量必须 ≥1");
                        if (!_monsters.ContainsKey(wm.monsterId ?? ""))
                            errors.Add($"encounter {enc.encounterId}/{w.waveId}: 引用了不存在的怪物 {wm.monsterId}");
                    }
                }
            }
        }
    }

    public class ConfigException : Exception
    {
        public ConfigException(string msg) : base(msg) { }
    }
}
