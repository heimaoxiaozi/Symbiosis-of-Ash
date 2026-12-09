using System.Collections.Generic;
using NUnit.Framework;
using SOA.Core;
using SOA.Core.Data;
using SOA.Core.Narrative;
using SOA.Core.Roster;
using SOA.Core.Save;

namespace SOA.Tests
{
    public class SaveSystemTests
    {
        static GameSession BuildPopulated()
        {
            var db = TestConfig.Load();
            var s = new GameSession(db, playerMaxHp: 200f);

            // 随行 2 + 驻守 3（解锁满岗）
            s.Roster.UnlockBaseSlot();
            s.Roster.UnlockBaseSlot();
            var ironjaw = s.GrantCompanion("ironjaw");          // active 0
            s.GrantCompanion("weeping_halo");                    // active 1
            s.GrantCompanion("abyssal_executioner");             // base 0
            s.GrantCompanion("hellforge");                       // base 1
            s.GrantCompanion("void_eclipse");                    // base 2

            // 阶位 / 招式熟练度 / visualParts
            ironjaw.TryAscend();
            ironjaw.TryAscend();                                 // tier 3
            ironjaw.affinity = 72f;
            ironjaw.geneStability = 64f;
            ironjaw.hp = 123f;
            var sp = ironjaw.GetSkill("ironjaw_throat_rip");
            sp.stage = SkillStage.Mature;
            sp.uses = 7;
            ironjaw.visualParts.Add("part_furnace_chest");
            ironjaw.devouredOrgans.Add("rust_tyrant_furnace_heart");
            ironjaw.criticallyInjured = true;

            // 主角状态
            s.Player.hp = 88f;
            s.Player.corruptionLevel = 2;
            s.Player.sanityMaxPenalty = 15f;
            s.Player.sanity = 70f;

            // 世界进度 + 序章
            s.World.EnterZone("zone2_spore_cathedral");
            s.World.SetFlag("campfire_lit", 1);
            s.World.playSeconds = 642.5;
            s.Prologue.Begin();
            s.Prologue.Advance(); // Phase2

            return s;
        }

        [Test]
        public void RoundTrip_ThroughJson_IsStable()
        {
            var s = BuildPopulated();
            var a = SaveSystem.Capture(s);
            string json = SaveSystem.Serialize(a);

            var b = SaveSystem.Deserialize(json);
            // 反序列化再序列化应与原串完全一致（确定性）
            Assert.That(SaveSystem.Serialize(b), Is.EqualTo(json));

            // 校验通过
            Assert.That(SaveSystem.Validate(b, s.Db), Is.Empty);

            // 恢复到全新会话后再采集，整串一致（savedAtUnix 每次采集都会变，比较前对齐）
            var restored = new GameSession(s.Db, playerMaxHp: 1f);
            SaveSystem.Restore(b, restored);
            var recap = SaveSystem.Capture(restored);
            recap.savedAtUnix = b.savedAtUnix;
            Assert.That(SaveSystem.Serialize(recap), Is.EqualTo(json));
        }

        [Test]
        public void Restore_RebuildsRosterSlots_AndCompanionState()
        {
            var s = BuildPopulated();
            string json = SaveSystem.ToJson(s);

            var restored = new GameSession(s.Db, playerMaxHp: 1f);
            SaveSystem.LoadInto(json, restored);

            Assert.That(restored.Roster.UnlockedBaseSlots, Is.EqualTo(3));
            Assert.That(restored.Roster.Active.Count, Is.EqualTo(2));
            Assert.That(restored.Roster.Active[0].defId, Is.EqualTo("ironjaw"));
            Assert.That(restored.Roster.Active[1].defId, Is.EqualTo("weeping_halo"));
            Assert.That(restored.Roster.GetBaseSlot(0).defId, Is.EqualTo("abyssal_executioner"));
            Assert.That(restored.Roster.GetBaseSlot(1).defId, Is.EqualTo("hellforge"));
            Assert.That(restored.Roster.GetBaseSlot(2).defId, Is.EqualTo("void_eclipse"));

            var iron = restored.Roster.Active[0];
            Assert.That(iron.tier, Is.EqualTo(3));
            Assert.That(iron.affinity, Is.EqualTo(72f));
            Assert.That(iron.geneStability, Is.EqualTo(64f));
            Assert.That(iron.hp, Is.EqualTo(123f));
            Assert.That(iron.criticallyInjured, Is.True);
            Assert.That(iron.visualParts, Does.Contain("part_furnace_chest"));
            Assert.That(iron.devouredOrgans, Does.Contain("rust_tyrant_furnace_heart"));
            var sp = iron.GetSkill("ironjaw_throat_rip");
            Assert.That(sp.stage, Is.EqualTo(SkillStage.Mature));
            Assert.That(sp.uses, Is.EqualTo(7));
        }

        [Test]
        public void Restore_RestoresPlayerVitals_World_AndPrologue()
        {
            var s = BuildPopulated();
            string json = SaveSystem.ToJson(s);

            var restored = new GameSession(s.Db, playerMaxHp: 1f);
            SaveSystem.LoadInto(json, restored);

            Assert.That(restored.Player.maxHp, Is.EqualTo(200f));
            Assert.That(restored.Player.hp, Is.EqualTo(88f));
            Assert.That(restored.Player.corruptionLevel, Is.EqualTo(2));
            Assert.That(restored.Player.sanityMaxPenalty, Is.EqualTo(15f));
            Assert.That(restored.Player.SanityMax, Is.EqualTo(85f));

            Assert.That(restored.World.currentZone, Is.EqualTo("zone2_spore_cathedral"));
            Assert.That(restored.World.IsZoneUnlocked("zone1_rust_overpass"), Is.True);
            Assert.That(restored.World.IsZoneUnlocked("zone2_spore_cathedral"), Is.True);
            Assert.That(restored.World.Flag("campfire_lit"), Is.EqualTo(1));
            Assert.That(restored.World.playSeconds, Is.EqualTo(642.5));

            Assert.That(restored.Prologue.Phase, Is.EqualTo(ProloguePhase.Phase2_IronjawAmbush));
        }

        [Test]
        public void InstanceSeq_PreservedSoNewCompanionsDontCollide()
        {
            var s = BuildPopulated();
            string json = SaveSystem.ToJson(s);
            var restored = new GameSession(s.Db);
            SaveSystem.LoadInto(json, restored);

            Assert.That(restored.InstanceSeq, Is.EqualTo(s.InstanceSeq));
            var ids = new HashSet<string>();
            foreach (var c in restored.Roster.All()) Assert.That(ids.Add(c.instanceId), Is.True);
            // 新伙伴的 id 不与已恢复的实例冲突
            var fresh = restored.NewInstanceId();
            Assert.That(ids.Contains(fresh), Is.False);
        }

        [Test]
        public void BaseSlotGaps_ArePreserved()
        {
            var db = TestConfig.Load();
            var save = new SaveGame
            {
                version = SaveSystem.CurrentVersion,
                instanceSeq = 9,
                roster = new RosterSave
                {
                    unlockedBaseSlots = 3,
                    active = { Comp("cmp_0001", "ironjaw", "AbyssBeast") },
                    baseSlots = { new BaseSlotSave { index = 2, companion = Comp("cmp_0002", "hellforge", "MechaGraft") } },
                },
                player = new VitalsSave { maxHp = 200f, hp = 200f, baseSanityMax = 100f, sanity = 100f },
                world = new WorldSave { currentZone = "zone1_rust_overpass", prologuePhase = 0 },
            };
            save.world.unlockedZones.Add("zone1_rust_overpass");

            Assert.That(SaveSystem.Validate(save, db), Is.Empty);

            var session = new GameSession(db);
            SaveSystem.Restore(save, session);
            Assert.That(session.Roster.GetBaseSlot(0), Is.Null);
            Assert.That(session.Roster.GetBaseSlot(1), Is.Null);
            Assert.That(session.Roster.GetBaseSlot(2), Is.Not.Null);
            Assert.That(session.Roster.GetBaseSlot(2).defId, Is.EqualTo("hellforge"));
        }

        static CompanionSave Comp(string id, string defId, string lineage) => new CompanionSave
        {
            instanceId = id,
            defId = defId,
            lineage = lineage,
            maxHp = 100f,
            hp = 100f,
            tier = 1,
        };

        // ---------------- 校验 ----------------
        [Test]
        public void Validate_EmptyForFreshSession()
        {
            var db = TestConfig.Load();
            var s = new GameSession(db);
            Assert.That(SaveSystem.Validate(SaveSystem.Capture(s), db), Is.Empty);
        }

        [Test]
        public void Validate_FlagsUnsupportedVersion()
        {
            var save = new SaveGame { version = 999, player = new VitalsSave { maxHp = 1f } };
            var errors = SaveSystem.Validate(save);
            Assert.That(errors, Is.Not.Empty);
            Assert.That(string.Join("\n", errors), Does.Contain("版本"));
        }

        [Test]
        public void Validate_FlagsBadTier_DuplicateIds_AndUnknownRefs()
        {
            var db = TestConfig.Load();
            var save = new SaveGame
            {
                version = 1,
                roster = new RosterSave
                {
                    unlockedBaseSlots = 1,
                    active =
                    {
                        new CompanionSave { instanceId = "dup", defId = "ironjaw", lineage = "AbyssBeast", maxHp = 1, tier = 9 },
                        new CompanionSave { instanceId = "dup", defId = "ghost_mon", lineage = "AbyssBeast", maxHp = 1, tier = 1,
                            skills = { new SkillProgressSave { skillId = "no_such_skill" } } },
                    },
                },
                player = new VitalsSave { maxHp = 200f },
                world = new WorldSave { prologuePhase = 99 },
            };
            var errors = SaveSystem.Validate(save, db);
            var joined = string.Join("\n", errors);
            Assert.That(joined, Does.Contain("阶位越界"));
            Assert.That(joined, Does.Contain("instanceId 重复"));
            Assert.That(joined, Does.Contain("不存在的伙伴定义"));
            Assert.That(joined, Does.Contain("不存在的招式"));
            Assert.That(joined, Does.Contain("序章阶段"));
        }

        [Test]
        public void Validate_FlagsInstanceSeqTooSmall()
        {
            var db = TestConfig.Load();
            var save = new SaveGame
            {
                version = 1,
                instanceSeq = 1, // 已有 cmp_0005，seq 必须 > 5
                roster = new RosterSave { unlockedBaseSlots = 1, active = { Comp("cmp_0005", "ironjaw", "AbyssBeast") } },
                player = new VitalsSave { maxHp = 200f },
                world = new WorldSave { currentZone = "zone1_rust_overpass", prologuePhase = 0 },
            };
            Assert.That(string.Join("\n", SaveSystem.Validate(save, db)), Does.Contain("InstanceSeq"));
        }

        [Test]
        public void Validate_FlagsUnknownOrgan_AndUnknownZone()
        {
            var db = TestConfig.Load();
            var c = Comp("cmp_0001", "ironjaw", "AbyssBeast");
            c.devouredOrgans.Add("no_such_organ");
            var save = new SaveGame
            {
                version = 1,
                instanceSeq = 2,
                roster = new RosterSave { unlockedBaseSlots = 1, active = { c } },
                player = new VitalsSave { maxHp = 200f },
                world = new WorldSave { currentZone = "zone_nowhere", prologuePhase = 0 },
            };
            var joined = string.Join("\n", SaveSystem.Validate(save, db));
            Assert.That(joined, Does.Contain("不存在的器官"));
            Assert.That(joined, Does.Contain("生态区"));
        }

        [Test]
        public void Validate_FlagsBaseSlotOutOfRange_AndDuplicate()
        {
            var db = TestConfig.Load();
            var save = new SaveGame
            {
                version = 1,
                instanceSeq = 10,
                roster = new RosterSave
                {
                    unlockedBaseSlots = 3,
                    baseSlots =
                    {
                        new BaseSlotSave { index = 5, companion = Comp("cmp_0001", "ironjaw", "AbyssBeast") },
                        new BaseSlotSave { index = 1, companion = Comp("cmp_0002", "hellforge", "MechaGraft") },
                        new BaseSlotSave { index = 1, companion = Comp("cmp_0003", "void_eclipse", "FallenAngel") },
                    },
                },
                player = new VitalsSave { maxHp = 200f },
                world = new WorldSave { currentZone = "zone1_rust_overpass", prologuePhase = 0 },
            };
            var joined = string.Join("\n", SaveSystem.Validate(save, db));
            Assert.That(joined, Does.Contain("下标越界"));
            Assert.That(joined, Does.Contain("下标重复"));
        }

        // ---------------- 恢复容错隔离 ----------------
        [Test]
        public void Restore_SkipsDirtyCompanion_AndKeepsTheRest()
        {
            var db = TestConfig.Load();
            var good = Comp("cmp_0001", "ironjaw", "AbyssBeast");
            var bad = Comp("cmp_0002", "weeping_halo", "NotARealLineage"); // 脏谱系
            var save = new SaveGame
            {
                version = 1,
                instanceSeq = 3,
                roster = new RosterSave { unlockedBaseSlots = 1, active = { good, bad } },
                player = new VitalsSave { maxHp = 200f, hp = 200f, baseSanityMax = 100f, sanity = 100f },
                world = new WorldSave { currentZone = "zone1_rust_overpass", prologuePhase = 0 },
            };
            var session = new GameSession(db);
            SaveSystem.Restore(save, session, out var warnings);
            Assert.That(session.Roster.Active.Count, Is.EqualTo(1));
            Assert.That(session.Roster.Active[0].defId, Is.EqualTo("ironjaw"));
            Assert.That(string.Join("\n", warnings), Does.Contain("未知谱系"));
        }

        [Test]
        public void Restore_OutOfRangeBaseSlot_DoesNotThrow_AndWarns()
        {
            var db = TestConfig.Load();
            var save = new SaveGame
            {
                version = 1,
                instanceSeq = 5,
                roster = new RosterSave
                {
                    unlockedBaseSlots = 1,
                    baseSlots = { new BaseSlotSave { index = 9, companion = Comp("cmp_0001", "ironjaw", "AbyssBeast") } },
                },
                player = new VitalsSave { maxHp = 200f },
                world = new WorldSave { currentZone = "zone1_rust_overpass", prologuePhase = 0 },
            };
            var session = new GameSession(db);
            List<string> warnings = null;
            Assert.DoesNotThrow(() => SaveSystem.Restore(save, session, out warnings));
            Assert.That(string.Join("\n", warnings), Does.Contain("越界"));
        }

        [Test]
        public void Restore_BumpsInstanceSeqPastRestoredIds_NoCollision()
        {
            var db = TestConfig.Load();
            var save = new SaveGame
            {
                version = 1,
                instanceSeq = 1, // 故意偏小
                roster = new RosterSave { unlockedBaseSlots = 1, active = { Comp("cmp_0009", "ironjaw", "AbyssBeast") } },
                player = new VitalsSave { maxHp = 200f },
                world = new WorldSave { currentZone = "zone1_rust_overpass", prologuePhase = 0 },
            };
            var session = new GameSession(db);
            SaveSystem.Restore(save, session);
            Assert.That(session.InstanceSeq, Is.GreaterThan(9));
            Assert.That(session.NewInstanceId(), Is.Not.EqualTo("cmp_0009"));
        }

        // ---------------- 严重度分级校验 + 分级加载 ----------------
        [Test]
        public void ValidateDetailed_GradesWarningVsError()
        {
            var db = TestConfig.Load();
            var save = new SaveGame
            {
                version = 1,
                instanceSeq = 3,
                roster = new RosterSave
                {
                    unlockedBaseSlots = 1,
                    active =
                    {
                        new CompanionSave { instanceId = "cmp_0001", defId = "ironjaw", lineage = "AbyssBeast", maxHp = 100, hp = 100, tier = 1 },
                        new CompanionSave { instanceId = "cmp_0001", defId = "weeping_halo", lineage = "Nope", maxHp = 100, hp = 100, tier = 1 },
                    },
                },
                player = new VitalsSave { maxHp = 200f },
                world = new WorldSave { currentZone = "zone1_rust_overpass", prologuePhase = 0 },
            };
            var res = SaveSystem.ValidateDetailed(save, db);
            Assert.That(res.HasErrors, Is.True);
            Assert.That(res.Errors.Exists(i => i.Code == "companion.id.duplicate"), Is.True, "重复 id 应为 Error");
            Assert.That(res.Warnings.Exists(i => i.Code == "companion.lineage"), Is.True, "未知谱系应为 Warning");
            // 旧接口仍返回全部消息
            Assert.That(SaveSystem.Validate(save, db), Is.Not.Empty);
        }

        [Test]
        public void Load_RefusesOnError_DoesNotMutateSession()
        {
            var db = TestConfig.Load();
            var save = new SaveGame
            {
                version = 1,
                instanceSeq = 4,
                roster = new RosterSave // 3 个随行 → 越界 (Error)
                {
                    unlockedBaseSlots = 1,
                    active =
                    {
                        Comp("cmp_0001", "ironjaw", "AbyssBeast"),
                        Comp("cmp_0002", "weeping_halo", "FallenAngel"),
                        Comp("cmp_0003", "abyssal_executioner", "Underworld"),
                    },
                },
                player = new VitalsSave { maxHp = 200f },
                world = new WorldSave { currentZone = "zone1_rust_overpass", prologuePhase = 0 },
            };
            var session = new GameSession(db);
            var res = SaveSystem.Load(save, session, db);
            Assert.That(res.Loaded, Is.False);
            Assert.That(res.HasErrors, Is.True);
            Assert.That(res.Errors.Exists(i => i.Code == "roster.active.overflow"), Is.True);
            Assert.That(session.Roster.Active.Count, Is.EqualTo(0), "出错时不得触碰会话");
        }

        [Test]
        public void Load_AppliesWarnings_SkipsDirty_ButLoads()
        {
            var db = TestConfig.Load();
            var save = new SaveGame
            {
                version = 1,
                instanceSeq = 3,
                roster = new RosterSave
                {
                    unlockedBaseSlots = 1,
                    active = { Comp("cmp_0001", "ironjaw", "AbyssBeast"), Comp("cmp_0002", "weeping_halo", "BadLineage") },
                },
                player = new VitalsSave { maxHp = 200f, hp = 200f, baseSanityMax = 100f, sanity = 100f },
                world = new WorldSave { currentZone = "zone1_rust_overpass", prologuePhase = 0 },
            };
            var session = new GameSession(db);
            var res = SaveSystem.Load(save, session, db);
            Assert.That(res.Loaded, Is.True);
            Assert.That(res.HasErrors, Is.False);
            Assert.That(res.Warnings.Count, Is.GreaterThan(0));
            Assert.That(session.Roster.Active.Count, Is.EqualTo(1));
            Assert.That(session.Roster.Active[0].defId, Is.EqualTo("ironjaw"));
        }

        [Test]
        public void LoadFromJson_MalformedJson_ReturnsError_WithoutMutating()
        {
            var db = TestConfig.Load();
            var session = new GameSession(db);
            session.GrantCompanion("ironjaw"); // 预置 1 只
            var res = SaveSystem.LoadFromJson("{ this is not valid json", session, db);
            Assert.That(res.Loaded, Is.False);
            Assert.That(res.Errors.Exists(i => i.Code == "json.malformed"), Is.True);
            Assert.That(session.Roster.Active.Count, Is.EqualTo(1), "结构损坏时不得触碰会话");
        }

        [Test]
        public void ValidateDetailed_NonStandardInstanceId_Warns()
        {
            var db = TestConfig.Load();
            var save = new SaveGame
            {
                version = 1,
                instanceSeq = 1,
                roster = new RosterSave { unlockedBaseSlots = 1, active = { Comp("hero-1", "ironjaw", "AbyssBeast") } },
                player = new VitalsSave { maxHp = 200f },
                world = new WorldSave { currentZone = "zone1_rust_overpass", prologuePhase = 0 },
            };
            var res = SaveSystem.ValidateDetailed(save, db);
            Assert.That(res.HasErrors, Is.False);
            Assert.That(res.Warnings.Exists(i => i.Code == "companion.id.format"), Is.True);
        }

        [Test]
        public void Restore_NonStandardInstanceId_WarnsAndStillBumpsSeq()
        {
            var db = TestConfig.Load();
            var save = new SaveGame
            {
                version = 1,
                instanceSeq = 1,
                roster = new RosterSave { unlockedBaseSlots = 1, active = { Comp("weird", "ironjaw", "AbyssBeast") } },
                player = new VitalsSave { maxHp = 200f },
                world = new WorldSave { currentZone = "zone1_rust_overpass", prologuePhase = 0 },
            };
            var session = new GameSession(db);
            SaveSystem.Restore(save, session, out var warnings);
            Assert.That(string.Join("\n", warnings), Does.Contain("格式非标准"));
            Assert.That(session.InstanceSeq, Is.EqualTo(1)); // max(1, 0+1)
        }
    }
}
