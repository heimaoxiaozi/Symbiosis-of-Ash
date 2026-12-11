// 爆炸溅射伤害规则（纯 C#，不依赖 UnityEngine）。
// Runtime 只负责找出爆点周围的敌人并量距离，伤害倍率一律从这里取。
using SOA.Core.Data;

namespace SOA.Core.Combat
{
    public static class SplashRules
    {
        /// <summary>
        /// 被溅射到的敌人（不含直接命中的目标）吃到的伤害倍率：
        /// 爆心 = splashDamageRatio，线性衰减到半径边缘 = splashDamageRatio 的一半，半径外 = 0。
        /// 武器没配溅射（splashRadius ≤ 0）时恒为 0。
        /// </summary>
        public static float Multiplier(WeaponDef weapon, float distance)
        {
            if (weapon == null || weapon.splashRadius <= 0f || distance < 0f || distance > weapon.splashRadius) return 0f;
            float ratio = weapon.splashDamageRatio < 0f ? 0f : weapon.splashDamageRatio > 1f ? 1f : weapon.splashDamageRatio;
            float t = distance / weapon.splashRadius;
            return ratio * (1f - 0.5f * t);
        }

        public static bool HasSplash(WeaponDef weapon) => weapon != null && weapon.splashRadius > 0f && weapon.splashDamageRatio > 0f;
    }
}
