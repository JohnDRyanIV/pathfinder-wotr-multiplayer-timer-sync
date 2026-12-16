using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using FakeItEasy;
using Kingmaker.GameModes;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using WOTRMultiplayer.Abstractions.GameInteraction;
using WOTRMultiplayer.Abstractions.Hashing;
using WOTRMultiplayer.Abstractions.IO;
using WOTRMultiplayer.Abstractions.Random;
using WOTRMultiplayer.Abstractions.Settings;
using WOTRMultiplayer.Config.Mapping;
using WOTRMultiplayer.Entities;
using WOTRMultiplayer.Entities.Combat;
using WOTRMultiplayer.Entities.Combat.Crusades;
using WOTRMultiplayer.Entities.Content;
using WOTRMultiplayer.Entities.Items;
using WOTRMultiplayer.Entities.Settings;
using WOTRMultiplayer.Networking;
using WOTRMultiplayer.Networking.Abstractions;
using WOTRMultiplayer.Networking.Configuration;
using WOTRMultiplayer.Networking.Messages.Game;
using WOTRMultiplayer.Networking.Messages.Lobby;
using WOTRMultiplayer.Services;
using WOTRMultiplayer.Services.Random;
using WOTRMultiplayer.UnitTests.FakeRules;

namespace WOTRMultiplayer.UnitTests.Services
{
    [TestFixture]
    public class MultiplayerHostTests
    {
        private MultiplayerHost _multiplayerHost;

        private ILogger<MultiplayerHost> _logger;
        private IGameInteractionService _gameInteractionService;
        private ILevelingInteractionService _levelingInteractionService;
        private IPlayerNotificationService _playerNotificationService;
        private IDialogInteractionService _dialogInteractionService;
        private IGlobalMapInteractionService _globalMapInteractionService;
        private IPingInteractionService _pingInteractionService;
        private ICombatInteractionService _combatInteractionService;
        private IMultiplayerSettingsService _multiplayerSettingsProvider;
        private IFileSystemService _fileSystemService;
        private IHashService _hashService;
        private INetworkHostConnection _networkServer;
        private IValueGenerator _valueGenerator;
        private IMapper _mapper;

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void RemoteDeathReleasesOnlyItsOriginalTurn(bool betweenTurns, bool replacedCombat)
        {
            var original = new NetworkCombatTurn { UnitId = "actor", LockCounter = 1 };
            var next = new NetworkCombatTurn { UnitId = "actor", LockCounter = 2 };
            var combat = new NetworkCombat { Turn = betweenTurns ? null : original };
            var game = _multiplayerHost.Game = new NetworkGame(null) { Combat = combat };
            var player = new NetworkPlayer(2);
            game.Players.Add(player);
            A.CallTo(() => _multiplayerSettingsProvider.GetSettings()).Returns(new NetworkMultiplayerSettings());
            A.CallTo(() => _combatInteractionService.IsRiderActive()).Invokes(() =>
            {
                if (replacedCombat) game.Combat = new NetworkCombat();
                game.Combat.Turn = next;
            }).Returns(false);
            var receive = FakeUtils.GetNetworkReceiverHandler<NotifyUnitKilled>(_networkServer);
            receive(2, new NotifyUnitKilled { PlayerId = 2, UnitId = "victim" });
            Assert.That(game.Combat.Turn, Is.SameAs(next));
            Assert.That(next.LockCounter, Is.EqualTo(2));
            Assert.That(original.LockCounter, Is.EqualTo(1));
            var kill = A.CallTo(() => _combatInteractionService.KillUnit(player, "victim"));
            if (replacedCombat) kill.MustNotHaveHappened();
            else kill.MustHaveHappenedOnceExactly();
        }

        [Test]
        public void RemoteDeathDuringKillCannotResetReusedRiderId()
        {
            var original = new NetworkCombatTurn { UnitId = "actor" };
            var next = new NetworkCombatTurn { UnitId = "actor", LockCounter = 1 };
            var combat = new NetworkCombat { Turn = original };
            var game = _multiplayerHost.Game = new NetworkGame(null) { Combat = combat };
            var player = new NetworkPlayer(2);
            game.Players.Add(player);
            A.CallTo(() => _multiplayerSettingsProvider.GetSettings()).Returns(new NetworkMultiplayerSettings());
            var held = 0;
            A.CallTo(() => _combatInteractionService.KillUnit(player, "actor")).Invokes(() =>
            {
                held = original.LockCounter;
                combat.Turn = next;
            }).Returns(true);
            FakeUtils.GetNetworkReceiverHandler<NotifyUnitKilled>(_networkServer)(2,
                new NotifyUnitKilled { PlayerId = 2, UnitId = "actor" });
            Assert.That(held, Is.EqualTo(1));
            Assert.That(original.LockCounter, Is.Zero);
            Assert.That(combat.Turn, Is.SameAs(next));
            Assert.That(next.LockCounter, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MechanicalCapabilityIsKnownBeforeFirstRound(bool legacy)
        {
            var combat = new NetworkCombat { Stage = NetworkCombatStage.Finalizing, Seed = 72 };
            var game = _multiplayerHost.Game = new NetworkGame(null) { Combat = combat };
            var init = FakeUtils.GetNetworkReceiverHandler<ClientCombatInitializationCompleted>(_networkServer);
            init(2, new ClientCombatInitializationCompleted { MechanicalStamp = "stale" });
            Assert.That(combat.PlayersFinishedStartupSequence, Is.Empty);
            init(2, ProtoBuf.Serializer.DeepClone(new ClientCombatInitializationCompleted
            {
                MechanicalStamp = legacy ? null : combat.Events.Stamp(game)
            }));
            Assert.That(combat.PlayersFinishedStartupSequence.ContainsKey(2), Is.True);
            combat.Stage = NetworkCombatStage.Running;
            var effect = new Entities.AreaEffects.NetworkAreaEffect { Id = "cloud", RoundAction = new() };
            Assert.That(_multiplayerHost.OnAreaEffectTriggered(effect), Is.True);
            Assert.That(effect.Recording, Is.EqualTo(!legacy));
            Assert.That(combat.TriggeredAreaEffects.Contains(effect), Is.EqualTo(legacy));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FullAttackRequiresEveryPeerAndStopsAtTurnReplacement(bool both)
        {
            var combat = new NetworkCombat { Stage = NetworkCombatStage.Finalizing, Seed = 72 };
            var game = _multiplayerHost.Game = new NetworkGame(null)
            {
                Stage = NetworkLobbyStage.Playing, Combat = combat, LocalPlayerId = NetworkConstants.HostPlayerId
            };
            var init = FakeUtils.GetNetworkReceiverHandler<ClientCombatInitializationCompleted>(_networkServer);
            foreach (var id in new long[] { NetworkConstants.HostPlayerId, 1, 2 })
            {
                game.Players.Add(new NetworkPlayer(id) { LobbySyncStatus = NetworkLobbySyncStatus.Succeed });
                if (id != NetworkConstants.HostPlayerId)
                    init(id, new ClientCombatInitializationCompleted
                    {
                        MechanicalStamp = combat.Events.Stamp(game), FullAttackDecisions = id == 1 || both
                    });
            }

            combat.Stage = NetworkCombatStage.Running;
            var turn = combat.Turn = new NetworkCombatTurn { Stage = NetworkCombatTurnStage.StartSynchronization, UnitId = "balor" };
            combat.PlayersNextTurnInitialization[turn.UnitId] = new HashSet<long>(game.Players.Select(p => p.Id));
            combat.PlayersNextTurnSynchronization[turn.UnitId] = new HashSet<long> { NetworkConstants.HostPlayerId, 1 };
            var ready = FakeUtils.GetNetworkReceiverHandler<ClientCombatTurnStartSynchronized>(_networkServer);
            ready(2, new ClientCombatTurnStartSynchronized { UnitId = turn.UnitId, MechanicalStamp = combat.Events.Stamp(game) });
            A.CallTo(() => _networkServer.Broadcast(A<NotifyCombatTurnStarted>.That.Matches(m => m.FullAttackDecisions == both)))
                .MustHaveHappenedOnceExactly();
            Assert.That(_multiplayerHost.AttackTurn != null, Is.EqualTo(both));
            if (!both)
                return;

            var seq = turn.Attacks.Begin("first", 7);
            seq.Send(1, "next", true);
            combat.Turn = new NetworkCombatTurn();
            seq.Send(2, "stale");
            foreach (var id in new long[] { 1, 2 })
                A.CallTo(() => _networkServer.Send(id, A<NotifyFullAttackDecision>._)).MustHaveHappenedOnceExactly();
        }

        [Test]
        public void MechanicalRoundCapturesAreIndependentAndSeededBeforeTheTurn()
        {
            var combat = new NetworkCombat { Stage = NetworkCombatStage.Running, Seed = 777 };
            var game = _multiplayerHost.Game = new NetworkGame(null) { Combat = combat, AreaInstance = 6 };
            foreach (var id in new[] { "a", "b", "a" })
            {
                var area = new Entities.AreaEffects.NetworkAreaEffect
                {
                    Id = id, RoundAction = new() { SourceId = id, Kind = 1, BlueprintId = "spell" }
                };
                Assert.That(_multiplayerHost.OnAreaEffectTriggered(area), Is.True);
                Assert.That(area.Recording, Is.True);
                Assert.That(area.RoundCombatSeed, Is.EqualTo(777));
                area.Recording = false;
            }
            Assert.That(combat.TriggeredAreaEffects, Is.Empty);
            combat.Turn = new NetworkCombatTurn { UnitId = "next", Stage = NetworkCombatTurnStage.StartSynchronization };
            var before = combat.Events.Stamp(game);
            var ready = FakeUtils.GetNetworkReceiverHandler<ClientCombatTurnStarted>(_networkServer);
            ready(2, new ClientCombatTurnStarted { UnitId = "next" });
            Assert.That(combat.Events.LegacyPeers, Is.Empty);
            Assert.That(combat.PlayersNextTurnInitialization, Is.Empty);
            var batch = combat.Events.Drain(game);
            Assert.That(batch.Events.Select(e => e.SourceId), Is.EqualTo(new[] { "a", "b", "a" }));
            var receive = FakeUtils.GetNetworkReceiverHandler<ClientCombatTurnStartSynchronized>(_networkServer);
            receive(2, new ClientCombatTurnStartSynchronized { UnitId = "next", MechanicalStamp = before });
            Assert.That(combat.PlayersNextTurnSynchronization, Is.Empty);
        }

        [Test]
        public void OpeningAreaEffectKeepsHostSeedThroughInitializationMessage()
        {
            var combat = new NetworkCombat();
            _multiplayerHost.Game = new NetworkGame(null) { Combat = combat };
            var effect = new Entities.AreaEffects.NetworkAreaEffect { Id = "gaze" };
            Assert.That(_multiplayerHost.OnAreaEffectTriggered(effect), Is.True);
            Assert.That(effect.OpeningSeedId, Does.Contain("CombatSeed=0,"));

            combat.Seed = 43607484;
            var message = new NotifyCombatInitializationRequired
            {
                CombatSeed = combat.Seed,
                TriggeredAreaEffects = _mapper.Map<List<Networking.Messages.Contracts.NetworkAreaEffect>>(combat.TriggeredAreaEffects)
            };
            var copy = ProtoBuf.Serializer.DeepClone(message);
            var replay = _mapper.Map<Entities.AreaEffects.NetworkAreaEffect>(copy.TriggeredAreaEffects.Single());
            Assert.That(replay.OpeningSeedId, Is.EqualTo(effect.OpeningSeedId));
            Assert.That(copy.CombatSeed, Is.EqualTo(43607484));

            combat.IsStarted = true;
            var later = new Entities.AreaEffects.NetworkAreaEffect { Id = "later" };
            Assert.That(_multiplayerHost.OnAreaEffectTriggered(later), Is.True);
            Assert.That(later.OpeningSeedId, Is.Null);
        }

        [Test]
        public void EndBarrierRejectsPreviousTurnOfSameUnit()
        {
            var turn = ThreePlayerTurn(NetworkCombatTurnStage.EndSynchronization);
            turn.SnapshotStamp = "1/2/3/4";
            turn.Seed = 12;
            var ack = new ClientCombatTurnEndSynchronized { PlayerId = 1, UnitId = turn.UnitId, TurnStamp = turn.EndStamp };
            var ready = FakeUtils.GetNetworkReceiverHandler<ClientCombatTurnEndSynchronized>(_networkServer);
            turn.Seed = 13;
            ready(1, ProtoBuf.Serializer.DeepClone(ack));
            Assert.That(turn.PlayersEndTurnSynchronization, Is.Empty);
            ack.TurnStamp = turn.EndStamp;
            ready(1, ProtoBuf.Serializer.DeepClone(ack));
            Assert.That(turn.PlayersEndTurnSynchronization, Does.Contain(1L));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TurnEndGuardRequiresOutstandingDeadUnitCorrection(bool replaced)
        {
            var turn = ThreePlayerTurn(NetworkCombatTurnStage.Starting);
            var game = _multiplayerHost.Game;
            var combat = game.Combat;
            Func<bool> begin = null;
            A.CallTo(() => _combatInteractionService.KillUnitAndResetTurnAsync(A<NetworkPlayer>._, turn.UnitId, A<Func<bool>>._))
                .Invokes((NetworkPlayer player, string unitId, Func<bool> guard) => begin = guard);
            var respond = FakeUtils.GetNetworkReceiverHandler<ClientInvalidUnitTurnStartRequested>(_networkServer);
            var message = new ClientInvalidUnitTurnStartRequested { UnitId = turn.UnitId, MechanicalStamp = combat.Events.Stamp(game) };
            respond(1, message);
            Assert.That(begin == null, Is.True);
            turn.PendingOrderCorrections.Add(1);
            respond(1, new ClientInvalidUnitTurnStartRequested { UnitId = turn.UnitId, MechanicalStamp = "old" });
            Assert.That(begin == null, Is.True);
            respond(1, ProtoBuf.Serializer.DeepClone(message));
            respond(1, message);
            Assert.That(combat.Turn, Is.SameAs(turn));
            A.CallTo(() => _combatInteractionService.KillUnitAndResetTurnAsync(A<NetworkPlayer>._, turn.UnitId, A<Func<bool>>._))
                .MustHaveHappenedOnceExactly();
            var replacement = new NetworkCombatTurn { UnitId = turn.UnitId, Stage = turn.Stage };
            if (replaced)
                combat.Turn = replacement;
            Assert.That(begin(), Is.EqualTo(!replaced));
            Assert.That(combat.Turn, Is.SameAs(replaced ? replacement : null));
            Assert.That(begin(), Is.False);
        }

        [TestCase("all")]
        [TestCase("mixed")]
        [TestCase("unfinished")]
        [TestCase("disabled")]
        [NonParallelizable]
        public void ExitRoundsOnlyPublishCompletedNegotiatedCaptures(string mode)
        {
            const string flag = "WOTR_EXPERIMENT_EXIT";
            var previous = Environment.GetEnvironmentVariable(flag);
            try
            {
                Environment.SetEnvironmentVariable(flag, mode == "disabled" ? null : "1");
                ThreePlayerTurn(NetworkCombatTurnStage.Starting);
                var combat = _multiplayerHost.Game.Combat;
                combat.Events.ExitPeers.Add(1);
                if (mode != "mixed") combat.Events.ExitPeers.Add(2);
                var capture = new Entities.AreaEffects.NetworkAreaEffect
                {
                    Id = "area", Recording = mode == "unfinished",
                    RoundAction = new Networking.Messages.Contracts.MechanicalEvent
                    {
                        Kind = Networking.Messages.Contracts.MechanicalEvent.AreaRound, SourceId = "area",
                        BlueprintId = "b21bc337e2beaa74b8823570cd45d6dd", Targets = ["mage"]
                    }
                };
                combat.Events.Record(capture.RoundAction, capture);
                Assert.That(_multiplayerHost.ClosingTurnReserved(), Is.False);
                combat.ExitAnnounced = true;
                Assert.That(_multiplayerHost.ClosingTurnReserved(), Is.EqualTo(mode == "all"));
                combat.ExitAnnounced = false;
                _multiplayerHost.CombatEnded();
                Assert.That(_multiplayerHost.ClosingTurnReserved(), Is.False);
                Assert.That(_multiplayerHost.Game.Combat, Is.Null);
                foreach (long id in new long[] { 1, 2 })
                {
                    var call = A.CallTo(() => _networkServer.Send(id, A<NotifyCombatExitRounds>._));
                    if (mode == "all") call.MustHaveHappenedOnceExactly();
                    else call.MustNotHaveHappened();
                }
            }
            finally { Environment.SetEnvironmentVariable(flag, previous); }
        }

        private NetworkCombatTurn ThreePlayerTurn(NetworkCombatTurnStage stage)
        {
            A.CallTo(() => _combatInteractionService.PostTurnCheck(A<Action>._))
                .Invokes((Action check) => check());
            var turn = new NetworkCombatTurn { Stage = stage, UnitId = "regill" };
            var combat = new NetworkCombat { Stage = NetworkCombatStage.Running, Seed = 72, Turn = turn };
            var game = _multiplayerHost.Game = new NetworkGame(null)
            {
                Stage = NetworkLobbyStage.Playing, Combat = combat, LocalPlayerId = NetworkConstants.HostPlayerId
            };
            foreach (var id in new long[] { NetworkConstants.HostPlayerId, 1, 2 })
                game.Players.Add(new NetworkPlayer(id) { Name = $"player{id}", IsHost = id == NetworkConstants.HostPlayerId,
                    LobbySyncStatus = NetworkLobbySyncStatus.Succeed });
            return turn;
        }

        [TestCase(1)]
        [TestCase(2)]
        public void EndBarrierTracksRemainingPlayersAfterDisconnect(long leaving)
        {
            var turn = ThreePlayerTurn(NetworkCombatTurnStage.EndSynchronization);
            turn.PlayersEndTurnInitialization.UnionWith([NetworkConstants.HostPlayerId, 1, 2]);
            turn.PlayersEndTurnSynchronization.UnionWith([NetworkConstants.HostPlayerId, 1]);
            _networkServer.OnPlayerDisconnected(leaving);

            var ready = FakeUtils.GetNetworkReceiverHandler<ClientCombatTurnEndSynchronized>(_networkServer);
            if (leaving == 1)
            {
                ready(1, new ClientCombatTurnEndSynchronized { PlayerId = 1, UnitId = turn.UnitId });
                ready(2, new ClientCombatTurnEndSynchronized { PlayerId = 2, UnitId = "stale" });
                Assert.That(turn.Stage, Is.EqualTo(NetworkCombatTurnStage.EndSynchronization));
                ready(2, new ClientCombatTurnEndSynchronized { PlayerId = 2, UnitId = turn.UnitId });
            }
            Assert.That(turn.Stage, Is.EqualTo(NetworkCombatTurnStage.Ended));
            ready(3 - leaving, new ClientCombatTurnEndSynchronized { PlayerId = 3 - leaving, UnitId = turn.UnitId });
            A.CallTo(() => _networkServer.Broadcast(A<NotifyCombatTurnEnded>._)).MustHaveHappenedOnceExactly();
        }

        [Test]
        public void EndBarrierCannotReuseDepartedAcknowledgment()
        {
            var turn = ThreePlayerTurn(NetworkCombatTurnStage.EndSynchronization);
            turn.PlayersEndTurnInitialization.UnionWith([NetworkConstants.HostPlayerId, 1, 2]);
            turn.PlayersEndTurnSynchronization.UnionWith([NetworkConstants.HostPlayerId, 99]);
            var ready = FakeUtils.GetNetworkReceiverHandler<ClientCombatTurnEndSynchronized>(_networkServer);
            ready(1, new ClientCombatTurnEndSynchronized { PlayerId = 1, UnitId = turn.UnitId });
            Assert.That(turn.Stage, Is.EqualTo(NetworkCombatTurnStage.EndSynchronization));
            ready(2, new ClientCombatTurnEndSynchronized { PlayerId = 2, UnitId = turn.UnitId });
            Assert.That(turn.Stage, Is.EqualTo(NetworkCombatTurnStage.Ended));
        }

        [Test]
        public void DisconnectBarrierCallbackCannotAdvanceReplacementTurn()
        {
            var turn = ThreePlayerTurn(NetworkCombatTurnStage.Ending);
            Action queued = null;
            A.CallTo(() => _combatInteractionService.PostTurnCheck(A<Action>._))
                .Invokes((Action check) => queued = check);
            _networkServer.OnPlayerDisconnected(2);
            var next = _multiplayerHost.Game.Combat.Turn = new NetworkCombatTurn
            {
                Stage = turn.Stage, UnitId = turn.UnitId,
                PlayersEndTurnInitialization = [NetworkConstants.HostPlayerId, 1]
            };
            Assert.That(queued, Is.Not.Null);
            queued();
            Assert.That(next.Stage, Is.EqualTo(NetworkCombatTurnStage.Ending));
            A.CallTo(() => _combatInteractionService.GetUnitsInCombat()).MustNotHaveHappened();
        }

        [Test]
        public void StartBarrierResumesAfterLastMissingPlayerLeaves()
        {
            var turn = ThreePlayerTurn(NetworkCombatTurnStage.StartSynchronization);
            var combat = _multiplayerHost.Game.Combat;
            combat.PlayersNextTurnInitialization[turn.UnitId] = [NetworkConstants.HostPlayerId, 1, 2];
            combat.PlayersNextTurnSynchronization[turn.UnitId] = [NetworkConstants.HostPlayerId, 1];
            _networkServer.OnPlayerDisconnected(2);
            Assert.That(turn.Stage, Is.EqualTo(NetworkCombatTurnStage.Playing));
            A.CallTo(() => _networkServer.Broadcast(A<NotifyCombatTurnStarted>._)).MustHaveHappenedOnceExactly();
        }

        [SetUp]
        public void SetUp()
        {
            _mapper = new MapperConfiguration(x =>
            {
                x.AddProfile<NetworkingProfile>();
                x.AddProfile<NetworkMessagesProfile>();
            }).CreateMapper();

            _logger = A.Fake<ILogger<MultiplayerHost>>();
            _gameInteractionService = A.Fake<IGameInteractionService>();
            _levelingInteractionService = A.Fake<ILevelingInteractionService>();
            _playerNotificationService = A.Fake<IPlayerNotificationService>();
            _dialogInteractionService = A.Fake<IDialogInteractionService>();
            _globalMapInteractionService = A.Fake<IGlobalMapInteractionService>();
            _pingInteractionService = A.Fake<IPingInteractionService>();
            _combatInteractionService = A.Fake<ICombatInteractionService>();
            _multiplayerSettingsProvider = A.Fake<IMultiplayerSettingsService>();
            _fileSystemService = A.Fake<IFileSystemService>();
            _hashService = A.Fake<IHashService>();

            _networkServer = A.Fake<INetworkHostConnection>();
            Fake.GetFakeManager(_networkServer).AddRuleFirst(new NetworkReceiverFakeRule<INetworkConnection>());

            _valueGenerator = A.Fake<IValueGenerator>();

            _multiplayerHost = new MultiplayerHost(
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
                _networkServer,
                _valueGenerator,
                _hashService,
                _mapper);
        }

        [Test]
        public void TurnSpeedRequiresCurrentSyncedSenderAndDeduplicatesRequests()
        {
            var turn = new NetworkCombatTurn { Stage = NetworkCombatTurnStage.Playing, Seed = 72, UnitId = "archer" };
            var game = _multiplayerHost.Game = new NetworkGame(null)
            {
                LocalPlayerId = NetworkConstants.HostPlayerId, Stage = NetworkLobbyStage.Playing,
                Combat = new NetworkCombat { Stage = NetworkCombatStage.Running, Turn = turn }
            };
            game.Players.Add(new NetworkPlayer(2) { LobbySyncStatus = NetworkLobbySyncStatus.Succeed });
            game.Players.Add(new NetworkPlayer(3) { LobbySyncStatus = NetworkLobbySyncStatus.Succeed });
            var receive = FakeUtils.GetNetworkReceiverHandler<NotifyTurnSpeedUp>(_networkServer);
            var request = new NotifyTurnSpeedUp { UnitId = "archer", TurnSeed = 72 };
            receive(99, request);
            receive(2, new NotifyTurnSpeedUp { UnitId = "archer", TurnSeed = 71 });
            receive(2, new NotifyTurnSpeedUp { UnitId = "mage", TurnSeed = 72 });
            Assert.That(_multiplayerHost.IsTurnAccelerated, Is.False);
            Parallel.Invoke(() => receive(2, request), () => receive(3, request), _multiplayerHost.RequestTurnSpeedUp);
            Assert.That(_multiplayerHost.IsTurnAccelerated, Is.True);
            A.CallTo(() => _networkServer.Broadcast(A<NotifyTurnSpeedUp>.That.Matches(m => m.Window == 0)))
                .MustHaveHappenedOnceExactly();
            _multiplayerHost.StopTurnSpeedUp();
            receive(3, request);
            Assert.That(_multiplayerHost.IsTurnAccelerated, Is.False);
            _multiplayerHost.RequestTurnSpeedUp();
            Assert.That(_multiplayerHost.IsTurnAccelerated, Is.True);
            A.CallTo(() => _networkServer.Broadcast(A<NotifyTurnSpeedUp>.That.Matches(m => m.Window == 1)))
                .MustHaveHappenedOnceExactly();
            game.Combat = null;
            Assert.That(_multiplayerHost.IsTurnAccelerated, Is.False);
        }

        [Test]
        public void AreaReadyCannotRaceSeedOrReusePreviousAcknowledgments()
        {
            var game = _multiplayerHost.Game = new NetworkGame(null)
            {
                SessionSeed = -12,
                LocalPlayerId = 1,
                Stage = NetworkLobbyStage.Playing,
                CurrentArea = new Entities.Area.NetworkArea { Id = "same" },
                ForcedPause = new NetworkForcedPause { Reason = NetworkForcedPauseReason.AreaLoading }
            };
            game.Players.Add(new NetworkPlayer(1) { LobbySyncStatus = NetworkLobbySyncStatus.Succeed });
            game.Players.Add(new NetworkPlayer(2) { LobbySyncStatus = NetworkLobbySyncStatus.Succeed });
            game.ForcedPause.ReadyPlayers.Add(2);
            A.CallTo(() => _valueGenerator.GetRandom(IdentifierLifetime.Area, A<string>._)).Returns(new System.Random(123));
            var ready = FakeUtils.GetNetworkReceiverHandler<ClientAreaLoaded>(_networkServer);
            Parallel.Invoke(_multiplayerHost.OnAreaLoaded, _multiplayerHost.OnAreaLoaded,
                () => ready(2, new ClientAreaLoaded { AreaInstance = 0 }));
            var message = Fake.GetCalls(_networkServer).SelectMany(c => c.Arguments)
                .OfType<NotifyAreaLoadingCompleted>().Single();
            Assert.That(message.AreaSeed, Is.EqualTo(game.CurrentArea.Seed).And.Not.Zero);
            Assert.That(message.AreaInstance, Is.EqualTo(game.AreaInstance));
            Assert.That(game.ForcedPause.IsLifting, Is.False);
            var pause = game.ForcedPause;
            var replacement = new NetworkForcedPause { Reason = NetworkForcedPauseReason.AreaLoading };
            // Queue the real ContinueWith behind this load on the same exclusive
            // scheduler. Replace the pause before the continuation can execute.
            var scheduler = new ConcurrentExclusiveSchedulerPair();
            Task.Factory.StartNew(() =>
            {
                ready(2, new ClientAreaLoaded { AreaInstance = message.AreaInstance });
                Assert.That(pause.IsLifting, Is.True);
                game.ForcedPause = replacement;
            }, default, TaskCreationOptions.None, scheduler.ExclusiveScheduler).GetAwaiter().GetResult();
            scheduler.Complete();
            Assert.That(scheduler.Completion.Wait(TimeSpan.FromSeconds(5)), Is.True);
            Assert.That(game.ForcedPause, Is.SameAs(replacement));
            A.CallTo(() => _gameInteractionService.SetPause(false)).MustNotHaveHappened();
            A.CallTo(() => _networkServer.Broadcast(A<NotifyGamePauseEnded>._)).MustNotHaveHappened();
        }

        [Test]
        public void Create_NonEmptySavePathAndGameId_StartsTcpServer()
        {
            // Arrange
            var startUp = new NetworkGameStartUp() { SavePath = Guid.NewGuid().ToString(), IsNewGameSequence = false };
            var gameId = Guid.NewGuid().ToString();
            var settings = new NetworkMultiplayerSettings { Host = "*", UseIPv6 = true, HostPortRangeStart = 123, HostPortRangeEnd = 1234, NetworkAwaiterTimeout = TimeSpan.FromMinutes(1) };
            A.CallTo(() => _multiplayerSettingsProvider.GetSettings()).Returns(settings);

            // Act
            _multiplayerHost.Create(gameId, null, null, startUp);

            // Assert
            A.CallTo(() => _networkServer.HostTcpServer(A<NetworkServerConfiguration>.That.Matches(x => IsSameConfiguration(x, settings))))
                .MustHaveHappenedOnceExactly();
        }

        [Test]
        public void OnNotifyDropItem__CallsGameInteraction()
        {
            // Arrange
            var startUp = new NetworkGameStartUp() { SavePath = Guid.NewGuid().ToString(), IsNewGameSequence = false };
            var gameId = Guid.NewGuid().ToString();
            var settings = new NetworkMultiplayerSettings() { HostPortRangeStart = 123, HostPortRangeEnd = 1234 };
            A.CallTo(() => _multiplayerSettingsProvider.GetSettings()).Returns(settings);
            _multiplayerHost.Create(gameId, null, null, startUp);
            var handler = FakeUtils.GetNetworkReceiverHandler<NotifyDropItem>(_networkServer);
            var request = new NotifyDropItem { Drop = new Networking.Messages.Contracts.NetworkDropItem { Item = new Networking.Messages.Contracts.NetworkItem() } };
            var playerId = 123;

            // Act
            handler.Invoke(playerId, request);

            // Assert
            A.CallTo(() => _gameInteractionService.DropItem(A<NetworkDropItem>.Ignored)).MustHaveHappenedOnceExactly();
        }

        [Test]
        public void OnNotifyRestEnded__AddsToReadyListAndCallsGameInteractionService()
        {
            // Arrange
            var startUp = new NetworkGameStartUp() { SavePath = Guid.NewGuid().ToString(), IsNewGameSequence = false };
            var gameId = Guid.NewGuid().ToString();
            var settings = new NetworkMultiplayerSettings() { HostPortRangeStart = 123, HostPortRangeEnd = 1234 };
            A.CallTo(() => _multiplayerSettingsProvider.GetSettings()).Returns(settings);
            _multiplayerHost.Create(gameId, null, null, startUp);
            _multiplayerHost.Game.Rest = new NetworkRest();
            var handler = FakeUtils.GetNetworkReceiverHandler<NotifyRestEnded>(_networkServer);
            var playerId = 123;
            var message = new NotifyRestEnded { PlayerId = playerId };

            // Act
            handler.Invoke(playerId, message);

            // Assert
            A.CallTo(() => _gameInteractionService.UpdateRestUI(true, 1, 0)).MustHaveHappenedOnceExactly();
            Assert.That(_multiplayerHost.Game.Rest.PlayersFinishedRest, Contains.Item(playerId));
        }

        [Test]
        public void ClientGameServerConnectionConfirmed_PlayerNameExists_PlayerNameIsUpdated()
        {
            // Arrange
            var startUp = new NetworkGameStartUp() { SavePath = Guid.NewGuid().ToString(), IsNewGameSequence = false };
            var gameId = Guid.NewGuid().ToString();
            var settings = new NetworkMultiplayerSettings() { HostPortRangeStart = 123, HostPortRangeEnd = 1234 };
            A.CallTo(() => _multiplayerSettingsProvider.GetSettings()).Returns(settings);
            _multiplayerHost.Create(gameId, null, null, startUp);
            var hostPlayer = new NetworkPlayer { Id = NetworkConstants.HostPlayerId, IsHost = true };
            var player = new NetworkPlayer { Id = 123 };
            _multiplayerHost.Game.Players.AddRange([hostPlayer, player]);
            var handler = FakeUtils.GetNetworkReceiverHandler<ClientGameServerConnectionConfirmed>(_networkServer);
            var message = new ClientGameServerConnectionConfirmed
            {
                PlayerName = Guid.NewGuid().ToString(),
                ContentState = new Networking.Messages.Contracts.NetworkContentState()
            };

            // Act
            handler.Invoke(player.Id, message);

            // Assert
            Assert.That(player.Name, Is.EqualTo(message.PlayerName));
        }

        [Test]
        public void ClientGameServerConnectionConfirmed_BothHaveEmptyContentState_PlayerStateRemainsUnchanged()
        {
            // Arrange
            var startUp = new NetworkGameStartUp() { SavePath = Guid.NewGuid().ToString(), IsNewGameSequence = false };
            var gameId = Guid.NewGuid().ToString();
            var settings = new NetworkMultiplayerSettings() { HostPortRangeStart = 123, HostPortRangeEnd = 1234 };
            A.CallTo(() => _multiplayerSettingsProvider.GetSettings()).Returns(settings);
            _multiplayerHost.Create(gameId, null, null, startUp);
            var hostPlayer = new NetworkPlayer { Id = NetworkConstants.HostPlayerId, IsHost = true };
            var player = new NetworkPlayer { Id = 123 };
            _multiplayerHost.Game.Players.AddRange([hostPlayer, player]);
            var handler = FakeUtils.GetNetworkReceiverHandler<ClientGameServerConnectionConfirmed>(_networkServer);
            var message = new ClientGameServerConnectionConfirmed
            {
                PlayerName = Guid.NewGuid().ToString(),
                ContentState = new Networking.Messages.Contracts.NetworkContentState()
            };

            // Act
            handler.Invoke(player.Id, message);

            // Assert
            Assert.That(player.ContentState.DiscrepantDLCs, Has.Count.EqualTo(0));
            Assert.That(player.ContentState.DiscrepantMods, Has.Count.EqualTo(0));
        }

        [TestCaseSource(nameof(DlcDifferencesTestCases))]
        public void ClientGameServerConnectionConfirmed_DlcContentStateIsDifferent_DiscrepantListContainsCorrectReasonAndNumberOfDLCs(ContentStateTestCase testCase)
        {
            // Arrange
            var startUp = new NetworkGameStartUp() { SavePath = Guid.NewGuid().ToString(), IsNewGameSequence = false };
            var gameId = Guid.NewGuid().ToString();
            var settings = new NetworkMultiplayerSettings() { HostPortRangeStart = 123, HostPortRangeEnd = 1234 };
            A.CallTo(() => _multiplayerSettingsProvider.GetSettings()).Returns(settings);
            _multiplayerHost.Create(gameId, null, null, startUp);
            var hostPlayer = new NetworkPlayer
            {
                Id = NetworkConstants.HostPlayerId,
                IsHost = true,
                ContentState = new NetworkContentState
                {
                    DLCs = testCase.HostDLCs,
                }
            };
            var player = new NetworkPlayer { Id = 123 };
            _multiplayerHost.Game.Players.AddRange([hostPlayer, player]);
            var handler = FakeUtils.GetNetworkReceiverHandler<ClientGameServerConnectionConfirmed>(_networkServer);
            var message = new ClientGameServerConnectionConfirmed
            {
                PlayerName = Guid.NewGuid().ToString(),
                ContentState = new Networking.Messages.Contracts.NetworkContentState
                {
                    DLCs = testCase.PlayerDLCs
                },
            };

            // Act
            handler.Invoke(player.Id, message);

            // Assert
            Assert.That(player.ContentState.DiscrepantDLCs, Has.Count.EqualTo(testCase.ExpectedDiscrepantDLCs.Count));
            foreach (var expectedDiscrepantDLC in testCase.ExpectedDiscrepantDLCs)
            {
                var actualDiscrepantDLC = player.ContentState.DiscrepantDLCs.FirstOrDefault(p => p.DLC.Id == expectedDiscrepantDLC.DLC.Id);
                Assert.That(actualDiscrepantDLC, Is.Not.Null);
                Assert.That(actualDiscrepantDLC.Reason, Is.EqualTo(expectedDiscrepantDLC.Reason));
            }
        }

        [TestCaseSource(nameof(ModDifferencesTestCases))]
        public void ClientGameServerConnectionConfirmed_ModContentStateIsDifferent_DiscrepantListContainsCorrectReasonAndNumberOfDLCs(ContentStateTestCase testCase)
        {
            // Arrange
            var startUp = new NetworkGameStartUp() { SavePath = Guid.NewGuid().ToString(), IsNewGameSequence = false };
            var gameId = Guid.NewGuid().ToString();
            var settings = new NetworkMultiplayerSettings() { HostPortRangeStart = 123, HostPortRangeEnd = 1234 };
            A.CallTo(() => _multiplayerSettingsProvider.GetSettings()).Returns(settings);
            _multiplayerHost.Create(gameId, null, null, startUp);
            var hostPlayer = new NetworkPlayer
            {
                Id = NetworkConstants.HostPlayerId,
                IsHost = true,
                ContentState = new NetworkContentState
                {
                    Mods = testCase.HostMods,
                }
            };
            var player = new NetworkPlayer { Id = 123 };
            _multiplayerHost.Game.Players.AddRange([hostPlayer, player]);
            var handler = FakeUtils.GetNetworkReceiverHandler<ClientGameServerConnectionConfirmed>(_networkServer);
            var message = new ClientGameServerConnectionConfirmed
            {
                PlayerName = Guid.NewGuid().ToString(),
                ContentState = new Networking.Messages.Contracts.NetworkContentState
                {
                    Mods = testCase.PlayerMods
                },
            };

            // Act
            handler.Invoke(player.Id, message);

            // Assert
            Assert.That(player.ContentState.DiscrepantMods, Has.Count.EqualTo(testCase.ExpectedDiscrepantMods.Count));
            foreach (var expectedDiscrepantMod in testCase.ExpectedDiscrepantMods)
            {
                var actualDiscrepantMod = player.ContentState.DiscrepantMods.FirstOrDefault(p => p.Id == expectedDiscrepantMod.Id);
                Assert.That(actualDiscrepantMod, Is.Not.Null);
                Assert.That(actualDiscrepantMod.Reason, Is.EqualTo(expectedDiscrepantMod.Reason));
            }
        }

        [TestCase(GameModeType.Enum.None)]
        [TestCase(GameModeType.Enum.Default)]
        [TestCase(GameModeType.Enum.Cutscene)]
        [TestCase(GameModeType.Enum.CutsceneGlobalMap)]
        [TestCase(GameModeType.Enum.GameOver)]
        [TestCase(GameModeType.Enum.Dialog)]
        [TestCase(GameModeType.Enum.Rest)]
        public void OnStartGameMode_ModeIsRegistered(GameModeType.Enum mode)
        {
            // Arrange
            var gameMode = GameModeType.All.First(x => x.Index == (int)mode);
            _multiplayerHost.Game = new NetworkGame(new NetworkGameStartUp())
            {
                LocalPlayerId = 12312313
            };

            // Act
            _multiplayerHost.OnStartGameMode(gameMode);

            // Assert
            _multiplayerHost.Game.PlayersInGameMode.TryGetValue(gameMode, out var players);
            Assert.That(players, Is.Not.Empty);
            Assert.That(players, Does.Contain(_multiplayerHost.Game.LocalPlayerId));
        }

        [Test]
        public void OnStartGameMode_RestMode_RestUIIsUpdated()
        {
            // Arrange
            var gameMode = GameModeType.All.First(x => x.Index == (int)GameModeType.Enum.Rest);
            _multiplayerHost.Game = new NetworkGame(new NetworkGameStartUp())
            {
                LocalPlayerId = NetworkConstants.HostPlayerId,
                Players = [
                    new NetworkPlayer { Id = NetworkConstants.HostPlayerId, LobbySyncStatus = NetworkLobbySyncStatus.Succeed },
                    new NetworkPlayer { Id = 123123, LobbySyncStatus = NetworkLobbySyncStatus.Succeed },
                    ]
            };

            // Act
            _multiplayerHost.OnStartGameMode(gameMode);

            // Assert
            _multiplayerHost.Game.PlayersInGameMode.TryGetValue(gameMode, out var players);
            A.CallTo(() => _gameInteractionService.UpdateRestUI(false, players.Count, _multiplayerHost.Game.Players.Count)).MustHaveHappened();
        }

        [TestCase(SeedKind.Session | SeedKind.LoadedSaveSeed, "Session=1,LoadedSaveSeed=2,AreaSeed=excluded,CombatSeed=excluded,CombatTurnSeed=excluded,CrusadeArmyCombatAreaSeed=excluded,CrusadeArmyCombatSeed=excluded")]
        [TestCase(SeedKind.Session, "Session=1,LoadedSaveSeed=excluded,AreaSeed=excluded,CombatSeed=excluded,CombatTurnSeed=excluded,CrusadeArmyCombatAreaSeed=excluded,CrusadeArmyCombatSeed=excluded")]
        [TestCase(SeedKind.All, "Session=1,LoadedSaveSeed=2,AreaSeed=3,CombatSeed=4,CombatTurnSeed=0,CrusadeArmyCombatAreaSeed=5,CrusadeArmyCombatSeed=6")]
        [TestCase(SeedKind.All & ~SeedKind.AreaSeed, "Session=1,LoadedSaveSeed=2,AreaSeed=excluded,CombatSeed=4,CombatTurnSeed=0,CrusadeArmyCombatAreaSeed=5,CrusadeArmyCombatSeed=6")]
        public void GetSeededContext_CombatTurnIsNull_ReturnsCorrectIdAndLifetime(SeedKind seedKind, string expected)
        {
            // Arrange
            var gameMode = GameModeType.All.First(x => x.Index == (int)GameModeType.Enum.Rest);
            _multiplayerHost.Game = new NetworkGame(new NetworkGameStartUp())
            {
                LocalPlayerId = NetworkConstants.HostPlayerId,
                Players = [new NetworkPlayer { Id = NetworkConstants.HostPlayerId, LobbySyncStatus = NetworkLobbySyncStatus.Succeed }],
                SessionSeed = 1,
                LoadedSaveSeed = 2,
                CurrentArea = new Entities.Area.NetworkArea { Seed = 3 },
                Combat = new NetworkCombat { Seed = 4 },
                ArmyCombat = new NetworkArmyCombat { Seed = 6, AreaSeed = 5 },
            };

            // Act
            var context = _multiplayerHost.GetSeededContext(seedKind);

            // Assert
            Assert.That(context, Is.Not.Null);
            Assert.That(context.Id, Is.EqualTo(expected));
            Assert.That(context.Lifetime, Is.EqualTo(IdentifierLifetime.Area));
        }

        [TestCase(SeedKind.Session, "Session=1,LoadedSaveSeed=excluded,AreaSeed=excluded,CombatSeed=excluded,CombatTurnSeed=excluded,CrusadeArmyCombatAreaSeed=excluded,CrusadeArmyCombatSeed=excluded")]
        [TestCase(SeedKind.All, "Session=1,LoadedSaveSeed=2,AreaSeed=3,CombatSeed=4,CombatTurnSeed=99,CrusadeArmyCombatAreaSeed=5,CrusadeArmyCombatSeed=6")]
        public void GetSeededContext_CombatTurnIsSet_ReturnsCorrectIdAndLifetime(SeedKind seedKind, string expected)
        {
            // Arrange
            var gameMode = GameModeType.All.First(x => x.Index == (int)GameModeType.Enum.Rest);
            _multiplayerHost.Game = new NetworkGame(new NetworkGameStartUp())
            {
                LocalPlayerId = NetworkConstants.HostPlayerId,
                Players = [new NetworkPlayer { Id = NetworkConstants.HostPlayerId, LobbySyncStatus = NetworkLobbySyncStatus.Succeed }],
                SessionSeed = 1,
                LoadedSaveSeed = 2,
                CurrentArea = new Entities.Area.NetworkArea { Seed = 3 },
                Combat = new NetworkCombat { Seed = 4, Turn = new NetworkCombatTurn { Seed = 99 } },
                ArmyCombat = new NetworkArmyCombat { Seed = 6, AreaSeed = 5 },
            };

            // Act
            var context = _multiplayerHost.GetSeededContext(seedKind);

            // Assert
            Assert.That(context, Is.Not.Null);
            Assert.That(context.Id, Is.EqualTo(expected));
            Assert.That(context.Lifetime, Is.EqualTo(IdentifierLifetime.CombatTurn));
        }

        private static IEnumerable<ContentStateTestCase> DlcDifferencesTestCases()
        {
            const string dlcId1 = "dlc1";
            yield return new ContentStateTestCase("dlc is available on host, but unavailable at player")
            {
                HostDLCs = [new NetworkDLC { Id = dlcId1, IsAvailable = true }],
                PlayerDLCs = [new Networking.Messages.Contracts.NetworkDLC { Id = dlcId1, IsAvailable = false }],
                ExpectedDiscrepantDLCs = [new NetworkDiscrepantDLC { DLC = new NetworkDLC { Id = dlcId1 }, Reason = NetworkDiscrepancyReason.Missing }]
            };

            yield return new ContentStateTestCase("dlc is unavailable on host, but available at player")
            {
                HostDLCs = [new NetworkDLC { Id = dlcId1, IsAvailable = false }],
                PlayerDLCs = [new Networking.Messages.Contracts.NetworkDLC { Id = dlcId1, IsAvailable = true }],
                ExpectedDiscrepantDLCs = [new NetworkDiscrepantDLC { DLC = new NetworkDLC { Id = dlcId1 }, Reason = NetworkDiscrepancyReason.Extra }]
            };

            yield return new ContentStateTestCase("dlc is unavailable for both")
            {
                HostDLCs = [new NetworkDLC { Id = dlcId1, IsAvailable = false }],
                PlayerDLCs = [new Networking.Messages.Contracts.NetworkDLC { Id = dlcId1, IsAvailable = false }],
                ExpectedDiscrepantDLCs = []
            };

            yield return new ContentStateTestCase("dlc is available for both")
            {
                HostDLCs = [new NetworkDLC { Id = dlcId1, IsAvailable = true }],
                PlayerDLCs = [new Networking.Messages.Contracts.NetworkDLC { Id = dlcId1, IsAvailable = true }],
                ExpectedDiscrepantDLCs = []
            };
        }

        private static IEnumerable<ContentStateTestCase> ModDifferencesTestCases()
        {
            const string modId1 = "mod1";
            yield return new ContentStateTestCase("mod is enabled on host, but disabled at player")
            {
                HostMods = [new NetworkMod { Id = modId1, IsEnabled = true }],
                PlayerMods = [new Networking.Messages.Contracts.NetworkMod { Id = modId1, IsEnabled = false }],
                ExpectedDiscrepantMods = [new NetworkDiscrepantMod(modId1, NetworkModType.UnityModManager, null, null, NetworkDiscrepancyReason.Disabled)]
            };

            yield return new ContentStateTestCase("mod is disabled on host, but enabled at player")
            {
                HostMods = [new NetworkMod { Id = modId1, IsEnabled = false }],
                PlayerMods = [new Networking.Messages.Contracts.NetworkMod { Id = modId1, IsEnabled = true }],
                ExpectedDiscrepantMods = [new NetworkDiscrepantMod(modId1, NetworkModType.UnityModManager, null, null, NetworkDiscrepancyReason.Extra)]
            };

            yield return new ContentStateTestCase("mod is installed and enabled on host, but it's not installed at player")
            {
                HostMods = [new NetworkMod { Id = modId1, IsEnabled = true }],
                PlayerMods = [],
                ExpectedDiscrepantMods = [new NetworkDiscrepantMod(modId1, NetworkModType.UnityModManager, null, null, NetworkDiscrepancyReason.Missing)]
            };

            yield return new ContentStateTestCase("mod is disabled for both")
            {
                HostMods = [new NetworkMod { Id = modId1, IsEnabled = false }],
                PlayerMods = [new Networking.Messages.Contracts.NetworkMod { Id = modId1, IsEnabled = false }],
                ExpectedDiscrepantMods = []
            };

            yield return new ContentStateTestCase("mod is not installed on host, but it's installed and disabled at player")
            {
                HostMods = [],
                PlayerMods = [new Networking.Messages.Contracts.NetworkMod { Id = modId1, IsEnabled = false }],
                ExpectedDiscrepantMods = []
            };

            yield return new ContentStateTestCase("mod is installed and disabled on host, but it's not installed at player")
            {
                HostMods = [new NetworkMod { Id = modId1, IsEnabled = false }],
                PlayerMods = [],
                ExpectedDiscrepantMods = []
            };

            yield return new ContentStateTestCase("mod is installed and enabled for both")
            {
                HostMods = [new NetworkMod { Id = modId1, IsEnabled = true }],
                PlayerMods = [new Networking.Messages.Contracts.NetworkMod { Id = modId1, IsEnabled = true }],
                ExpectedDiscrepantMods = []
            };

            yield return new ContentStateTestCase("different mod version")
            {
                HostMods = [new NetworkMod { Id = modId1, IsEnabled = true, Version = "1111" }],
                PlayerMods = [new Networking.Messages.Contracts.NetworkMod { Id = modId1, IsEnabled = true, Version = "2222" }],
                ExpectedDiscrepantMods = [new NetworkDiscrepantMod(modId1, NetworkModType.UnityModManager, "2222", "1111", NetworkDiscrepancyReason.VersionMismatch)]
            };
        }

        private bool IsSameConfiguration(NetworkServerConfiguration networkServerConfiguration, NetworkMultiplayerSettings settings)
        {
            var isSame = networkServerConfiguration.Host == settings.Host
                && networkServerConfiguration.PortRangeStart == settings.HostPortRangeStart
                && networkServerConfiguration.PortRangeEnd == settings.HostPortRangeEnd
                && networkServerConfiguration.UseIPv6 == settings.UseIPv6
                && networkServerConfiguration.AwaiterTimeout == settings.NetworkAwaiterTimeout;

            return isSame;
        }
    }
}
