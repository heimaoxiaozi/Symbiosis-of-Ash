using System.Collections.Generic;

namespace SOA.Core.Save
{
    /// <summary>一条招式熟练度的存档快照。</summary>
    public class SkillProgressSave
    {
        public string skillId;
        public int stage;   // 0=Nascent 1=Mature 2=Calamity
        public int uses;
    }

    /// <summary>一只伙伴的存档快照（阶位 / 招式 / visualParts 等）。</summary>
    public class CompanionSave
    {
        public string instanceId;
        public string defId;
        public string lineage;              // 枚举名
        public float maxHp;
        public float hp;
        public float affinity;
        public float geneStability;
        public int tier;
        public bool criticallyInjured;
        public List<string> loadout = new List<string>();
        public List<SkillProgressSave> skills = new List<SkillProgressSave>();
        public List<string> devouredOrgans = new List<string>();
        public List<string> visualParts = new List<string>();
    }

    /// <summary>驻守岗位快照：下标对齐真实槽位，companion 为 null 表示空岗。</summary>
    public class BaseSlotSave
    {
        public int index;
        public CompanionSave companion;
    }

    /// <summary>收容编制快照（随行 + 驻守，2+3 槽位结构）。</summary>
    public class RosterSave
    {
        public int unlockedBaseSlots;
        public List<CompanionSave> active = new List<CompanionSave>();
        public List<BaseSlotSave> baseSlots = new List<BaseSlotSave>();
    }

    /// <summary>主角生命 / 理智上限 / 左臂侵蚀的存档快照。</summary>
    public class VitalsSave
    {
        public float maxHp;
        public float hp;
        public float baseSanityMax;
        public float sanityMaxPenalty;
        public float sanity;
        public int corruptionLevel;
    }

    /// <summary>世界进度快照。</summary>
    public class WorldSave
    {
        public string currentZone;
        public List<string> unlockedZones = new List<string>();
        public int prologuePhase;
        public double playSeconds;
        public Dictionary<string, int> flags = new Dictionary<string, int>();
        public List<string> clearedEncounters = new List<string>();
        public List<string> defeatedBosses = new List<string>();
        public List<string> unlockedSafehouses = new List<string>();
    }

    /// <summary>主角资源库存快照（魂质 / 材料 / 未吞噬器官背包）。</summary>
    public class InventorySave
    {
        public int soulEssences;
        public Dictionary<string, int> materials = new Dictionary<string, int>();
        public Dictionary<string, int> organs = new Dictionary<string, int>();
    }

    /// <summary>待跑尸找回的掉落行囊快照。</summary>
    public class CorpseBagSave
    {
        public bool pending;
        public string encounterId;
        public int soulEssences;
        public Dictionary<string, int> materials = new Dictionary<string, int>();
        public Dictionary<string, int> organs = new Dictionary<string, int>();
    }

    /// <summary>一份完整存档。</summary>
    public class SaveGame
    {
        public int version;
        public long savedAtUnix;
        public int instanceSeq;
        public RosterSave roster = new RosterSave();
        public VitalsSave player = new VitalsSave();
        public WorldSave world = new WorldSave();
        public InventorySave inventory = new InventorySave();
        public CorpseBagSave pendingCorpseBag = new CorpseBagSave();
    }
}
