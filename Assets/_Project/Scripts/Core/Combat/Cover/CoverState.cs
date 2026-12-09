// 掩体耐久状态（纯 C#，不依赖 UnityEngine）。
// NIKKE-like：全队蹲伏进入 Cover 后，来袭伤害先由掩体血条承受；耐久清零即碎裂、保护失效。
using System;

namespace SOA.Core.Combat
{
    /// <summary>掩体耐久分级：完好 / 受损 / 濒破 / 碎裂。按耐久比例与 CoverTuningDef 阈值判定。</summary>
    public enum CoverTier { Intact, Damaged, Critical, Shattered }

    /// <summary>掩体耐久与碎裂。只在 Cover 架势下由 GameSession 调用 <see cref="Absorb"/> 承伤。</summary>
    public class CoverState
    {
        readonly EventBus _bus;
        readonly Data.CoverTuningDef _def;
        readonly float _damagedRatio;
        readonly float _criticalRatio;

        CoverTier _tier = CoverTier.Intact;

        public float Max { get; private set; }
        public float Durability { get; private set; }
        public bool Shattered => Durability <= 0f;
        /// <summary>剩余耐久比例 0~1，供 HUD 掩体血条显示。</summary>
        public float Ratio => Max <= 0f ? 0f : Durability / Max;

        /// <summary>当前耐久分级（完好/受损/濒破/碎裂），供 HUD 配色、边缘预警脉冲、掩体受损贴图切换。</summary>
        public CoverTier Tier => _tier;

        public CoverState(Data.CoverTuningDef def, EventBus bus = null)
        {
            _def = def ?? new Data.CoverTuningDef();
            _bus = bus;
            Max = Math.Max(1f, _def.maxDurability);
            Durability = Max;

            // 阈值做安全夹取与排序，避免配置写反（criticalRatio 必须 ≤ damagedRatio，且都落在 (0,1)）。
            float dmg = Clamp01Open(_def.damagedRatio, 0.6f);
            float crit = Clamp01Open(_def.criticalRatio, 0.25f);
            _damagedRatio = Math.Max(dmg, crit);
            _criticalRatio = Math.Min(dmg, crit);
            _tier = ComputeTier(Ratio);
        }

        static float Clamp01Open(float v, float fallback)
        {
            if (v <= 0f || v >= 1f) return fallback;
            return v;
        }

        CoverTier ComputeTier(float ratio)
        {
            if (ratio <= 0f) return CoverTier.Shattered;
            if (ratio <= _criticalRatio) return CoverTier.Critical;
            if (ratio <= _damagedRatio) return CoverTier.Damaged;
            return CoverTier.Intact;
        }

        /// <summary>
        /// 掩体吸收伤害，返回实际被掩体吸收掉的量；溢出部分（amount - 返回值）应转由主角承受。
        /// 已碎裂时不再吸收（返回 0）。耐久由正数被打到 0 时发布 <see cref="CoverShattered"/>（只发一次）；
        /// 跨越分级阈值时发布 <see cref="CoverTierChanged"/>。
        /// </summary>
        public float Absorb(float amount)
        {
            if (amount <= 0f || Shattered) return 0f;
            float before = Durability;
            Durability = Math.Max(0f, Durability - amount);
            if (Durability <= 0f && before > 0f) _bus?.Publish(new CoverShattered());
            RefreshTier();
            return before - Durability;
        }

        /// <summary>脱离掩体（Aiming 架势）时按配置缓慢恢复；碎裂后需 <see cref="Reset"/> 才能重建。</summary>
        public void Tick(float dt, bool inCover)
        {
            if (dt <= 0f) return;
            if (!inCover && !Shattered && _def.regenPerSec > 0f && Durability < Max)
            {
                Durability = Math.Min(Max, Durability + _def.regenPerSec * dt);
                RefreshTier();
            }
        }

        /// <summary>重建掩体（换掩体 / 新一波），耐久回满并复位分级（跨级时广播 CoverTierChanged）。</summary>
        public void Reset()
        {
            Durability = Max;
            RefreshTier();
        }

        void RefreshTier()
        {
            var next = ComputeTier(Ratio);
            if (next == _tier) return;
            var from = _tier;
            _tier = next;
            _bus?.Publish(new CoverTierChanged { from = from, to = next });
        }
    }
}
