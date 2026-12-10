// 后坐力 / 弹簧阻尼（纯 C#，不依赖 UnityEngine）。
// 可被 Runtime 每部位（枪口/肩/头/手）每轴复用：开火给一次冲量，之后每帧向回正点弹簧阻尼积分。
// 连射档（轻快）与重击/冲击档（大而缓）参数来自 combat.recoil 配置。
using System;

namespace SOA.Core.Combat
{
    /// <summary>一维弹簧-阻尼状态：当前偏移 value 与速度 velocity。</summary>
    public struct SpringState
    {
        public float value;
        public float velocity;
    }

    /// <summary>纯函数式一维弹簧-阻尼积分器（半隐式欧拉，可在任意部位/任意轴复用）。</summary>
    public static class SpringDamper
    {
        /// <summary>
        /// 朝 target（通常为 0，即回正）做一次半隐式欧拉积分。
        /// stiffness 刚度（回正速度），damping 阻尼（抑制回弹振荡）。
        /// </summary>
        public static SpringState Step(SpringState s, float target, float stiffness, float damping, float dt)
        {
            if (dt <= 0f) return s;
            float accel = -stiffness * (s.value - target) - damping * s.velocity;
            s.velocity += accel * dt;
            s.value += s.velocity * dt;
            return s;
        }

        /// <summary>施加一次后坐冲量（直接给速度一个增量）。</summary>
        public static SpringState Kick(SpringState s, float impulse)
        {
            s.velocity += impulse;
            return s;
        }
    }

    /// <summary>便捷选择后坐力档位：重击/冲击 vs 连射。</summary>
    public static class RecoilProfile
    {
        public static Data.RecoilStageDef Pick(Data.CombatTuningDef combat, bool heavy)
        {
            var recoil = combat?.recoil ?? new Data.RecoilTuningDef();
            if (heavy) return recoil.heavy ?? new Data.RecoilStageDef();
            return recoil.burstFire ?? new Data.RecoilStageDef();
        }

        /// <summary>按武器档位决定是否走重击档；Full Burst 期间所有武器一律走 heavy。</summary>
        public static bool IsHeavy(Data.RecoilTier tier, bool fullBurst) =>
            fullBurst || tier == Data.RecoilTier.Heavy;
    }

    /// <summary>单武器数值规则（纯 C#）。</summary>
    public static class WeaponRules
    {
        /// <summary>单发基础伤害 = combat.fire.shotDamage × 武器 damageMul（Full Burst / 弱点倍率另乘）。</summary>
        public static float BaseShotDamage(Data.FireTuningDef fire, Data.WeaponDef weapon)
        {
            float baseDmg = fire != null ? fire.shotDamage : new Data.FireTuningDef().shotDamage;
            float mul = weapon != null ? weapon.damageMul : 1f;
            return baseDmg * mul;
        }

        /// <summary>Burst 段伤害基准 = shotDamage × (burstDamageMul，未配置时用 damageMul)。
        /// 让高射速、低单发的武器（如烬的突击步枪）调攻速时不会连带削弱大招。</summary>
        public static float BurstBaseDamage(Data.FireTuningDef fire, Data.WeaponDef weapon)
        {
            float baseDmg = fire != null ? fire.shotDamage : new Data.FireTuningDef().shotDamage;
            float mul = weapon == null ? 1f : weapon.burstDamageMul > 0f ? weapon.burstDamageMul : weapon.damageMul;
            return baseDmg * mul;
        }
    }
}
