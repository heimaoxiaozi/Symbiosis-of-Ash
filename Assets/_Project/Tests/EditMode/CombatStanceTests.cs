using NUnit.Framework;
using SOA.Core;
using SOA.Core.Combat;

namespace SOA.Tests
{
    public class CombatStanceTests
    {
        [Test]
        public void DefaultsToAiming()
        {
            var sm = new CombatStanceMachine();
            Assert.That(sm.Stance, Is.EqualTo(CombatStance.Aiming));
            Assert.That(sm.IsAiming, Is.True);
            Assert.That(sm.InCover, Is.False);
        }

        [Test]
        public void Toggle_SwitchesAndPublishesOncePerChange()
        {
            var bus = new EventBus();
            int count = 0;
            CombatStance lastFrom = CombatStance.Aiming, lastTo = CombatStance.Aiming;
            bus.Subscribe<StanceChanged>(e => { count++; lastFrom = e.from; lastTo = e.to; });

            var sm = new CombatStanceMachine(bus);
            Assert.That(sm.Toggle(), Is.EqualTo(CombatStance.Cover));
            Assert.That(sm.InCover, Is.True);
            Assert.That(count, Is.EqualTo(1));
            Assert.That(lastFrom, Is.EqualTo(CombatStance.Aiming));
            Assert.That(lastTo, Is.EqualTo(CombatStance.Cover));

            Assert.That(sm.Toggle(), Is.EqualTo(CombatStance.Aiming));
            Assert.That(count, Is.EqualTo(2));
        }

        [Test]
        public void EnterSameStance_DoesNotRepublish()
        {
            var bus = new EventBus();
            int count = 0;
            bus.Subscribe<StanceChanged>(_ => count++);
            var sm = new CombatStanceMachine(bus);

            sm.EnterAiming();          // 已经是 Aiming，不应发事件
            Assert.That(count, Is.EqualTo(0));
            sm.EnterCover();
            sm.EnterCover();           // 重复进入，只发一次
            Assert.That(count, Is.EqualTo(1));
        }
    }
}
