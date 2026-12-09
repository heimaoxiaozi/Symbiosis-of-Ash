using System;
using SOA.Core.Data;

namespace SOA.Core.Combat.UtilityAI
{
    /// <summary>
    /// 单只伙伴对单个候选目标的战场快照。Runtime 每次决策前填充（感知层），Core 只读。
    /// 用数组按 ContextKey 索引，避免字典开销，手机上每帧可评估多次。
    /// </summary>
    public class CombatContext
    {
        static readonly int KeyCount = Enum.GetValues(typeof(ContextKey)).Length;
        readonly float[] _values = new float[KeyCount];

        public int targetId = -1;
        public WhistleCommand whistle = WhistleCommand.None;

        public CombatContext() { Reset(); }

        public void Reset()
        {
            Array.Clear(_values, 0, _values.Length);
            _values[(int)ContextKey.Constant] = 1f;
            targetId = -1;
            whistle = WhistleCommand.None;
        }

        public float this[ContextKey key]
        {
            get => _values[(int)key];
            set { if (key != ContextKey.Constant) _values[(int)key] = value; }
        }

        public CombatContext Set(ContextKey key, float value) { this[key] = value; return this; }
        public CombatContext Set(ContextKey key, bool value) { this[key] = value ? 1f : 0f; return this; }

        public CombatContext WithWhistle(WhistleCommand cmd)
        {
            whistle = cmd;
            this[ContextKey.CommandFocus] = cmd == WhistleCommand.Focus ? 1f : 0f;
            this[ContextKey.CommandRecall] = cmd == WhistleCommand.Recall ? 1f : 0f;
            return this;
        }
    }
}
