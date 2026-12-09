// 同波多怪编队站位解析（纯 C#，不依赖 UnityEngine）。
// Core 只产出“归一化槽位”（横向 -1..1、纵深 0..1、入场序号），Runtime 再把归一化坐标映射到世界刷怪区，
// 并按 WaveDef.spawnStagger 施加轻微入场间隔。严守 Core 纯规则红线：不做空间查询、不碰 Unity 类型。
using System;
using SOA.Core.Data;

namespace SOA.Core.Combat
{
    /// <summary>一只怪在编队中的归一化槽位。</summary>
    public struct FormationSlot
    {
        public float lateral;  // 横向位置 −1（最左）~ +1（最右），0 = 正中
        public float depth;    // 纵深位置 0（贴近玩家）~ 1（最远景）
        public int order;      // 入场序号（0 起），Runtime 用于 spawnStagger 延迟

        public FormationSlot(float lateral, float depth, int order)
        {
            this.lateral = lateral;
            this.depth = depth;
            this.order = order;
        }
    }

    /// <summary>
    /// 把“数量 + 编队形态 + 纵深基准”解析成一组归一化槽位。确定性、可测；不含随机（抖动交给 Runtime）。
    /// Boss 波不走此解析（Runtime 直接居中单刷）。
    /// </summary>
    public static class WaveFormationResolver
    {
        const float DepthSpread = 0.22f;  // 纵深展开幅度（归一化）
        const float FlankGap = 0.4f;      // 两翼编队中路留空的横向半宽

        public static FormationSlot[] Resolve(int count, WaveFormationKind kind, float depthBias)
        {
            if (count <= 0) return Array.Empty<FormationSlot>();
            float bias = Clamp01(depthBias);
            var slots = new FormationSlot[count];

            for (int i = 0; i < count; i++)
            {
                float t = count == 1 ? 0.5f : (float)i / (count - 1); // 0..1
                float lateral = Lerp(-1f, 1f, t);                     // 对称横向均布
                float depth;
                switch (kind)
                {
                    case WaveFormationKind.Line:
                        depth = bias;
                        break;
                    case WaveFormationKind.Column:
                        // 同一横向（微错开避免完全重叠），纵深一字推进。
                        lateral = count == 1 ? 0f : Lerp(-0.12f, 0.12f, t);
                        depth = Clamp01(bias - DepthSpread + 2f * DepthSpread * t);
                        break;
                    case WaveFormationKind.Arc:
                        // 对称半包围：正中靠后（深），两翼靠前（浅）。
                        depth = Clamp01(bias + DepthSpread * (1f - lateral * lateral));
                        break;
                    case WaveFormationKind.Flank:
                        // 左右两簇包抄，中路留空；按奇偶分配到左/右翼。
                        {
                            int side = i % 2 == 0 ? -1 : 1;
                            int sideIdx = i / 2;
                            int sideCount = side == -1 ? (count + 1) / 2 : count / 2;
                            float st = sideCount <= 1 ? 0.5f : (float)sideIdx / (sideCount - 1);
                            lateral = side * Lerp(FlankGap, 1f, st);
                            depth = Clamp01(bias + (DepthSpread * 0.5f) * (sideIdx % 2 == 0 ? 1f : -1f));
                        }
                        break;
                    default: // Scatter
                        // 横向均布 + 纵深三段错落（接近原随机铺开手感，但确定性）。
                        float band = (i % 3) / 2f; // 0, 0.5, 1
                        depth = Clamp01(bias - DepthSpread + 2f * DepthSpread * band);
                        break;
                }
                slots[i] = new FormationSlot(Clamp(lateral, -1f, 1f), depth, i);
            }
            return slots;
        }

        static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
        static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
