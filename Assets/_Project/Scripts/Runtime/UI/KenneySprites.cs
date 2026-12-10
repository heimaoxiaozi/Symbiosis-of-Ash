using System.Collections.Generic;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// Kenney 素材（CC0）运行时取用：Resources/KenneyUI/*.png（Sprite 导入，ui_frame 已设九宫格边距）。
    /// 缺图时返回 null，调用方回退到 RuntimeSpriteFactory 程序化贴图。
    /// </summary>
    public static class KenneySprites
    {
        static readonly Dictionary<string, Sprite> s_cache = new Dictionary<string, Sprite>();
        static Sprite[] s_puffs, s_flashes, s_smokes;

        public static Sprite Get(string name)
        {
            if (s_cache.TryGetValue(name, out var sp) && sp != null) return sp;
            sp = Resources.Load<Sprite>("KenneyUI/" + name);
            s_cache[name] = sp;
            return sp;
        }

        static Sprite[] Set(ref Sprite[] arr, string prefix, int n)
        {
            if (arr != null && arr.Length > 0 && arr[0] != null) return arr;
            var list = new List<Sprite>(n);
            for (int i = 0; i < n; i++) { var s = Get(prefix + i); if (s != null) list.Add(s); }
            arr = list.ToArray();
            return arr;
        }

        /// <summary>白色烟团（可染任意色）：命中、尘土、碎石烟。</summary>
        public static Sprite RandomPuff() { var a = Set(ref s_puffs, "puff_", 6); return a.Length > 0 ? a[Random.Range(0, a.Length)] : null; }
        /// <summary>亮黄闪光：火力命中、爆裂核心。</summary>
        public static Sprite RandomFlash() { var a = Set(ref s_flashes, "flash_", 3); return a.Length > 0 ? a[Random.Range(0, a.Length)] : null; }
        /// <summary>黑烟：怪物死亡、焦灼。</summary>
        public static Sprite RandomSmoke() { var a = Set(ref s_smokes, "smoke_", 3); return a.Length > 0 ? a[Random.Range(0, a.Length)] : null; }
    }
}
