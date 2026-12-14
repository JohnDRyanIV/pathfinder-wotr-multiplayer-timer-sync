using System.Collections.Generic;
using NUnit.Framework;
using ProtoBuf;
using WOTRMultiplayer.Networking.Messages.Game;
using WOTRMultiplayer.Services;

namespace WOTRMultiplayer.UnitTests
{
    public class EnvironmentalDelaySyncTests
    {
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

            Assert.That(host.Tick("trap", false, -1), Is.False);
            Assert.That(sent, Is.Empty);
            Assert.That(fast.Tick("trap", true, 0.1), Is.False);
            Assert.That(host.Tick("trap", true, 0), Is.True);
            Assert.That(sent, Has.Count.EqualTo(1));

            fast.Receive(Serializer.DeepClone(sent[0]));
            slow.Receive(Serializer.DeepClone(sent[0]));
            Assert.That(fast.Tick("trap", true, 0.2), Is.True);
            Assert.That(slow.Tick("trap", false, -2), Is.True);
        }

        [Test]
        public void ReorderedDuplicatesReleaseOnlyTheCompletedLoopsOfOneTimer()
        {
            var sent = new List<NotifyEnvironmentalDelayFinished>();
            var host = Host(42, sent.Add);
            var client = new EnvironmentalDelaySync(42, null);
            host.Tick("left", true, 0);
            host.Tick("left", true, 0);
            client.Receive(sent[1]);
            client.Receive(sent[0]);
            Assert.That(client.Tick("right", true, 0), Is.False);
            Assert.That(client.Tick("left", false, -1), Is.True);
            Assert.That(client.Tick("left", false, -1), Is.True);
            client.Receive(sent[1]);
            Assert.That(client.Tick("left", true, 0), Is.False);
        }

        [Test]
        public void ReloadRejectsPreviousAreaAndTimeoutConsumesLateSignal()
        {
            var client = new EnvironmentalDelaySync(43, null);
            Host(42, client.Receive).Tick("trap", true, 0);
            Assert.That(client.Tick("trap", true, -2), Is.False);
            Assert.That(client.Tick("trap", true, 4.99), Is.False);
            Assert.That(client.Tick("trap", true, 5), Is.True);
            var host = Host(43, client.Receive);
            host.Tick("trap", true, 0);
            Assert.That(client.Tick("trap", true, 0), Is.False);
            host.Tick("trap", true, 0);
            Assert.That(client.Tick("trap", true, 0), Is.True);
        }
    }
}
