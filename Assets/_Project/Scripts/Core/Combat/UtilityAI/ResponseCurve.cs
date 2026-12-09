using System;
using SOA.Core.Data;

namespace SOA.Core.Combat.UtilityAI
{
    /// <summary>响应曲线：把归一化输入 x∈[0,1] 映射为效用 y∈[0,1]。</summary>
    public static class ResponseCurve
    {
        public static float Normalize(float raw, float min, float max)
        {
            if (max <= min) return raw >= max ? 1f : 0f;
            return Clamp01((raw - min) / (max - min));
        }

        public static float Evaluate(CurveDef c, float x)
        {
            x = Clamp01(x);
            float y;
            switch (c.type)
            {
                case CurveType.Linear:
                    y = c.m * x + c.b;
                    break;
                case CurveType.Quadratic:
                    y = c.m * (float)Math.Pow(x, c.k) + c.b;
                    break;
                case CurveType.Logistic:
                    // m = 陡度，threshold = 中点
                    y = 1f / (1f + (float)Math.Exp(-c.m * (x - c.threshold))) + c.b;
                    break;
                case CurveType.Step:
                    y = x >= c.threshold ? 1f : 0f;
                    break;
                default:
                    y = x;
                    break;
            }
            y = Clamp01(y);
            return c.invert ? 1f - y : y;
        }

        public static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
