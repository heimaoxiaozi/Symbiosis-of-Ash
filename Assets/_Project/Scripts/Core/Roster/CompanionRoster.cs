using System.Collections.Generic;
using SOA.Core.Data;

namespace SOA.Core.Roster
{
    public enum AddResult { AddedToActive, AddedToBase, RosterFull }
    public enum ReleaseResult { Ok, NotFound, WrongZone, LastCompanion }

    /// <summary>放归时回收的传承核心，可灌注给新伙伴继承部分招式熟练度。</summary>
    public class LegacyCore
    {
        public string fromDefId;
        public Lineage lineage;
        public List<SkillProgress> inheritedSkills = new List<SkillProgress>();
    }

    /// <summary>
    /// 黄金三角编制：随行 2 只 + 安全屋驻守最多 3 只（随营地扩建解锁）。
    /// 满员时接纳新伙伴前必须带旧伙伴到其生态区执行【废土放归】。
    /// </summary>
    public class CompanionRoster
    {
        readonly RosterRulesDef _rules;
        readonly EventBus _bus;
        readonly List<CompanionInstance> _active = new List<CompanionInstance>();
        readonly CompanionInstance[] _base;
        int _unlockedBaseSlots;

        public IReadOnlyList<CompanionInstance> Active => _active;
        public int UnlockedBaseSlots => _unlockedBaseSlots;
        public int ActiveSlots => _rules.activeSlots;
        public int BaseSlotsMax => _rules.baseSlotsMax;
        public int Capacity => _rules.activeSlots + _unlockedBaseSlots;
        public int Count
        {
            get
            {
                int n = _active.Count;
                for (int i = 0; i < _unlockedBaseSlots; i++) if (_base[i] != null) n++;
                return n;
            }
        }
        public bool IsFull => Count >= Capacity;

        public CompanionRoster(RosterRulesDef rules, EventBus bus = null)
        {
            _rules = rules;
            _bus = bus;
            _base = new CompanionInstance[rules.baseSlotsMax];
            _unlockedBaseSlots = System.Math.Min(rules.baseSlotsUnlockedAtStart, rules.baseSlotsMax);
        }

        public CompanionInstance GetBaseSlot(int index) => index < _unlockedBaseSlots ? _base[index] : null;
        public string BaseSlotRole(int index) => index < _rules.baseSlotRoles.Count ? _rules.baseSlotRoles[index] : "generic";

        public IEnumerable<CompanionInstance> All()
        {
            foreach (var c in _active) yield return c;
            for (int i = 0; i < _unlockedBaseSlots; i++) if (_base[i] != null) yield return _base[i];
        }

        public CompanionInstance Find(string instanceId)
        {
            foreach (var c in All()) if (c.instanceId == instanceId) return c;
            return null;
        }

        /// <summary>营地扩建：解锁下一个驻守岗（外围警戒岗 → 生态素材分泌岗 → 伤病疗养岗）。</summary>
        public bool UnlockBaseSlot()
        {
            if (_unlockedBaseSlots >= _rules.baseSlotsMax) return false;
            _unlockedBaseSlots++;
            return true;
        }

        public AddResult Add(CompanionInstance c)
        {
            if (_active.Count < _rules.activeSlots)
            {
                _active.Add(c);
                _bus?.Publish(new CompanionBonded { instanceId = c.instanceId, defId = c.defId });
                return AddResult.AddedToActive;
            }
            for (int i = 0; i < _unlockedBaseSlots; i++)
            {
                if (_base[i] != null) continue;
                _base[i] = c;
                _bus?.Publish(new CompanionBonded { instanceId = c.instanceId, defId = c.defId });
                return AddResult.AddedToBase;
            }
            return AddResult.RosterFull;
        }

        /// <summary>随行伙伴与驻守岗位互换（驻守岗为空时即“留守”）。</summary>
        public bool SwapActiveWithBase(int activeIndex, int baseIndex)
        {
            if (activeIndex < 0 || activeIndex >= _active.Count || baseIndex < 0 || baseIndex >= _unlockedBaseSlots) return false;
            var benched = _base[baseIndex];
            _base[baseIndex] = _active[activeIndex];
            if (benched != null) _active[activeIndex] = benched;
            else _active.RemoveAt(activeIndex);
            return true;
        }

        /// <summary>把驻守伙伴带出（随行有空位时）。</summary>
        public bool MoveBaseToActive(int baseIndex)
        {
            if (_active.Count >= _rules.activeSlots || baseIndex >= _unlockedBaseSlots || _base[baseIndex] == null) return false;
            _active.Add(_base[baseIndex]);
            _base[baseIndex] = null;
            return true;
        }

        /// <summary>
        /// 废土放归：必须在伙伴的原生生态区执行，必须是随行状态（GDD：“带旧伙伴回到对应生态区”）。
        /// 返回传承核心；放归的伙伴由世界系统转为游荡单位（订阅 CompanionReleased）。
        /// </summary>
        public ReleaseResult Release(string instanceId, string currentZone, CompanionDef def, out LegacyCore core)
        {
            core = null;
            var c = _active.Find(x => x.instanceId == instanceId);
            if (c == null) return ReleaseResult.NotFound;
            if (def.homeZone != currentZone) return ReleaseResult.WrongZone;
            if (Count <= 1) return ReleaseResult.LastCompanion;

            core = new LegacyCore { fromDefId = c.defId, lineage = c.lineage };
            foreach (var s in c.skills)
            {
                int carried = (int)(s.uses * _rules.legacyInheritRatio);
                // 灾厄/成熟段的熟练度按阶段折算，最多传到成熟段
                var stage = s.stage == SkillStage.Calamity ? SkillStage.Mature : SkillStage.Nascent;
                core.inheritedSkills.Add(new SkillProgress { skillId = s.skillId, stage = stage, uses = carried });
            }
            _active.Remove(c);
            _bus?.Publish(new CompanionReleased { instanceId = c.instanceId, defId = c.defId, zone = currentZone });
            return ReleaseResult.Ok;
        }

        /// <summary>
        /// 存档恢复：直接写入槽位结构（随行列表 + 驻守数组），不发布结缘事件。
        /// <paramref name="baseSlots"/> 按下标对齐（null 表示空岗），长度不超过 baseSlotsMax。
        /// </summary>
        public void RestoreFrom(int unlockedBaseSlots, IList<CompanionInstance> active, IList<CompanionInstance> baseSlots)
        {
            _active.Clear();
            if (active != null)
                foreach (var c in active) _active.Add(c);
            _unlockedBaseSlots = System.Math.Min(System.Math.Max(0, unlockedBaseSlots), _rules.baseSlotsMax);
            for (int i = 0; i < _base.Length; i++)
                _base[i] = (baseSlots != null && i < baseSlots.Count) ? baseSlots[i] : null;
        }

        /// <summary>传承核心只对新伙伴已掌握的同名招式生效（继承“部分招式经验”）。</summary>
        public static int ApplyLegacy(CompanionInstance target, LegacyCore core)
        {
            int applied = 0;
            foreach (var inh in core.inheritedSkills)
            {
                var p = target.GetSkill(inh.skillId);
                if (p == null) continue;
                if (inh.stage > p.stage) { p.stage = inh.stage; p.uses = 0; }
                p.uses += inh.uses;
                applied++;
            }
            return applied;
        }
    }
}
