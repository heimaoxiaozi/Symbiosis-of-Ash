using System;
using System.Collections.Generic;

namespace SOA.Core
{
    /// <summary>
    /// 通用回收池（纯 C#，表现层的特效精灵 / 伤害数字 / 电弧线条共用）：
    /// Rent 优先取池里仍然有效的对象（isAlive 判定，换场景被引擎销毁的会被跳过），没有才 create；
    /// Return 放回池里，超过容量交给 onOverflow 真正销毁。稳态下不分配。
    /// </summary>
    public sealed class RecyclePool<T> where T : class
    {
        readonly Stack<T> _stack;
        readonly Func<T> _create;
        readonly Func<T, bool> _isAlive;
        readonly Action<T> _onOverflow;
        readonly int _capacity;

        /// <summary>累计新建的数量（测试 / 调试用：稳态下不应持续增长）。</summary>
        public int Created { get; private set; }
        public int Pooled => _stack.Count;
        public int Capacity => _capacity;

        public RecyclePool(Func<T> create, Func<T, bool> isAlive = null, Action<T> onOverflow = null, int capacity = 128)
        {
            _create = create ?? throw new ArgumentNullException(nameof(create));
            _isAlive = isAlive;
            _onOverflow = onOverflow;
            _capacity = Math.Max(0, capacity);
            _stack = new Stack<T>(Math.Min(_capacity, 64));
        }

        /// <summary>取一个对象；reused = true 表示来自池（调用方需要复位状态）。</summary>
        public T Rent(out bool reused)
        {
            while (_stack.Count > 0)
            {
                var item = _stack.Pop();
                if (item != null && (_isAlive == null || _isAlive(item))) { reused = true; return item; }
            }
            reused = false;
            Created++;
            return _create();
        }

        public T Rent() => Rent(out _);

        /// <summary>归还；池满则 onOverflow（通常是 Destroy）。null 忽略。</summary>
        public void Return(T item)
        {
            if (item == null) return;
            if (_stack.Count >= _capacity) { _onOverflow?.Invoke(item); return; }
            _stack.Push(item);
        }

        /// <summary>丢弃池里全部对象（不调用 onOverflow；换场景时引擎已经销毁它们）。</summary>
        public void Clear() => _stack.Clear();
    }
}
