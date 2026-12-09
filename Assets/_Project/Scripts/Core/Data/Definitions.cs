// 数据定义层（纯 C#，不依赖 UnityEngine）。
// 所有字段由 StreamingAssets/Config/*.json 反序列化填充，新增怪物/招式/食物只改 JSON。
// 约定：字段用 public field + camelCase，枚举在 JSON 中以字符串书写。
using System.Collections.Generic;

namespace SOA.Core.Data
{
    public enum CombatRole { Tank, Controller, Assassin, Support }

    /// <summary>异类谱系：决定食谱、器官兼容性与放归生态区。</summary>
    public enum Lineage { AbyssBeast, FallenAngel, Underworld, FleshDemon, MechaGraft }

    /// <summary>招式类别，用于 AI 调试面板和自动连携分组。</summary>
    public enum SkillCategory { Engage, Control, Protect, Execute, Sustain }

    /// <summary>招式三段质变：初生 → 成熟 → 灾厄。</summary>
    public enum SkillStage { Nascent = 0, Mature = 1, Calamity = 2 }

    /// <summary>Utility AI 可读取的战场输入，全部归一化或原始值后由 Consideration 的 min/max 归一化。</summary>
    public enum ContextKey
    {
        DistanceToTarget,       // 米
        EnemiesNearSelf,        // 自身半径内敌人数
        EnemiesNearOwner,       // 主角半径内敌人数
        OwnerHpRatio,           // 0~1
        SelfHpRatio,            // 0~1
        TargetHpRatio,          // 0~1
        TargetIsElite,          // 0/1（精英或领主）
        TargetWeakPointExposed, // 0/1
        OwnerUnderAttack,       // 0/1
        CommandFocus,           // 0/1 上划“狂暴集火”哨音生效中
        CommandRecall,          // 0/1 下划“撤回护主”哨音生效中
        PartnerSkillJustUsed,   // 0/1 另一只伙伴刚放完招（连携窗口）
        Constant                // 恒为 1，用于基础分
    }

    public enum CurveType { Linear, Quadratic, Logistic, Step }

    public enum WhistleCommand { None, Focus, Recall }

    public class CurveDef
    {
        public CurveType type = CurveType.Linear;
        public float m = 1f;   // 斜率 / 指数 / 陡度
        public float k = 1f;   // Quadratic 指数、Logistic 中点偏移
        public float b = 0f;   // 纵向偏移
        public bool invert;    // 结果取 1-x
        public float threshold = 0.5f; // Step 用
    }

    public class ConsiderationDef
    {
        public string name;
        public ContextKey input;
        public float min = 0f;
        public float max = 1f;
        public CurveDef curve = new CurveDef();
    }

    public class SkillStageDef
    {
        public SkillStage stage;
        public float power = 1f;       // 伤害/效果倍率
        public float cooldown = 5f;    // 秒
        public int usesToEvolve;       // 使用多少次后进入下一段（灾厄段忽略）
        public string extraEffect;     // 质变后新增效果的标识，由 Runtime 解释
    }

    public class SkillDef
    {
        public string id;
        public string nameZh;
        public string nameEn;
        public SkillCategory category;
        public float range = 2f;
        public float aoeRadius;                // >0 表示范围招式，以目标为中心
        public float weight = 1f;              // 招式整体偏好权重
        public bool exposesWeakPoint;          // 命中后暴露红色弱点准星
        public float weakPointDuration = 3f;
        public bool comboStarter;              // 放出后给同行伙伴开启连携窗口
        public List<ConsiderationDef> considerations = new List<ConsiderationDef>();
        public List<SkillStageDef> stages = new List<SkillStageDef>();
    }

    public class FusionDef
    {
        public string armorNameZh;
        public string overloadNameZh;
        public float gaugeMax = 100f;
        public float armorDuration = 12f;
        public float armorDamageReduction = 0.5f;
        public float armorDamageMul = 1.5f;
        public float overloadDamageMul = 3f;
        public float overloadHpDrainPerSec = 0.04f;   // 每秒扣主角最大生命的比例
        public float overloadLifesteal = 0.25f;       // 造成伤害转化为生命的比例
        public float overloadTriggerOwnerHp = 0.2f;   // 主角血量低于此比例时可直接进入极限超载
        public float disengageCooldown = 20f;         // 解体后冷却
    }

    public class CompanionDef
    {
        public string id;
        public string nameZh;
        public string nameEn;
        public Lineage lineage;
        public CombatRole role;
        public string dietGroup;
        public string homeZone;              // 放归目标生态区
        public float baseHp = 100f;
        public float baseAttack = 10f;
        public float moveSpeed = 4f;
        public List<string> defaultSkills = new List<string>(); // 2~4 个
        public FusionDef fusion = new FusionDef();
    }

    public class FoodDef
    {
        public string id;
        public string nameZh;
        public List<string> tags = new List<string>();
        public float nutrition = 10f;
    }

    public class DietGroupDef
    {
        public string id;
        public List<string> preferredTags = new List<string>();
        public List<string> acceptedTags = new List<string>();
        public List<string> forbiddenTags = new List<string>();
        public float preferredAffinity = 8f;
        public float acceptedAffinity = 3f;
        public float forbiddenAffinityPenalty = -12f;
        public float forbiddenStabilityPenalty = -10f;
    }

    public class OrganDef
    {
        public string id;
        public string nameZh;
        public string sourceBossId;
        public string grantsSkillId;
        public List<Lineage> compatibleLineages = new List<Lineage>(); // 空 = 全兼容
        public float stabilityCost = 15f;
        public int requiredTier = 1;
        public string visualPartId;           // 吞噬后替换的立绘部件
    }

    public class RosterRulesDef
    {
        public int activeSlots = 2;
        public int baseSlotsMax = 3;
        public int baseSlotsUnlockedAtStart = 1;
        public List<string> baseSlotRoles = new List<string> { "perimeter", "secretion", "infirmary" };
        public float legacyInheritRatio = 0.3f;   // 放归后传承核心继承的熟练度比例
        public int maxLoadoutSlots = 4;
    }

    public class BondingRulesDef
    {
        public float resonanceRequired = 100f;
        public float rescueGain = 45f;
        public float feedGainPreferred = 25f;
        public float feedGainAccepted = 10f;
        public float duelGain = 60f;
    }

    /// <summary>所有配置表聚合；JSON 加载后交给 ConfigDatabase 建索引和校验。</summary>
    public class GameConfig
    {
        public RosterRulesDef roster = new RosterRulesDef();
        public BondingRulesDef bonding = new BondingRulesDef();
        public SettlementRulesDef settlement = new SettlementRulesDef();
        public CorruptionRulesDef corruption = new CorruptionRulesDef();
        public List<ZoneDef> zones = new List<ZoneDef>();
        public List<CompanionDef> companions = new List<CompanionDef>();
        public List<SkillDef> skills = new List<SkillDef>();
        public List<FoodDef> foods = new List<FoodDef>();
        public List<DietGroupDef> dietGroups = new List<DietGroupDef>();
        public List<OrganDef> organs = new List<OrganDef>();
        public List<MonsterDef> monsters = new List<MonsterDef>();
        public List<DropTableDef> dropTables = new List<DropTableDef>();
        public List<EncounterDef> encounters = new List<EncounterDef>();
        public List<ArtEntryDef> art = new List<ArtEntryDef>();
    }
}
