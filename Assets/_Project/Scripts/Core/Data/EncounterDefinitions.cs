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
        public int recommendedCorruption;   // 推荐进入时的左臂侵蚀阶（难度提示）
        public string unlockByEncounterId;   // 通关该前置遭遇后解锁；空 = 开局即解锁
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
