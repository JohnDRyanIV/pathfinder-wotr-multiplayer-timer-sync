using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using WOTRMultiplayer.Abstractions.Random;
using WOTRMultiplayer.Services.Random;
using WOTRMultiplayer.Networking.Messages.Game;

namespace WOTRMultiplayer.Services
{
    // One instance per area. The wire identity remains the blueprint/action/command
    // plus its occurrence in command-start order, never a local Unity object ID.
    internal sealed class EnvironmentalDelaySync(int areaSeed, Action<string, long> broadcast, ILogger logger = null, long areaInstance = 0)
    {
        private sealed class Timer
        {
            public long Started;
            public int Timeouts;
            public readonly HashSet<long> Early = [];
            public readonly Dictionary<long, WeakReference<Run>> Waiting = [];
        }

        private sealed class Run(string id, Timer timer, long sequence)
        {
            public readonly string Id = id;
            public readonly Timer Timer = timer;
            public readonly long Sequence = sequence;
            public bool Released;
            public bool Finished;
        }

        private readonly ILogger _trace = Environment.GetEnvironmentVariable("WOTR_TRACE_DELAYS") == "1" ? logger : null;
        private readonly Dictionary<string, Timer> _timers = new();
        private readonly ConditionalWeakTable<object, Run> _runs = new();

        private readonly Dictionary<string, long> _gateActivations = new();

        // The execution context is only a local lookup key. A projectile may resolve
        // after another cast from this trap, or across multiple combat turns.
        private readonly ConditionalWeakTable<object, SeededContext> _casts = new();
        private readonly Dictionary<string, long> _castCounts = new();

        public void RegisterEnvironmentalCast(object context, string evaluator, string spell)
        {
            lock (_timers)
            {
                if (_casts.TryGetValue(context, out _))
                    return;

                _castCounts.TryGetValue(evaluator, out var previous);
                var sequence = _castCounts[evaluator] = previous + 1;
                var id = FormattableString.Invariant($"EnvironmentalCast:{areaInstance}:{areaSeed}:{evaluator}:{spell}:{sequence}");
                _casts.Add(context, new SeededContext { Id = id, Lifetime = IdentifierLifetime.Area });
                _trace?.LogInformation("Environmental cast registered {CastId}", id);
            }
        }

        public SeededContext GetEnvironmentalCast(object context)
            => context != null && _casts.TryGetValue(context, out var cast) ? cast : null;

        // SelectTrackToStart is synchronous. Each gate draws once per activation
        // from its own area stream, independent of frame timing and other gates.
        public (int Index, long Sequence) SelectTrack(string id, int count, IValueGenerator generator)
        {
            lock (_timers)
            {
                var key = FormattableString.Invariant($"EnvironmentalGate:{areaInstance}:{areaSeed}:{id}");
                var index = generator.Range(IdentifierLifetime.Area, key, 0, count);
                _gateActivations.TryGetValue(id, out var previous);
                _gateActivations[id] = previous + 1;
                return (index, previous + 1);
            }
        }

        private Timer GetTimer(string id)
        {
            if (!_timers.TryGetValue(id, out var timer))
                _timers[id] = timer = new Timer();
            return timer;
        }

        public void Receive(NotifyEnvironmentalDelayFinished message)
        {
            lock (_timers)
            {
                if (message.AreaInstance != areaInstance || message.AreaSeed != areaSeed ||
                    string.IsNullOrEmpty(message.DelayId) || message.Sequence <= 0)
                {
                    logger?.LogDebug("Delay rejected: invalid or stale {Instance} {Seed} {DelayId} {Sequence}, current {CurrentInstance} {CurrentSeed}",
                        message.AreaInstance, message.AreaSeed, message.DelayId, message.Sequence, areaInstance, areaSeed);
                    return;
                }

                var timer = GetTimer(message.DelayId);
                var sequence = message.Sequence;
                // Exact matches only. A later run may finish first, or an earlier
                // command may have been interrupted without ever broadcasting.
                var accepted = sequence > timer.Started
                    ? timer.Early.Add(sequence)
                    : ReleaseWaiting(timer, sequence);
                if (accepted)
                    _trace?.LogInformation("Delay received {AreaSeed} {DelayId} {Sequence}", areaSeed, message.DelayId, sequence);
                else
                    logger?.LogDebug("Delay rejected: late or duplicate {AreaSeed} {DelayId} {Sequence}, started {Started}",
                        areaSeed, message.DelayId, sequence, timer.Started);
            }
        }

        private static bool ReleaseWaiting(Timer timer, long sequence)
        {
            if (!timer.Waiting.TryGetValue(sequence, out var reference))
                return false;

            timer.Waiting.Remove(sequence);
            if (!reference.TryGetTarget(out var run))
                return false;

            run.Released = true;
            return true;
        }

        private Run Start(string id, object data)
        {
            var timer = GetTimer(id);
            var run = new Run(id, timer, ++timer.Started);
            _runs.Add(data, run);
            _trace?.LogInformation("Delay started {AreaInstance} {AreaSeed} {DelayId} {Sequence}", areaInstance, areaSeed, id, run.Sequence);
            if (broadcast == null)
            {
                run.Released = timer.Early.Remove(run.Sequence);
                if (!run.Released)
                {
                    // An interrupted track need not tick again. Never retain game
                    // objects, and periodically drop abandoned weak entries.
                    if (timer.Waiting.Count > 0 && run.Sequence % 32 == 0)
                    {
                        foreach (var entry in new List<KeyValuePair<long, WeakReference<Run>>>(timer.Waiting))
                            if (!entry.Value.TryGetTarget(out _))
                                timer.Waiting.Remove(entry.Key);
                    }
                    timer.Waiting.Add(run.Sequence, new WeakReference<Run>(run));
                }
            }
            return run;
        }

        public bool Tick(string id, bool locallyFinished, double timePastMaximum, object data, bool starting = false)
        {
            lock (_timers)
            {
                // A restored command can first be observed in SetTime.
                if (!_runs.TryGetValue(data, out var run))
                    run = Start(id, data);
                if (starting || run.Finished)
                    return run.Finished;

                var timeout = broadcast == null && !run.Released;
                if (broadcast != null && !locallyFinished ||
                    timeout && !(locallyFinished && timePastMaximum >= 5))
                    return false;

                run.Finished = true;
                if (timeout)
                {
                    run.Timer.Waiting.Remove(run.Sequence);
                    run.Timer.Timeouts++;
                    logger?.LogWarning("Delay timeout {AreaSeed} {DelayId} {Sequence}, offset {Offset}s, consecutive {Count}. Continuing locally",
                        areaSeed, run.Id, run.Sequence, timePastMaximum, run.Timer.Timeouts);
                }
                else
                {
                    if (run.Timer.Timeouts > 0)
                        logger?.LogInformation("Delay signal resumed {AreaSeed} {DelayId} {Sequence} after {Count} timeouts",
                            areaSeed, run.Id, run.Sequence, run.Timer.Timeouts);
                    run.Timer.Timeouts = 0;
                    broadcast?.Invoke(run.Id, run.Sequence);
                    _trace?.LogInformation("Delay {Event} {AreaSeed} {DelayId} {Sequence} seconds past maximum {Offset}",
                        broadcast != null ? "sent" : "released", areaSeed, run.Id, run.Sequence, timePastMaximum);
                }
                return true;
            }
        }
    }
}
