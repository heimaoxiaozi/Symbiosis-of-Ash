using System.Collections.Generic;
using NUnit.Framework;
using SOA.Core.Data;

namespace SOA.Tests
{
    /// <summary>关卡波次 / 遭遇 / 掉落表配置加载与交叉校验。</summary>
    public class EncounterConfigTests
    {
        [Test]
        public void RealConfig_LoadsAndValidates()
        {
            var db = TestConfig.Load();
            var errors = db.Validate();
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [Test]
        public void Covers_FiveSectors_AndSafehouseOutpost()
        {
            var db = TestConfig.Load();
            foreach (var id in new[] {
                "enc_sector01_rust", "enc_sector02_spore", "enc_sector03_subway",
                "enc_sector04_foundry", "enc_sector05_blacksun", "enc_safehouse_outpost" })
                Assert.That(db.HasEncounter(id), Is.True, id);

            var outpost = db.Encounter("enc_safehouse_outpost");
            Assert.That(outpost.isSafehouseOutpost, Is.True);
            Assert.That(outpost.clearCondition, Is.EqualTo(EncounterClearCondition.SurviveDuration));
            Assert.That(outpost.clearDuration, Is.GreaterThan(0f));
        }

        [Test]
        public void MonsterAttackCadence_IsBrisk()
        {
            // 用户反馈怪物出手太慢、不自然：一轮（前摇+出手+收招+冷却）杂兵 ≤2.5s、精英 ≤4.5s、首领 ≤5.5s
            var db = TestConfig.Load();
            foreach (var m in db.Raw.monsters)
            {
                if (m.combat == null) continue;
                var c = m.combat;
                float cycle = c.telegraphSeconds + c.attackSeconds + c.recoverSeconds + c.attackCooldown;
                float max = m.rank == MonsterRank.Boss ? 5.5f : m.rank == MonsterRank.Elite ? 4.5f : 2.5f;
                Assert.That(cycle, Is.LessThanOrEqualTo(max), $"{m.id}: 出手一轮 {cycle:0.00}s 太慢");
            }
        }

        [Test]
        public void EveryWave_HasEveryNonBossMonster_AndElites_BossOnlyInBossWave()
        {
            // 用户要求：每场都有几只精英；同一遭遇里出现的每种怪（王除外）每一波都要有；王只在王波
            var db = TestConfig.Load();
            foreach (var enc in db.Raw.encounters)
            {
                var kinds = new HashSet<string>();
                foreach (var w in enc.waves)
                    foreach (var m in w.monsters)
                        if (db.Monster(m.monsterId).rank != MonsterRank.Boss) kinds.Add(m.monsterId);
                int elites = 0;
                foreach (var w in enc.waves)
                {
                    var here = new HashSet<string>();
                    foreach (var m in w.monsters)
                    {
                        var rank = db.Monster(m.monsterId).rank;
                        if (rank == MonsterRank.Boss) Assert.That(w.isBoss, Is.True, $"{enc.encounterId}/{w.waveId}: 王只能在王波");
                        else here.Add(m.monsterId);
                        if (rank == MonsterRank.Elite) elites += m.count;
                    }
                    foreach (var k in kinds) Assert.That(here.Contains(k), Is.True, $"{enc.encounterId}/{w.waveId} 缺少 {k}");
                }
                Assert.That(elites, Is.GreaterThanOrEqualTo(2), $"{enc.encounterId}: 每场至少要有几只精英");
            }
        }

        [Test]
        public void BossWaves_ReferenceExistingBossMonsters_AndOrganDrops()
        {
            var db = TestConfig.Load();
            var rust = db.Encounter("enc_sector01_rust");
            var bossWave = rust.waves[rust.waves.Count - 1];
            Assert.That(bossWave.isBoss, Is.True);
            var boss = db.Monster(bossWave.monsters[0].monsterId);
            Assert.That(boss.rank, Is.EqualTo(MonsterRank.Boss));
            // 首领掉落表保证掉一枚活性器官
            var table = db.DropTable(boss.dropTableId);
            bool hasOrgan = false;
            foreach (var e in table.guaranteed)
                if (e.kind == DropKind.Organ) { hasOrgan = true; Assert.That(db.HasOrgan(e.itemId), Is.True, e.itemId); }
            Assert.That(hasOrgan, Is.True, "首领掉落表应含 Organ");
        }

        [Test]
        public void Validate_RejectsUnknownZone()
        {
            var db = BuildMinimal(out var enc);
            enc.zoneId = "zone_nowhere";
            AssertHasError(db, "zoneId 不在已知生态区");
        }

        [Test]
        public void Validate_RejectsMissingMonsterReference()
        {
            var db = BuildMinimal(out var enc);
            enc.waves[0].monsters[0].monsterId = "ghost_that_does_not_exist";
            AssertHasError(db, "不存在的怪物");
        }

        [Test]
        public void Validate_RejectsMissingDropItemReference()
        {
            var db = BuildMinimal(out _);
            db.Raw.dropTables[0].guaranteed.Add(new DropEntryDef { kind = DropKind.Organ, itemId = "no_such_organ" });
            AssertHasError(db, "不存在的器官");
        }

        [Test]
        public void Validate_RejectsBossConditionWithoutBossWave()
        {
            var db = BuildMinimal(out var enc);
            enc.clearCondition = EncounterClearCondition.BossDefeated;
            enc.waves[0].isBoss = false;
            AssertHasError(db, "没有任何首领波");
        }

        [Test]
        public void Validate_RejectsBadChanceAndRange()
        {
            var db = BuildMinimal(out _);
            db.Raw.dropTables[0].guaranteed[0].chance = 1.5f;
            db.Raw.dropTables[0].guaranteed[0].min = 5;
            db.Raw.dropTables[0].guaranteed[0].max = 2;
            var errors = db.Validate();
            Assert.That(errors.Exists(e => e.Contains("chance 必须在 0~1")), Is.True);
            Assert.That(errors.Exists(e => e.Contains("数量区间非法")), Is.True);
        }

        // ---- helpers：构造一个最小但合法的配置，再在单测里破坏某一处 ----
        static void AssertHasError(ConfigDatabase db, string fragment)
        {
            var errors = db.Validate();
            Assert.That(errors.Exists(e => e.Contains(fragment)), Is.True,
                "期望包含『" + fragment + "』，实际:\n" + string.Join("\n", errors));
        }

        static ConfigDatabase BuildMinimal(out EncounterDef enc)
        {
            var cfg = new GameConfig();
            // 权威生态区显式声明 zoneX（不再由伙伴 homeZone 隐式回退）
            cfg.zones.Add(new ZoneDef { zoneId = "zoneX", nameZh = "X区" });
            cfg.companions.Add(new CompanionDef
            {
                id = "c0", lineage = Lineage.AbyssBeast, role = CombatRole.Tank,
                dietGroup = "d0", homeZone = "zoneX",
                defaultSkills = new List<string> { "s0", "s1" },
            });
            cfg.skills.Add(StubSkill("s0"));
            cfg.skills.Add(StubSkill("s1"));
            cfg.dietGroups.Add(new DietGroupDef { id = "d0" });
            cfg.foods.Add(new FoodDef { id = "f0" });

            cfg.dropTables.Add(new DropTableDef
            {
                id = "t0",
                guaranteed = new List<DropEntryDef> { new DropEntryDef { kind = DropKind.Material, itemId = "f0", min = 1, max = 1 } },
            });
            cfg.monsters.Add(new MonsterDef { id = "m0", rank = MonsterRank.Boss, baseHp = 100, dropTableId = "t0" });
            enc = new EncounterDef
            {
                encounterId = "e0", zoneId = "zoneX",
                clearCondition = EncounterClearCondition.AllWavesCleared,
                waves = new List<WaveDef>
                {
                    new WaveDef { waveId = "w1", trigger = WaveTrigger.Immediate, isBoss = true,
                        monsters = new List<WaveMonsterDef> { new WaveMonsterDef { monsterId = "m0", count = 1 } } }
                },
            };
            cfg.encounters.Add(enc);
            return new ConfigDatabase(cfg);
        }

        static SkillDef StubSkill(string id)
        {
            var s = new SkillDef { id = id };
            s.considerations.Add(new ConsiderationDef { name = "k", input = ContextKey.Constant });
            s.stages.Add(new SkillStageDef { stage = SkillStage.Nascent });
            s.stages.Add(new SkillStageDef { stage = SkillStage.Mature });
            s.stages.Add(new SkillStageDef { stage = SkillStage.Calamity });
            return s;
        }
    }
}
