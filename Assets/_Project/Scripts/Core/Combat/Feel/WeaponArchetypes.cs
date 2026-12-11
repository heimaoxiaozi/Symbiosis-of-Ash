// 武器投送模式映射（纯 C#，不依赖 UnityEngine）。
// 把“武器身份（WeaponType）”与“攻击投送表现（WeaponDelivery）”解耦：WeaponPresenter 按投送模式分派管线，
// 新增武器类型只需在此登记其投送模式，不必在 Runtime 里加角色/武器专属分支。
using SOA.Core.Data;

namespace SOA.Core.Combat
{
    public static class WeaponArchetypes
    {
        /// <summary>
        /// 解析一把武器实际走哪条投送管线。显式配置了 <see cref="WeaponDef.delivery"/>（非 Auto）时以配置为准，
        /// 否则按 <see cref="WeaponType"/> 推断（找不到映射时安全回退 Hitscan，绝不抛异常）。
        /// </summary>
        public static WeaponDelivery DeliveryOf(WeaponDef weapon)
        {
            if (weapon == null) return WeaponDelivery.Hitscan;
            if (weapon.delivery != WeaponDelivery.Auto) return weapon.delivery;
            return DeliveryOf(weapon.type);
        }

        public static WeaponDelivery DeliveryOf(WeaponType type)
        {
            switch (type)
            {
                case WeaponType.PowerHammer: return WeaponDelivery.GroundShockwave;
                case WeaponType.SlagLauncher: return WeaponDelivery.ExplosiveProjectile;
                case WeaponType.ThornChakram: return WeaponDelivery.ReturningProjectile;
                case WeaponType.AssaultRifle:
                case WeaponType.Sniper:
                case WeaponType.Shotgun: return WeaponDelivery.Hitscan;
                default: return WeaponDelivery.Hitscan; // 新类型未登记时的安全默认
            }
        }

        /// <summary>单次攻击命中发数（霰弹等多发由配置 pellets 指定；至少 1）。</summary>
        public static int PelletsOf(WeaponDef weapon)
        {
            if (weapon == null || weapon.pellets < 1) return 1;
            return weapon.pellets;
        }
    }
}
