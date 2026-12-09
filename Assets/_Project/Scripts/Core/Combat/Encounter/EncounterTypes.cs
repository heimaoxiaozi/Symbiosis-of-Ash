using System.Collections.Generic;
using SOA.Core.Data;

namespace SOA.Core.Combat
{
    /// <summary>遭遇运行时状态。</summary>
    public enum EncounterState { NotStarted, AwaitingWave, WaveActive, Completed, Failed }

    /// <summary>战斗结果：胜利 / 撤退 / 团灭失败。</summary>
    public enum EncounterOutcome { Victory, Retreat, Wipe }

    /// <summary>一堆同类掉落物（魂质以外的材料/器官/食物）。</summary>
    public class DropStack
    {
        public DropKind kind;
        public string itemId;
        public int amount;

        public DropStack(DropKind kind, string itemId, int amount)
        {
            this.kind = kind;
            this.itemId = itemId;
            this.amount = amount;
        }
    }

    /// <summary>一次结算的奖励包：魂质 + 若干物品堆。</summary>
    public class RewardBundle
    {
        public int soulEssence;
        public readonly List<DropStack> items = new List<DropStack>();

        /// <summary>累加一条掉落；魂质并入 soulEssence，其余按 (kind,itemId) 合并堆叠。</summary>
        public void Add(DropKind kind, string itemId, int amount)
        {
            if (amount <= 0) return;
            if (kind == DropKind.SoulEssence) { soulEssence += amount; return; }
            foreach (var s in items)
                if (s.kind == kind && s.itemId == itemId) { s.amount += amount; return; }
            items.Add(new DropStack(kind, itemId, amount));
        }

        public void Merge(RewardBundle other)
        {
            if (other == null) return;
            soulEssence += other.soulEssence;
            foreach (var s in other.items) Add(s.kind, s.itemId, s.amount);
        }

        /// <summary>按比例折算（向下取整）返回新包；比例 ≤0 返回空包，≥1 原样复制。</summary>
        public RewardBundle Scale(float ratio)
        {
            var r = new RewardBundle();
            if (ratio <= 0f) return r;
            r.soulEssence = (int)System.Math.Floor(soulEssence * ratio);
            foreach (var s in items)
            {
                int amt = (int)System.Math.Floor(s.amount * ratio);
                if (amt > 0) r.items.Add(new DropStack(s.kind, s.itemId, amt));
            }
            return r;
        }

        public int CountOf(DropKind kind, string itemId)
        {
            foreach (var s in items) if (s.kind == kind && s.itemId == itemId) return s.amount;
            return 0;
        }
    }

    /// <summary>一次战斗结算的完整结果。</summary>
    public class BattleSettlementResult
    {
        public EncounterOutcome outcome;
        public RewardBundle rolledRewards;   // 掉落判定出的全部奖励（团灭时即掉落行囊，供“跑尸捡回”）
        public RewardBundle grantedRewards;  // 按结果保留比例实际入账的奖励
        public float sanityDelta;
        public int corruptionDelta;
        public float sanityMaxPenaltyDelta;
        public bool safehouseAdvanced;       // 本次是否解锁了一个驻守岗
    }
}
