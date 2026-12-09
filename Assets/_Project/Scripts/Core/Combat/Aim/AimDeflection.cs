// 准星偏转（纯 C#，不依赖 UnityEngine）。
// NIKKE-like 越肩背身：拖拽准星在安全扇形内偏转角色朝向（yaw/pitch），不做横向翻转。
// Runtime 把归一化准星偏移喂进来，拿到夹在安全扇形内的目标角度，再平滑跟随表现。
using System;

namespace SOA.Core.Combat
{
    /// <summary>安全扇形内的朝向角（度）。yaw>0 向右，pitch>0 向上（朝屏幕纵深上方）。</summary>
    public struct AimAngles
    {
        public float yawDeg;
        public float pitchDeg;
    }

    /// <summary>把准星偏移解算为安全扇形内的朝向角，并提供帧率无关的角度平滑。</summary>
    public static class AimDeflection
    {
        /// <summary>
        /// 由归一化准星偏移（各轴 -1~1，超出会被夹紧）解算安全扇形内的朝向角。
        /// </summary>
        public static AimAngles Resolve(float offsetX, float offsetY, Data.AimTuningDef aim)
        {
            if (aim == null) aim = new Data.AimTuningDef();
            return new AimAngles
            {
                yawDeg = Clamp(offsetX, -1f, 1f) * aim.maxYawDeg,
                pitchDeg = Clamp(offsetY, -1f, 1f) * aim.maxPitchDeg
            };
        }

        /// <summary>
        /// 帧率无关的指数平滑：当前角朝目标角逼近，followSmooth 越大越跟手。
        /// </summary>
        public static float ApproachAngle(float current, float target, float followSmooth, float dt)
        {
            if (dt <= 0f) return current;
            float k = 1f - (float)Math.Exp(-Math.Max(0f, followSmooth) * dt);
            return current + (target - current) * k;
        }

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
    }
}
