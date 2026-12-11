using System;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// Runtime 表现层本地反馈总线（与 Core.EventBus 隔离，仅传递飘字、受击闪白、射击弹道等视觉事件）。
    /// </summary>
    public static class CombatFeedbackBus
    {
        public struct DamagePopupEvent
        {
            public Vector3 worldPosition;
            public float amount;
            public bool isCritical;
            public bool isPlayerTarget;
            /// <summary>目标标识（同一目标的普通伤害会合并成一个跳字）；0 = 不合并。</summary>
            public int targetKey;
        }

        public struct ShotTracerEvent
        {
            public Vector3 from;
            public Vector3 to;
            public bool isCritical;
        }

        public static event Action<DamagePopupEvent> DamagePopupRequested;
        public static event Action<ShotTracerEvent> ShotTracerRequested;
        public static event Action<float, float> CameraShakeRequested;
        public static event Action<float> HitStopRequested;
        public static event Action CurrencyChanged;
        /// <summary>首领登场（参数 = monsterId）：HUD 弹出“首领降临”警示条。</summary>
        public static event Action<string> BossEntranceRequested;
        public static void RaiseBossEntrance(string monsterId) => BossEntranceRequested?.Invoke(monsterId);
        /// <summary>
        /// 后坐力请求：source = 开火的角色根节点（只有挂在它身上的 RecoilShaker 响应；null = 全体），
        /// heavy=true 用重击/冲击档，false 用连射档（参数来自 Core combat.recoil，档位由武器 recoilTier 与 Full Burst 决定）。
        /// </summary>
        public static event Action<Transform, bool> RecoilRequested;

        public static void RaiseDamagePopup(Vector3 worldPos, float amount, bool isCritical, bool isPlayerTarget = false, int targetKey = 0)
        {
            DamagePopupRequested?.Invoke(new DamagePopupEvent
            {
                worldPosition = worldPos,
                amount = amount,
                isCritical = isCritical,
                isPlayerTarget = isPlayerTarget,
                targetKey = targetKey
            });
        }

        public static void RaiseShotTracer(Vector3 from, Vector3 to, bool isCritical)
        {
            ShotTracerRequested?.Invoke(new ShotTracerEvent
            {
                from = from,
                to = to,
                isCritical = isCritical
            });
        }

        public static void RaiseCameraShake(float intensity, float duration)
        {
            CameraShakeRequested?.Invoke(intensity, duration);
        }

        /// <summary>小队 / 掩体挨了一下（severity 0~1）：屏幕红边闪、全队受击抖动、掩体泛红。</summary>
        public static event Action<float> SquadHitRequested;
        public static void RaiseSquadHit(float severity) => SquadHitRequested?.Invoke(Mathf.Clamp01(severity));

        public static void RaiseHitStop(float duration)
        {
            HitStopRequested?.Invoke(duration);
        }

        public static void RaiseCurrencyChanged()
        {
            CurrencyChanged?.Invoke();
        }

        public static void RaiseRecoil(Transform source, bool heavy)
        {
            RecoilRequested?.Invoke(source, heavy);
        }
    }
}
