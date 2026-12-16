using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.View;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Microsoft.Extensions.Logging;
using UnityEngine;
using WOTRMultiplayer.Extensions;

namespace WOTRMultiplayer.HarmonyPatches.RandomIdGeneration
{
    [HarmonyPatch]
    internal sealed class PetPlacement
    {
        [ThreadStatic] private static string current;
        private static readonly bool Trace = Environment.GetEnvironmentVariable("WOTR_TRACE_RESOLUTION") == "1";
        private static readonly bool Groups = Environment.GetEnvironmentVariable("WOTR_EXPERIMENT_GROUP_PLACEMENT") == "1";
        private static readonly bool Summons = Environment.GetEnvironmentVariable("WOTR_EXPERIMENT_SUMMON_PLACEMENT") == "1";
        private static readonly bool Seed = Environment.GetEnvironmentVariable("WOTR_EXPERIMENT_PET_PLACEMENT") == "1";

        [HarmonyPrepare]
        internal static bool Prepare() => Seed || Summons || Groups || Trace;

        [HarmonyPatch(typeof(AddPet), "TryUpdatePet")]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> PetScope(IEnumerable<CodeInstruction> instructions) =>
            Scope(instructions, nameof(PlacePet));

        [HarmonyPatch(typeof(ContextActionSpawnMonster), "RunAction")]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> SummonScope(IEnumerable<CodeInstruction> instructions) =>
            Scope(instructions, nameof(PlaceSummon));

        private static IEnumerable<CodeInstruction> Scope(IEnumerable<CodeInstruction> instructions, string wrapper)
        {
            var place = AccessTools.Method(typeof(FreePlaceSelector), "PlaceSpawnPlaces",
                new[] { typeof(int), typeof(float), typeof(Vector3) });
            var relaxed = AccessTools.Method(typeof(FreePlaceSelector), "GetRelaxedPosition",
                new[] { typeof(int), typeof(bool) });
            foreach (var op in instructions)
            {
                if (op.Calls(relaxed))
                {
                    yield return op;
                    yield return CodeInstruction.Call(typeof(PetPlacement), nameof(RecordPosition));
                    continue;
                }
                if (!op.Calls(place)) { yield return op; continue; }
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
                yield return CodeInstruction.Call(typeof(PetPlacement), wrapper);
            }
        }

        private static Vector3 RecordPosition(Vector3 point)
        {
            if (Main.Multiplayer?.IsActive == true)
                Main.GetLogger<PetPlacement>().LogInformation("Native spawn point. Position={Position}", point.ToString("F4"));
            return point;
        }

        private static void PlacePet(int count, float radius, Vector3 origin, AddPet pet) =>
            Place(count, radius, origin, Main.Multiplayer?.IsActive == true && count == 1
                ? $"Pet:{pet.Owner.UniqueId}:{pet.Pet?.AssetGuid}" : null);

        private static void PlaceSummon(int count, float radius, Vector3 origin, ContextActionSpawnMonster action) =>
            Place(count, radius, origin, Main.Multiplayer?.IsActive == true && count > 0 && action.Context?.MaybeCaster is { } caster
                ? SummonSource(count, caster.UniqueId, action.Blueprint?.AssetGuid.ToString(), action.name) : null);

        internal static string SummonSource(int count, string caster, string blueprint, string action)
        {
            if (count < 1 || string.IsNullOrEmpty(caster) || string.IsNullOrEmpty(blueprint)) return null;
            if (count == 1) return $"Summon:{caster}:{blueprint}:{action}";
            // The first slot starts at the origin, and relaxing it can move adjacent slots.
            // Group draws must not consume a single creature's separation stream.
            if (string.IsNullOrWhiteSpace(action)) return null;
            return FormattableString.Invariant($"Group:{count}:{caster}:{blueprint}:{action}");
        }

        private static void Place(int count, float radius, Vector3 origin, string source)
        {
            var previous = current;
            try
            {
                current = source;
                FreePlaceSelector.PlaceSpawnPlaces(count, radius, origin);
                if (current != null)
                    Main.GetLogger<PetPlacement>().LogInformation("Spawn placement. Source={Source} Origin={Origin}",
                        source, origin.ToString("F4"));
            }
            finally { current = previous; }
        }

        // Observe the native list before relaxation. The vector holds X, Z and
        // corpulence. Read identities only for diagnostics, without reordering.
        [HarmonyPatch(typeof(FreePlaceSelector), "CollectUnitObstacles")]
        [HarmonyPostfix]
        private static void Obstacles(List<Vector3> ___s_Obstacles)
        {
            if (!Trace || current == null) return;
            try
            {
                var labels = new Dictionary<Vector2, string>();
                foreach (var unit in Kingmaker.Game.Instance.State.Units)
                {
                    if (unit == null || !unit.IsInGame || unit.Descriptor.State.IsDead) continue;
                    var p = new Vector2(unit.Position.x, unit.Position.z);
                    labels[p] = labels.TryGetValue(p, out var prior) ? prior + "+" + unit.UniqueId : unit.UniqueId;
                }
                var rows = ___s_Obstacles.ConvertAll(o =>
                    (labels.TryGetValue(new Vector2(o.x, o.y), out var id) ? id : "?") + "@" +
                    FormattableString.Invariant($"{o.x:R},{o.y:R},{o.z:R}"));
                Main.GetLogger<PetPlacement>().LogInformation("Spawn obstacles. Source={Source} Ordered={Ordered}",
                    current, string.Join("|", rows));
            }
            catch (Exception error)
            {
                System.Diagnostics.Debug.WriteLine(error);
            }
        }

        [HarmonyPatch(typeof(FreePlaceSelector), "MoveAwayFromObstacle")]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Direction(IEnumerable<CodeInstruction> instructions)
        {
            var random = AccessTools.PropertyGetter(typeof(UnityEngine.Random), nameof(UnityEngine.Random.insideUnitCircle));
            foreach (var op in instructions)
            {
                yield return op;
                // Keep Unity's native draw and the engine's normalization and path checks.
                if (op.Calls(random)) yield return CodeInstruction.Call(typeof(PetPlacement), nameof(Choose));
            }
        }

        private static Vector2 Choose(Vector2 native)
        {
            var source = current;
            if (source == null) return native;
            var enabled = source.StartsWith("Pet:", StringComparison.Ordinal) ? Seed :
                source.StartsWith("Group:", StringComparison.Ordinal) ? Groups : Summons;
            var context = Main.Multiplayer.GetSeededContext();
            var key = $"Placement:{source}_{context.Id}";
            var chosen = enabled ? Main.Multiplayer.ValueGenerator.GetRandomUnitCircle(context.Lifetime, key).ToUnityVector2() : native;
            Main.GetLogger<PetPlacement>().LogInformation("Spawn separation. Key={Key} Native={Native} Selected={Selected}",
                key, native.ToString("F5"), chosen.ToString("F5"));
            return chosen;
        }
    }
}
