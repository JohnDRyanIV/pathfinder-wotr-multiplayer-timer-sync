using System.Collections.Generic;
using FakeItEasy;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using WOTRMultiplayer.Networking.Abstractions;
using WOTRMultiplayer.Networking.Abstractions.ExternalConnections;
using WOTRMultiplayer.Networking.Abstractions.TCP;
using WOTRMultiplayer.Networking.Channels;
using WOTRMultiplayer.Networking.Consuming;
using WOTRMultiplayer.Networking.Messages;

namespace WOTRMultiplayer.Networking.UnitTests
{
    [TestFixture]
    public class NetworkHostConnectionTests
    {
        private INetworkServer _tcp;
        private IExternalConnectionService _p2p;
        private IMessageConsumer _consumer;
        private NetworkHostConnection _host;
        private List<long> _joined;
        private List<long> _left;

        [SetUp]
        public void SetUp()
        {
            _tcp = A.Fake<INetworkServer>();
            _p2p = A.Fake<IExternalConnectionService>();
            _consumer = A.Fake<IMessageConsumer>();
            _host = new NetworkHostConnection(A.Fake<ILogger<NetworkHostConnection>>(), _consumer, _tcp, _p2p);
            _joined = [];
            _left = [];
            _host.OnPlayerConnected = _joined.Add;
            _host.OnPlayerDisconnected = _left.Add;
        }

        [Test]
        public void DisconnectDuringResetCannotPublishStalePlayers()
        {
            _tcp.OnClientConnected(7);
            A.CallTo(() => _consumer.Reset()).Invokes(() => _tcp.OnClientDisconnected(7));
            A.CallTo(() => _tcp.Reset()).Invokes(() => _tcp.OnClientConnected(7));
            _host.Reset();

            Assert.That(_left, Is.Empty);
            Assert.That(_joined, Is.EqualTo(new long[] { 1 }));
            _tcp.OnClientConnected(7);
            _tcp.OnClientDisconnected(7);
            Assert.That(_joined, Is.EqualTo(new long[] { 1, 1 }));
            Assert.That(_left, Is.EqualTo(new long[] { 1 }));
        }

        [Test]
        public void RepeatedChannelCallbacksDoNotAllocateGhostPlayers()
        {
            _tcp.OnClientConnected(12);
            _tcp.OnClientConnected(12);
            _p2p.OnPeerConnected(12, "peer");
            Assert.That(_joined, Is.EqualTo(new long[] { 1, 2 }));
            _tcp.OnClientDisconnected(12);
            _tcp.OnClientDisconnected(12);
            Assert.That(_left, Is.EqualTo(new long[] { 1 }));

            var message = new object();
            _host.Send(2, message);
            A.CallTo(() => _p2p.Send(12, message)).MustHaveHappenedOnceExactly();
            _p2p.OnPeerDisconnected(12, "peer", false);
            Assert.That(_left, Is.EqualTo(new long[] { 1, 2 }));
        }

        [Test]
        public void OnlyRegisteredPeersCanForward()
        {
            var message = A.Fake<IForwardableMessage>();
            NetworkMessageMetadata Packet() => new(NetworkChannelType.TCP, 7, message);
            _tcp.OnMessageReceived(Packet());
            _tcp.OnClientConnected(7);
            _tcp.OnMessageReceived(Packet());
            _tcp.OnClientDisconnected(7);
            _tcp.OnMessageReceived(Packet());
            A.CallTo(() => _tcp.BroadcastExcept(7, message)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _p2p.Broadcast(message)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _consumer.Enqueue(A<NetworkMessageMetadata>.That.Matches(m => m.PlayerId == 1)))
                .MustHaveHappenedOnceExactly();
        }

        [Test]
        public void ResetFailureDoesNotBlockLaterSessions()
        {
            A.CallTo(() => _tcp.Reset()).Throws<System.InvalidOperationException>();
            Assert.Throws<System.InvalidOperationException>(() => _host.Reset());
            _tcp.OnClientConnected(7);
            Assert.That(_joined, Is.EqualTo(new long[] { 1 }));
        }
    }
}
