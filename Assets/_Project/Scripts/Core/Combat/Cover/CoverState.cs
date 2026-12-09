// 掩体耐久状态（纯 C#，不依赖 UnityEngine）。
// NIKKE-like：全队蹲伏进入 Cover 后，来袭伤害先由掩体血条承受；耐久清零即碎裂、保护失效。
using System;

namespace SOA.Core.Combat
{
    /// <summary>掩体耐久与碎裂。只在 Cover 架势下由 GameSession 调用 <see cref="Absorb"/> 承伤。</summary>
    public class CoverState
    {
        readonly EventBus _bus;
        readonly Data.CoverTuningDef _def;

        public float Max { get; private set; }
        public float Durability { get; private set; }
        public bool Shattered => Durability <= 0f;
        /// <summary>剩余耐久比例 0~1，供 HUD 掩体血条显示。</summary>
        public float Ratio => Max <= 0f ? 0f : Durability / Max;

        public CoverState(Data.CoverTuningDef def, EventBus bus = null)
        {
            _def = def ?? new Data.CoverTuningDef();
            _bus = bus;
            Max = Math.Max(1f, _def.maxDurability);
            Durability = Max;
        }

        /// <summary>
        /// 掩体吸收伤害，返回实际被掩体吸收掉的量；溢出部分（amount - 返回值）应转由主角承受。
        /// 已碎裂时不再吸收（返回 0）。耐久由正数被打到 0 时发布 <see cref="CoverShattered"/>（只发一次）。
        /// </summary>
        public float Absorb(float amount)
        {
            if (amount <= 0f || Shattered) return 0f;
            float before = Durability;
            Durability = Math.Max(0f, Durability - amount);
            if (Durability <= 0f && before > 0f) _bus?.Publish(new CoverShattered());
            return before - Durability;
        }

        /// <summary>脱离掩体（Aiming 架势）时按配置缓慢恢复；碎裂后需 <see cref="Reset"/> 才能重建。</summary>
        public void Tick(float dt, bool inCover)
        {
            if (dt <= 0f) return;
            if (!inCover && !Shattered && _def.regenPerSec > 0f && Durability < Max)
                Durability = Math.Min(Max, Durability + _def.regenPerSec * dt);
        }

        /// <summary>重建掩体（换掩体 / 新一波），耐久回满。</summary>
        public void Reset()
        {
            Durability = Max;
        }
    }
}
