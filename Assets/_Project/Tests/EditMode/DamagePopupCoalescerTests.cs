using System.Collections.Generic;
using NUnit.Framework;
using SOA.Core.Combat;

namespace SOA.Tests
{
    /// <summary>连射跳字合并：同一目标的普通伤害在窗口内累加成一个数字；暴击 / 受伤立即单独弹。</summary>
    public class DamagePopupCoalescerTests
    {
        [Test]
        public void SameTarget_NormalHits_MergeWithinWindow()
        {
            var c = new DamagePopupCoalescer(0.3f);
            var outList = new List<DamagePopupCoalescer.Popup>();
            for (int i = 0; i < 3; i++) Assert.That(c.Add(7, 4.5f, i * 0.12f, false), Is.False);
            c.Flush(0.29f, outList);
            Assert.That(outList, Is.Empty, "窗口未满不弹");
            c.Flush(0.31f, outList);
            Assert.That(outList.Count, Is.EqualTo(1));
            Assert.That(outList[0].amount, Is.EqualTo(13.5f).Within(1e-4));
            Assert.That(c.PendingCount, Is.EqualTo(0));
        }

        [Test]
        public void CritAndUnkeyed_PopImmediately_DifferentTargetsSeparate()
        {
            var c = new DamagePopupCoalescer(0.3f);
            Assert.That(c.Add(7, 20f, 0f, true), Is.True, "暴击立即弹出");
            Assert.That(c.Add(0, 5f, 0f, false), Is.True, "无目标 key 不合并");
            c.Add(1, 4f, 0f, false);
            c.Add(2, 6f, 0.1f, false);
            var outList = new List<DamagePopupCoalescer.Popup>();
            c.Flush(0.35f, outList);
            Assert.That(outList.Count, Is.EqualTo(1), "只有先开窗的目标到期");
            c.FlushKey(2, outList);
            Assert.That(outList.Count, Is.EqualTo(2));
            Assert.That(outList[1].amount, Is.EqualTo(6f).Within(1e-4));
        }
    }
}
