using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using ProtoBuf;
using WOTRMultiplayer.Entities;
using WOTRMultiplayer.Entities.Combat;
using WOTRMultiplayer.Networking.Messages.Game;
using Capture = WOTRMultiplayer.Entities.AreaEffects.NetworkAreaEffect;
using Wire = WOTRMultiplayer.Networking.Messages.Contracts;

namespace WOTRMultiplayer.UnitTests
{
    public class MechanicalEventTests
    {
        private static NetworkGame Peer() => new(null)
        {
            SessionSeed = 17, AreaInstance = (17L << 32) | 4, LoadedSaveSeed = -7,
            Combat = new NetworkCombat
            {
                Seed = 91, Stage = NetworkCombatStage.Running,
                Turn = new NetworkCombatTurn { UnitId = "caster", Stage = NetworkCombatTurnStage.Initialization }
            }
        };

        [Test]
        public void ClockRequiresDrainedBoundaryOrConfirmedReceipt()
        {
            var game = Peer();
            var events = game.Combat.Events;
            Assert.That(events.ClockAnchor(game), Is.Null);
            events.Drain(game);
            Assert.That(events.ClockAnchor(game), Does.StartWith("turn/"));
            events.ExitScheduled = true;
            Assert.That(events.ClockAnchor(game), Is.Null);
            events.ExitScheduled = false;
            Record(game, "pending");
            Assert.That(events.ClockAnchor(game), Is.Null);
            events.ExitReceipt = "confirmed";
            Assert.That(events.ClockAnchor(game), Is.EqualTo("confirmed"));
        }

        private static Capture Record(NetworkGame host, string source, params string[] targets)
        {
            var capture = new Capture
            {
                Id = source,
                RoundAction = new Wire.MechanicalEvent
                {
                    Kind = Wire.MechanicalEvent.AreaRound, SourceId = source,
                    BlueprintId = "same-spell", Targets = targets.ToList()
                }
            };
            host.Combat.Events.Record(capture.RoundAction, capture);
            return capture;
        }

        private static NotifyCombatTurnStartSynchronizationRequired Send(NetworkGame host)
        {
            var snapshot = new NotifyCombatTurnStartSynchronizationRequired
            {
                CombatState = new Wire.NetworkCombatState(),
                Mechanics = host.Combat.Events.Drain(host),
                TriggeredAreaEffects = host.Combat.TriggeredAreaEffects
                    .Select(a => new Wire.NetworkAreaEffect { Id = a.Id }).ToList()
            };
            host.Combat.TriggeredAreaEffects.Clear();
            return Serializer.DeepClone(snapshot);
        }

        private static List<Wire.MechanicalEvent> Receive(NetworkGame peer, Wire.MechanicalBatch batch, bool valid = true)
        {
            var ok = peer.Combat.Events.Accept(peer, batch, NullLogger.Instance, out var events);
            Assert.That(ok, Is.EqualTo(valid));
            if (!valid)
                Assert.That(events, Is.Empty);
            return events;
        }

        [Test]
        public void SiroccoLastRoundCanBeSealedOnlyWhileOldCombatIsAvailable()
        {
            // Connected seed 17. Host.combat:11-12 had occurrence 2 pending
            // at exit while the host waited for the next turn to initialize.
            const string area = "AE_-86432211_1";
            var host = Peer();
            var client = Peer();
            var late = Peer();
            Record(host, area, "mage", "a", "b");
            var first = Send(host).Mechanics;
            Receive(client, first);
            Receive(late, first);
            host.Combat.Turn.Stage = NetworkCombatTurnStage.Starting;
            Record(host, area, "mage", "a");

            // Prototype a final boundary without starting another turn.
            var sealedBatch = Serializer.DeepClone(host.Combat.Events.Drain(host));
            host.Combat = null;
            var accepted = Receive(client, sealedBatch).Single();
            Assert.That(accepted.Sequence, Is.EqualTo(2));
            Assert.That(accepted.Targets, Is.EqualTo(new[] { "mage", "a" }));
            Receive(client, sealedBatch, false);
            late.Combat = new NetworkCombat { Seed = 92, Turn = late.Combat.Turn };
            Receive(late, sealedBatch, false);
        }

        [Test]
        public void TwoClientsPreserveOccurrenceAndTargetOrderDespiteReorderingAndDuplicates()
        {
            var host = Peer();
            var fast = Peer();
            var slow = Peer();
            Record(host, "A", "wolf", "archer");
            Record(host, "B", "wolf");
            Record(host, "A", "spider");
            var first = Send(host);
            var delayed = Serializer.DeepClone(first).Mechanics;
            var expected = Receive(fast, first.Mechanics);
            Assert.That(expected.Select(e => e.SourceId), Is.EqualTo(new[] { "A", "B", "A" }));
            Assert.That(expected.Select(e => string.Join(",", e.Targets)), Is.EqualTo(new[] { "wolf,archer", "wolf", "spider" }));

            Record(host, "A");
            var next = Send(host).Mechanics;
            Assert.That(Receive(fast, next).Single().Sequence, Is.EqualTo(4));
            delayed.Events.Add(Serializer.DeepClone(delayed.Events[0]));
            delayed.Events.Reverse();
            var actual = Receive(slow, delayed);
            Assert.That(actual.Select(e => e.Sequence), Is.EqualTo(new long[] { 1, 2, 3 }));
            Assert.That(actual.Select(e => string.Join(",", e.Targets)), Is.EqualTo(expected.Select(e => string.Join(",", e.Targets))));
            Receive(slow, delayed, false);
            Assert.That(Receive(slow, next).Single().Targets, Is.Empty);
            Receive(fast, first.Mechanics, false);
            Assert.That(slow.Combat.Events.Stamp(slow), Is.EqualTo(host.Combat.Events.Stamp(host)));
        }

        [Test]
        public void NewerBoundaryClosesMissingEventsAndRejectsLateReplay()
        {
            var host = Peer();
            var peer = Peer();
            Record(host, "missed");
            var late = Send(host).Mechanics;
            Record(host, "current");
            var current = Send(host).Mechanics;
            Assert.That(Receive(peer, current).Single().SourceId, Is.EqualTo("current"));
            Receive(peer, late, false);
            Record(host, "next");
            var next = Send(host).Mechanics;
            next.Events.Add(late.Events.Single());
            Assert.That(Receive(peer, next).Single().Sequence, Is.EqualTo(3));
        }

        [Test]
        public void MissingConflictingAndUnknownEventsDoNotPoisonLaterOccurrences()
        {
            var host = Peer();
            var peer = Peer();
            foreach (var source in new[] { "missing", "conflict", "unknown", "valid" })
                Record(host, source, "wolf");
            var batch = Send(host).Mechanics;
            batch.Events.RemoveAt(0);
            var conflicting = Serializer.DeepClone(batch.Events[0]);
            conflicting.Targets.Add("archer");
            batch.Events.Add(conflicting);
            batch.Events[1].Kind = int.MaxValue;
            Assert.That(Receive(peer, batch).Single().SourceId, Is.EqualTo("valid"));
            Record(host, "conflict", "wolf");
            Assert.That(Receive(peer, Send(host).Mechanics).Single().Sequence, Is.EqualTo(5));
        }

        [Test]
        public void IncompleteCaptureNeverEscapesOrLeaksToNextTurn()
        {
            var host = Peer();
            var peer = Peer();
            var pending = Record(host, "A", "first");
            pending.Recording = true;
            Record(host, "B");
            var batch = Send(host).Mechanics;
            pending.RoundAction.Targets.Add("second");
            pending.Recording = false;
            Assert.That(Receive(peer, batch).Single().SourceId, Is.EqualTo("B"));
            Assert.That(Receive(peer, Send(host).Mechanics), Is.Empty);
        }

        [TestCase("session")]
        [TestCase("area")]
        [TestCase("save")]
        [TestCase("combat")]
        [TestCase("unit")]
        [TestCase("seeded")]
        [TestCase("playing")]
        public void StaleBatchDoesNotConsumeTheCurrentBoundary(string changed)
        {
            var host = Peer();
            var peer = Peer();
            Record(host, "A");
            var valid = Send(host).Mechanics;
            var stale = Serializer.DeepClone(valid);
            switch (changed)
            {
                case "session": stale.AreaInstance += 1L << 32; break;
                case "area": stale.AreaInstance++; break;
                case "save": stale.SaveSeed++; break;
                case "combat": stale.CombatSeed++; break;
                case "unit": stale.TurnUnit = "other"; break;
                case "seeded": peer.Combat.Turn.Seed = 5; break;
                case "playing": peer.Combat.Turn.Stage = NetworkCombatTurnStage.Playing; break;
            }
            Receive(peer, stale, false);
            peer.Combat.Turn = Peer().Combat.Turn;
            Assert.That(Receive(peer, valid).Single().SourceId, Is.EqualTo("A"));
        }

        [Test]
        public void LegacyFallbackSendsEachEffectOnlyThroughTheOldListButStillAdvancesModernStamps()
        {
            var host = Peer();
            var peer = Peer();
            host.Combat.Events.LegacyPeers.Add(3);
            Record(host, "A");
            Record(host, "unfinished").Recording = true;
            var first = Send(host);
            Assert.That(first.TriggeredAreaEffects.Select(a => a.Id), Is.EqualTo(new[] { "A" }));
            Assert.That(first.Mechanics, Is.Not.Null);
            Assert.That(Receive(peer, first.Mechanics), Is.Empty);
            var ack = Serializer.DeepClone(new ClientCombatTurnStartSynchronized
            {
                UnitId = peer.Combat.Turn.UnitId, MechanicalStamp = peer.Combat.Events.Stamp(peer)
            });
            Assert.That(ack.MechanicalStamp, Is.EqualTo(host.Combat.Events.Stamp(host)));
            var next = Send(host);
            Assert.That(next.TriggeredAreaEffects, Is.Empty);
            Assert.That(Receive(peer, next.Mechanics), Is.Empty);
            Assert.That(ack.MechanicalStamp, Is.Not.EqualTo(host.Combat.Events.Stamp(host)));
            Receive(peer, first.Mechanics, false);
        }
    }
}
