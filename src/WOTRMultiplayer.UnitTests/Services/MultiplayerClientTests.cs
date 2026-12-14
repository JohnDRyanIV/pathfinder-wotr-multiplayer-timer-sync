using System;
using System.Threading.Tasks;
using WOTRMultiplayer.Entities;
using WOTRMultiplayer.Networking.Messages.Game;
using AutoMapper;
using FakeItEasy;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using WOTRMultiplayer.Abstractions.GameInteraction;
using WOTRMultiplayer.Abstractions.IO;
using WOTRMultiplayer.Abstractions.Random;
using WOTRMultiplayer.Abstractions.Settings;
using WOTRMultiplayer.Config.Mapping;
using WOTRMultiplayer.Networking;
using WOTRMultiplayer.Networking.Abstractions;
using WOTRMultiplayer.Networking.Messages.Lobby;
using WOTRMultiplayer.Services;
using WOTRMultiplayer.UnitTests.FakeRules;

namespace WOTRMultiplayer.UnitTests.Services
{
    [TestFixture]
    public class MultiplayerClientTests
    {
        private MultiplayerClient _multiplayerClient;

        private ILogger<MultiplayerClient> _logger;
        private IGameInteractionService _gameInteractionService;
        private ILevelingInteractionService _levelingInteractionService;
        private IPlayerNotificationService _playerNotificationService;
        private IDialogInteractionService _dialogInteractionService;
        private IGlobalMapInteractionService _globalMapInteractionService;
        private IPingInteractionService _pingInteractionService;
        private ICombatInteractionService _combatInteractionService;
        private IMultiplayerSettingsService _multiplayerSettingsProvider;
        private IFileSystemService _fileSystemService;
        private INetworkClientConnection _networkClient;
        private IValueGenerator _valueGenerator;
        private IMapper _mapper;

        [SetUp]
        public void SetUp()
        {
            _mapper = new MapperConfiguration(x =>
            {
                x.AddProfile<NetworkMessagesProfile>();
            }).CreateMapper();

            _logger = A.Fake<ILogger<MultiplayerClient>>();
            _gameInteractionService = A.Fake<IGameInteractionService>();
            _levelingInteractionService = A.Fake<ILevelingInteractionService>();
            _playerNotificationService = A.Fake<IPlayerNotificationService>();
            _dialogInteractionService = A.Fake<IDialogInteractionService>();
            _globalMapInteractionService = A.Fake<IGlobalMapInteractionService>();
            _pingInteractionService = A.Fake<IPingInteractionService>();
            _combatInteractionService = A.Fake<ICombatInteractionService>();
            _multiplayerSettingsProvider = A.Fake<IMultiplayerSettingsService>();
            _fileSystemService = A.Fake<IFileSystemService>();

            _networkClient = A.Fake<INetworkClientConnection>();
            Fake.GetFakeManager(_networkClient).AddRuleFirst(new NetworkReceiverFakeRule<INetworkConnection>());

            _valueGenerator = A.Fake<IValueGenerator>();

            _multiplayerClient = new MultiplayerClient(
                _logger,
                _gameInteractionService,
                _levelingInteractionService,
                _playerNotificationService,
                _dialogInteractionService,
                _globalMapInteractionService,
                _pingInteractionService,
                _combatInteractionService,
                _multiplayerSettingsProvider,
                _fileSystemService,
                _networkClient,
                _valueGenerator,
                _mapper);
        }

        [Test]
        public void ConcurrentAreaLoadAndReceptionRejectStaleSeedPauseAndDelay()
        {
            var game = _multiplayerClient.Game = new NetworkGame(null)
            {
                LocalPlayerId = 2,
                Stage = NetworkLobbyStage.Playing,
                CurrentArea = new Entities.Area.NetworkArea { Id = "same" },
                ForcedPause = new NetworkForcedPause { Reason = NetworkForcedPauseReason.AreaLoading }
            };
            var area = FakeUtils.GetNetworkReceiverHandler<NotifyAreaLoadingCompleted>(_networkClient);
            var delay = FakeUtils.GetNetworkReceiverHandler<NotifyEnvironmentalDelayFinished>(_networkClient);
            var unpause = FakeUtils.GetNetworkReceiverHandler<NotifyGamePauseEnded>(_networkClient);
            var first = new NotifyAreaLoadingCompleted { AreaId = "same", AreaInstance = 1, AreaSeed = 7 };
            Parallel.Invoke(_multiplayerClient.OnAreaLoaded, () => area(1, first));
            A.CallTo(() => _networkClient.Broadcast(A<ClientAreaLoaded>.That.Matches(m => m.AreaInstance == 1)))
                .MustHaveHappenedOnceExactly();
            unpause(1, new NotifyGamePauseEnded { AreaInstance = 1 });
            Assert.That(game.ForcedPause, Is.Null);

            A.CallTo(() => _gameInteractionService.GetCurrentArea()).Returns(new Entities.Area.NetworkArea { Id = "same" });
            _multiplayerClient.OnAreaLoadingComplete();
            _multiplayerClient.OnAreaLoaded();
            area(1, first);
            Assert.That(_multiplayerClient.SelectEnvironmentalTrack("trap", 4), Is.Null);
            Assert.That(game.CurrentArea.Seed, Is.Zero);
            area(1, new NotifyAreaLoadingCompleted { AreaId = "same", AreaInstance = 2, AreaSeed = 7 });
            unpause(1, new NotifyGamePauseEnded { AreaInstance = 1 });
            Assert.That(game.ForcedPause, Is.Not.Null);
            var run = new object();
            var signal = new NotifyEnvironmentalDelayFinished { DelayId = "fire", AreaSeed = 7, AreaInstance = 1, Sequence = 1 };
            delay(1, signal);
            Assert.That(_multiplayerClient.TickEnvironmentalDelay("fire", run, true, 0, false), Is.False);
            Assert.That(_multiplayerClient.SelectEnvironmentalTrack("trap", 4)?.Sequence, Is.EqualTo(1));
            signal.AreaInstance = 2;
            delay(1, signal);
            area(1, first);
            Assert.That(_multiplayerClient.TickEnvironmentalDelay("fire", run, false, -1, false), Is.True);
            Assert.That(_multiplayerClient.SelectEnvironmentalTrack("trap", 4)?.Sequence, Is.EqualTo(2));
            _multiplayerClient.Reset();
            Assert.That(_multiplayerClient.SelectEnvironmentalTrack("trap", 4), Is.Null);
            delay(1, signal);
            area(1, first);
            Assert.That(_multiplayerClient.TickEnvironmentalDelay("fire", run, false, -1, false), Is.False);
        }

        [Test]
        public void ReconnectIgnoresPriorAreaAndWrongSaveEvenWhenSeedRepeats()
        {
            var area = FakeUtils.GetNetworkReceiverHandler<NotifyAreaLoadingCompleted>(_networkClient);
            var connection = FakeUtils.GetNetworkReceiverHandler<GameServerConnectionSucceeded>(_networkClient);
            var previous = new NotifyAreaLoadingCompleted { AreaInstance = 4, AreaSeed = 7, AreaId = "same" };
            _multiplayerClient.Game = new NetworkGame(null)
            {
                Stage = NetworkLobbyStage.Playing,
                CurrentArea = new Entities.Area.NetworkArea { Id = "same" },
                ForcedPause = new NetworkForcedPause { Reason = NetworkForcedPauseReason.AreaLoading }
            };
            area(1, previous);
            _multiplayerClient.OnAreaLoaded();
            Assert.That(_multiplayerClient.TickEnvironmentalDelay("fire", new object(), true, 0, false), Is.False);
            _networkClient.OnError(new NetworkError(NetworkErrorType.Disconnected));
            Assert.That(_multiplayerClient.TickEnvironmentalDelay("fire", new object(), true, 0, false), Is.True);

            _networkClient.OnConnected(null, null);
            connection(1, new GameServerConnectionSucceeded { ClientPlayerId = 2, AreaInstance = 4 });
            var game = _multiplayerClient.Game;
            game.LoadedSaveSeed = 33;
            game.CurrentArea = new Entities.Area.NetworkArea { Id = "same" };
            game.ForcedPause = new NetworkForcedPause { Reason = NetworkForcedPauseReason.AreaLoading };
            _multiplayerClient.OnAreaLoaded();
            area(1, new NotifyAreaLoadingCompleted { AreaInstance = 4, AreaSeed = 7, AreaId = "same", LoadedSaveSeed = 33 });
            area(1, new NotifyAreaLoadingCompleted { AreaInstance = 5, AreaSeed = 7, AreaId = "same", LoadedSaveSeed = 32 });
            Assert.That(game.CurrentArea.Seed, Is.Zero);
            area(1, new NotifyAreaLoadingCompleted { AreaInstance = 5, AreaSeed = 7, AreaId = "same", LoadedSaveSeed = 33 });
            Assert.That(game.CurrentArea.Seed, Is.EqualTo(7));
        }

        [Test]
        public void Connect_ValidAddress_CallsConnectOnNetworkClient()
        {
            // Arrange
            var host = "192.168.1.1";
            var port = 555;

            // Act
            _multiplayerClient.Connect(host, port);

            // Assert
            A.CallTo(() => _networkClient.ConnectAsync(host, port, A<TimeSpan>.Ignored)).MustHaveHappenedOnceExactly();
        }
    }
}