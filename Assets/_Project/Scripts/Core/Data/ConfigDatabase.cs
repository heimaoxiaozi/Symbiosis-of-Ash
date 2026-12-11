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
        readonly Dictionary<string, ZoneDef> _zones = new Dictionary<string, ZoneDef>();
        readonly Dictionary<string, ArtEntryDef> _art = new Dictionary<string, ArtEntryDef>();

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
            Index(config.zones, z => z.zoneId, _zones, "zone");
            Index(config.art, a => a.key, _art, "art");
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
        public ZoneDef Zone(string id) => Get(_zones, id, "zone");
        public bool HasSkill(string id) => id != null && _skills.ContainsKey(id);
        public bool HasFood(string id) => id != null && _foods.ContainsKey(id);
        public bool HasOrgan(string id) => id != null && _organs.ContainsKey(id);
        public bool HasCompanion(string id) => id != null && _companions.ContainsKey(id);
        public bool HasMonster(string id) => id != null && _monsters.ContainsKey(id);
        public bool HasDropTable(string id) => id != null && _dropTables.ContainsKey(id);
        public bool HasEncounter(string id) => id != null && _encounters.ContainsKey(id);
        public bool HasZone(string id) => id != null && _zones.ContainsKey(id);
        public bool HasArt(string key) => key != null && _art.ContainsKey(key);
        public ArtEntryDef Art(string key) => Get(_art, key, "art");

        /// <summary>战斗手感调参（NIKKE-like Aiming/Cover/Burst/后坐力）。缺省也有安全默认值。</summary>
        public CombatTuningDef Combat => Raw.combat ?? (Raw.combat = new CombatTuningDef());

        /// <summary>
        /// 合法生态区集合，一律取权威 <c>zones</c> 配置表（不再由伙伴 homeZone 隐式回退）。
        /// 正式配置必须显式提供 zones；为空时返回空集，<see cref="Validate"/> 会据此报错。
        /// </summary>
        public HashSet<string> KnownZones()
        {
            var zones = new HashSet<string>();
            foreach (var z in Raw.zones) if (!string.IsNullOrEmpty(z.zoneId)) zones.Add(z.zoneId);
            return zones;
        }

        /// <summary>
        /// 向后兼容重载：仅按遭遇前置解锁判定（视玩家腐蚀阶无限高，忽略 minCorruptionLevel 门槛）。
        /// </summary>
        public HashSet<string> ZonesUnlockedBy(ICollection<string> clearedEncounters)
            => ZonesUnlockedBy(clearedEncounters, int.MaxValue);

        /// <summary>
        /// 依据权威 zones 的解锁门槛与玩家状态，算出当前已解锁的生态区。一个区解锁需同时满足：
        ///   1. <c>unlockByEncounterId</c> 为空或已通关；
        ///   2. <c>requiredClearedEncounters</c> 列出的多前置遭遇全部已通关；
        ///   3. 玩家 <paramref name="corruptionLevel"/> ≥ <c>minCorruptionLevel</c>。
        /// 未配 zones 时返回空集。
        /// </summary>
        public HashSet<string> ZonesUnlockedBy(ICollection<string> clearedEncounters, int corruptionLevel)
        {
            var unlocked = new HashSet<string>();
            foreach (var z in Raw.zones)
            {
                if (string.IsNullOrEmpty(z.zoneId)) continue;
                if (!Cleared(clearedEncounters, z.unlockByEncounterId)) continue;
                if (corruptionLevel < z.minCorruptionLevel) continue;
                bool allPrereq = true;
                if (z.requiredClearedEncounters != null)
                    foreach (var req in z.requiredClearedEncounters)
                        if (!Cleared(clearedEncounters, req)) { allPrereq = false; break; }
                if (allPrereq) unlocked.Add(z.zoneId);
            }
            return unlocked;
        }

        // 前置遭遇是否满足：空 id 视为无门槛（恒满足）。
        static bool Cleared(ICollection<string> clearedEncounters, string encounterId)
            => string.IsNullOrEmpty(encounterId)
               || (clearedEncounters != null && clearedEncounters.Contains(encounterId));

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

            ValidateZones(errors);
            ValidateDropTables(errors);
            ValidateMonsters(errors);
            ValidateEncounters(errors);
            ValidateArt(errors);
            ValidateCombat(errors);
            return errors;
        }

        /// <summary>校验 NIKKE-like 战斗手感调参的数值范围（combat 段缺省时用安全默认，恒合法）。</summary>
        void ValidateCombat(List<string> errors)
        {
            var combat = Combat;
            var cover = combat.cover ?? new CoverTuningDef();
            if (cover.maxDurability <= 0f) errors.Add("combat.cover.maxDurability 必须为正");
            if (cover.regenPerSec < 0f) errors.Add("combat.cover.regenPerSec 不能为负");
            if (cover.aimingAbsorbRatio < 0f || cover.aimingAbsorbRatio > 1f) errors.Add("combat.cover.aimingAbsorbRatio 必须在 0～1");
            if (!SOA.Core.Combat.CoverOcclusion.InKneeToMidThigh(cover.occlusionTargetRatio))
                errors.Add($"combat.cover.occlusionTargetRatio 必须在 {SOA.Core.Combat.CoverOcclusion.KneeRatio}～{SOA.Core.Combat.CoverOcclusion.MidThighRatio}（掩体顶缘对齐膝盖～大腿中段）");
            if (cover.coverPeekRatio < 0f || cover.coverPeekRatio > 0.1f) errors.Add("combat.cover.coverPeekRatio 必须在 0～0.1");

            var aim = combat.aim ?? new AimTuningDef();
            if (aim.maxYawDeg <= 0f || aim.maxYawDeg > 90f) errors.Add("combat.aim.maxYawDeg 必须在 (0,90]");
            if (aim.maxPitchDeg <= 0f || aim.maxPitchDeg > 90f) errors.Add("combat.aim.maxPitchDeg 必须在 (0,90]");
            if (aim.followSmooth <= 0f) errors.Add("combat.aim.followSmooth 必须为正");

            var burst = combat.burst ?? new BurstTuningDef();
            if (burst.gaugeMax <= 0f) errors.Add("combat.burst.gaugeMax 必须为正");
            if (burst.stageWindowSeconds <= 0f) errors.Add("combat.burst.stageWindowSeconds 必须为正");
            if (burst.fullBurstDuration <= 0f) errors.Add("combat.burst.fullBurstDuration 必须为正");
            if (burst.fullBurstDamageMul < 1f) errors.Add("combat.burst.fullBurstDamageMul 不能小于 1");
            if (burst.fullBurstAttackSpeedMul < 1f) errors.Add("combat.burst.fullBurstAttackSpeedMul 不能小于 1");
            if (burst.stageIDamageMul <= 0f || burst.stageIIDamageMul <= 0f || burst.stageIIIShotDamageMul <= 0f)
                errors.Add("combat.burst 分段技能倍率（stageIDamageMul / stageIIDamageMul / stageIIIShotDamageMul）必须为正");
            if (burst.stageIExposeSeconds < 0f) errors.Add("combat.burst.stageIExposeSeconds 不能为负");
            if (burst.stageIIRadius <= 0f || burst.stageIIRadius > 12f) errors.Add("combat.burst.stageIIRadius 必须在 (0, 12] 米");
            if (burst.stageIIIShots < 1 || burst.stageIIIShots > 30) errors.Add("combat.burst.stageIIIShots 必须在 1..30");
            if (burst.stageIIIShotInterval < 0.02f || burst.stageIIIShotInterval > 0.5f) errors.Add("combat.burst.stageIIIShotInterval 必须在 0.02..0.5 秒");

            var fire = combat.fire ?? new FireTuningDef();
            if (fire.shotDamage <= 0f) errors.Add("combat.fire.shotDamage 必须为正");
            if (fire.autoAimRadius <= 0f) errors.Add("combat.fire.autoAimRadius 必须为正");
            if (fire.falloffStart < 0f || fire.falloffEnd <= fire.falloffStart) errors.Add("combat.fire.falloffStart / falloffEnd 必须满足 0 ≤ start < end");
            if (fire.falloffMinMul <= 0f || fire.falloffMinMul > 1f) errors.Add("combat.fire.falloffMinMul 必须在 (0, 1]");
            if (fire.burstGainOnDealt < 0f) errors.Add("combat.fire.burstGainOnDealt 不能为负");
            if (fire.burstGainOnHit < 0f) errors.Add("combat.fire.burstGainOnHit 不能为负");
            if (fire.burstGainOnCompanionSkill < 0f) errors.Add("combat.fire.burstGainOnCompanionSkill 不能为负");

            // 主角与伙伴的单武器、Burst 阶位
            var hero = combat.hero ?? new HeroCombatDef();
            if (hero.weapon == null) errors.Add("combat.hero.weapon 缺失（主角必须聚焦一把武器）");
            else ValidateWeapon(errors, "combat.hero.weapon", hero.weapon);
            if (hero.burstStage < 1 || hero.burstStage > 3) errors.Add("combat.hero.burstStage 必须是 1~3");
            var stageCovered = new bool[4];
            if (hero.burstStage >= 1 && hero.burstStage <= 3) stageCovered[hero.burstStage] = true;
            foreach (var c in Raw.companions)
            {
                if (c.weapon != null) ValidateWeapon(errors, $"companion {c.id}.weapon", c.weapon);
                if (c.burstStage < 0 || c.burstStage > 3) errors.Add($"companion {c.id}.burstStage 必须是 0~3（0 = 不担当）");
                else if (c.burstStage > 0)
                {
                    if (c.weapon == null) errors.Add($"companion {c.id} 担当 Burst {c.burstStage} 却没有配置 weapon");
                    stageCovered[c.burstStage] = true;
                }
            }
            for (int st = 1; st <= 3; st++)
                if (!stageCovered[st]) errors.Add($"没有任何角色担当 Burst {st}，连携 I→II→III 无法打通");

            var recoil = combat.recoil ?? new RecoilTuningDef();
            ValidateRecoilStage(errors, "burstFire", recoil.burstFire);
            ValidateRecoilStage(errors, "heavy", recoil.heavy);
        }

        static void ValidateWeapon(List<string> errors, string path, WeaponDef w)
        {
            if (w.attackInterval <= 0f) errors.Add($"{path}.attackInterval 必须为正");
            if (w.damageMul <= 0f) errors.Add($"{path}.damageMul 必须为正");
            if (w.pellets < 1) errors.Add($"{path}.pellets 至少为 1");
            if (w.splashRadius < 0f) errors.Add($"{path}.splashRadius 不能为负");
            if (w.splashDamageRatio < 0f || w.splashDamageRatio > 1f) errors.Add($"{path}.splashDamageRatio 必须在 0~1");
        }

        static void ValidateRecoilStage(List<string> errors, string name, RecoilStageDef stage)
        {
            if (stage == null) { errors.Add($"combat.recoil.{name} 缺失"); return; }
            if (stage.kickAmplitude < 0f) errors.Add($"combat.recoil.{name}.kickAmplitude 不能为负");
            if (stage.stiffness <= 0f) errors.Add($"combat.recoil.{name}.stiffness 必须为正");
            if (stage.delay < 0f) errors.Add($"combat.recoil.{name}.delay 不能为负");
            if (stage.damping < 0f) errors.Add($"combat.recoil.{name}.damping 不能为负");
        }

        void ValidateZones(List<string> errors)
        {
            if (_zones.Count == 0)
            {
                // 正式配置必须显式提供权威生态区，不再隐式回退伙伴 homeZone。
                errors.Add("zones 未配置：正式配置必须提供权威生态区列表（zones）");
                return;
            }
            var zones = KnownZones();
            foreach (var z in Raw.zones)
            {
                if (!string.IsNullOrEmpty(z.unlockByEncounterId) && !_encounters.ContainsKey(z.unlockByEncounterId))
                    errors.Add($"zone {z.zoneId}: 前置解锁遭遇不存在 {z.unlockByEncounterId}");
                if (z.minCorruptionLevel < 0)
                    errors.Add($"zone {z.zoneId}: minCorruptionLevel 不能为负 {z.minCorruptionLevel}");
                if (z.requiredClearedEncounters != null)
                    foreach (var req in z.requiredClearedEncounters)
                        if (string.IsNullOrEmpty(req) || !_encounters.ContainsKey(req))
                            errors.Add($"zone {z.zoneId}: requiredClearedEncounters 前置遭遇不存在 {req}");
            }
            foreach (var c in Raw.companions)
                if (!string.IsNullOrEmpty(c.homeZone) && !zones.Contains(c.homeZone))
                    errors.Add($"{c.id}: homeZone 不在权威生态区内 {c.homeZone}");
            foreach (var m in Raw.monsters)
                if (!string.IsNullOrEmpty(m.homeZone) && !zones.Contains(m.homeZone))
                    errors.Add($"monster {m.id}: homeZone 不在权威生态区内 {m.homeZone}");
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
                if (m.combat != null) ValidateMonsterCombat(errors, m.id, m.combat);
            }
        }

        static void ValidateMonsterCombat(List<string> errors, string id, MonsterCombatDef c)
        {
            if (c.attackDepth < 0f || c.attackDepth > 1f)
                errors.Add($"monster {id}.combat: attackDepth 必须在 0~1，当前 {c.attackDepth}");
            if (c.telegraphSeconds < 0f) errors.Add($"monster {id}.combat: telegraphSeconds 不能为负");
            if (c.attackSeconds < 0f) errors.Add($"monster {id}.combat: attackSeconds 不能为负");
            if (c.recoverSeconds < 0f) errors.Add($"monster {id}.combat: recoverSeconds 不能为负");
            if (c.attackCooldown < 0f) errors.Add($"monster {id}.combat: attackCooldown 不能为负");
            if (c.coverDamage < 0f) errors.Add($"monster {id}.combat: coverDamage 不能为负");
            if (c.poiseMax < 0f) errors.Add($"monster {id}.combat: poiseMax 不能为负");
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

        /// <summary>
        /// art.json 交叉校验：key 必须指向真实存在的配置对象；裁切合法；
        /// 每只伙伴、每个首领、每个生态区都必须有概念图（避免“图和配置对不上”再次发生）。
        /// 概念图文件是否真的存在由测试检查（Core 不访问文件系统）。
        /// </summary>
        void ValidateArt(List<string> errors)
        {
            foreach (var a in Raw.art)
            {
                if (string.IsNullOrEmpty(a.concept)) errors.Add($"art {a.key}: concept 不能为空");
                switch (a.kind)
                {
                    case ArtKind.Companion:
                        if (!_companions.ContainsKey(a.key)) errors.Add($"art {a.key}: 不是已配置的伙伴 id");
                        break;
                    case ArtKind.Fusion:
                        const string prefix = "fusion_";
                        if (!a.key.StartsWith(prefix) || !_companions.ContainsKey(a.key.Substring(prefix.Length)))
                            errors.Add($"art {a.key}: 融合形态 key 必须是 fusion_<伙伴 id>");
                        break;
                    case ArtKind.Monster:
                        if (!_monsters.ContainsKey(a.key)) errors.Add($"art {a.key}: 不是已配置的怪物 id");
                        break;
                    case ArtKind.Zone:
                        if (!_zones.ContainsKey(a.key)) errors.Add($"art {a.key}: 不是已配置的生态区 zoneId");
                        break;
                }
                ValidateCrop(errors, a.key, "billboardCrop", a.billboardCrop);
                ValidateCrop(errors, a.key, "portraitCrop", a.portraitCrop);
                if (a.rig != null) ValidateRig(errors, a.key, a.rig);
                if (a.rig != null && string.IsNullOrEmpty(a.sprite))
                    errors.Add($"art {a.key}: 配了 rig 却没有 sprite（rig 只对游戏内立绘生效）");
                if ((!string.IsNullOrEmpty(a.weaponSprite) || !string.IsNullOrEmpty(a.projectileSprite)
                     || !string.IsNullOrEmpty(a.coverSprite) || !string.IsNullOrEmpty(a.attackSprite) || !string.IsNullOrEmpty(a.burstSprite) || !string.IsNullOrEmpty(a.hitVfxSprite))
                    && string.IsNullOrEmpty(a.sprite))
                    errors.Add($"art {a.key}: 配了拆件 / 姿态图（weaponSprite / projectileSprite / coverSprite / attackSprite / burstSprite / hitVfxSprite）却没有本体 sprite");
            }
            if (Raw.art.Count == 0) return; // 未提供 art.json 时不强制（便于最小化测试配置）
            foreach (var c in Raw.companions)
                if (!_art.ContainsKey(c.id)) errors.Add($"伙伴 {c.id} 缺少概念图映射（art.json）");
            foreach (var m in Raw.monsters)
                if (m.rank == MonsterRank.Boss && !_art.ContainsKey(m.id)) errors.Add($"首领 {m.id} 缺少概念图映射（art.json）");
            foreach (var z in Raw.zones)
                if (!_art.ContainsKey(z.zoneId)) errors.Add($"生态区 {z.zoneId} 缺少概念图映射（art.json）");
        }

        static void ValidateRig(List<string> errors, string key, SpriteRigDef rig)
        {
            if (rig.baseFacing != 1 && rig.baseFacing != -1) errors.Add($"art {key}: rig.baseFacing 只能是 1 或 -1");
            if (rig.worldHeight <= 0f) errors.Add($"art {key}: rig.worldHeight 必须大于 0");
            ValidatePoint(errors, key, "rig.bodyPivot", rig.bodyPivot);
            ValidatePart(errors, key, "head", rig.head);
            ValidatePart(errors, key, "hand", rig.hand);
            ValidatePart(errors, key, "footL", rig.footL);
            ValidatePart(errors, key, "footR", rig.footR);
            if (rig.muzzle != null) ValidatePoint(errors, key, "rig.muzzle", rig.muzzle);
            if (rig.holdPoint != null) ValidatePoint(errors, key, "rig.holdPoint", rig.holdPoint);
        }

        static void ValidatePart(List<string> errors, string key, string name, RigPartDef part)
        {
            if (part == null) { errors.Add($"art {key}: rig.{name} 缺失"); return; }
            ValidateCrop(errors, key, "rig." + name + ".rect", part.rect);
            ValidatePoint(errors, key, "rig." + name + ".pivot", part.pivot);
        }

        static void ValidatePoint(List<string> errors, string key, string field, float[] p)
        {
            if (p == null || p.Length != 2) { errors.Add($"art {key}: {field} 必须是 [u, v] 两个数"); return; }
            if (p[0] < 0f || p[0] > 1f || p[1] < 0f || p[1] > 1f) errors.Add($"art {key}: {field} 超出 0~1 的 UV 范围");
        }

        static void ValidateCrop(List<string> errors, string key, string field, float[] r)
        {
            if (r == null || r.Length != 4) { errors.Add($"art {key}: {field} 必须是 [x, y, w, h] 四个数"); return; }
            if (r[2] <= 0f || r[3] <= 0f) errors.Add($"art {key}: {field} 宽高必须大于 0");
            if (r[0] < 0f || r[1] < 0f || r[0] + r[2] > 1.0001f || r[1] + r[3] > 1.0001f)
                errors.Add($"art {key}: {field} 超出 0~1 的 UV 范围");
        }
    }

    public class ConfigException : Exception
    {
        public ConfigException(string msg) : base(msg) { }
    }
}
