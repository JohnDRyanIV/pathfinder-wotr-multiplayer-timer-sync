using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WOTRMultiplayer.Entities.Combat;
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

        [Test]
        public void OpeningSeedIsConsumedOnlyByMatchingEffect()
        {
            var combat = new Entities.Combat.NetworkCombat { Seed = 43607484 };
            _multiplayerClient.Game = new NetworkGame(null) { Combat = combat };
            combat.TriggeredAreaEffects.Add(new Entities.AreaEffects.NetworkAreaEffect { Id = "gaze", OpeningSeedId = "original" });
            combat.TriggeredAreaEffects.Add(new Entities.AreaEffects.NetworkAreaEffect { Id = "ordinary" });
            var gaze = new Entities.AreaEffects.NetworkAreaEffect { Id = "gaze" };
            var ordinary = new Entities.AreaEffects.NetworkAreaEffect { Id = "ordinary" };
            Assert.That(_multiplayerClient.OnAreaEffectTriggered(ordinary), Is.True);
            Assert.That(ordinary.OpeningSeedId, Is.Null);
            Assert.That(_multiplayerClient.OnAreaEffectTriggered(gaze), Is.True);
            Assert.That(gaze.OpeningSeedId, Is.EqualTo("original"));
            Assert.That(_multiplayerClient.OnAreaEffectTriggered(gaze), Is.False);
            Assert.That(combat.Seed, Is.EqualTo(43607484));
        }

        [TestCase(false)]
        [TestCase(true)]
        [NonParallelizable]
        public void ExitRoundsRequireOriginalWaitingTurnAndExecuteOnce(bool replace)
        {
            const string flag = "WOTR_EXPERIMENT_EXIT";
            var previous = Environment.GetEnvironmentVariable(flag);
            try
            {
                Environment.SetEnvironmentVariable(flag, "1");
                var combat = CreateReinforcementCombat();
                combat.Turn = new NetworkCombatTurn { UnitId = "mage", Stage = NetworkCombatTurnStage.Initialization };
                var packet = new NotifyCombatExitRounds
                {
                    Receipt = "exit",
                    Batch = new Networking.Messages.Contracts.MechanicalBatch
                    {
                        TurnUnit = "mage", Boundary = 1, Through = 1,
                        Events = [new Networking.Messages.Contracts.MechanicalEvent
                        {
                            Kind = Networking.Messages.Contracts.MechanicalEvent.AreaRound,
                            SourceId = "area", BlueprintId = "b21bc337e2beaa74b8823570cd45d6dd", Sequence = 1,
                            Targets = ["mage", "a"]
                        }]
                    }
                };
                Action queued = null;
                A.CallTo(() => _combatInteractionService.PostTurnCheck(A<Action>._))
                    .Invokes((Action check) => queued = check);
                int executed = 0;
                A.CallTo(() => _combatInteractionService.ReplayExitRound(A<Networking.Messages.Contracts.MechanicalEvent>._, 0))
                    .Invokes(() => executed++).Returns(true);
                var receive = FakeUtils.GetNetworkReceiverHandler<NotifyCombatExitRounds>(_networkClient);
                receive(2, packet);
                Assert.That(queued == null, Is.True);
                receive(NetworkConstants.HostPlayerId, ProtoBuf.Serializer.DeepClone(packet));
                if (replace)
                    combat.Turn = new NetworkCombatTurn { UnitId = "mage", Stage = NetworkCombatTurnStage.Initialization };
                queued();
                queued();
                Assert.That(executed, Is.EqualTo(replace ? 0 : 1));
                if (!replace)
                {
                    receive(NetworkConstants.HostPlayerId, packet);
                    A.CallTo(() => _networkClient.Broadcast(A<ClientCombatExitRoundsProcessed>.That.Matches(r => r.Completed)))
                        .MustHaveHappenedOnceExactly();
                }
            }
            finally { Environment.SetEnvironmentVariable(flag, previous); }
        }

        private NetworkCombat CreateReinforcementCombat()
        {
            var game = _multiplayerClient.Game = new NetworkGame(null)
            {
                LocalPlayerId = 2,
                Stage = NetworkLobbyStage.Playing,
                Combat = new NetworkCombat { Stage = NetworkCombatStage.Running }
            };
            foreach (var id in new[] { 1, 2 })
                game.Players.Add(new NetworkPlayer(id) { LobbySyncStatus = NetworkLobbySyncStatus.Succeed });
            return game.Combat;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void EndBarrierChecksHostStageAndSnapshot(bool legacy)
        {
            var combat = CreateReinforcementCombat();
            var turn = combat.Turn = new NetworkCombatTurn
            {
                UnitId = "archer", Stage = NetworkCombatTurnStage.Playing, Seed = 42, SnapshotStamp = "1/2/3/4"
            };
            var finish = FakeUtils.GetNetworkReceiverHandler<NotifyCombatTurnEnded>(_networkClient);
            var message = new NotifyCombatTurnEnded { TurnStamp = turn.EndStamp };
            finish(NetworkConstants.HostPlayerId, message);
            Assert.That(turn.Stage, Is.EqualTo(NetworkCombatTurnStage.Playing));
            turn.Stage = NetworkCombatTurnStage.Ending;
            finish(2, message);
            Assert.That(turn.Stage, Is.EqualTo(NetworkCombatTurnStage.Ending));
            turn.SnapshotStamp = "1/2/3/5";
            finish(NetworkConstants.HostPlayerId, ProtoBuf.Serializer.DeepClone(message));
            Assert.That(turn.Stage, Is.EqualTo(NetworkCombatTurnStage.Ending));
            message.TurnStamp = legacy ? null : turn.EndStamp;
            finish(NetworkConstants.HostPlayerId, ProtoBuf.Serializer.DeepClone(message));
            Assert.That(turn.Stage, Is.EqualTo(NetworkCombatTurnStage.Ended));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OnlyCurrentHostCanSupplyNegotiatedAttacks(bool negotiated)
        {
            var combat = CreateReinforcementCombat();
            var stamp = combat.Events.Stamp(_multiplayerClient.Game);
            var turn = combat.Turn = new NetworkCombatTurn
            {
                UnitId = "archer", Stage = NetworkCombatTurnStage.Initialization, SnapshotStamp = stamp
            };
            var start = FakeUtils.GetNetworkReceiverHandler<NotifyCombatTurnStarted>(_networkClient);
            var receive = FakeUtils.GetNetworkReceiverHandler<NotifyFullAttackDecision>(_networkClient);
            start(NetworkConstants.HostPlayerId, new NotifyCombatTurnStarted
            {
                MechanicalStamp = stamp, UnitId = turn.UnitId, Seed = 7, FullAttackDecisions = negotiated
            });
            Assert.That(_multiplayerClient.AttackTurn != null, Is.EqualTo(negotiated));
            if (!negotiated)
                return;

            var seq = turn.Attacks.Begin("a", 2);
            var host = new FullAttackSync(stamp, 7, "archer", message =>
            {
                receive(2, message);
                Assert.That(seq.Poll(1, "a", false, TimeSpan.Zero, out _), Is.EqualTo(FullAttackSync.Sequence.Outcome.Wait));
                receive(NetworkConstants.HostPlayerId, ProtoBuf.Serializer.DeepClone(message));
            });
            host.Begin("a", 2).Send(1, "b");
            Assert.That(seq.Poll(1, "a", false, TimeSpan.Zero, out var decision), Is.EqualTo(FullAttackSync.Sequence.Outcome.Ready));
            Assert.That(decision.TargetId, Is.EqualTo("b"));
            combat.Turn = new NetworkCombatTurn();
            Assert.That(_multiplayerClient.AttackTurn, Is.Null);
        }

        [TestCase("normal")]
        [TestCase("area")]
        [TestCase("save")]
        [TestCase("combat")]
        [TestCase("disconnect")]
        public async Task MechanicalSnapshotRequiresLiveTurnBeforeReplayAndConfirmation(string transition)
        {
            var combat = CreateReinforcementCombat();
            var game = _multiplayerClient.Game;
            var turn = combat.Turn = new NetworkCombatTurn { UnitId = "archer", Stage = NetworkCombatTurnStage.Initialization };
            var old = combat.Events.Stamp(game);
            var host = NetworkConstants.HostPlayerId;
            var receive = FakeUtils.GetNetworkReceiverHandler<NotifyCombatTurnStartSynchronizationRequired>(_networkClient);
            var start = FakeUtils.GetNetworkReceiverHandler<NotifyCombatTurnStarted>(_networkClient);
            var correct = FakeUtils.GetNetworkReceiverHandler<NotifyInvalidCombatTurnStarted>(_networkClient);
            var message = new NotifyCombatTurnStartSynchronizationRequired
            {
                CombatState = new(),
                Mechanics = new()
                {
                    TurnUnit = turn.UnitId, Boundary = 1, Through = 1,
                    Events = [new() { Sequence = 1, Kind = 1, SourceId = "cloud", BlueprintId = "spell", Targets = ["archer"] }]
                }
            };
            var gate = new TaskCompletionSource<bool>();
            NetworkCombatState queued = null;
            A.CallTo(() => _combatInteractionService.UpdateCombatStateAsync(A<NetworkCombatState>._,
                A<List<Entities.AreaEffects.NetworkAreaEffect>>._, false))
                .Invokes((NetworkCombatState snapshot, List<Entities.AreaEffects.NetworkAreaEffect> _, bool full) => queued = snapshot)
                .Returns(gate.Task);

            receive(42, message);
            Assert.That(queued, Is.Null);
            start(host, new NotifyCombatTurnStarted { UnitId = turn.UnitId, Seed = 3, MechanicalStamp = old });
            Assert.That(turn.Seed, Is.Null);
            receive(host, message);
            Assert.That(queued?.Events.Count, Is.EqualTo(1));
            Assert.That(queued.StillCurrent(), Is.True);
            receive(host, message);
            correct(host, new NotifyInvalidCombatTurnStarted { UnitId = "other", MechanicalStamp = old });
            Assert.That(combat.Turn, Is.SameAs(turn));
            A.CallTo(() => _combatInteractionService.UpdateCombatStateAsync(A<NetworkCombatState>._,
                A<List<Entities.AreaEffects.NetworkAreaEffect>>._, false)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _networkClient.Broadcast(A<ClientCombatTurnStartSynchronized>._)).MustNotHaveHappened();
            switch (transition)
            {
                case "area": game.AreaInstance++; break;
                case "save": game.LoadedSaveSeed++; break;
                case "combat": game.Combat = new NetworkCombat(); break;
                case "disconnect": _multiplayerClient.Game = null; break;
            }
            Assert.That(queued.StillCurrent(), Is.EqualTo(transition == "normal"));
            gate.SetResult(true);
            await Task.Yield();
            if (transition != "normal")
            {
                A.CallTo(() => _networkClient.Broadcast(A<ClientCombatTurnStartSynchronized>._)).MustNotHaveHappened();
                return;
            }

            var stamp = combat.Events.Stamp(game);
            A.CallTo(() => _networkClient.Broadcast(A<ClientCombatTurnStartSynchronized>.That.Matches(m =>
                m.UnitId == "archer" && m.MechanicalStamp == stamp))).MustHaveHappenedOnceExactly();
            start(host, new NotifyCombatTurnStarted { UnitId = turn.UnitId, Seed = 4, MechanicalStamp = old });
            Assert.That(turn.Seed, Is.Null);
            start(host, new NotifyCombatTurnStarted { UnitId = turn.UnitId, Seed = 5, MechanicalStamp = stamp });
            Assert.That(turn.Seed, Is.EqualTo(5));
        }

        [Test]
        public void MechanicalRoundSuppressesOnlyUnapprovedInterTurnCallbacks()
        {
            var combat = CreateReinforcementCombat();
            var effect = new Entities.AreaEffects.NetworkAreaEffect { Id = "cloud", RoundAction = new() };
            Assert.That(_multiplayerClient.OnAreaEffectTriggered(effect), Is.False);
            combat.Turn = new NetworkCombatTurn { Stage = NetworkCombatTurnStage.Initialization };
            Assert.That(_multiplayerClient.OnAreaEffectTriggered(effect), Is.False);
            Assert.That(_multiplayerClient.OnAreaEffectTriggered(new Entities.AreaEffects.NetworkAreaEffect { Id = "other" }), Is.True);
            combat.Turn.Seed = 7;
            Assert.That(_multiplayerClient.OnAreaEffectTriggered(effect), Is.True);
            combat.Turn.Stage = NetworkCombatTurnStage.Playing;
            Assert.That(_multiplayerClient.OnAreaEffectTriggered(effect), Is.True);
        }

        [Test]
        public void TurnSpeedWaitsForHostAndCannotLeakAcrossCommandsOrTurns()
        {
            var combat = CreateReinforcementCombat();
            var turn = combat.Turn = new NetworkCombatTurn { Stage = NetworkCombatTurnStage.Playing, UnitId = "archer", Seed = 3 };
            var receive = FakeUtils.GetNetworkReceiverHandler<NotifyTurnSpeedUp>(_networkClient);
            var approval = ProtoBuf.Serializer.DeepClone(new NotifyTurnSpeedUp { UnitId = "archer", TurnSeed = 3 });
            _multiplayerClient.RequestTurnSpeedUp();
            A.CallTo(() => _networkClient.Broadcast(A<NotifyTurnSpeedUp>.That.Matches(m => m.TurnSeed == 3 && m.UnitId == "archer")))
                .MustHaveHappenedOnceExactly();
            receive(3, approval);
            Assert.That(_multiplayerClient.IsTurnAccelerated, Is.False);
            receive(NetworkConstants.HostPlayerId, approval);
            Assert.That(_multiplayerClient.IsTurnAccelerated, Is.True);
            _multiplayerClient.StopTurnSpeedUp();
            receive(NetworkConstants.HostPlayerId, approval);
            Assert.That(_multiplayerClient.IsTurnAccelerated, Is.False);
            combat.Turn = new NetworkCombatTurn { Stage = NetworkCombatTurnStage.Initialization, UnitId = "archer", Seed = 4 };
            receive(NetworkConstants.HostPlayerId, approval);
            Assert.That(combat.Turn.SpeedUp, Is.False);
            approval.TurnSeed = 4;
            receive(NetworkConstants.HostPlayerId, approval);
            Assert.That(_multiplayerClient.IsTurnAccelerated, Is.False);
            combat.Turn.Stage = NetworkCombatTurnStage.Playing;
            Assert.That(_multiplayerClient.IsTurnAccelerated, Is.True);
            combat.Turn.Stage = NetworkCombatTurnStage.Ending;
            Assert.That(_multiplayerClient.IsTurnAccelerated, Is.False);
            A.CallTo(() => _networkClient.Broadcast(A<NotifyTurnSpeedUp>._)).MustHaveHappenedOnceExactly();
        }

        [Test]
        public void ReinforcementConfirmationSchedulesOnlyOneJoinAndRetainsPermission()
        {
            var combat = CreateReinforcementCombat();
            combat.MidCombatUnitJoins["incubus"] = [2, 1];
            combat.MidCombatUnitJoins["archer"] = [1, 2];
            combat.MidCombatUnitJoins["late"] = [1];
            var batches = new List<List<string>>();
            Func<bool> current = null;
            A.CallTo(() => _combatInteractionService.AddUnitsToCombat(A<List<string>>._, A<Func<bool>>._))
                .Invokes((List<string> ids, Func<bool> guard) => { batches.Add(ids); current = guard; });

            void PlayTurn()
            {
                combat.Turn = new NetworkCombatTurn { UnitId = "leader", Stage = NetworkCombatTurnStage.Playing };
                Assert.That(_multiplayerClient.OnBeforeTurnStart("leader", false), Is.True);
                combat.Turn.Stage = NetworkCombatTurnStage.Ended;
                Assert.That(_multiplayerClient.OnBeforeTurnEnd("leader"), Is.True);
            }

            PlayTurn();
            PlayTurn();
            Assert.That(batches.Count, Is.EqualTo(1));
            Assert.That(batches[0], Is.EqualTo(new[] { "archer", "incubus" }));
            Assert.That(_multiplayerClient.CanUnitJoinCombat("incubus", "group"), Is.True);
            combat.MidCombatUnitJoins["late"].Add(2);
            PlayTurn();
            PlayTurn();
            Assert.That(batches.Count, Is.EqualTo(2));
            Assert.That(batches[1], Is.EqualTo(new[] { "late" }));
            Assert.That(current(), Is.True);
            _multiplayerClient.Game.Combat = new NetworkCombat();
            Assert.That(current(), Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ReinforcementCorrectionExpiresWhenCombatIsReplaced(bool confirmed)
        {
            var combat = CreateReinforcementCombat();
            if (confirmed)
                combat.ConfirmedMidCombatUnits.Add("incubus");
            combat.Turn = new NetworkCombatTurn { UnitId = "spider", Stage = NetworkCombatTurnStage.Initialization };
            var correct = FakeUtils.GetNetworkReceiverHandler<NotifyInvalidCombatTurnStarted>(_networkClient);
            var message = new NotifyInvalidCombatTurnStarted { UnitId = "incubus" };
            Func<bool> current = null;
            A.CallTo(() => _combatInteractionService.StartTurnBasedCombatTurn("incubus", A<Action>._, A<Func<bool>>._, confirmed))
                .Invokes((string id, Action invalid, Func<bool> guard, bool restore) => current = guard);
            correct(1, message);
            correct(1, message);
            Assert.That(combat.Turn, Is.Null);
            Assert.That(current(), Is.True);
            _multiplayerClient.Game.Combat = new NetworkCombat();
            Assert.That(current(), Is.False);
            A.CallTo(() => _combatInteractionService.StartTurnBasedCombatTurn("incubus", A<Action>._, A<Func<bool>>._, confirmed))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _networkClient.Broadcast(A<ClientInvalidUnitTurnStartRequested>._)).MustNotHaveHappened();
        }

        [Test]
        public void ReinforcementTurnIgnoresWrongUnitDuplicateSeedAndLateCorrection()
        {
            var combat = CreateReinforcementCombat();
            var turn = combat.Turn = new NetworkCombatTurn { UnitId = "incubus", Stage = NetworkCombatTurnStage.Initialization };
            var start = FakeUtils.GetNetworkReceiverHandler<NotifyCombatTurnStarted>(_networkClient);
            var correct = FakeUtils.GetNetworkReceiverHandler<NotifyInvalidCombatTurnStarted>(_networkClient);
            start(1, new NotifyCombatTurnStarted { UnitId = "spider", Seed = 2 });
            Assert.That(turn.Seed, Is.Null);
            start(1, new NotifyCombatTurnStarted { UnitId = "incubus", Seed = 3 });
            start(1, new NotifyCombatTurnStarted { UnitId = "incubus", Seed = 4 });
            correct(1, new NotifyInvalidCombatTurnStarted { UnitId = "spider" });
            Assert.That(combat.Turn, Is.SameAs(turn));
            Assert.That(turn.Stage, Is.EqualTo(NetworkCombatTurnStage.Playing));
            Assert.That(turn.Seed, Is.EqualTo(3));
            A.CallTo(() => _combatInteractionService.StartTurnBasedCombatTurn("incubus", A<Action>._, A<Func<bool>>._, false))
                .MustHaveHappenedOnceExactly();
        }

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
