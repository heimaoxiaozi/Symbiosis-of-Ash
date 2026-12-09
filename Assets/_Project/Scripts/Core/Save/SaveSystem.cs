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
                clearedEncounters = new List<string>(w.clearedEncounters),
                defeatedBosses = new List<string>(w.defeatedBosses),
                unlockedSafehouses = new List<string>(w.unlockedSafehouses),
            };

            var inv = session.Inventory;
            save.inventory = new InventorySave
            {
                soulEssences = inv.soulEssences,
                materials = new Dictionary<string, int>(inv.materials),
                organs = new Dictionary<string, int>(inv.organs),
            };

            var bag = session.PendingCorpseBag;
            save.pendingCorpseBag = new CorpseBagSave { pending = bag.pending, encounterId = bag.encounterId };
            if (bag.pending)
            {
                save.pendingCorpseBag.soulEssences = bag.contents.soulEssence;
                foreach (var st in bag.contents.items)
                {
                    var tgt = st.kind == DropKind.Organ ? save.pendingCorpseBag.organs : save.pendingCorpseBag.materials;
                    tgt[st.itemId] = (tgt.TryGetValue(st.itemId, out var v) ? v : 0) + st.amount;
                }
            }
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
        public static void Restore(SaveGame save, GameSession session) => Restore(save, session, out _);

        /// <summary>
        /// 恢复到一局会话，并做“单条脏数据隔离”：某只伙伴 / 某个驻守槽位无法重建时，
        /// 跳过该条、把原因收集进 <paramref name="warnings"/>，其余数据照常恢复，整份存档不至于全盘失败。
        /// 结构性缺失（save/session 为 null）仍然抛出。
        /// </summary>
        public static void Restore(SaveGame save, GameSession session, out List<string> warnings)
        {
            if (save == null) throw new ArgumentNullException(nameof(save));
            if (session == null) throw new ArgumentNullException(nameof(session));
            warnings = new List<string>();

            int maxSeq = 0;
            var active = new List<CompanionInstance>();
            if (save.roster != null)
            {
                int activeCap = session.Roster.ActiveSlots;
                foreach (var cs in save.roster.active)
                {
                    if (active.Count >= activeCap)
                    {
                        warnings.Add($"随行伙伴超过 {activeCap} 个，跳过多余的 {cs?.instanceId}");
                        continue;
                    }
                    if (TryRestoreCompanion(cs, warnings, out var c)) { active.Add(c); TrackSeq(c, warnings, ref maxSeq); }
                }
            }

            var baseArr = new CompanionInstance[session.Roster.BaseSlotsMax];
            if (save.roster != null)
            {
                foreach (var slot in save.roster.baseSlots)
                {
                    if (slot == null) continue;
                    if (slot.index < 0 || slot.index >= baseArr.Length)
                    {
                        warnings.Add($"驻守槽位下标越界，跳过: {slot.index}");
                        continue;
                    }
                    if (baseArr[slot.index] != null)
                    {
                        warnings.Add($"驻守槽位下标重复，跳过后者: {slot.index}");
                        continue;
                    }
                    if (slot.companion != null && TryRestoreCompanion(slot.companion, warnings, out var c))
                    {
                        baseArr[slot.index] = c;
                        TrackSeq(c, warnings, ref maxSeq);
                    }
                }
            }
            session.Roster.RestoreFrom(save.roster?.unlockedBaseSlots ?? 0, active, baseArr);

            if (save.player != null)
            {
                var p = session.Player;
                p.maxHp = save.player.maxHp;
                p.hp = save.player.hp;
                p.baseSanityMax = save.player.baseSanityMax;
                p.sanityMaxPenalty = save.player.sanityMaxPenalty;
                p.sanity = save.player.sanity;
                p.corruptionLevel = save.player.corruptionLevel;
            }

            if (save.world != null)
            {
                var w = session.World;
                w.currentZone = save.world.currentZone;
                w.unlockedZones = new List<string>(save.world.unlockedZones);
                w.playSeconds = save.world.playSeconds;
                w.flags = new Dictionary<string, int>(save.world.flags);
                if (Enum.IsDefined(typeof(ProloguePhase), save.world.prologuePhase))
                    session.Prologue.RestorePhase((ProloguePhase)save.world.prologuePhase);
                else
                    warnings.Add($"非法序章阶段 {save.world.prologuePhase}，保持默认");

                // 遭遇进度：配置中不存在的 encounterId / 首领 monsterId 按脏数据单条跳过。
                var db = session.Db;
                w.clearedEncounters.Clear();
                foreach (var id in save.world.clearedEncounters)
                    if (db == null || db.HasEncounter(id)) w.clearedEncounters.Add(id);
                    else warnings.Add($"已通关遭遇在配置中不存在，跳过: {id}");
                w.defeatedBosses.Clear();
                foreach (var id in save.world.defeatedBosses)
                    if (db == null || db.HasMonster(id)) w.defeatedBosses.Add(id);
                    else warnings.Add($"已击杀首领在配置中不存在，跳过: {id}");
                w.unlockedSafehouses.Clear();
                foreach (var id in save.world.unlockedSafehouses)
                    if (db == null || db.HasEncounter(id)) w.unlockedSafehouses.Add(id);
                    else warnings.Add($"已解锁安全屋遭遇在配置中不存在，跳过: {id}");
            }

            RestoreInventory(save, session, warnings);
            RestoreCorpseBag(save, session, warnings);

            // InstanceSeq 容错：即便存档里的序号偏小，也至少跨过已恢复实例的最大序号，杜绝新建伙伴 ID 碰撞。
            session.InstanceSeq = Math.Max(save.instanceSeq, maxSeq + 1);
        }

        static void RestoreInventory(SaveGame save, GameSession session, List<string> warnings)
        {
            session.Inventory.Clear();
            if (save.inventory == null) return;
            var db = session.Db;
            session.Inventory.AddSoul(save.inventory.soulEssences);
            foreach (var kv in save.inventory.materials)
            {
                if (db != null && !db.HasFood(kv.Key)) { warnings.Add($"库存材料在配置中不存在，跳过: {kv.Key}"); continue; }
                session.Inventory.AddMaterial(kv.Key, kv.Value);
            }
            foreach (var kv in save.inventory.organs)
            {
                if (db != null && !db.HasOrgan(kv.Key)) { warnings.Add($"库存器官在配置中不存在，跳过: {kv.Key}"); continue; }
                session.Inventory.AddOrgan(kv.Key, kv.Value);
            }
        }

        static void RestoreCorpseBag(SaveGame save, GameSession session, List<string> warnings)
        {
            session.PendingCorpseBag.Clear();
            var cb = save.pendingCorpseBag;
            if (cb == null || !cb.pending) return;
            var db = session.Db;
            var bundle = new Combat.RewardBundle { soulEssence = cb.soulEssences };
            foreach (var kv in cb.materials)
            {
                if (db != null && !db.HasFood(kv.Key)) { warnings.Add($"跑尸行囊材料在配置中不存在，跳过: {kv.Key}"); continue; }
                bundle.Add(Data.DropKind.Material, kv.Key, kv.Value);
            }
            foreach (var kv in cb.organs)
            {
                if (db != null && !db.HasOrgan(kv.Key)) { warnings.Add($"跑尸行囊器官在配置中不存在，跳过: {kv.Key}"); continue; }
                bundle.Add(Data.DropKind.Organ, kv.Key, kv.Value);
            }
            session.PendingCorpseBag.SetFrom(cb.encounterId, bundle);
        }

        static bool TryRestoreCompanion(CompanionSave cs, List<string> warnings, out CompanionInstance result)
        {
            result = null;
            if (cs == null) { warnings.Add("遇到空的伙伴条目，跳过"); return false; }
            if (!Enum.TryParse(cs.lineage, out Lineage lineage))
            {
                warnings.Add($"{cs.instanceId}: 未知谱系 '{cs.lineage}'，跳过该伙伴");
                return false;
            }
            var c = new CompanionInstance
            {
                instanceId = cs.instanceId,
                defId = cs.defId,
                lineage = lineage,
                maxHp = cs.maxHp,
                hp = cs.hp,
                affinity = cs.affinity,
                geneStability = cs.geneStability,
                tier = cs.tier,
                criticallyInjured = cs.criticallyInjured,
                loadout = new List<string>(cs.loadout ?? new List<string>()),
                devouredOrgans = new List<string>(cs.devouredOrgans ?? new List<string>()),
                visualParts = new List<string>(cs.visualParts ?? new List<string>()),
            };
            if (cs.skills != null)
                foreach (var s in cs.skills)
                    if (s != null)
                        c.skills.Add(new SkillProgress { skillId = s.skillId, stage = (SkillStage)s.stage, uses = s.uses });
            result = c;
            return true;
        }

        /// <summary>
        /// 解析实例 id 序号。格式契约：<c>"cmp_" + 非负十进制整数</c>（<see cref="GameSession.NewInstanceId"/>
        /// 用 D4 零填充，但解析不强制位数）。不符合契约返回 false，调用方据此告警而非静默当作 0。
        /// </summary>
        internal static bool TryParseInstanceSeq(string instanceId, out int seq)
        {
            seq = 0;
            const string prefix = "cmp_";
            if (string.IsNullOrEmpty(instanceId) || !instanceId.StartsWith(prefix, StringComparison.Ordinal)) return false;
            var rest = instanceId.Substring(prefix.Length);
            if (rest.Length == 0) return false;
            foreach (char ch in rest) if (ch < '0' || ch > '9') return false;
            return int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out seq);
        }

        static void TrackSeq(CompanionInstance c, List<string> warnings, ref int maxSeq)
        {
            if (TryParseInstanceSeq(c.instanceId, out var n)) { if (n > maxSeq) maxSeq = n; }
            else warnings.Add($"instanceId 格式非标准（期望 cmp_数字），按 0 记序号: {c.instanceId}");
        }

        /// <summary>一步到位：从 JSON 字符串恢复到一局会话（尽力而为，脏数据跳过）。</summary>
        public static void LoadInto(string json, GameSession session) => Restore(Deserialize(json), session);

        /// <summary>一步到位：把一局会话序列化为 JSON 字符串。</summary>
        public static string ToJson(GameSession session, bool pretty = false) => Serialize(Capture(session), pretty);

        // ======================= 分级加载（Error 拒绝覆盖 / Warning 隔离恢复） =======================
        /// <summary>
        /// 先做分级校验：存在 <see cref="SaveIssueSeverity.Error"/> 则**不触碰会话**、返回 Loaded=false；
        /// 否则执行尽力而为恢复，把被跳过的脏数据作为 Warning 汇总返回 Loaded=true。
        /// </summary>
        public static SaveLoadResult Load(SaveGame save, GameSession session, ConfigDatabase db = null)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            var result = new SaveLoadResult();
            if (save == null) { result.Add(SaveIssueSeverity.Error, "save.null", "存档为 null"); return result; }

            var validation = ValidateDetailed(save, db);
            result.Issues.AddRange(validation.Issues);
            if (validation.HasErrors) { result.Loaded = false; return result; }

            Restore(save, session, out var restoreWarnings);
            foreach (var w in restoreWarnings) result.Add(SaveIssueSeverity.Warning, "restore.skip", w);
            result.Loaded = true;
            return result;
        }

        /// <summary>从 JSON 字符串分级加载；JSON 顶层结构损坏视为致命 Error，不触碰会话。</summary>
        public static SaveLoadResult LoadFromJson(string json, GameSession session, ConfigDatabase db = null)
        {
            SaveGame save;
            try { save = Deserialize(json); }
            catch (JsonException ex)
            {
                var r = new SaveLoadResult();
                r.Add(SaveIssueSeverity.Error, "json.malformed", "存档 JSON 结构损坏: " + ex.Message);
                return r;
            }
            return Load(save, session, db);
        }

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
                ["inventory"] = InventoryToMap(save.inventory),
                ["pendingCorpseBag"] = CorpseBagToMap(save.pendingCorpseBag),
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
                ["clearedEncounters"] = StrList(w.clearedEncounters),
                ["defeatedBosses"] = StrList(w.defeatedBosses),
                ["unlockedSafehouses"] = StrList(w.unlockedSafehouses),
            };
        }

        static Dictionary<string, object> IntMapToObj(Dictionary<string, int> src)
        {
            var m = new Dictionary<string, object>();
            foreach (var kv in src) m[kv.Key] = kv.Value;
            return m;
        }

        static Dictionary<string, object> InventoryToMap(InventorySave inv) => new Dictionary<string, object>
        {
            ["soulEssences"] = inv.soulEssences,
            ["materials"] = IntMapToObj(inv.materials),
            ["organs"] = IntMapToObj(inv.organs),
        };

        static Dictionary<string, object> CorpseBagToMap(CorpseBagSave b) => new Dictionary<string, object>
        {
            ["pending"] = b.pending,
            ["encounterId"] = b.encounterId,
            ["soulEssences"] = b.soulEssences,
            ["materials"] = IntMapToObj(b.materials),
            ["organs"] = IntMapToObj(b.organs),
        };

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
                inventory = InventoryFromMap(ObjOpt(root, "inventory")),
                pendingCorpseBag = CorpseBagFromMap(ObjOpt(root, "pendingCorpseBag")),
            };
            return save;
        }

        static InventorySave InventoryFromMap(Dictionary<string, object> m)
        {
            var inv = new InventorySave();
            if (m == null) return inv; // 旧版本存档无此段 → 空库存，向后兼容
            inv.soulEssences = I(m, "soulEssences");
            inv.materials = IntMapFrom(m, "materials");
            inv.organs = IntMapFrom(m, "organs");
            return inv;
        }

        static CorpseBagSave CorpseBagFromMap(Dictionary<string, object> m)
        {
            var b = new CorpseBagSave();
            if (m == null) return b; // 旧版本存档无此段 → 无待跑尸行囊
            b.pending = B(m, "pending");
            b.encounterId = S(m, "encounterId");
            b.soulEssences = I(m, "soulEssences");
            b.materials = IntMapFrom(m, "materials");
            b.organs = IntMapFrom(m, "organs");
            return b;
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
                // 旧版本存档缺失以下集合时 Arr() 返回空表 → 向后兼容，不报错
                clearedEncounters = StrListFrom(Arr(m, "clearedEncounters")),
                defeatedBosses = StrListFrom(Arr(m, "defeatedBosses")),
                unlockedSafehouses = StrListFrom(Arr(m, "unlockedSafehouses")),
            };
            if (m.TryGetValue("flags", out var fv) && fv is Dictionary<string, object> fm)
                foreach (var kv in fm) w.flags[kv.Key] = (int)Convert.ToInt64(kv.Value, CultureInfo.InvariantCulture);
            return w;
        }

        /// <summary>可选对象字段：缺失或为 null 返回 null（用于向后兼容新增段）。</summary>
        static Dictionary<string, object> ObjOpt(Dictionary<string, object> m, string key)
            => m.TryGetValue(key, out var v) && v is Dictionary<string, object> d ? d : null;

        static Dictionary<string, int> IntMapFrom(Dictionary<string, object> m, string key)
        {
            var result = new Dictionary<string, int>();
            if (m.TryGetValue(key, out var v) && v is Dictionary<string, object> im)
                foreach (var kv in im)
                    if (kv.Value != null) result[kv.Key] = (int)Convert.ToInt64(kv.Value, CultureInfo.InvariantCulture);
            return result;
        }

        // ======================= 校验 =======================
        /// <summary>
        /// 向后兼容接口：返回全部问题的文字消息（含 Warning 与 Error），为空表示无任何问题。
        /// 需要区分严重度时请改用 <see cref="ValidateDetailed"/>。
        /// </summary>
        public static List<string> Validate(SaveGame save, ConfigDatabase db = null)
            => ValidateDetailed(save, db).Messages();

        /// <summary>
        /// 分级校验：收集结构化问题并区分 <see cref="SaveIssueSeverity.Error"/>（致命，破坏整档一致性）
        /// 与 <see cref="SaveIssueSeverity.Warning"/>（局部脏数据，可单条隔离）。
        /// </summary>
        public static SaveValidationResult ValidateDetailed(SaveGame save, ConfigDatabase db = null)
        {
            var r = new SaveValidationResult();
            if (save == null) { r.Add(SaveIssueSeverity.Error, "save.null", "存档为 null"); return r; }

            if (save.version <= 0 || save.version > CurrentVersion)
                r.Add(SaveIssueSeverity.Error, "version.unsupported", $"存档版本不受支持: {save.version}（当前 {CurrentVersion}）");
            if (save.roster == null) { r.Add(SaveIssueSeverity.Error, "roster.missing", "缺少 roster"); return r; }

            int activeSlots = db?.Raw.roster.activeSlots ?? 2;
            int baseSlotsMax = db?.Raw.roster.baseSlotsMax ?? 3;

            // Error：随行列表越界破坏整档一致性。
            if (save.roster.active.Count > activeSlots)
                r.Add(SaveIssueSeverity.Error, "roster.active.overflow", $"随行伙伴 {save.roster.active.Count} 超过随行槽位 {activeSlots}");
            // Warning：驻守解锁数越界可在恢复时钳制。
            if (save.roster.unlockedBaseSlots < 0 || save.roster.unlockedBaseSlots > baseSlotsMax)
                r.Add(SaveIssueSeverity.Warning, "roster.unlockedBaseSlots", $"已解锁驻守岗 {save.roster.unlockedBaseSlots} 越界（0~{baseSlotsMax}），恢复时将钳制");

            var seenIds = new HashSet<string>();
            var seenIndex = new HashSet<int>();
            if (save.roster.active != null)
                foreach (var c in save.roster.active) ValidateCompanion(c, db, seenIds, r);
            if (save.roster.baseSlots != null)
                foreach (var slot in save.roster.baseSlots)
                {
                    if (slot == null) continue;
                    if (slot.index < 0 || slot.index >= baseSlotsMax)
                        r.Add(SaveIssueSeverity.Warning, "baseSlot.index", $"驻守槽位下标越界: {slot.index}（恢复时跳过）");
                    else if (slot.index >= save.roster.unlockedBaseSlots)
                        r.Add(SaveIssueSeverity.Warning, "baseSlot.locked", $"驻守槽位 {slot.index} 尚未解锁");
                    if (!seenIndex.Add(slot.index))
                        r.Add(SaveIssueSeverity.Warning, "baseSlot.duplicate", $"驻守槽位下标重复: {slot.index}");
                    if (slot.companion != null) ValidateCompanion(slot.companion, db, seenIds, r);
                }

            // InstanceSeq 必须大于所有已存在实例的序号，否则读档后 NewInstanceId 会撞 id（恢复时会自动兜底提升）。
            int maxSeq = 0;
            foreach (var c in AllCompanions(save.roster))
                if (TryParseInstanceSeq(c.instanceId, out var n) && n > maxSeq) maxSeq = n;
            if (save.instanceSeq <= maxSeq)
                r.Add(SaveIssueSeverity.Warning, "instanceSeq.low",
                    $"InstanceSeq {save.instanceSeq} 不大于已有实例最大序号 {maxSeq}，恢复时会自动提升以防 ID 碰撞");

            if (save.player == null) r.Add(SaveIssueSeverity.Error, "player.missing", "缺少 player");
            else if (save.player.maxHp <= 0f) r.Add(SaveIssueSeverity.Error, "player.maxHp", "主角 maxHp 必须为正");

            if (save.world == null) r.Add(SaveIssueSeverity.Error, "world.missing", "缺少 world");
            else
            {
                if (!Enum.IsDefined(typeof(ProloguePhase), save.world.prologuePhase))
                    r.Add(SaveIssueSeverity.Warning, "prologuePhase.invalid", $"非法序章阶段: {save.world.prologuePhase}（恢复时保持默认）");
                if (db != null && !string.IsNullOrEmpty(save.world.currentZone) && !db.KnownZones().Contains(save.world.currentZone))
                    r.Add(SaveIssueSeverity.Warning, "world.currentZone", $"当前生态区在配置表中不存在: {save.world.currentZone}");

                // 遭遇进度引用失效 → 局部脏数据 Warning（恢复时单条跳过），缺失字段（旧档）为空集不报。
                if (db != null)
                {
                    foreach (var id in save.world.clearedEncounters)
                        if (!db.HasEncounter(id)) r.Add(SaveIssueSeverity.Warning, "world.clearedEncounter.unknown", $"已通关遭遇不存在: {id}");
                    foreach (var id in save.world.defeatedBosses)
                        if (!db.HasMonster(id)) r.Add(SaveIssueSeverity.Warning, "world.defeatedBoss.unknown", $"已击杀首领不存在: {id}");
                    foreach (var id in save.world.unlockedSafehouses)
                        if (!db.HasEncounter(id)) r.Add(SaveIssueSeverity.Warning, "world.safehouse.unknown", $"已解锁安全屋遭遇不存在: {id}");
                }
            }

            // 负库存 / 负序号属结构损坏：升级为 Error（拒绝覆盖当前会话），不与配置缺失（Warning）混为一谈。
            if (save.instanceSeq < 0)
                r.Add(SaveIssueSeverity.Error, "instanceSeq.negative", $"InstanceSeq 不能为负: {save.instanceSeq}");
            CheckNonNegativeStash(save.inventory?.soulEssences ?? 0, save.inventory?.materials, save.inventory?.organs, "inventory", r);
            if (save.pendingCorpseBag != null && save.pendingCorpseBag.pending)
                CheckNonNegativeStash(save.pendingCorpseBag.soulEssences, save.pendingCorpseBag.materials, save.pendingCorpseBag.organs, "corpseBag", r);

            if (db != null)
            {
                if (save.inventory != null)
                {
                    foreach (var kv in save.inventory.materials)
                        if (!db.HasFood(kv.Key)) r.Add(SaveIssueSeverity.Warning, "inventory.material.unknown", $"库存材料不存在: {kv.Key}");
                    foreach (var kv in save.inventory.organs)
                        if (!db.HasOrgan(kv.Key)) r.Add(SaveIssueSeverity.Warning, "inventory.organ.unknown", $"库存器官不存在: {kv.Key}");
                }
                if (save.pendingCorpseBag != null && save.pendingCorpseBag.pending)
                {
                    foreach (var kv in save.pendingCorpseBag.materials)
                        if (!db.HasFood(kv.Key)) r.Add(SaveIssueSeverity.Warning, "corpseBag.material.unknown", $"跑尸行囊材料不存在: {kv.Key}");
                    foreach (var kv in save.pendingCorpseBag.organs)
                        if (!db.HasOrgan(kv.Key)) r.Add(SaveIssueSeverity.Warning, "corpseBag.organ.unknown", $"跑尸行囊器官不存在: {kv.Key}");
                }
            }
            return r;
        }

        /// <summary>库存/跑尸行囊的魂质与各条目数量不得为负；为负视为结构损坏，记 Error。</summary>
        static void CheckNonNegativeStash(int soul, Dictionary<string, int> materials, Dictionary<string, int> organs,
            string prefix, SaveValidationResult r)
        {
            if (soul < 0) r.Add(SaveIssueSeverity.Error, prefix + ".soul.negative", $"{prefix} 魂质数量为负: {soul}");
            if (materials != null)
                foreach (var kv in materials)
                    if (kv.Value < 0) r.Add(SaveIssueSeverity.Error, prefix + ".material.negative", $"{prefix} 材料数量为负: {kv.Key}={kv.Value}");
            if (organs != null)
                foreach (var kv in organs)
                    if (kv.Value < 0) r.Add(SaveIssueSeverity.Error, prefix + ".organ.negative", $"{prefix} 器官数量为负: {kv.Key}={kv.Value}");
        }

        static IEnumerable<CompanionSave> AllCompanions(RosterSave r)
        {
            if (r == null) yield break;
            if (r.active != null)
                foreach (var c in r.active) if (c != null) yield return c;
            if (r.baseSlots != null)
                foreach (var s in r.baseSlots) if (s?.companion != null) yield return s.companion;
        }

        static void ValidateCompanion(CompanionSave c, ConfigDatabase db, HashSet<string> seenIds, SaveValidationResult r)
        {
            if (c == null) { r.Add(SaveIssueSeverity.Warning, "companion.null", "遇到空的伙伴条目"); return; }
            if (string.IsNullOrEmpty(c.instanceId))
                r.Add(SaveIssueSeverity.Warning, "companion.id.empty", "伙伴缺少 instanceId");
            else if (!seenIds.Add(c.instanceId))
                // Error：instanceId 冲突破坏整档一致性（放归/传承/疗养都按 id 寻址）。
                r.Add(SaveIssueSeverity.Error, "companion.id.duplicate", $"instanceId 重复: {c.instanceId}");
            else if (!TryParseInstanceSeq(c.instanceId, out _))
                r.Add(SaveIssueSeverity.Warning, "companion.id.format", $"instanceId 格式非标准（期望 cmp_数字）: {c.instanceId}");

            if (c.tier < 1 || c.tier > CompanionInstance.MaxTier)
                r.Add(SaveIssueSeverity.Warning, "companion.tier", $"{c.instanceId}: 异变阶位越界 {c.tier}（1~{CompanionInstance.MaxTier}）");
            if (!Enum.TryParse(c.lineage, out Lineage _))
                r.Add(SaveIssueSeverity.Warning, "companion.lineage", $"{c.instanceId}: 未知谱系 {c.lineage}");
            if (db != null)
            {
                if (!DbHas(() => db.Companion(c.defId)))
                    r.Add(SaveIssueSeverity.Warning, "companion.defId", $"{c.instanceId}: 引用了不存在的伙伴定义 {c.defId}");
                if (c.skills != null)
                    foreach (var s in c.skills)
                        if (s != null && !db.HasSkill(s.skillId))
                            r.Add(SaveIssueSeverity.Warning, "skill.unknown", $"{c.instanceId}: 引用了不存在的招式 {s.skillId}");
                if (c.loadout != null)
                    foreach (var s in c.loadout)
                        if (!db.HasSkill(s))
                            r.Add(SaveIssueSeverity.Warning, "skill.unknown", $"{c.instanceId}: 招式链引用了不存在的招式 {s}");
                if (c.devouredOrgans != null)
                    foreach (var o in c.devouredOrgans)
                        if (!DbHas(() => db.Organ(o)))
                            r.Add(SaveIssueSeverity.Warning, "organ.unknown", $"{c.instanceId}: 吞噬记录引用了不存在的器官 {o}");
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

        // 整数读取：解析器把整数存为 long，直接取用以保全 64 位精度（不经 double），
        // 仅当值恰好是浮点时才回退四舍五入。
        static long L(Dictionary<string, object> m, string key)
        {
            if (!m.TryGetValue(key, out var v) || v == null) return 0;
            if (v is long l) return l;
            if (v is int i) return i;
            return (long)Math.Round(Convert.ToDouble(v, CultureInfo.InvariantCulture));
        }

        static int I(Dictionary<string, object> m, string key) => (int)L(m, key);

        static List<string> StrListFrom(List<object> src)
        {
            var list = new List<string>(src.Count);
            foreach (var o in src) list.Add(o?.ToString());
            return list;
        }
    }
}
