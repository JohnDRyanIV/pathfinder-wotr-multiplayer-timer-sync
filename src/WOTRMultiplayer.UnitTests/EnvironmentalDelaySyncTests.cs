using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using ProtoBuf;
using WOTRMultiplayer.Networking.Messages.Game;
using WOTRMultiplayer.Services;

namespace WOTRMultiplayer.UnitTests
{
    public class EnvironmentalDelaySyncTests
    {
        [Test]
        public void OverlappingRunsCanFinishInReverseOrderWithoutCrossRelease()
        {
            var client = new EnvironmentalDelaySync(7, null);
            var host = Host(7, client.Receive);
            object first = new(), second = new(), a = new(), b = new();
            host.Tick("fire", false, 0, first, starting: true);
            host.Tick("fire", false, 0, second, starting: true);
            client.Tick("fire", false, 0, a, starting: true);
            client.Tick("fire", false, 0, b, starting: true);

            Assert.That(host.Tick("fire", true, 0, second), Is.True);
            Assert.That(client.Tick("fire", true, 0, a), Is.False);
            Assert.That(client.Tick("fire", false, -1, b), Is.True);
            host.Tick("fire", true, 0, first);
            Assert.That(client.Tick("fire", false, -1, a), Is.True);
        }

        [Test]
        public void InterruptedRunDoesNotDonateItsCompletionToRestart()
        {
            var client = new EnvironmentalDelaySync(3, null);
            var host = Host(3, client.Receive);
            object interrupted = new(), restart = new();
            client.Tick("fire", false, 0, interrupted, starting: true);
            host.Tick("fire", true, 0, new object());
            Assert.That(client.Tick("fire", true, 0, restart), Is.False);
            host.Tick("fire", true, 0, new object());
            Assert.That(client.Tick("fire", false, -1, restart), Is.True);
        }

        [Test]
        public void ConcurrentRepeatCallsPublishAndConsumeOnce()
        {
            var sent = new List<NotifyEnvironmentalDelayFinished>();
            var host = Host(7, sent.Add);
            var client = new EnvironmentalDelaySync(7, null);
            object h = new(), c = new();
            Parallel.For(0, 32, _ => Assert.That(host.Tick("trap", true, 0, h), Is.True));
            Assert.That(sent, Has.Count.EqualTo(1));
            Parallel.For(0, 32, _ =>
            {
                client.Receive(sent[0]);
                Assert.That(client.Tick("trap", false, -1, c), Is.True);
            });
            host.Tick("trap", true, 0, new object());
            Assert.That(sent[1].Sequence, Is.EqualTo(2));
            client.Receive(sent[1]);
            Assert.That(client.Tick("trap", false, -1, new object()), Is.True);
        }

        [Test]
        public void ConsecutiveTimeoutsAndDelayedPacketsRejoinAtExactNextRun()
        {
            var client = new EnvironmentalDelaySync(7, null);
            var host = Host(7, client.Receive);
            for (var i = 0; i < 3; i++)
            {
                var run = new object();
                Assert.That(client.Tick("trap", true, 5, run), Is.True);
                Assert.That(client.Tick("trap", false, -1, run), Is.True);
            }
            var next = new object();
            for (var i = 0; i < 3; i++)
            {
                host.Tick("trap", true, 0, new object());
                Assert.That(client.Tick("trap", true, 0, next), Is.False);
            }
            host.Tick("trap", true, 0, new object());
            Assert.That(client.Tick("trap", false, -1, next), Is.True);
        }

        [Test]
        public void SlowClientBuffersExactReleasesAcrossMultipleFastClientTimeouts()
        {
            var slow = new EnvironmentalDelaySync(5, null);
            var fast = new EnvironmentalDelaySync(5, null);
            var sent = new List<NotifyEnvironmentalDelayFinished>();
            var host = Host(5, sent.Add);
            for (var i = 0; i < 12; i++)
            {
                var fastRun = new object();
                Assert.That(fast.Tick("trap", true, 0, fastRun), Is.False);
                if (i < 3)
                    Assert.That(fast.Tick("trap", true, 5, fastRun), Is.True);
                host.Tick("trap", true, 0, new object());
                fast.Receive(sent[i]);
                slow.Receive(sent[i]);
                Assert.That(fast.Tick("trap", false, -1, fastRun), Is.True);
            }
            for (var i = 0; i < 12; i++)
                Assert.That(slow.Tick("trap", false, -1, new object()), Is.True);
            Assert.That(slow.Tick("trap", true, 0, new object()), Is.False);
            Assert.That(fast.Tick("trap", true, 0, new object()), Is.False);
        }

        private static EnvironmentalDelaySync Host(int seed, System.Action<NotifyEnvironmentalDelayFinished> send)
            => new EnvironmentalDelaySync(seed, (id, sequence) => send(new NotifyEnvironmentalDelayFinished
            {
                AreaSeed = seed, DelayId = id, Sequence = sequence
            }));

        [Test]
        public void FasterClientWaitsAndSlowerClientAdvancesOnHostSignal()
        {
            var sent = new List<NotifyEnvironmentalDelayFinished>();
            var host = Host(42, sent.Add);
            var fast = new EnvironmentalDelaySync(42, null);
            var slow = new EnvironmentalDelaySync(42, null);

            var hostRun = new object();
            var fastRun = new object();
            Assert.That(host.Tick("trap", false, -1, hostRun), Is.False);
            Assert.That(sent, Is.Empty);
            Assert.That(fast.Tick("trap", true, 0.1, fastRun), Is.False);
            Assert.That(host.Tick("trap", true, 0, hostRun), Is.True);
            Assert.That(sent, Has.Count.EqualTo(1));

            fast.Receive(Serializer.DeepClone(sent[0]));
            slow.Receive(Serializer.DeepClone(sent[0]));
            Assert.That(fast.Tick("trap", true, 0.2, fastRun), Is.True);
            Assert.That(slow.Tick("trap", false, -2, new object()), Is.True);
        }

        [Test]
        public void ReorderedDuplicatesReleaseOnlyTheCompletedLoopsOfOneTimer()
        {
            var sent = new List<NotifyEnvironmentalDelayFinished>();
            var host = Host(42, sent.Add);
            var client = new EnvironmentalDelaySync(42, null);
            host.Tick("left", true, 0, new object());
            host.Tick("left", true, 0, new object());
            client.Receive(sent[1]);
            client.Receive(sent[0]);
            Assert.That(client.Tick("right", true, 0, new object()), Is.False);
            Assert.That(client.Tick("left", false, -1, new object()), Is.True);
            Assert.That(client.Tick("left", false, -1, new object()), Is.True);
            client.Receive(sent[1]);
            Assert.That(client.Tick("left", true, 0, new object()), Is.False);
        }

        [Test]
        public void ReloadRejectsPreviousAreaAndTimeoutConsumesLateSignal()
        {
            var client = new EnvironmentalDelaySync(43, null);
            var first = new object();
            var second = new object();
            Host(42, client.Receive).Tick("trap", true, 0, new object());
            Assert.That(client.Tick("trap", true, -2, first), Is.False);
            Assert.That(client.Tick("trap", true, 4.99, first), Is.False);
            Assert.That(client.Tick("trap", true, 5, first), Is.True);
            var host = Host(43, client.Receive);
            host.Tick("trap", true, 0, new object());
            Assert.That(client.Tick("trap", true, 0, second), Is.False);
            host.Tick("trap", true, 0, new object());
            Assert.That(client.Tick("trap", true, 0, second), Is.True);
        }
    }
}
