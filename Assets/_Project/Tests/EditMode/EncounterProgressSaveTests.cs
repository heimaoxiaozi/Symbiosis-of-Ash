using NUnit.Framework;
using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Save;

namespace SOA.Tests
{
    /// <summary>遭遇进度 / 库存 / 跑尸行囊的存档往返、旧档向后兼容与脏数据隔离。</summary>
    public class EncounterProgressSaveTests
    {
        [Test]
        public void RoundTrip_PreservesProgressInventoryAndCorpseBag()
        {
            var db = TestConfig.Load();
            var s = new GameSession(db, 200f);
            s.SettleEncounter("enc_sector01_rust", EncounterOutcome.Victory, new SystemRandom(7)); // 入账 + 进度
            s.SettleEncounter("enc_sector02_spore", EncounterOutcome.Wipe, new SystemRandom(8));   // 跑尸行囊

            var json = SaveSystem.ToJson(s);
            var restored = new GameSession(db, 1f);
            var result = SaveSystem.LoadFromJson(json, restored, db);

            Assert.That(result.Loaded, Is.True);
            Assert.That(result.HasErrors, Is.False);
            Assert.That(restored.World.IsEncounterCleared("enc_sector01_rust"), Is.True);
            Assert.That(restored.World.IsBossDefeated("boss_rust_tyrant"), Is.True);
            Assert.That(restored.Inventory.soulEssences, Is.EqualTo(s.Inventory.soulEssences));
            Assert.That(restored.Inventory.OrganCount("rust_tyrant_furnace_heart"),
                        Is.EqualTo(s.Inventory.OrganCount("rust_tyrant_furnace_heart")));
            Assert.That(restored.PendingCorpseBag.pending, Is.True);
            Assert.That(restored.PendingCorpseBag.encounterId, Is.EqualTo("enc_sector02_spore"));
            Assert.That(restored.PendingCorpseBag.contents.soulEssence,
                        Is.EqualTo(s.PendingCorpseBag.contents.soulEssence));
        }

        [Test]
        public void ZoneUnlock_PersistsThroughSave()
        {
            var db = TestConfig.Load();
            var s = new GameSession(db, 200f);
            Assert.That(s.World.IsZoneUnlocked("zone2_spore_cathedral"), Is.False);
            s.SettleEncounter("enc_sector01_rust", EncounterOutcome.Victory, new SystemRandom(9)); // 解锁 zone2
            Assert.That(s.World.IsZoneUnlocked("zone2_spore_cathedral"), Is.True);

            var restored = new GameSession(db, 1f);
            SaveSystem.LoadFromJson(SaveSystem.ToJson(s), restored, db);
            Assert.That(restored.World.IsZoneUnlocked("zone2_spore_cathedral"), Is.True);
        }

        [Test]
        public void OldSave_WithoutNewFields_LoadsCleanly()
        {
            var db = TestConfig.Load();
            // 旧版本存档：无 inventory / pendingCorpseBag / world 新集合字段
            string legacy = "{\"version\":1,\"savedAtUnix\":0,\"instanceSeq\":1," +
                "\"roster\":{\"unlockedBaseSlots\":1,\"active\":[],\"baseSlots\":[]}," +
                "\"player\":{\"maxHp\":200,\"hp\":200,\"baseSanityMax\":100,\"sanityMaxPenalty\":0,\"sanity\":100,\"corruptionLevel\":0}," +
                "\"world\":{\"currentZone\":\"zone1_rust_overpass\",\"unlockedZones\":[\"zone1_rust_overpass\"],\"prologuePhase\":0,\"playSeconds\":0,\"flags\":{}}}";
            var s = new GameSession(db, 1f);
            var result = SaveSystem.LoadFromJson(legacy, s, db);

            Assert.That(result.Loaded, Is.True);
            Assert.That(result.HasErrors, Is.False);
            Assert.That(s.Inventory.soulEssences, Is.EqualTo(0));
            Assert.That(s.PendingCorpseBag.pending, Is.False);
            Assert.That(s.World.clearedEncounters.Count, Is.EqualTo(0));
        }

        [Test]
        public void NegativeInventory_IsError_RefusesLoad()
        {
            var db = TestConfig.Load();
            var s = new GameSession(db, 200f);
            var save = SaveSystem.Capture(s);
            save.inventory.soulEssences = -5;                                  // 负魂质：结构损坏 → Error
            save.inventory.organs["rust_tyrant_furnace_heart"] = -1;           // 负器官数量 → Error

            var vr = SaveSystem.ValidateDetailed(save, db);
            Assert.That(vr.HasErrors, Is.True);
            Assert.That(vr.Messages().Exists(m => m.Contains("魂质数量为负")), Is.True);
            Assert.That(vr.Messages().Exists(m => m.Contains("器官数量为负")), Is.True);

            var restored = new GameSession(db, 1f);
            var lr = SaveSystem.Load(save, restored, db);
            Assert.That(lr.Loaded, Is.False, "存在 Error 必须拒绝覆盖会话");
        }

        [Test]
        public void NegativeInstanceSeq_IsError()
        {
            var db = TestConfig.Load();
            var save = SaveSystem.Capture(new GameSession(db, 200f));
            save.instanceSeq = -1;
            var vr = SaveSystem.ValidateDetailed(save, db);
            Assert.That(vr.HasErrors, Is.True);
            Assert.That(vr.Messages().Exists(m => m.Contains("InstanceSeq 不能为负")), Is.True);
        }

        [Test]
        public void DirtyRefs_AreWarnings_NotErrors_AndSkippedOnRestore()
        {
            var db = TestConfig.Load();
            var s = new GameSession(db, 200f);
            var save = SaveSystem.Capture(s);
            save.world.clearedEncounters.Add("enc_ghost_sector");      // 不存在的遭遇
            save.world.defeatedBosses.Add("boss_that_never_was");       // 不存在的首领
            save.inventory.organs["organ_phantom"] = 2;                 // 不存在的器官
            save.pendingCorpseBag.pending = true;
            save.pendingCorpseBag.encounterId = "enc_sector01_rust";
            save.pendingCorpseBag.materials["food_phantom"] = 1;        // 不存在的材料

            var vr = SaveSystem.ValidateDetailed(save, db);
            Assert.That(vr.HasErrors, Is.False, "脏引用应是 Warning 而非 Error");
            Assert.That(vr.Warnings.Count, Is.GreaterThanOrEqualTo(4));

            var restored = new GameSession(db, 1f);
            var lr = SaveSystem.Load(save, restored, db);
            Assert.That(lr.Loaded, Is.True); // 无 Error → 仍恢复
            Assert.That(restored.World.IsEncounterCleared("enc_ghost_sector"), Is.False); // 脏数据被跳过
            Assert.That(restored.Inventory.OrganCount("organ_phantom"), Is.EqualTo(0));
        }
    }
}
