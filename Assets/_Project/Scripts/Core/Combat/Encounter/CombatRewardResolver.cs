using System;
using SOA.Core.Data;

namespace SOA.Core.Combat
{
    /// <summary>
    /// 掉落结算计算器（纯 C#，确定性）。所有随机走注入的 <see cref="IRandom"/>，
    /// 固定种子即可复现，便于单测。规则分两段：
    ///   1. <see cref="Roll"/> / <see cref="RollEncounter"/>：按掉落表判定出“应得奖励” RewardBundle；
    ///   2. <see cref="Settle"/>：按战斗结果（胜/撤/灭）折算保留比例，并结算理智、腐蚀度、安全屋衔接。
    /// 不依赖 UnityEngine；主角/编制/世界进度的实际写入通过 <see cref="GameSession"/> 完成。
    /// </summary>
    public class CombatRewardResolver
    {
        readonly ConfigDatabase _db;

        public CombatRewardResolver(ConfigDatabase db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        /// <summary>按掉落表 id 判定一次奖励。表不存在抛 ConfigException。</summary>
        public RewardBundle Roll(string dropTableId, IRandom rng)
        {
            var bundle = new RewardBundle();
            if (string.IsNullOrEmpty(dropTableId)) return bundle;
            RollInto(_db.DropTable(dropTableId), rng, bundle);
            return bundle;
        }

        void RollInto(DropTableDef table, IRandom rng, RewardBundle bundle)
        {
            if (table == null) return;
            if (rng == null) throw new ArgumentNullException(nameof(rng));

            // 固定掉落：每条独立按 chance 判定，命中则给 [min,max] 的均匀数量。
            foreach (var e in table.guaranteed)
                if (e.chance >= 1f || rng.Value() < e.chance)
                    bundle.Add(e.kind, e.itemId, AmountOf(e, rng));

            // 权重掉落：从权重池抽 weightedRolls 次（有放回）。
            if (table.weightedRolls > 0 && table.weighted.Count > 0)
            {
                float total = 0f;
                foreach (var e in table.weighted) total += Math.Max(0f, e.weight);
                if (total > 0f)
                    for (int i = 0; i < table.weightedRolls; i++)
                    {
                        var picked = PickWeighted(table, total, rng);
                        if (picked != null) bundle.Add(picked.kind, picked.itemId, AmountOf(picked, rng));
                    }
            }
        }

        static DropEntryDef PickWeighted(DropTableDef table, float total, IRandom rng)
        {
            float r = rng.Value() * total;
            DropEntryDef last = null;
            foreach (var e in table.weighted)
            {
                float w = Math.Max(0f, e.weight);
                if (w <= 0f) continue;
                last = e;
                r -= w;
                if (r < 0f) return e;
            }
            return last; // 浮点兜底：落到末尾
        }

        static int AmountOf(DropEntryDef e, IRandom rng)
        {
            if (e.max <= e.min) return e.min;
            // [min,max] 闭区间均匀整数
            return e.min + (int)(rng.Value() * (e.max - e.min + 1));
        }

        /// <summary>遭遇整体奖励：各波每种怪物按数量累加其掉落表，再叠加遭遇完成奖励表。</summary>
        public RewardBundle RollEncounter(EncounterDef enc, IRandom rng)
        {
            var bundle = new RewardBundle();
            if (enc == null) return bundle;
            foreach (var w in enc.waves)
                foreach (var wm in w.monsters)
                {
                    var mon = _db.Monster(wm.monsterId);
                    if (string.IsNullOrEmpty(mon.dropTableId)) continue;
                    var table = _db.DropTable(mon.dropTableId);
                    for (int i = 0; i < Math.Max(0, wm.count); i++) RollInto(table, rng, bundle);
                }
            if (!string.IsNullOrEmpty(enc.completionDropTableId))
                RollInto(_db.DropTable(enc.completionDropTableId), rng, bundle);
            return bundle;
        }

        /// <summary>
        /// 战斗结算收口：判定奖励 → 按结果折算保留比例 → 结算理智/腐蚀度/理智上限 → 安全屋衔接。
        /// 直接写入 <paramref name="session"/> 的主角状态与编制，并广播 <see cref="BattleSettled"/>
        /// （安全屋前哨胜利时额外广播 <see cref="SafehouseReached"/>）。
        /// </summary>
        public BattleSettlementResult Settle(GameSession session, EncounterDef enc, EncounterOutcome outcome, IRandom rng)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            if (enc == null) throw new ArgumentNullException(nameof(enc));
            var s = _db.Raw.settlement ?? new SettlementRulesDef();

            var rolled = RollEncounter(enc, rng);
            float retain;
            float sanityDelta;
            int corruptionDelta = 0;
            float sanityMaxPenaltyDelta = 0f;
            switch (outcome)
            {
                case EncounterOutcome.Victory: retain = s.victoryRetain; sanityDelta = s.victorySanityDelta; break;
                case EncounterOutcome.Retreat: retain = s.retreatRetain; sanityDelta = s.retreatSanityDelta; break;
                default: // Wipe
                    retain = s.wipeRetain;
                    sanityDelta = s.wipeSanityDelta;
                    corruptionDelta = s.wipeCorruptionDelta;
                    sanityMaxPenaltyDelta = s.wipeSanityMaxPenalty;
                    break;
            }
            // 器官保留走概率判定（传入确定性 rng，固定种子可复现）。
            var granted = rolled.Scale(retain, rng);

            // 区域腐蚀难度修正：高腐蚀区（玩家越级）放大魂质 / 材料收益（器官不受影响，保留概率已单独判定）。
            // 对位或碾压时 rewardMul=1，不改变既有数值。团灭不入账，无需放大。
            float rewardMul = session.ZoneDifficulty(enc.zoneId).rewardMul;
            if (outcome != EncounterOutcome.Wipe && rewardMul > 1f)
            {
                granted.soulEssence = (int)Math.Floor(granted.soulEssence * rewardMul);
                foreach (var it in granted.items)
                    if (it.kind != DropKind.Organ)
                        it.amount = (int)Math.Floor(it.amount * rewardMul);
            }

            var p = session.Player;
            if (sanityMaxPenaltyDelta != 0f) p.sanityMaxPenalty = Math.Max(0f, p.sanityMaxPenalty + sanityMaxPenaltyDelta);
            if (corruptionDelta != 0) p.corruptionLevel += corruptionDelta;
            p.sanity = Clamp(p.sanity + sanityDelta, 0f, p.SanityMax);

            // 奖励正式入账：非团灭入账 grantedRewards；团灭不入账、整包记入待跑尸行囊（可被下次团灭覆盖）。
            if (outcome == EncounterOutcome.Wipe)
                session.StashCorpseBag(enc.encounterId, rolled); // 覆盖旧行囊时内部广播 CorpseBagOverwritten
            else
                session.GrantRewards(granted);

            // 胜利推进遭遇进度：记已通关、已击杀首领，并按权威 zones 的前置解锁打开新区。
            if (outcome == EncounterOutcome.Victory)
            {
                session.World.MarkEncounterCleared(enc.encounterId);
                foreach (var w in enc.waves)
                    if (w.isBoss)
                        foreach (var wm in w.monsters)
                            session.World.MarkBossDefeated(wm.monsterId);
                foreach (var zid in _db.ZonesUnlockedBy(session.World.clearedEncounters, session.Player.corruptionLevel))
                    session.World.UnlockZone(zid);
            }

            bool safehouseAdvanced = false;
            if (enc.isSafehouseOutpost && outcome == EncounterOutcome.Victory && s.safehouseUnlockOnVictory)
            {
                safehouseAdvanced = session.Roster.UnlockBaseSlot();
                session.World.UnlockSafehouse(enc.encounterId);
                session.Bus.Publish(new SafehouseReached
                {
                    encounterId = enc.encounterId,
                    zoneId = enc.zoneId,
                    unlockedBaseSlots = session.Roster.UnlockedBaseSlots,
                });
            }

            var result = new BattleSettlementResult
            {
                outcome = outcome,
                rolledRewards = rolled,
                grantedRewards = granted,
                sanityDelta = sanityDelta,
                corruptionDelta = corruptionDelta,
                sanityMaxPenaltyDelta = sanityMaxPenaltyDelta,
                safehouseAdvanced = safehouseAdvanced,
            };

            session.Bus.Publish(new BattleSettled
            {
                encounterId = enc.encounterId,
                outcome = outcome,
                soulEssence = granted.soulEssence,
                sanityDelta = sanityDelta,
                corruptionDelta = corruptionDelta,
            });
            return result;
        }

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
    }
}
