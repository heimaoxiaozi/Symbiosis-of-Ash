using System.Collections.Generic;
using NUnit.Framework;
using SOA.Core;

namespace SOA.Tests
{
    /// <summary>RecyclePool / FrameStepList / ChangeGate：特效统一驱动、伤害数字对象池、HUD 文字闸门的规则层。</summary>
    public class FxDriverCoreTests
    {
        sealed class Item { public int id; public bool alive = true; public int steps; public int life; }

        // ---------------- RecyclePool ----------------

        [Test]
        public void Pool_ReusesReturnedItems_InSteadyState()
        {
            int n = 0;
            var pool = new RecyclePool<Item>(() => new Item { id = ++n }, i => i.alive, null, 8);
            var a = pool.Rent(out bool r1);
            Assert.That(r1, Is.False);
            pool.Return(a);
            for (int k = 0; k < 100; k++) { var x = pool.Rent(out bool r); Assert.That(r, Is.True); Assert.That(x, Is.SameAs(a)); pool.Return(x); }
            Assert.That(pool.Created, Is.EqualTo(1), "稳态下借还循环不应再新建");
        }

        [Test]
        public void Pool_SkipsDeadItems()
        {
            int n = 0;
            var pool = new RecyclePool<Item>(() => new Item { id = ++n }, i => i.alive, null, 8);
            var a = pool.Rent(); var b = pool.Rent();
            pool.Return(a); pool.Return(b);
            b.alive = false;                     // 例如换场景时被引擎销毁
            var x = pool.Rent(out bool reused);
            Assert.That(reused, Is.True);
            Assert.That(x, Is.SameAs(a));
            Assert.That(pool.Pooled, Is.EqualTo(0));
        }

        [Test]
        public void Pool_OverflowGoesToOnOverflow()
        {
            var discarded = new List<Item>();
            var pool = new RecyclePool<Item>(() => new Item(), null, discarded.Add, 2);
            var items = new[] { pool.Rent(), pool.Rent(), pool.Rent() };
            foreach (var i in items) pool.Return(i);
            Assert.That(pool.Pooled, Is.EqualTo(2));
            Assert.That(discarded, Is.EqualTo(new[] { items[2] }));
        }

        [Test]
        public void Pool_ReturnNull_IsIgnored()
        {
            var pool = new RecyclePool<Item>(() => new Item(), null, null, 2);
            pool.Return(null);
            Assert.That(pool.Pooled, Is.EqualTo(0));
        }

        // ---------------- FrameStepList ----------------

        static bool StepLife(Item i) { if (i.steps >= i.life) return false; i.steps++; return true; }

        [Test]
        public void StepList_SkipsItemsAddedThisFrame()
        {
            var list = new FrameStepList<Item>();
            var a = new Item { life = 5 };
            list.Add(a, 10);
            list.StepAll(10, StepLife, null);
            Assert.That(a.steps, Is.EqualTo(0), "生成当帧不再推进（与协程一致：启动时已跑过第一段）");
            list.StepAll(11, StepLife, null);
            Assert.That(a.steps, Is.EqualTo(1));
        }

        [Test]
        public void StepList_RemovesFinished_AndCallsOnFinishedAfterRemoval()
        {
            var list = new FrameStepList<Item>();
            var done = new List<Item>();
            var a = new Item { id = 1, life = 1 }; var b = new Item { id = 2, life = 3 };
            list.Add(a, 0); list.Add(b, 0);
            list.StepAll(1, StepLife, x => { done.Add(x); Assert.That(list.Count, Is.LessThan(3)); });
            list.StepAll(2, StepLife, x => done.Add(x));
            Assert.That(done, Is.EqualTo(new[] { a }));
            Assert.That(list.Count, Is.EqualTo(1));
            list.StepAll(3, StepLife, x => done.Add(x));
            list.StepAll(4, StepLife, x => done.Add(x));
            Assert.That(done, Is.EqualTo(new[] { a, b }));
            Assert.That(list.Count, Is.EqualTo(0));
        }

        [Test]
        public void StepList_AddDuringStepOrFinish_IsSafe_AndWaitsOneFrame()
        {
            var list = new FrameStepList<Item>();
            var spawned = new List<Item>();
            var parent = new Item { life = 1 };
            list.Add(parent, 0);
            int frame = 1;
            System.Func<Item, bool> step = i =>
            {
                if (i == parent && i.steps == 0) { var c = new Item { life = 2 }; spawned.Add(c); list.Add(c, frame); }   // 推进中生成新特效（火星）
                return StepLife(i);
            };
            System.Action<Item> finish = i => { if (i == parent) { var c = new Item { life = 1 }; spawned.Add(c); list.Add(c, frame); } };   // 收尾时生成（落点爆闪）
            list.StepAll(frame, step, finish);           // parent 走一步；生成的子项本帧不动
            Assert.That(spawned[0].steps, Is.EqualTo(0));
            frame = 2;
            list.StepAll(frame, step, finish);           // parent 结束 → finish 再生成一个
            Assert.That(spawned.Count, Is.EqualTo(2));
            Assert.That(spawned[0].steps, Is.EqualTo(1));
            Assert.That(spawned[1].steps, Is.EqualTo(0));
            for (frame = 3; frame < 10; frame++) list.StepAll(frame, step, finish);
            Assert.That(list.Count, Is.EqualTo(0), "全部特效最终都要结束，不能残留");
        }

        [Test]
        public void StepList_SteadyState_DoesNotGrowAfterPeak()
        {
            // 模拟连射：每帧生成 3 个寿命 5 帧的火花，跑 1000 帧，活动数稳定在上限附近
            var list = new FrameStepList<Item>();
            var pool = new RecyclePool<Item>(() => new Item(), null, null, 256);
            int peak = 0;
            for (int f = 0; f < 1000; f++)
            {
                list.StepAll(f, StepLife, i => pool.Return(i));
                for (int k = 0; k < 3; k++) { var it = pool.Rent(); it.steps = 0; it.life = 5; list.Add(it, f); }
                if (f > 20) Assert.That(list.Count, Is.LessThanOrEqualTo(peak), "活动数不应持续增长");
                if (f == 20) peak = list.Count;
            }
            Assert.That(pool.Created, Is.LessThanOrEqualTo(peak + 3), "稳态后不再新建对象");
        }

        [Test]
        public void StepList_Clear_DropsWithoutCallbacks()
        {
            var list = new FrameStepList<Item>();
            list.Add(new Item { life = 9 }, 0);
            list.Clear();
            int finished = list.StepAll(1, StepLife, _ => Assert.Fail("Clear 后不应回调"));
            Assert.That(finished, Is.EqualTo(0));
        }

        // ---------------- ChangeGate ----------------

        [Test]
        public void Gate_OnlyFiresWhenKeyChanges()
        {
            var gate = new ChangeGate<Item>();
            var label = new Item();
            Assert.That(gate.Changed(label, 5), Is.True, "第一次必定刷新");
            for (int i = 0; i < 60; i++) Assert.That(gate.Changed(label, 5), Is.False, "同值每帧都不刷新");
            Assert.That(gate.Changed(label, 6), Is.True);
            Assert.That(gate.Changed(label, 6), Is.False);
        }

        [Test]
        public void Gate_TracksOwnersIndependently_AndInvalidate()
        {
            var gate = new ChangeGate<Item>();
            var a = new Item(); var b = new Item();
            gate.Changed(a, 1); gate.Changed(b, 1);
            Assert.That(gate.Changed(a, 1), Is.False);
            Assert.That(gate.Changed(b, 2), Is.True);
            gate.Invalidate(a);
            Assert.That(gate.Changed(a, 1), Is.True);
            Assert.That(gate.Changed(null, 1), Is.False);
        }
    }
}
