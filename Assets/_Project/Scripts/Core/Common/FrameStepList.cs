using System;
using System.Collections.Generic;

namespace SOA.Core
{
    /// <summary>
    /// 按帧推进的活动列表（特效统一驱动用，代替“每个特效一个协程”）：
    ///  · Add 时记下当前帧号；StepAll 跳过本帧刚加入的项——与协程“启动当帧已执行第一段、下一帧才继续”的时序一致；
    ///  · step 返回 false 的项用“末项换位”移除（O(1)，不保序），移除之后才调用 onFinished，
    ///    所以 onFinished / step 里再 Add 新项是安全的（新项本帧不推进）。
    /// 稳态下不分配：内部 List 只增长到峰值；step / onFinished 委托由调用方缓存。
    /// </summary>
    public sealed class FrameStepList<T> where T : class
    {
        readonly List<T> _items = new List<T>(64);
        readonly List<int> _frames = new List<int>(64);

        public int Count => _items.Count;
        public T this[int i] => _items[i];

        public void Add(T item, int frame)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            _items.Add(item);
            _frames.Add(frame);
        }

        /// <summary>推进所有“早于本帧加入”的项。返回本次结束（移除）的数量。</summary>
        public int StepAll(int frame, Func<T, bool> step, Action<T> onFinished)
        {
            int finished = 0;
            for (int i = 0; i < _items.Count;)
            {
                if (_frames[i] == frame) { i++; continue; }
                var item = _items[i];
                bool keep;
                try { keep = step(item); }
                catch { RemoveAtSwap(i); finished++; throw; }   // 出错的项直接丢掉，免得每帧重复抛异常
                if (keep) { i++; continue; }
                RemoveAtSwap(i);
                finished++;
                onFinished?.Invoke(item);
            }
            return finished;
        }

        void RemoveAtSwap(int i)
        {
            int last = _items.Count - 1;
            _items[i] = _items[last];
            _frames[i] = _frames[last];
            _items.RemoveAt(last);
            _frames.RemoveAt(last);
        }

        /// <summary>清空（不回调）：换场景、驱动器被销毁时用，与协程随宿主一起停止的行为一致。</summary>
        public void Clear() { _items.Clear(); _frames.Clear(); }
    }
}
