using System.Collections.Generic;

namespace SOA.Core.Combat
{
    /// <summary>
    /// 伤害跳字合并（纯 C#）：高射速武器对同一目标的普通伤害，在 window 秒内累加成一个数字再弹出，
    /// 避免一串 “4 4 7 4” 糊满屏幕；暴击 / 弱点 / 角色受伤不合并，立即弹出。
    /// </summary>
    public class DamagePopupCoalescer
    {
        public struct Popup { public int key; public float amount; }

        readonly float _window;
        readonly Dictionary<int, float> _sum = new Dictionary<int, float>();
        readonly Dictionary<int, float> _start = new Dictionary<int, float>();
        readonly List<int> _due = new List<int>();

        public DamagePopupCoalescer(float window = 0.3f) { _window = window > 0f ? window : 0.3f; }

        public float Window => _window;
        public int PendingCount => _sum.Count;

        /// <summary>登记一次伤害。返回 true = 应立即单独弹出（不合并）；false = 已并入待弹出的累计值。</summary>
        public bool Add(int key, float amount, float now, bool immediate)
        {
            if (immediate || key == 0) return true;
            if (_sum.TryGetValue(key, out var s)) { _sum[key] = s + amount; return false; }
            _sum[key] = amount;
            _start[key] = now;
            return false;
        }

        /// <summary>取出窗口已满的累计跳字（目标死亡等可用 FlushKey 提前取出）。</summary>
        public void Flush(float now, List<Popup> into)
        {
            _due.Clear();
            foreach (var kv in _start) if (now - kv.Value >= _window) _due.Add(kv.Key);
            foreach (var k in _due) Take(k, into);
        }

        public void FlushKey(int key, List<Popup> into)
        {
            if (_sum.ContainsKey(key)) Take(key, into);
        }

        void Take(int key, List<Popup> into)
        {
            into.Add(new Popup { key = key, amount = _sum[key] });
            _sum.Remove(key);
            _start.Remove(key);
        }
    }
}
