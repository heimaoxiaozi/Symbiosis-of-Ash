using System;
using System.Collections.Generic;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>成品粒子特效的用途键（与具体素材包解耦：换包只改 VfxLibrary 资源里的映射）。</summary>
    public enum VfxKey
    {
        RifleHit, RifleCrit, ChakramHit, HammerSwing, HammerImpact,
        BurstAsh, BurstIronjaw, BurstHalo,
        BossSlam, MonsterDeath, CoverHit
    }

    /// <summary>
    /// 成品粒子特效库（Assets/_Project/Data/VfxLibrary.asset，菜单 SOA → Rebuild VFX Library 自动填写）。
    /// 由场景里的 GameBootstrap 引用 → 预制体与其 Shader 一定进包（不会像 Shader.Find 那样真机变粉）。
    /// 某个键没配（例如没导入素材包）时 Play 返回 false，调用方回退到 WeaponFx 程序化特效。
    /// </summary>
    [CreateAssetMenu(menuName = "SOA/VFX Library", fileName = "VfxLibrary")]
    public class VfxLibrary : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public VfxKey key;
            public GameObject prefab;
            [Tooltip("世界缩放（素材默认约 1 米大小，本作角色约 3 米高）")]
            public float scale = 1f;
            [Tooltip("同一特效的最短重复间隔（秒）：连射时防止一帧刷出几十个粒子系统")]
            public float minInterval = 0.05f;
            [Tooltip("染色（乘到粒子起始颜色上）；白色 = 保持素材原色。例：泣环环刃命中把电光染成紫色")]
            public Color tint = Color.white;
        }

        public Entry[] entries = new Entry[0];

        public static VfxLibrary Current { get; set; }

        readonly Dictionary<VfxKey, float> _last = new Dictionary<VfxKey, float>();

        /// <summary>
        /// Cartoon FX 部分素材（如 Hit Electric C）自带“镜头震动”，每次命中都会把整个画面抖一下（角色 / 地上的酸液一起晃）。
        /// 镜头震动统一由本作 CombatFeedbackBus 控制：生成时把该实例 CFXR_Effect.cameraShake.enabled 关掉。
        /// 按组件名取、反射改字段，素材包没导入也不会编译失败（不扫 AppDomain，Unity 会对此报 UAC0005 警告）。
        /// </summary>
        static void DisablePackCameraShake(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (c == null || c.GetType().Name != "CFXR_Effect") continue;
                var shakeField = c.GetType().GetField("cameraShake");
                var shake = shakeField != null ? shakeField.GetValue(c) : null;
                var enabledField = shake != null ? shake.GetType().GetField("enabled") : null;
                if (enabledField != null) enabledField.SetValue(shake, false);
            }
        }

        Entry Find(VfxKey key)
        {
            if (entries == null) return null;
            foreach (var e in entries) if (e != null && e.key == key && e.prefab != null) return e;
            return null;
        }

        public static bool Has(VfxKey key) => Current != null && Current.Find(key) != null;

        /// <summary>在世界坐标播放一次特效。返回 false = 没配这个特效（调用方自己回退）；限频跳过时也返回 true（不要再叠程序特效）。</summary>
        public static bool Play(VfxKey key, Vector3 pos, float scaleMul = 1f)
        {
            var lib = Current;
            var e = lib != null ? lib.Find(key) : null;
            if (e == null) return false;
            float now = Time.unscaledTime;
            if (lib._last.TryGetValue(key, out var t) && now - t < e.minInterval) return true;
            lib._last[key] = now;

            var go = Instantiate(e.prefab, pos, Quaternion.identity);
            DisablePackCameraShake(go);
            go.transform.localScale = Vector3.one * (e.scale * scaleMul);
            // 素材默认多为 Local 缩放：改成随层级缩放，transform 放大才对粒子生效
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                if (e.tint != Color.white)
                {
                    var sc = main.startColor;
                    main.startColor = sc.mode == ParticleSystemGradientMode.Color ? new ParticleSystem.MinMaxGradient(sc.color * e.tint) : new ParticleSystem.MinMaxGradient(e.tint);
                }
            }
            Destroy(go, 5f);   // 兜底：素材自带播完自毁，这里防止循环型粒子残留
            return true;
        }
    }
}
