using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using WOTRMultiplayer.Entities.Combat;
using WOTRMultiplayer.Entities.Units;

namespace WOTRMultiplayer.Services.GameInteraction
{
    // The normal synchronization already carries the host snapshot. Compare locally
    // before correction, without an RPC, a second state protocol or any game writes.
    internal static class MechanicalComparison
    {
        internal static readonly bool Enabled = Environment.GetEnvironmentVariable("WOTR_TRACE_MECHANICS") == "1";

        private static string Sorted(IEnumerable<string> ids) => string.Join(",", ids.OrderBy(s => s, StringComparer.Ordinal));

        private static string Seconds(TimeSpan time) => time == TimeSpan.MaxValue ? "never" :
            Math.Round(time.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static string Buff(NetworkBuff buff) => FormattableString.Invariant(
            $"{buff.CasterId}/{buff.Rank}/{(buff.IsPermanent ? "permanent" : Seconds(buff.TimeLeft))}/{Seconds(buff.NextTickTime)}");

        private static SortedDictionary<string, string> Snapshot(NetworkCombatState state)
        {
            var rows = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var unit in state.Units)
            {
                var id = unit.Id;
                rows[id + "/damage"] = FormattableString.Invariant($"{unit.Descriptor?.Damage}/{unit.Descriptor?.State?.Prone?.Active}");
                if (unit.Position is { } p)
                    rows[id + "/position"] = FormattableString.Invariant($"{p.X:F1},{p.Y:F1},{p.Z:F1}");
                if (unit.CombatState is { } combat)
                {
                    rows[id + "/engagement"] = Sorted(combat.EngagedUnits.Select(e => e.UnitId)) + "|" +
                        Sorted(combat.EngagedBy.Select(e => e.UnitId));
                    rows[id + "/opportunity"] = combat.OpportunityCount?.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                if (unit.BuffCollection != null)
                    foreach (var group in unit.BuffCollection.Buffs.GroupBy(b => b.BlueprintId))
                        rows[id + "/buffs/" + group.Key] = Sorted(group.Select(Buff));
                if (unit.PitFloorId != null)
                    rows[id + "/pit"] = FormattableString.Invariant($"{unit.PitFloorId}/{unit.PitFloorTicks}/{unit.PitFloorSeconds:F1}");
            }
            foreach (var area in state.AreaEffects)
                rows["area/" + area.Id] = Sorted(area.UnitsInside);
            return rows;
        }

        internal static IEnumerable<string> Differences(NetworkCombatState host, NetworkCombatState local)
        {
            var left = Snapshot(host);
            var right = Snapshot(local);
            foreach (var key in left.Keys.Union(right.Keys).OrderBy(k => k, StringComparer.Ordinal))
            {
                left.TryGetValue(key, out var a);
                right.TryGetValue(key, out var b);
                if (a == null && key.EndsWith("/opportunity", StringComparison.Ordinal))
                    continue; // Older builds do not send this field.
                if (a != b)
                    yield return $"{key} host={a ?? "missing"} local={b ?? "missing"}";
            }
        }

        private static string Field(string difference) =>
            difference.Substring(0, difference.IndexOf(" host=", StringComparison.Ordinal));

        internal static IEnumerable<string> Concealed(IEnumerable<string> before, IEnumerable<string> after)
        {
            var remaining = new HashSet<string>(after.Select(Field), StringComparer.Ordinal);
            return before.Where(row => !remaining.Contains(Field(row)));
        }

        internal static Action Report(ILogger log, string phase, NetworkCombatState host, Func<NetworkCombatState> local)
        {
            try
            {
                var differences = Differences(host, local()).ToList();
                if (differences.Count != 0)
                    log.LogWarning("Mechanical differences before correction. Phase={Phase}, Count={Count}, First={Details}",
                        phase, differences.Count, string.Join("; ", differences.Take(8).Select(s => s.Length > 500 ? s.Substring(0, 500) : s)));
                return () =>
                {
                    try
                    {
                        var after = Differences(host, local()).ToList();
                        var hidden = Concealed(differences, after).ToList();
                        if (differences.Count != 0 || after.Count != 0)
                            log.LogInformation("Reconciliation. Phase={Phase}, Before={Before}, After={After}, Concealed={Count}, Hidden={Hidden}, Remaining={Remaining}",
                                phase, differences.Count, after.Count, hidden.Count,
                                string.Join("; ", hidden.Take(8)), string.Join("; ", after.Take(8)));
                    }
                    catch (Exception error)
                    {
                        log.LogWarning(error, "Mechanical comparison unavailable after {Phase}", phase);
                    }
                };
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Mechanical comparison unavailable at {Phase}", phase);
                return null;
            }
        }
    }
}
