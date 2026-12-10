// 关卡波次 / 遭遇 / 掉落表的数据定义层（纯 C#，不依赖 UnityEngine）。
// 由 StreamingAssets/Config/encounters.json 反序列化填充；新增怪物/波次/掉落只改 JSON。
// 约定：public field + camelCase，枚举在 JSON 中以字符串书写（与其余配置表一致）。
using System.Collections.Generic;

namespace SOA.Core.Data
{
    /// <summary>怪物等级标记：普通 / 精英 / 首领。</summary>
    public enum MonsterRank { Normal, Elite, Boss }

    /// <summary>掉落物类别：魂质货币 / 变异提取物·食谱材料 / 活性器官 / 食物。</summary>
    public enum DropKind { SoulEssence, Material, Organ, Food }

    /// <summary>波次生成触发方式。</summary>
    public enum WaveTrigger
    {
        Immediate,          // 遭遇一开始立即生成
        OnPreviousCleared,  // 上一波清空后生成
        AfterDelay          // 上一波就绪后延迟 spawnDelay 秒生成
    }

    /// <summary>
    /// 同波多怪的编队站位（纵深平面上的横向×纵深分布形态）。由 <see cref="SOA.Core.Combat.WaveFormationResolver"/>
    /// 解析为归一化槽位，Runtime 再映射到世界刷怪区。Boss 永远居中单列，不受此影响。
    /// </summary>
    public enum WaveFormationKind
    {
        Scatter,  // 散列：横向均布 + 纵深三段错落（默认，接近原随机铺开手感）
        Arc,      // 弧形：对称半包围，正中靠后、两翼靠前
        Line,     // 横列：同一纵深一字排开
        Column,   // 纵列：同一横向分纵深推进（逼近感）
        Flank     // 两翼：左右两簇包抄，中路留空
    }

    /// <summary>遭遇通关 / 推进条件。</summary>
    public enum EncounterClearCondition
    {
        AllWavesCleared, // 清空所有波次
        BossDefeated,    // 击杀首领波即通关（可不打完残余杂兵）
        SurviveDuration  // 存活到 clearDuration 秒
    }

    /// <summary>单条掉落项。</summary>
    public class DropEntryDef
    {
        public DropKind kind = DropKind.Material;
        public string itemId;        // Food→food.id，Organ→organ.id，Material→food.id（可食材料），SoulEssence→忽略
        public int min = 1;          // 数量下限（含）
        public int max = 1;          // 数量上限（含）
        public float chance = 1f;    // guaranteed 列表：独立命中概率 0~1
        public float weight = 1f;    // weighted 池：相对权重（>0）
    }

    /// <summary>
    /// 掉落表：<see cref="guaranteed"/> 每条按 chance 独立判定；
    /// <see cref="weighted"/> 池按权重抽 <see cref="weightedRolls"/> 次（有放回）。
    /// </summary>
    public class DropTableDef
    {
        public string id;
        public List<DropEntryDef> guaranteed = new List<DropEntryDef>();
        public int weightedRolls;
        public List<DropEntryDef> weighted = new List<DropEntryDef>();
    }

    /// <summary>
    /// 怪物交火风格（决定纵深逼近后的起手形态；具体数值仍由 <see cref="MonsterCombatDef"/> 配置）。
    /// </summary>
    public enum MonsterAttackStyle
    {
        Melee,    // 近身挥击（抵达掩体线再打）
        Lunge,    // 突进扑击（四足爬行者：推进到阈值即扑上来，一次性）
        Spit,     // 远程吐射（骨翼飞行怪：悬停后周期喷吐腐液火团，循环）
        Smash,    // 冲撞砸击（骨甲重装：推进到中前排蓄力重砸掩体）
        BossNova  // 全屏大招 / 冲击波循环（Boss 暴吞者：远景循环施压）
    }

    /// <summary>
    /// 怪物交火参数（MonsterDef.combat，整段可选）：纯数值，驱动 Core 的
    /// <see cref="SOA.Core.Combat.MonsterCombatPlanner"/> 状态机。未配置时按默认近战生效。
    /// </summary>
    public class MonsterCombatDef
    {
        public MonsterAttackStyle style = MonsterAttackStyle.Melee;
        public float attackDepth = 1f;        // 推进纵深达到此比例(0~1)即可起手，无需贴到掩体；1=必须抵达掩体线
        public float telegraphSeconds = 0.6f; // 前摇预警时长（出手前的蓄力警示）
        public float attackSeconds = 0.2f;    // 出手结算窗口（命中判定发生在进入此阶段的瞬间）
        public float recoverSeconds = 0.5f;   // 收招恢复（恢复后才回到推进/常态）
        public float attackCooldown = 2.5f;   // 两次起手之间的最小冷却
        public float coverDamage = 10f;       // 一次命中对掩体/玩家造成的伤害
        public bool repeat = true;            // true=停在原地循环攻击(吐射/重砸/Boss循环)；false=一次性(扑击后结束)
        public float poiseMax = 0f;           // 霸体韧性上限；0=无霸体，起手期间任意受击即被打断
        public bool superArmorInTelegraph = false; // 起手/前摇期间完全免打断（精英/Boss 抗单发锁控）
        public float[] fxTint;                // 可选：攻击特效 / 弹道颜色 RGB(0~1)，如骨翼的酸液黄绿；空 = 按攻击风格的默认熔火橙
    }

    /// <summary>怪物定义（含首领），由遭遇波次按 id 引用。</summary>
    public class MonsterDef
    {
        public string id;
        public string nameZh;
        public string nameEn;
        public MonsterRank rank = MonsterRank.Normal;
        public string homeZone;          // 归属生态区（信息/校验用）
        public float baseHp = 50f;
        public float baseAttack = 5f;
        public string dropTableId;       // 击杀掉落表；空 = 无掉落
        public MonsterCombatDef combat;  // 交火风格与纵深起手参数；空 = 抵达掩体的默认近战
    }

    /// <summary>一波里某种怪物的数量。</summary>
    public class WaveMonsterDef
    {
        public string monsterId;
        public int count = 1;
    }

    /// <summary>一波敌人。</summary>
    public class WaveDef
    {
        public string waveId;
        public WaveTrigger trigger = WaveTrigger.OnPreviousCleared;
        public float spawnDelay;   // AfterDelay 用（秒）
        public bool isElite;       // 精英波标记
        public bool isBoss;        // 首领波标记（BossDefeated 条件据此判定）
        public List<WaveMonsterDef> monsters = new List<WaveMonsterDef>();

        // ---- 编队站位与入场节奏（点 3：多怪同屏编队，可配置站位/纵深分布与轻微入场间隔）----
        public WaveFormationKind formation = WaveFormationKind.Scatter; // 本波编队形态
        public float spawnStagger;  // 同波内每只的入场间隔（秒）；0 = 全部同时出现（无排队感）
        public float depthBias = 0.5f; // 整体纵深基准 0~1（0=贴近玩家，1=最远景），编队在此基准附近展开
    }

    /// <summary>一场遭遇：归属生态区 + 若干波次 + 通关条件 + 可选的整体完成奖励。</summary>
    public class EncounterDef
    {
        public string encounterId;
        public string zoneId;
        public string nameZh;
        public bool isSafehouseOutpost;  // 安全屋前哨遭遇（胜利衔接营地扩建）
        public EncounterClearCondition clearCondition = EncounterClearCondition.AllWavesCleared;
        public float clearDuration;      // SurviveDuration 用（秒）
        public List<WaveDef> waves = new List<WaveDef>();
        public string completionDropTableId; // 遭遇完成额外奖励掉落表（叠加在各波掉落之上），可空
    }

    /// <summary>
    /// 权威生态区定义（落在 rules.json 的 zones 段，覆盖五大分区）。
    /// 伙伴/怪物/遭遇的 zoneId 一律以此为准校验，不再由伙伴 homeZone 反推。
    /// </summary>
    public class ZoneDef
    {
        public string zoneId;
        public string nameZh;
        public string nameEn;
        public int recommendedCorruption;   // 推荐进入时的左臂侵蚀阶（难度提示 / 腐蚀修正基准）
        public string unlockByEncounterId;   // 通关该主前置遭遇后解锁；空 = 开局即解锁

        // 额外解锁门槛（在 unlockByEncounterId 之外叠加，全部满足才解锁）：
        public List<string> requiredClearedEncounters = new List<string>(); // 需全部通关的多前置遭遇；空 = 无额外前置
        public int minCorruptionLevel;        // 需达到的最低左臂侵蚀阶；≤0 = 无腐蚀门槛
    }

    /// <summary>
    /// 区域腐蚀难度修正规则（data-driven，落在 rules.json 的 corruption 段，整段可选）。
    /// 依据 gap = zone.recommendedCorruption − player.corruptionLevel：
    ///   gap&gt;0（玩家侵蚀阶低于区域推荐 → 越级高危）：受伤与奖励同时上调（高风险高回报）；
    ///   gap&lt;0（玩家侵蚀阶高于区域推荐 → 碾压）：受伤下调（腐蚀压制减伤），奖励不加成。
    /// 所有系数带默认值，未配置 corruption 段时按默认生效。
    /// </summary>
    public class CorruptionRulesDef
    {
        public float riskPerStep = 0.15f;    // gap 每 +1 阶，受到伤害系数增量
        public float rewardPerStep = 0.2f;   // gap 每 +1 阶，结算奖励系数增量
        public float reliefPerStep = 0.05f;  // gap 每 −1 阶（碾压），受到伤害系数减量
        public float maxRiskMul = 3f;        // 受伤系数上限
        public float minRiskMul = 0.5f;      // 受伤系数下限（碾压也不至于无敌）
        public float maxRewardMul = 3f;      // 奖励系数上限
    }

    /// <summary>战斗结算数值规则（data-driven，落在 rules.json 的 settlement 段）。</summary>
    public class SettlementRulesDef
    {
        // 不同战斗结果的奖励保留比例
        public float victoryRetain = 1f;
        public float retreatRetain = 0.5f;
        public float wipeRetain = 0f;         // 团灭丢失全部掉落（跑尸捡回另算，见 rolledRewards）

        // 理智（Sanity）变化
        public float victorySanityDelta = 2f;
        public float retreatSanityDelta = -5f;
        public float wipeSanityDelta = -15f;

        // 团灭在安全屋篝火重塑肉身：左臂异变加深 + 理智上限暂时削减
        public int wipeCorruptionDelta = 1;
        public float wipeSanityMaxPenalty = 10f;

        // 安全屋前哨遭遇胜利时自动解锁一个驻守岗（营地扩建衔接）
        public bool safehouseUnlockOnVictory = true;
    }
}
