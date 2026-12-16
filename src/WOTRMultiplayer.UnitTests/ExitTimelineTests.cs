using System;
using System.Collections.Generic;
using NUnit.Framework;
using ProtoBuf;
using WOTRMultiplayer.Entities.Combat;
using WOTRMultiplayer.Networking.Messages.Contracts;

namespace WOTRMultiplayer.UnitTests
{
    public class ExitTimelineTests
    {
        [Test]
        public void OverdueOrderingRequiresMatchingExpiredInstance()
        {
            var wire = Serializer.DeepClone(new NetworkBuff { OverdueTicks = 60000000 });
            var snapshot = new Entities.Units.NetworkBuff { OverdueTicks = wire.OverdueTicks, Id = "buff", CasterId = "mage" };
            var now = TimeSpan.FromSeconds(11);
            var zero = TimeSpan.Zero;
            Assert.That(snapshot.ExistingDuration("buff", "mage", zero, now), Is.EqualTo(TimeSpan.FromSeconds(-6)));
            Assert.That(snapshot.ExistingDuration("other", "mage", zero, now), Is.EqualTo(zero));
            Assert.That(snapshot.ExistingDuration("buff", "other", zero, now), Is.EqualTo(zero));
            Assert.That(snapshot.ExistingDuration("buff", "mage", TimeSpan.FromTicks(1), now), Is.EqualTo(zero));
            Assert.That(snapshot.ExistingDuration("buff", "mage", zero, zero), Is.EqualTo(zero));
            snapshot.TimeLeft = now;
            Assert.That(snapshot.ExistingDuration("buff", "mage", zero, now), Is.EqualTo(now));
            snapshot.TimeLeft = zero;
            foreach (var age in new long?[] { null, -1, 60000001, long.MaxValue })
            {
                snapshot.OverdueTicks = age;
                Assert.That(snapshot.ExistingDuration("buff", "mage", zero, now), Is.EqualTo(zero));
            }
        }

        [TestCase(0L, 0)]
        [TestCase(2970000L, 0)]
        [TestCase(62500001L, 1)]
        [TestCase(120000000L, 2)]
        public void EngagementUsesRelativeAgeAcrossDifferentClockOrigins(long age, int rounds)
        {
            var wire = Serializer.DeepClone(new NetworkUnitEngagement { Rounds = rounds, AgeTicks = age });
            var local = new Entities.Units.NetworkUnitEngagement { Rounds = wire.Rounds, AgeTicks = wire.AgeTicks };
            var now = TimeSpan.FromSeconds(180);
            Assert.That(local.StartAt(now, true), Is.EqualTo(now - TimeSpan.FromTicks(age)));
            var legacy = now - TimeSpan.FromSeconds(rounds);
            Assert.That(local.StartAt(now, false), Is.EqualTo(legacy));
            foreach (var invalid in new long?[] { null, -1, long.MaxValue, age + 60000000 })
            {
                local.AgeTicks = invalid;
                Assert.That(local.StartAt(now, true), Is.EqualTo(legacy));
            }
        }

        [Test]
        public void ExitOriginIsLocalAndEveryInterveningTickRuns()
        {
            long world = 100, peer = 350;
            var host = new ExitTimeline("epoch", () => true, () => world, () => 0);
            var client = new ExitTimeline("epoch", () => true, () => peer, () => 0);
            var callbacks = new Queue<Action>();
            var history = new List<string>();
            world += 2921;
            var attack = Serializer.DeepClone(host.Stamp());
            world += 33;
            var move = Serializer.DeepClone(host.Stamp());
            void Admit(ExitCommandTime time, string action) =>
                client.Admit(time, () => history.Add(action), callbacks.Enqueue, _ => { });
            Admit(attack, "attack");
            Admit(attack, "duplicate");
            Admit(move, "move");
            Assert.That(callbacks.Count, Is.EqualTo(1));
            for (int i = 0; i < 2921; i++)
            {
                callbacks.Dequeue()();
                peer++;
                if (i == 2000) history.Add("expiry");
            }
            Assert.That(history, Is.EqualTo(new[] { "expiry" }));
            callbacks.Dequeue()();
            Assert.That(history, Is.EqualTo(new[] { "expiry", "attack" }));
            peer += 33;
            callbacks.Dequeue()();
            Assert.That(history, Is.EqualTo(new[] { "expiry", "attack", "move" }));
            Assert.That(callbacks, Is.Empty);
        }

        [TestCase("timeout")]
        [TestCase("area")]
        [TestCase("gap")]
        [TestCase("reversal")]
        public void InvalidContinuationStopsInsteadOfReplaying(string fault)
        {
            long wall = 0, clock = 30;
            bool valid = true;
            var timeline = new ExitTimeline("stamp", () => valid, () => clock, () => wall);
            var queue = new Queue<Action>();
            var trace = new List<string>();
            void Submit(int n, int due) => timeline.Admit(new ExitCommandTime
                { Receipt = "stamp", Sequence = n, ElapsedTicks = due },
                () => Assert.Fail("stale command"), queue.Enqueue, trace.Add);
            Submit(1, 100);
            if (fault == "timeout") wall = 5000;
            if (fault == "area") valid = false;
            if (fault == "gap") Submit(3, 150);
            if (fault == "reversal") Submit(2, 50);
            clock += 150;
            queue.Dequeue()();
            Assert.That(trace[0], Does.Contain("stopped"));
            Assert.That(queue, Is.Empty);
        }

        [Test]
        public void LateCommandCannotRewindWorld()
        {
            long now = 12;
            var clock = new ExitTimeline("new", () => true, () => now, () => 0);
            now = 987;
            int ran = 0;
            foreach (var key in new[] { "old", "new", "new" })
                clock.Admit(new ExitCommandTime { Receipt = key, ElapsedTicks = 100, Sequence = 1 },
                    () => ran++, _ => Assert.Fail("late work queued"), _ => { });
            Assert.That(ran, Is.EqualTo(1));
            Assert.That(now, Is.EqualTo(987));
        }
    }
}
