using System.Collections.Generic;

namespace SOA.Core
{
    /// <summary>
    /// “值变了才重建”闸门：HUD 每帧把要显示的数值压成一个 long key 交进来，
    /// 只有 key 与上次不同才返回 true（调用方这时才拼字符串、写 Text）。避免每帧字符串分配与 Text 重建。
    /// </summary>
    public sealed class ChangeGate<TOwner> where TOwner : class
    {
        readonly Dictionary<TOwner, long> _keys = new Dictionary<TOwner, long>();

        public bool Changed(TOwner owner, long key)
        {
            if (owner == null) return false;
            if (_keys.TryGetValue(owner, out var k) && k == key) return false;
            _keys[owner] = key;
            return true;
        }

        /// <summary>强制下次必定刷新（例如语言切换、控件被重建）。</summary>
        public void Invalidate(TOwner owner) { if (owner != null) _keys.Remove(owner); }

        public void Clear() => _keys.Clear();
    }
}
