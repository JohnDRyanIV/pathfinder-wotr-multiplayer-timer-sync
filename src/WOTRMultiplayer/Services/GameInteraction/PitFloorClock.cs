using System;
using System.Runtime.CompilerServices;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Parts;
using Microsoft.Extensions.Logging;
using WOTRMultiplayer.Entities.Units;

namespace WOTRMultiplayer.Services.GameInteraction
{
    // The snapshot builder can run off the game thread. Publish only the values
    // observed by TickOnUnit, without looking up native parts on that thread.
    internal sealed class PitFloorClock
    {
        internal const float Interval = 3.5f;
        private static readonly ConditionalWeakTable<UnitEntityData, PitFloorClock> Clocks = new();
        private static readonly bool Trace = Environment.GetEnvironmentVariable("WOTR_TRACE_DELAYS") == "1";
        private UnitPartInPit _part;
        private string _pit;
        private int _ticks;
        private float _seconds;

        internal static void Observe(UnitPartInPit part, bool tick)
        {
            var unit = part.Owner.Unit;
            var pit = part.State == UnitInPitState.OnFloor ? part.AreaEffect?.UniqueId : null;
            if (string.IsNullOrEmpty(pit))
            {
                Clocks.Remove(unit);
                return;
            }

            Clocks.GetOrCreateValue(unit).Record(part, pit, tick);
        }

        internal void Record(UnitPartInPit part, string pit, bool tick)
        {
            lock (this)
            {
                if (_part != part || _pit != pit)
                {
                    _part = part;
                    _pit = pit;
                    _ticks = 0;
                }
                if (tick)
                    _ticks++;
                // The native reset immediately follows the threshold check.
                _seconds = tick ? 0 : part.CurrentRoundSeconds;
            }
        }

        internal static void Capture(UnitEntityData unit, NetworkUnit snapshot)
        {
            if (Clocks.TryGetValue(unit, out var clock))
                clock.CopyTo(snapshot);
        }

        internal void CopyTo(NetworkUnit snapshot)
        {
            lock (this)
            {
                snapshot.PitFloorId = _pit;
                snapshot.PitFloorTicks = _ticks;
                snapshot.PitFloorSeconds = _seconds;
            }
        }

        internal static void TraceDisposal(UnitEntityData unit)
        {
            if (!Clocks.TryGetValue(unit, out var clock))
                return;

            Clocks.Remove(unit);
            if (Trace && Main.ServiceProvider != null && unit.Descriptor != null)
                Main.GetLogger<PitFloorClock>().LogInformation(
                    "Pit unit disposal Unit={Unit} Pit={Pit} Ticks={Ticks} HP={HP} FinallyDead={FinallyDead}",
                    unit.UniqueId, clock._pit, clock._ticks, unit.HPLeft, unit.State.IsFinallyDead);
        }

        internal static bool CanAlign(NetworkUnit host, string pit, int ticks) =>
            !string.IsNullOrEmpty(pit) && host.PitFloorId == pit && host.PitFloorTicks == ticks &&
            host.PitFloorSeconds >= 0 && host.PitFloorSeconds < Interval;

        internal static void Apply(UnitEntityData unit, NetworkUnit host, ILogger logger)
        {
            if (!Clocks.TryGetValue(unit, out var clock))
                return;

            var part = unit.Get<UnitPartInPit>();
            if (part == null || part.State != UnitInPitState.OnFloor || part.AreaEffect?.UniqueId != host.PitFloorId)
                return;

            var before = part.CurrentRoundSeconds;
            var applied = clock.TryAlign(part, host);
            if (Trace && (!applied || before != host.PitFloorSeconds))
                logger.LogInformation("Pit floor sync Unit={Unit} Pit={Pit} Applied={Applied} LocalTicks={LocalTicks} HostTicks={HostTicks} LocalSeconds={LocalSeconds} HostSeconds={HostSeconds}",
                    host.Id, host.PitFloorId, applied, clock._ticks, host.PitFloorTicks, before, host.PitFloorSeconds);
        }

        internal bool TryAlign(UnitPartInPit part, NetworkUnit host)
        {
            lock (this)
            {
                // A completed tick may have dealt damage or started a climb.
                // Never replay it or overwrite the local completion count.
                if (part != _part || !CanAlign(host, _pit, _ticks))
                    return false;

                _seconds = part.CurrentRoundSeconds = host.PitFloorSeconds;
                return true;
            }
        }
    }
}
