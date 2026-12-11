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
        BossSlam, MonsterDeath, CoverHit,
        BloodSplash, BloodSpray, ClawRend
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
        // ---- 对象池：每种特效一组实例，播完（CFXR clearBehavior=Disable 自动停用）就复用，不再每发子弹 Instantiate / Destroy ----
        const int MaxPerPrefab = 24;
        readonly Dictionary<GameObject, List<GameObject>> _pool = new Dictionary<GameObject, List<GameObject>>();

        GameObject Acquire(Entry e)
        {
            if (!_pool.TryGetValue(e.prefab, out var list)) _pool[e.prefab] = list = new List<GameObject>(8);
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var g = list[i];
                if (g == null) { list.RemoveAt(i); continue; }      // 换场景被销毁
                if (!g.activeSelf) return g;
            }
            if (list.Count >= MaxPerPrefab) return null;
            var go = Instantiate(e.prefab);
            go.SetActive(false);
            PrepareInstance(go, e);
            list.Add(go);
            return go;
        }

        /// <summary>新实例一次性设置：粒子随层级缩放、染色、关掉素材自带镜头震动、播完停用而不是销毁（回池）。</summary>
        static void PrepareInstance(GameObject go, Entry e)
        {
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                // 素材血花只亮 0.25 秒，竖屏远处一闪就没：放慢到约 0.45 秒，看得清爆开
                if (e.key == VfxKey.BloodSplash) main.simulationSpeed = 0.55f;
                if (e.tint != Color.white)
                {
                    var sc = main.startColor;
                    main.startColor = sc.mode == ParticleSystemGradientMode.Color ? new ParticleSystem.MinMaxGradient(sc.color * e.tint) : new ParticleSystem.MinMaxGradient(e.tint);
                }
            }
            DisablePackCameraShake(go);
            bool handled = false;
            foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (c == null || c.GetType().Name != "CFXR_Effect") continue;
                var f = c.GetType().GetField("clearBehavior");
                if (f != null && f.FieldType.IsEnum) { f.SetValue(c, Enum.ToObject(f.FieldType, 1)); handled = true; }   // ClearBehavior.Disable
            }
            if (!handled) go.AddComponent<VfxAutoDisable>();   // 非 CFXR 素材：粒子全部播完后自己停用回池
        }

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
        public static bool Play(VfxKey key, Vector3 pos, float scaleMul = 1f) => Play(key, pos, Quaternion.identity, scaleMul);

        /// <summary>带朝向播放（定向喷溅类特效：如血雾朝镜头喷）。</summary>
        public static bool Play(VfxKey key, Vector3 pos, Quaternion rot, float scaleMul = 1f)
        {
            var lib = Current;
            var e = lib != null ? lib.Find(key) : null;
            if (e == null) return false;
            float now = Time.unscaledTime;
            if (lib._last.TryGetValue(key, out var t) && now - t < e.minInterval) return true;
            lib._last[key] = now;
            return lib.Spawn(e, pos, rot, scaleMul);
        }

        /// <summary>同一帧要连播几份时用（如死亡时多道喷血）：不受最短间隔限频，仍受实例上限约束。</summary>
        public static bool PlayForced(VfxKey key, Vector3 pos, Quaternion rot, float scaleMul = 1f)
        {
            var lib = Current;
            var e = lib != null ? lib.Find(key) : null;
            if (e == null) return false;
            lib._last[key] = Time.unscaledTime;
            return lib.Spawn(e, pos, rot, scaleMul);
        }

        bool Spawn(Entry e, Vector3 pos, Quaternion rot, float scaleMul)
        {
            var lib = this;
            var go = lib.Acquire(e);
            if (go == null) return true;                 // 该特效同时在场的实例已达上限：跳过这一个（不叠程序特效）
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = Vector3.one * (e.scale * scaleMul);
            go.SetActive(true);                           // 粒子 playOnAwake → 重新播放；CFXR 播完自己 SetActive(false) 回池
            return true;
        }
    }
}
