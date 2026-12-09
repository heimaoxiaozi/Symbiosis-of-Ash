using System.Collections.Generic;
using SOA.Core.Bonding;
using SOA.Core.Combat;
using SOA.Core.Combat.UtilityAI;
using SOA.Core.Data;
using SOA.Core.Economy;
using SOA.Core.Narrative;
using SOA.Core.Roster;
using SOA.Core.World;

namespace SOA.Core
{
    /// <summary>
    /// 一局游戏的纯逻辑根对象。Runtime 的 GameBootstrap 只持有它，
    /// 所有 MonoBehaviour 通过它访问规则，不互相直接引用。
    /// </summary>
    public class GameSession
    {
        public readonly ConfigDatabase Db;
        public readonly EventBus Bus = new EventBus();
        public readonly CompanionRoster Roster;
        public readonly PlayerVitals Player;
        // NIKKE-like 越肩掩体射击战斗层：架势 / 掩体 / 爆裂连携（共生融合已退役，由 Burst 取代）。
        public readonly CombatStanceMachine Stance;
        public readonly CoverState Cover;
        public readonly BurstController Burst;
        public readonly WeakPointTracker WeakPoints;
        public readonly DeathRules Death;
        public readonly BondingService Bonding;
        public readonly FeedingService Feeding;
        public readonly PartyCoordinator Party = new PartyCoordinator();
        public readonly PrologueController Prologue;
        public readonly WorldProgress World = new WorldProgress();
        public readonly CombatRewardResolver Rewards;
        public readonly PlayerInventory Inventory = new PlayerInventory();
        public readonly CorpseBag PendingCorpseBag = new CorpseBag();

        readonly Dictionary<string, UtilityBrain> _brains = new Dictionary<string, UtilityBrain>();
        int _nextInstance = 1;

        /// <summary>实例 id 计数器（存档恢复时写回，避免新伙伴 id 与存档冲突）。</summary>
        public int InstanceSeq { get => _nextInstance; set => _nextInstance = value; }

        public GameSession(ConfigDatabase db, float playerMaxHp = 200f)
        {
            Db = db;
            Roster = new CompanionRoster(db.Raw.roster, Bus);
            Player = new PlayerVitals(playerMaxHp);
            Stance = new CombatStanceMachine(Bus);
            Cover = new CoverState(db.Combat.cover, Bus);
            Burst = new BurstController(db.Combat.burst, Bus);
            // 每场遭遇开打时重置战斗层：起身回 Aiming、掩体修满、Burst 能量与连携清零。
            // 否则上一场碎掉的掩体 / 残留的 Full Burst 会带进下一场（撤退、团灭重开同理）。
            Bus.Subscribe<EncounterStarted>(_ => ResetCombatState());
            WeakPoints = new WeakPointTracker(Bus);
            Death = new DeathRules(Bus);
            Bonding = new BondingService(db);
            Feeding = new FeedingService(db, Bus);
            Prologue = new PrologueController(Bus);
            Rewards = new CombatRewardResolver(db);
        }

        /// <summary>开启一场遭遇（统一入口）：构建波次状态机、广播遭遇开始并装填首波。</summary>
        public WaveController StartEncounter(string encounterId)
        {
            var wc = new WaveController(Db.Encounter(encounterId), Bus);
            wc.Begin();
            return wc;
        }

        /// <summary>战斗结算收口（统一入口）：按战斗结果折算奖励、结算理智/腐蚀度并衔接安全屋。</summary>
        public BattleSettlementResult SettleEncounter(string encounterId, EncounterOutcome outcome, IRandom rng)
            => Rewards.Settle(this, Db.Encounter(encounterId), outcome, rng);

        public string NewInstanceId() => "cmp_" + (_nextInstance++).ToString("D4");

        /// <summary>剧情/调试直接入队（序章【铁颚】走这里）。</summary>
        public CompanionInstance GrantCompanion(string defId)
        {
            var c = CompanionInstance.Create(Db.Companion(defId), NewInstanceId());
            return Roster.Add(c) == AddResult.RosterFull ? null : c;
        }

        public UtilityBrain BrainFor(CompanionInstance c)
        {
            if (!_brains.TryGetValue(c.instanceId, out var b)) _brains[c.instanceId] = b = new UtilityBrain(Db, c);
            return b;
        }

        /// <summary>伙伴放招：统一入口，处理冷却、熟练度、连携、弱点暴露。</summary>
        public void ExecuteCompanionSkill(CompanionInstance c, string skillId, int targetId)
        {
            var def = Db.Skill(skillId);
            BrainFor(c).CommitSkill(skillId, Bus);
            Party.NotifySkillUsed(c.instanceId, def, Roster.Active);
            if (def.exposesWeakPoint && targetId >= 0) WeakPoints.Expose(targetId, def.weakPointDuration);
        }

        /// <summary>
        /// 伙伴吞噬领主活性器官（营地操作）。成功时发布 OrganDevoured 供立绘换部件。
        /// 向后兼容重载：不校验/不消耗库存背包（既有单测与剧情直给走这里）。
        /// </summary>
        public DevourResult DevourOrgan(CompanionInstance c, string organId)
        {
            var organ = Db.Organ(organId);
            var r = c.Devour(organ);
            if (r == DevourResult.Ok)
                Bus.Publish(new OrganDevoured { instanceId = c.instanceId, organId = organId, visualPartId = organ.visualPartId });
            return r;
        }

        /// <summary>
        /// 从库存背包吞噬器官：先检查库存，库存不足返回 <see cref="DevourResult.NoStock"/>；
        /// 吞噬成功（Ok）才从背包扣 1，失败不扣（保留器官改日再试）。
        /// </summary>
        public DevourResult DevourOrganFromBackpack(CompanionInstance c, string organId)
        {
            if (Inventory.OrganCount(organId) < 1) return DevourResult.NoStock;
            var r = DevourOrgan(c, organId);
            if (r == DevourResult.Ok) Inventory.ConsumeOrgan(organId, 1);
            return r;
        }

        /// <summary>投喂（不消耗库存）：直接走 <see cref="FeedingService"/>，向后兼容既有调用。</summary>
        public FeedOutcome FeedCompanion(CompanionInstance c, string foodId) => Feeding.Feed(c, foodId);

        /// <summary>
        /// 从库存投喂：库存无该食物返回 <see cref="FeedOutcome.NoStock"/> 且不投喂；
        /// 否则先扣 1 份再结算（排异也照常扣，符合“喂错也算喂了”）。
        /// </summary>
        public FeedOutcome FeedCompanionFromInventory(CompanionInstance c, string foodId)
        {
            if (!Inventory.ConsumeMaterial(foodId, 1)) return FeedOutcome.NoStock;
            return Feeding.Feed(c, foodId);
        }

        /// <summary>把一份奖励正式入账：魂质→货币，器官→背包，其余材料/食物→材料库存。</summary>
        public void GrantRewards(RewardBundle bundle)
        {
            if (bundle == null) return;
            Inventory.AddSoul(bundle.soulEssence);
            foreach (var s in bundle.items)
            {
                if (s.kind == DropKind.Organ) Inventory.AddOrgan(s.itemId, s.amount);
                else Inventory.AddMaterial(s.itemId, s.amount); // Material / Food
            }
        }

        /// <summary>
        /// 团灭时把整包掉落记入待跑尸行囊。若此前已有未找回的行囊，则旧包被覆盖（永久丢失），
        /// 并广播 <see cref="CorpseBagOverwritten"/> 供 UI 提示。统一入口，结算层只调此方法。
        /// </summary>
        public void StashCorpseBag(string encounterId, RewardBundle bundle)
        {
            if (PendingCorpseBag.pending)
                Bus.Publish(new CorpseBagOverwritten
                {
                    oldEncounterId = PendingCorpseBag.encounterId,
                    newEncounterId = encounterId,
                });
            PendingCorpseBag.SetFrom(encounterId, bundle);
        }

        /// <summary>
        /// 查询某生态区对当前主角的腐蚀难度修正系数（受伤倍率 / 奖励倍率）。
        /// 战斗层据 incomingDamageMul 放大来袭伤害，结算层据 rewardMul 放大魂质/材料收益。
        /// </summary>
        public CorruptionModifier ZoneDifficulty(string zoneId)
        {
            int rec = (zoneId != null && Db.HasZone(zoneId)) ? Db.Zone(zoneId).recommendedCorruption : 0;
            return CorruptionScaling.Evaluate(rec, Player.corruptionLevel, Db.Raw.corruption);
        }

        /// <summary>跑尸找回：把待回收行囊并入库存并清空；无行囊返回 false。</summary>
        public bool ReclaimCorpseBag()
        {
            if (!PendingCorpseBag.pending) return false;
            GrantRewards(PendingCorpseBag.contents);
            PendingCorpseBag.Clear();
            return true;
        }

        /// <summary>战斗层回到开场状态：Aiming、掩体满耐久、Burst 清零。遭遇开始时自动调用。</summary>
        public void ResetCombatState()
        {
            Stance.EnterAiming();
            Cover.Reset();
            Burst.Reset();
        }

        /// <summary>战斗手感调参入口（Aiming/Cover/Burst/后坐力）。</summary>
        public CombatTuningDef CombatTuning => Db.Combat;

        /// <summary>
        /// 伤害进入主角：Cover 架势下先由掩体承伤，掩体未碎则完全吸收、碎裂后溢出部分转主角；
        /// 转主角的部分走替死/倒地判定。Aiming 架势直接由主角承受。
        /// </summary>
        public LethalOutcome DamagePlayer(float rawDamage, out CompanionInstance sacrificed)
        {
            if (Stance.InCover && !Cover.Shattered && rawDamage > 0f)
            {
                float absorbed = Cover.Absorb(rawDamage);
                rawDamage -= absorbed;
                if (rawDamage <= 0f) { sacrificed = null; return LethalOutcome.NotLethal; }
            }
            return Death.ApplyDamageToPlayer(Player, rawDamage, Roster.Active, out sacrificed);
        }

        public void Tick(float dt)
        {
            foreach (var c in Roster.Active) BrainFor(c).Tick(dt);
            Party.Tick(dt);
            Cover.Tick(dt, Stance.InCover);
            Burst.Tick(dt);
            WeakPoints.Tick(dt);
        }
    }
}
