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
        public FusionDef fusion = new FusionDef();               // 阶段B 起战斗不再使用（Fusion 退役），保留只为养成/存档兼容
        public WeaponDef weapon;                                 // 单武器聚焦（不换枪）；为空 = 不参与自动开火
        public int burstStage;                                   // 担当的 Burst 阶位：1 / 2 / 3；0 = 不担当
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

    // ===== NIKKE-like 越肩掩体射击战斗数值（阶段A 新增，数据驱动）=====

    /// <summary>掩体耐久调参：全队蹲伏进入 Cover 后，由掩体血条承伤。</summary>
    public class CoverTuningDef
    {
        public float maxDurability = 300f;   // 掩体满耐久
        public float regenPerSec = 0f;       // 脱离掩体时每秒恢复（0=不恢复；碎裂后需 Reset）
        public float occlusionTargetRatio = 0.36f; // 前景掩体顶缘在角色身上的遮挡高度（占身高，膝盖 0.28 ～ 大腿中段 0.45）
        public float coverPeekRatio = 0.0f;        // Cover 下沉后允许头顶露出的比例（0 = 完全藏到墙后）
        public float aimingAbsorbRatio = 0.5f;     // Aiming 探身时，掩体（在小队与敌群之间）替小队挡下的伤害比例；Cover 时 100%

        // 耐久分级阈值（供 CoverState 的完好/受损/濒破状态机与 HUD/遮挡表现切换）：
        // ratio > damagedRatio = 完好；(criticalRatio, damagedRatio] = 受损；(0, criticalRatio] = 濒破；0 = 碎裂。
        public float damagedRatio = 0.6f;    // 跌破此比例进入“受损”
        public float criticalRatio = 0.25f;  // 跌破此比例进入“濒破”（边缘红脉冲预警）
    }

    /// <summary>准星偏转调参：拖拽准星在安全扇形内偏转角色朝向（非横向翻转）。</summary>
    public class AimTuningDef
    {
        public float maxYawDeg = 35f;        // 水平安全扇形半角（度）
        public float maxPitchDeg = 20f;      // 垂直安全扇形半角（度）
        public float followSmooth = 12f;     // 朝目标角度的指数平滑系数（越大越跟手）
    }

    /// <summary>Burst 连携调参：Burst I/II/III → Full Burst。</summary>
    public class BurstTuningDef
    {
        public float gaugeMax = 100f;            // 起手所需爆裂能量
        public float stageWindowSeconds = 3f;    // 每段连携的衔接窗口（秒）
        public float fullBurstDuration = 10f;    // Full Burst 持续时间（秒）
        public float fullBurstDamageMul = 1.5f;  // Full Burst 期间全队增伤
        public float fullBurstAttackSpeedMul = 1.5f; // Full Burst 期间全队攻速（攻击间隔 ÷ 该值）

        // 分段技能（BurstSkillRules）：倍率均乘担当者武器基础伤害
        public float stageIDamageMul = 4f;         // I 铁证 破盾重击倍率
        public float stageIExposeSeconds = 4f;     // I 破盾后暴露弱点时长（秒）
        public float stageIIDamageMul = 2.5f;      // II 泣环 紫电环刃群控爆裂：范围内每个敌人的倍率
        public float stageIIRadius = 3.5f;         // II 爆裂半径（米）
        public float stageIIIShotDamageMul = 1.2f; // III 烬 全速爆发：每发倍率
        public int stageIIIShots = 8;              // III 连射发数
        public float stageIIIShotInterval = 0.06f; // III 连射间隔（秒）
    }

    /// <summary>单档后坐力/弹簧阻尼参数，供 Runtime 每部位每轴复用。</summary>
    public class RecoilStageDef
    {
        public float kickAmplitude = 0.04f;  // 单次挫动冲量
        public float stiffness = 120f;       // 弹簧刚度（回正速度）
        public float delay = 0f;             // 触发延迟（秒）
        public float damping = 14f;          // 阻尼（抑制回弹振荡）
    }

    /// <summary>后坐力两档：连射（轻快）与重击/冲击（大而缓）。</summary>
    public class RecoilTuningDef
    {
        public RecoilStageDef burstFire = new RecoilStageDef();
        public RecoilStageDef heavy = new RecoilStageDef { kickAmplitude = 0.14f, stiffness = 60f, delay = 0.03f, damping = 9f };
    }

    /// <summary>主角自动点射与 Burst 充能（阶段B 从 PlayerActor 写死的序列化字段迁入）。</summary>
    public class FireTuningDef
    {
        public float shotDamage = 18f;         // 单发基础伤害；实际 = shotDamage × 武器 damageMul（弱点/暴击再乘）
        public float autoAimRadius = 55f;      // 自动索敌半径（世界单位）：覆盖整条街，怪物一出现就交火
        public float falloffStart = 18f;       // 伤害距离衰减起点（米，距小队）：此距离内全额
        public float falloffEnd = 50f;         // 衰减终点：此距离及更远按 falloffMinMul
        public float falloffMinMul = 0.6f;     // 最远处伤害倍率（远处能打，但不至于在远景就被秒）
        public float burstGainOnDealt = 0.6f;  // 造成伤害 → Burst 能量的系数
        public float burstGainOnHit = 0.5f;    // 承受伤害 → Burst 能量的系数
        public float burstGainOnCompanionSkill = 4f; // 伙伴自动招式施放 → Burst 能量（原 CompanionAgent 写死）
    }

    /// <summary>武器类型：每名角色聚焦一把，不换枪。新增武器类型在此追加枚举即可。</summary>
    public enum WeaponType
    {
        AssaultRifle,  // 战损突击步枪（烬）
        ThornChakram,  // 紫电荆棘环刃（泣环）
        PowerHammer,   // 熔渣动力战锤（旧：铁证已改用熔渣火箭筒，保留枚举以兼容配置）
        SlagLauncher,  // 熔渣火箭筒（铁证）：单发重火箭，命中爆炸波及周围

        // ---- 后续扩展预留（映射到现有投送模式即可复用表现管线，无需改 Runtime 分支）----
        Sniper,        // 狙击：高倍率单发命中（Hitscan）
        Shotgun        // 霰弹：一次多发扩散命中（Hitscan，多发）
    }

    /// <summary>
    /// 武器“投送模式”——把攻击的空间表现与结算方式从具体武器身份中抽离，作为可扩展策略键。
    /// WeaponPresenter 按投送模式分派表现管线（而非按角色/武器身份写死分支），
    /// 新增武器类型只需在 <see cref="SOA.Core.Combat.WeaponArchetypes"/> 里指定其投送模式。
    /// </summary>
    public enum WeaponDelivery
    {
        Auto,                // 按 WeaponType 推断（见 WeaponArchetypes.DeliveryOf）
        Hitscan,             // 瞬时命中：枪口→目标直线命中（步枪/狙击/霰弹）
        GroundShockwave,     // 贴地冲击波：沿地面推进到目标后结算（战锤重击）
        ReturningProjectile, // 回旋投射物：独立飞行命中后回收（环刃）
        ExplosiveProjectile  // 爆炸投射物：火箭飞向目标，命中爆炸，溅射伤害周围（火箭筒）
    }

    /// <summary>后坐力档位，对应 combat.recoil 的 burstFire / heavy。Full Burst 期间一律走 Heavy。</summary>
    public enum RecoilTier
    {
        BurstFire,
        Heavy
    }

    /// <summary>单武器手感与数值（companions.json 的 weapon、rules.json 的 combat.hero.weapon）。</summary>
    public class WeaponDef
    {
        public WeaponType type = WeaponType.AssaultRifle;
        public string nameZh;
        public float attackInterval = 0.5f;   // 自动攻击间隔（秒）
        public float damageMul = 1f;          // 相对 combat.fire.shotDamage 的单发倍率
        public float burstDamageMul = 0f;     // Burst 段伤害基准倍率；0 = 沿用 damageMul（高射速武器单发伤害低，Burst 需单独基准）
        public RecoilTier recoilTier = RecoilTier.BurstFire;
        public WeaponDelivery delivery = WeaponDelivery.Auto; // 投送模式覆写；Auto = 按 type 推断（见 WeaponArchetypes）
        public int pellets = 1;               // 单次攻击的命中发数（霰弹>1；其余 1）
        public float splashRadius = 0f;       // 爆炸溅射半径（米）；0 = 无溅射。直接命中的目标吃满额，其余按 SplashRules 衰减
        public float splashDamageRatio = 0.5f; // 溅射中心处相对单发伤害的比例（0~1），边缘衰减到一半
    }

    /// <summary>主角【烬】的战斗配置（主角不在 companions.json 里）。</summary>
    public class HeroCombatDef
    {
        public string nameZh = "烬";
        public WeaponDef weapon = new WeaponDef { type = WeaponType.AssaultRifle, nameZh = "战损突击步枪" };
        public int burstStage = 3;            // 终结主 C：Burst III 后直接进入 Full Burst
    }

    /// <summary>战斗手感总调参，JSON 中的 "combat" 段。缺省也有安全默认值。</summary>
    public class CombatTuningDef
    {
        public FireTuningDef fire = new FireTuningDef();
        public HeroCombatDef hero = new HeroCombatDef();
        public CoverTuningDef cover = new CoverTuningDef();
        public AimTuningDef aim = new AimTuningDef();
        public BurstTuningDef burst = new BurstTuningDef();
        public RecoilTuningDef recoil = new RecoilTuningDef();
    }

    /// <summary>所有配置表聚合；JSON 加载后交给 ConfigDatabase 建索引和校验。</summary>
    public class GameConfig
    {
        public RosterRulesDef roster = new RosterRulesDef();
        public BondingRulesDef bonding = new BondingRulesDef();
        public SettlementRulesDef settlement = new SettlementRulesDef();
        public CorruptionRulesDef corruption = new CorruptionRulesDef();
        public CombatTuningDef combat = new CombatTuningDef();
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
