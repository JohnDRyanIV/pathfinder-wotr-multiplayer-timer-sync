using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using WOTRMultiplayer.Networking.Messages.Contracts;

namespace WOTRMultiplayer.Entities.Combat
{
    // One stream per combat, serialized under the actor action lock. Each turn-start
    // handshake closes a batch, including empty batches. Never replay across a barrier.
    internal sealed class MechanicalEvents
    {
        private long _boundary;
        private long _through;
        private readonly List<(MechanicalEvent Event, AreaEffects.NetworkAreaEffect Capture)> _pending = [];

        internal HashSet<long> ExitPeers { get; } = [];
        internal Networking.Messages.Game.NotifyCombatExitRounds PendingExit { get; set; }

        internal string ExitReceipt { get; set; }

        internal ExitCompletion ExitGate { get; set; }

        internal bool ExitScheduled { get; set; }

        // A normally drained turn already has a shared boundary. Never
        // substitute it for an incomplete or rejected terminal occurrence.
        internal string ClockAnchor(NetworkGame game) => ExitReceipt ??
            (game?.Combat?.Events == this && _boundary > 0 && _pending.Count == 0 &&
             PendingExit == null && ExitGate == null && !ExitScheduled && LegacyPeers.Count == 0
                ? FormattableString.Invariant($"turn/{Stamp(game)}/{_through}") : null);

        internal bool CanSealExit => _pending.Count > 0 && LegacyPeers.Count == 0 &&
            _pending.All(p => p.Capture?.Recording == false && p.Event.Kind == MechanicalEvent.AreaRound &&
                p.Event.BlueprintId == "b21bc337e2beaa74b8823570cd45d6dd");

        internal bool IsNextExit(NetworkGame game, MechanicalBatch batch) =>
            game?.Combat?.Events == this && batch != null && batch.AreaInstance == game.AreaInstance &&
            batch.CombatSeed == game.Combat.Seed && batch.SaveSeed == game.LoadedSaveSeed &&
            batch.Boundary == _boundary + 1 && batch.Events is { Count: > 0 } &&
            batch.Through == _through + batch.Events.Count && !string.IsNullOrEmpty(batch.TurnUnit) &&
            batch.Events.Select((e, i) => e != null && e.Sequence == _through + i + 1 &&
                e.Kind == MechanicalEvent.AreaRound && e.BlueprintId == "b21bc337e2beaa74b8823570cd45d6dd" &&
                !string.IsNullOrEmpty(e.SourceId) && e.Targets != null && !e.Targets.Any(string.IsNullOrEmpty)).All(ok => ok);

        internal HashSet<long> LegacyPeers { get; } = [];

        internal string Stamp(NetworkGame game) =>
            FormattableString.Invariant($"{game.AreaInstance}/{game.LoadedSaveSeed}/{game.Combat.Seed}/{_boundary}");

        internal void Record(MechanicalEvent occurrence, AreaEffects.NetworkAreaEffect capture = null)
        {
            occurrence.Sequence = ++_through;
            _pending.Add((occurrence, capture));
        }

        internal MechanicalBatch Drain(NetworkGame game)
        {
            // Keep the existing handshake usable with peers lacking the extension.
            // A mixed lobby uses legacy replay for the rest of this combat.
            if (LegacyPeers.Count > 0)
            {
                foreach (var item in _pending)
                    if (item.Capture != null && !item.Capture.Recording && item.Event.Kind == MechanicalEvent.AreaRound)
                        game.Combat.TriggeredAreaEffects.Add(item.Capture);
                // Updated peers still receive a fresh stamp. The legacy list
                // carries the work, so these unpublished numbers are not gaps.
                _through -= _pending.Count;
                _pending.Clear();
            }
            var batch = new MechanicalBatch
            {
                AreaInstance = game.AreaInstance, SaveSeed = game.LoadedSaveSeed,
                CombatSeed = game.Combat.Seed, TurnUnit = game.Combat.Turn.UnitId,
                Boundary = ++_boundary, Through = _through,
                // A reentrant turn change must never serialize a partially enumerated
                // action. Its sequence gap is reported by every receiving client.
                Events = _pending.Where(p => p.Capture?.Recording != true).Select(p => p.Event).ToList()
            };
            _pending.Clear();
            return batch;
        }

        internal bool Accept(NetworkGame game, MechanicalBatch batch, ILogger log, out List<MechanicalEvent> accepted)
        {
            accepted = [];
            var combat = game?.Combat;
            if (combat?.Events != this || combat.Turn is not { Stage: NetworkCombatTurnStage.Initialization, Seed: null } turn ||
                batch.AreaInstance != game.AreaInstance || batch.SaveSeed != game.LoadedSaveSeed ||
                batch.CombatSeed != combat.Seed || !string.Equals(batch.TurnUnit, turn.UnitId, StringComparison.OrdinalIgnoreCase) ||
                batch.Boundary <= _boundary || batch.Through < _through)
            {
                log.LogWarning("Rejected stale mechanical batch. Area={Area}, Combat={Combat}, Boundary={Boundary}, Previous={Previous}",
                    batch.AreaInstance, batch.CombatSeed, batch.Boundary, _boundary);
                return false;
            }

            if (batch.Boundary != _boundary + 1)
                log.LogWarning("Missing mechanical boundary. Previous={Previous}, Received={Received}", _boundary, batch.Boundary);
            _boundary = batch.Boundary;
            foreach (var group in batch.Events.GroupBy(e => e.Sequence).OrderBy(g => g.Key))
            {
                var e = group.First();
                if (e.Sequence <= _through || e.Sequence > batch.Through)
                {
                    log.LogWarning("Unexpected mechanical sequence {Sequence} through {Through}", e.Sequence, batch.Through);
                    continue;
                }
                if (e.Sequence != _through + 1)
                    log.LogWarning("Missing mechanical events {First} to {Last}", _through + 1, e.Sequence - 1);
                _through = e.Sequence;
                if (e.Kind != MechanicalEvent.AreaRound || string.IsNullOrEmpty(e.SourceId) ||
                    string.IsNullOrEmpty(e.BlueprintId) || e.Targets.Any(string.IsNullOrEmpty) ||
                    group.Any(x => x.Kind != e.Kind || x.SourceId != e.SourceId ||
                        x.BlueprintId != e.BlueprintId || !x.Targets.SequenceEqual(e.Targets)))
                {
                    log.LogWarning("Skipped conflicting or unsupported mechanical event {Sequence}", e.Sequence);
                    continue;
                }
                accepted.Add(e);
            }
            // A missing action may have already affected the snapshot. Late replay
            // would apply it twice. Report the hole and advance to the host watermark.
            if (_through != batch.Through)
                log.LogWarning("Missing mechanical events {First} to {Last}", _through + 1, batch.Through);
            _through = batch.Through;
            return true;
        }
    }
}
