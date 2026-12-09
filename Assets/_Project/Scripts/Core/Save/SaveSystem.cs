using System;
using System.Collections.Generic;
using System.Globalization;
using SOA.Core.Combat;
using SOA.Core.Data;
using SOA.Core.Narrative;
using SOA.Core.Roster;
using SOA.Core.World;

namespace SOA.Core.Save
{
    /// <summary>
    /// 纯 C# 存档：把一局 <see cref="GameSession"/> 的收容编制、伙伴、主角状态与世界进度
    /// 序列化为 JSON 字符串，并支持从 JSON 恢复。
    /// Core 只负责“生成 / 解析 JSON 字符串”；文件读写路径由 Runtime 传入（见 ARCHITECTURE 第 7 节）。
    /// 典型 Runtime 用法：
    ///   File.WriteAllText(path, SaveSystem.ToJson(session));
    ///   SaveSystem.LoadInto(File.ReadAllText(path), session);
    /// </summary>
    public static class SaveSystem
    {
        public const int CurrentVersion = 1;

        // ======================= 采集（live -> model） =======================
        public static SaveGame Capture(GameSession session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            var save = new SaveGame
            {
                version = CurrentVersion,
                savedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                instanceSeq = session.InstanceSeq,
            };

            var r = session.Roster;
            save.roster.unlockedBaseSlots = r.UnlockedBaseSlots;
            foreach (var c in r.Active)
                save.roster.active.Add(CaptureCompanion(c));
            for (int i = 0; i < r.UnlockedBaseSlots; i++)
            {
                var c = r.GetBaseSlot(i);
                if (c != null)
                    save.roster.baseSlots.Add(new BaseSlotSave { index = i, companion = CaptureCompanion(c) });
            }

            var p = session.Player;
            save.player = new VitalsSave
            {
                maxHp = p.maxHp,
                hp = p.hp,
                baseSanityMax = p.baseSanityMax,
                sanityMaxPenalty = p.sanityMaxPenalty,
                sanity = p.sanity,
                corruptionLevel = p.corruptionLevel,
            };

            var w = session.World;
            save.world = new WorldSave
            {
                currentZone = w.currentZone,
                unlockedZones = new List<string>(w.unlockedZones),
                prologuePhase = (int)session.Prologue.Phase,
                playSeconds = w.playSeconds,
                flags = new Dictionary<string, int>(w.flags),
            };
            return save;
        }

        static CompanionSave CaptureCompanion(CompanionInstance c)
        {
            var cs = new CompanionSave
            {
                instanceId = c.instanceId,
                defId = c.defId,
                lineage = c.lineage.ToString(),
                maxHp = c.maxHp,
                hp = c.hp,
                affinity = c.affinity,
                geneStability = c.geneStability,
                tier = c.tier,
                criticallyInjured = c.criticallyInjured,
                loadout = new List<string>(c.loadout),
                devouredOrgans = new List<string>(c.devouredOrgans),
                visualParts = new List<string>(c.visualParts),
            };
            foreach (var s in c.skills)
                cs.skills.Add(new SkillProgressSave { skillId = s.skillId, stage = (int)s.stage, uses = s.uses });
            return cs;
        }

        // ======================= 恢复（model -> live） =======================
        public static void Restore(SaveGame save, GameSession session)
        {
            if (save == null) throw new ArgumentNullException(nameof(save));
            if (session == null) throw new ArgumentNullException(nameof(session));

            var active = new List<CompanionInstance>();
            foreach (var cs in save.roster.active) active.Add(RestoreCompanion(cs));

            var baseArr = new CompanionInstance[session.Roster.BaseSlotsMax];
            foreach (var slot in save.roster.baseSlots)
            {
                if (slot.index < 0 || slot.index >= baseArr.Length)
                    throw new JsonException("驻守槽位下标越界: " + slot.index);
                if (slot.companion != null) baseArr[slot.index] = RestoreCompanion(slot.companion);
            }
            session.Roster.RestoreFrom(save.roster.unlockedBaseSlots, active, baseArr);

            var p = session.Player;
            p.maxHp = save.player.maxHp;
            p.hp = save.player.hp;
            p.baseSanityMax = save.player.baseSanityMax;
            p.sanityMaxPenalty = save.player.sanityMaxPenalty;
            p.sanity = save.player.sanity;
            p.corruptionLevel = save.player.corruptionLevel;

            var w = session.World;
            w.currentZone = save.world.currentZone;
            w.unlockedZones = new List<string>(save.world.unlockedZones);
            w.playSeconds = save.world.playSeconds;
            w.flags = new Dictionary<string, int>(save.world.flags);

            session.Prologue.RestorePhase((ProloguePhase)save.world.prologuePhase);
            session.InstanceSeq = save.instanceSeq;
        }

        static CompanionInstance RestoreCompanion(CompanionSave cs)
        {
            var c = new CompanionInstance
            {
                instanceId = cs.instanceId,
                defId = cs.defId,
                lineage = ParseLineage(cs.lineage),
                maxHp = cs.maxHp,
                hp = cs.hp,
                affinity = cs.affinity,
                geneStability = cs.geneStability,
                tier = cs.tier,
                criticallyInjured = cs.criticallyInjured,
                loadout = new List<string>(cs.loadout),
                devouredOrgans = new List<string>(cs.devouredOrgans),
                visualParts = new List<string>(cs.visualParts),
            };
            foreach (var s in cs.skills)
                c.skills.Add(new SkillProgress { skillId = s.skillId, stage = (SkillStage)s.stage, uses = s.uses });
            return c;
        }

        static Lineage ParseLineage(string s)
        {
            if (Enum.TryParse(s, out Lineage lineage)) return lineage;
            throw new JsonException("未知谱系: " + s);
        }

        /// <summary>一步到位：从 JSON 字符串恢复到一局会话。</summary>
        public static void LoadInto(string json, GameSession session) => Restore(Deserialize(json), session);

        /// <summary>一步到位：把一局会话序列化为 JSON 字符串。</summary>
        public static string ToJson(GameSession session, bool pretty = false) => Serialize(Capture(session), pretty);

        // ======================= 序列化（model -> json） =======================
        public static string Serialize(SaveGame save, bool pretty = false)
        {
            if (save == null) throw new ArgumentNullException(nameof(save));
            var root = new Dictionary<string, object>
            {
                ["version"] = save.version,
                ["savedAtUnix"] = save.savedAtUnix,
                ["instanceSeq"] = save.instanceSeq,
                ["roster"] = RosterToMap(save.roster),
                ["player"] = VitalsToMap(save.player),
                ["world"] = WorldToMap(save.world),
            };
            return Json.Write(root, pretty);
        }

        static Dictionary<string, object> RosterToMap(RosterSave r)
        {
            var active = new List<object>();
            foreach (var c in r.active) active.Add(CompanionToMap(c));
            var baseSlots = new List<object>();
            foreach (var s in r.baseSlots)
                baseSlots.Add(new Dictionary<string, object>
                {
                    ["index"] = s.index,
                    ["companion"] = s.companion == null ? null : CompanionToMap(s.companion),
                });
            return new Dictionary<string, object>
            {
                ["unlockedBaseSlots"] = r.unlockedBaseSlots,
                ["active"] = active,
                ["baseSlots"] = baseSlots,
            };
        }

        static Dictionary<string, object> CompanionToMap(CompanionSave c)
        {
            var skills = new List<object>();
            foreach (var s in c.skills)
                skills.Add(new Dictionary<string, object>
                {
                    ["skillId"] = s.skillId,
                    ["stage"] = s.stage,
                    ["uses"] = s.uses,
                });
            return new Dictionary<string, object>
            {
                ["instanceId"] = c.instanceId,
                ["defId"] = c.defId,
                ["lineage"] = c.lineage,
                ["maxHp"] = c.maxHp,
                ["hp"] = c.hp,
                ["affinity"] = c.affinity,
                ["geneStability"] = c.geneStability,
                ["tier"] = c.tier,
                ["criticallyInjured"] = c.criticallyInjured,
                ["loadout"] = StrList(c.loadout),
                ["skills"] = skills,
                ["devouredOrgans"] = StrList(c.devouredOrgans),
                ["visualParts"] = StrList(c.visualParts),
            };
        }

        static Dictionary<string, object> VitalsToMap(VitalsSave v) => new Dictionary<string, object>
        {
            ["maxHp"] = v.maxHp,
            ["hp"] = v.hp,
            ["baseSanityMax"] = v.baseSanityMax,
            ["sanityMaxPenalty"] = v.sanityMaxPenalty,
            ["sanity"] = v.sanity,
            ["corruptionLevel"] = v.corruptionLevel,
        };

        static Dictionary<string, object> WorldToMap(WorldSave w)
        {
            var flags = new Dictionary<string, object>();
            foreach (var kv in w.flags) flags[kv.Key] = kv.Value;
            return new Dictionary<string, object>
            {
                ["currentZone"] = w.currentZone,
                ["unlockedZones"] = StrList(w.unlockedZones),
                ["prologuePhase"] = w.prologuePhase,
                ["playSeconds"] = w.playSeconds,
                ["flags"] = flags,
            };
        }

        static List<object> StrList(List<string> src)
        {
            var list = new List<object>(src.Count);
            foreach (var s in src) list.Add(s);
            return list;
        }

        // ======================= 反序列化（json -> model） =======================
        public static SaveGame Deserialize(string json)
        {
            var root = Json.Parse(json) as Dictionary<string, object>;
            if (root == null) throw new JsonException("存档根节点必须是 JSON 对象");
            var save = new SaveGame
            {
                version = I(root, "version"),
                savedAtUnix = L(root, "savedAtUnix"),
                instanceSeq = I(root, "instanceSeq"),
                roster = RosterFromMap(Obj(root, "roster")),
                player = VitalsFromMap(Obj(root, "player")),
                world = WorldFromMap(Obj(root, "world")),
            };
            return save;
        }

        static RosterSave RosterFromMap(Dictionary<string, object> m)
        {
            var r = new RosterSave { unlockedBaseSlots = I(m, "unlockedBaseSlots") };
            foreach (var o in Arr(m, "active"))
                r.active.Add(CompanionFromMap((Dictionary<string, object>)o));
            foreach (var o in Arr(m, "baseSlots"))
            {
                var sm = (Dictionary<string, object>)o;
                var comp = sm.TryGetValue("companion", out var cv) && cv != null
                    ? CompanionFromMap((Dictionary<string, object>)cv) : null;
                r.baseSlots.Add(new BaseSlotSave { index = I(sm, "index"), companion = comp });
            }
            return r;
        }

        static CompanionSave CompanionFromMap(Dictionary<string, object> m)
        {
            var c = new CompanionSave
            {
                instanceId = S(m, "instanceId"),
                defId = S(m, "defId"),
                lineage = S(m, "lineage"),
                maxHp = F(m, "maxHp"),
                hp = F(m, "hp"),
                affinity = F(m, "affinity"),
                geneStability = F(m, "geneStability"),
                tier = I(m, "tier"),
                criticallyInjured = B(m, "criticallyInjured"),
                loadout = StrListFrom(Arr(m, "loadout")),
                devouredOrgans = StrListFrom(Arr(m, "devouredOrgans")),
                visualParts = StrListFrom(Arr(m, "visualParts")),
            };
            foreach (var o in Arr(m, "skills"))
            {
                var sm = (Dictionary<string, object>)o;
                c.skills.Add(new SkillProgressSave
                {
                    skillId = S(sm, "skillId"),
                    stage = I(sm, "stage"),
                    uses = I(sm, "uses"),
                });
            }
            return c;
        }

        static VitalsSave VitalsFromMap(Dictionary<string, object> m) => new VitalsSave
        {
            maxHp = F(m, "maxHp"),
            hp = F(m, "hp"),
            baseSanityMax = F(m, "baseSanityMax"),
            sanityMaxPenalty = F(m, "sanityMaxPenalty"),
            sanity = F(m, "sanity"),
            corruptionLevel = I(m, "corruptionLevel"),
        };

        static WorldSave WorldFromMap(Dictionary<string, object> m)
        {
            var w = new WorldSave
            {
                currentZone = S(m, "currentZone"),
                unlockedZones = StrListFrom(Arr(m, "unlockedZones")),
                prologuePhase = I(m, "prologuePhase"),
                playSeconds = D(m, "playSeconds"),
            };
            if (m.TryGetValue("flags", out var fv) && fv is Dictionary<string, object> fm)
                foreach (var kv in fm) w.flags[kv.Key] = (int)Convert.ToInt64(kv.Value, CultureInfo.InvariantCulture);
            return w;
        }

        // ======================= 校验 =======================
        /// <summary>返回全部问题；为空表示存档结构合法。传入 <paramref name="db"/> 可一并校验引用是否存在。</summary>
        public static List<string> Validate(SaveGame save, ConfigDatabase db = null)
        {
            var errors = new List<string>();
            if (save == null) { errors.Add("存档为 null"); return errors; }
            if (save.version <= 0 || save.version > CurrentVersion)
                errors.Add($"存档版本不受支持: {save.version}（当前 {CurrentVersion}）");
            if (save.roster == null) { errors.Add("缺少 roster"); return errors; }

            int activeSlots = db?.Raw.roster.activeSlots ?? 2;
            int baseSlotsMax = db?.Raw.roster.baseSlotsMax ?? 3;

            if (save.roster.active.Count > activeSlots)
                errors.Add($"随行伙伴 {save.roster.active.Count} 超过随行槽位 {activeSlots}");
            if (save.roster.unlockedBaseSlots < 0 || save.roster.unlockedBaseSlots > baseSlotsMax)
                errors.Add($"已解锁驻守岗 {save.roster.unlockedBaseSlots} 越界（0~{baseSlotsMax}）");

            var seenIds = new HashSet<string>();
            var seenIndex = new HashSet<int>();
            foreach (var c in save.roster.active) ValidateCompanion(c, db, seenIds, errors);
            foreach (var slot in save.roster.baseSlots)
            {
                if (slot.index < 0 || slot.index >= baseSlotsMax)
                    errors.Add($"驻守槽位下标越界: {slot.index}");
                else if (slot.index >= save.roster.unlockedBaseSlots)
                    errors.Add($"驻守槽位 {slot.index} 尚未解锁");
                if (!seenIndex.Add(slot.index))
                    errors.Add($"驻守槽位下标重复: {slot.index}");
                if (slot.companion != null) ValidateCompanion(slot.companion, db, seenIds, errors);
            }

            if (save.player == null) errors.Add("缺少 player");
            else if (save.player.maxHp <= 0f) errors.Add("主角 maxHp 必须为正");

            if (save.world == null) errors.Add("缺少 world");
            else if (!Enum.IsDefined(typeof(ProloguePhase), save.world.prologuePhase))
                errors.Add($"非法序章阶段: {save.world.prologuePhase}");
            return errors;
        }

        static void ValidateCompanion(CompanionSave c, ConfigDatabase db, HashSet<string> seenIds, List<string> errors)
        {
            if (string.IsNullOrEmpty(c.instanceId)) errors.Add("伙伴缺少 instanceId");
            else if (!seenIds.Add(c.instanceId)) errors.Add($"instanceId 重复: {c.instanceId}");
            if (c.tier < 1 || c.tier > CompanionInstance.MaxTier)
                errors.Add($"{c.instanceId}: 异变阶位越界 {c.tier}（1~{CompanionInstance.MaxTier}）");
            if (!Enum.TryParse(c.lineage, out Lineage _))
                errors.Add($"{c.instanceId}: 未知谱系 {c.lineage}");
            if (db != null)
            {
                if (!DbHas(() => db.Companion(c.defId))) errors.Add($"{c.instanceId}: 引用了不存在的伙伴定义 {c.defId}");
                foreach (var s in c.skills)
                    if (!db.HasSkill(s.skillId)) errors.Add($"{c.instanceId}: 引用了不存在的招式 {s.skillId}");
                foreach (var s in c.loadout)
                    if (!db.HasSkill(s)) errors.Add($"{c.instanceId}: 招式链引用了不存在的招式 {s}");
            }
        }

        static bool DbHas(Func<object> getter)
        {
            try { getter(); return true; }
            catch (ConfigException) { return false; }
        }

        // ======================= 读取小工具 =======================
        static Dictionary<string, object> Obj(Dictionary<string, object> m, string key)
        {
            if (!m.TryGetValue(key, out var v) || v == null)
                throw new JsonException("缺少对象字段: " + key);
            if (v is Dictionary<string, object> d) return d;
            throw new JsonException("字段不是对象: " + key);
        }

        static List<object> Arr(Dictionary<string, object> m, string key)
        {
            if (!m.TryGetValue(key, out var v) || v == null) return new List<object>();
            if (v is List<object> l) return l;
            throw new JsonException("字段不是数组: " + key);
        }

        static string S(Dictionary<string, object> m, string key)
            => m.TryGetValue(key, out var v) && v != null ? v.ToString() : null;

        static bool B(Dictionary<string, object> m, string key)
            => m.TryGetValue(key, out var v) && v is bool b && b;

        static double D(Dictionary<string, object> m, string key)
            => m.TryGetValue(key, out var v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : 0d;

        static float F(Dictionary<string, object> m, string key) => (float)D(m, key);
        static int I(Dictionary<string, object> m, string key) => (int)Math.Round(D(m, key));
        static long L(Dictionary<string, object> m, string key) => (long)Math.Round(D(m, key));

        static List<string> StrListFrom(List<object> src)
        {
            var list = new List<string>(src.Count);
            foreach (var o in src) list.Add(o?.ToString());
            return list;
        }
    }
}
