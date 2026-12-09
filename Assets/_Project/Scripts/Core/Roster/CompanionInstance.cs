using System;
using System.Collections.Generic;
using SOA.Core.Data;

namespace SOA.Core.Roster
{
    public class SkillProgress
    {
        public string skillId;
        public SkillStage stage = SkillStage.Nascent;
        public int uses;
    }

    public enum DevourResult { Ok, IncompatibleLineage, TierTooLow, StabilityTooLow, AlreadyKnown, NoStock }

    /// <summary>一只伙伴的运行时存档数据（可直接序列化进存档）。</summary>
    public class CompanionInstance
    {
        public const float MaxAffinity = 100f;
        public const float MaxStability = 100f;
        public const int MaxTier = 5;

        public string instanceId;
        public string defId;
        public Lineage lineage;
        public float maxHp;
        public float hp;
        public float affinity = 30f;        // 好感
        public float geneStability = 100f;  // 基因稳定度
        public int tier = 1;                // 异变阶位 I~V
        public bool criticallyInjured;      // 舍命替死后需进疗养槽
        public List<string> loadout = new List<string>();          // 当前招式链（≤4，顺序即优先展示顺序）
        public List<SkillProgress> skills = new List<SkillProgress>(); // 已掌握的全部招式
        public List<string> devouredOrgans = new List<string>();
        public List<string> visualParts = new List<string>();      // 立绘部件覆盖，表现层据此换图层

        public static CompanionInstance Create(CompanionDef def, string instanceId)
        {
            var c = new CompanionInstance
            {
                instanceId = instanceId,
                defId = def.id,
                lineage = def.lineage,
                maxHp = def.baseHp,
                hp = def.baseHp,
            };
            foreach (var s in def.defaultSkills)
            {
                c.skills.Add(new SkillProgress { skillId = s });
                c.loadout.Add(s);
            }
            return c;
        }

        public SkillProgress GetSkill(string skillId) => skills.Find(s => s.skillId == skillId);
        public bool Knows(string skillId) => GetSkill(skillId) != null;
        public bool CanFight => !criticallyInjured && hp > 0f;

        /// <summary>记录一次招式使用；达到阈值后质变，返回是否发生了质变。</summary>
        public bool RecordSkillUse(SkillDef def)
        {
            var p = GetSkill(def.id);
            if (p == null || p.stage == SkillStage.Calamity) return false;
            p.uses++;
            var stageDef = def.stages[(int)p.stage];
            if (stageDef.usesToEvolve > 0 && p.uses >= stageDef.usesToEvolve)
            {
                p.stage++;
                p.uses = 0;
                return true;
            }
            return false;
        }

        /// <summary>营地中调整招式链（≤maxSlots，必须是已掌握的招式，不能重复）。</summary>
        public bool TrySetLoadout(IList<string> newLoadout, int maxSlots)
        {
            if (newLoadout.Count == 0 || newLoadout.Count > maxSlots) return false;
            var seen = new HashSet<string>();
            foreach (var s in newLoadout)
                if (!Knows(s) || !seen.Add(s)) return false;
            loadout = new List<string>(newLoadout);
            return true;
        }

        public DevourResult CanDevour(OrganDef organ)
        {
            if (organ.compatibleLineages.Count > 0 && !organ.compatibleLineages.Contains(lineage))
                return DevourResult.IncompatibleLineage;
            if (tier < organ.requiredTier) return DevourResult.TierTooLow;
            if (geneStability - organ.stabilityCost < 0f) return DevourResult.StabilityTooLow;
            if (Knows(organ.grantsSkillId)) return DevourResult.AlreadyKnown;
            return DevourResult.Ok;
        }

        /// <summary>吞噬领主活性器官：跨物种获得新招式、扣稳定度、替换外观部件。</summary>
        public DevourResult Devour(OrganDef organ)
        {
            var r = CanDevour(organ);
            if (r != DevourResult.Ok) return r;
            geneStability -= organ.stabilityCost;
            skills.Add(new SkillProgress { skillId = organ.grantsSkillId });
            devouredOrgans.Add(organ.id);
            if (!string.IsNullOrEmpty(organ.visualPartId)) visualParts.Add(organ.visualPartId);
            return DevourResult.Ok;
        }

        public void ChangeAffinity(float delta) => affinity = Clamp(affinity + delta, 0f, MaxAffinity);
        public void ChangeStability(float delta) => geneStability = Clamp(geneStability + delta, 0f, MaxStability);

        public bool TryAscend()
        {
            if (tier >= MaxTier) return false;
            tier++;
            return true;
        }

        static float Clamp(float v, float lo, float hi) => Math.Max(lo, Math.Min(hi, v));
    }
}
