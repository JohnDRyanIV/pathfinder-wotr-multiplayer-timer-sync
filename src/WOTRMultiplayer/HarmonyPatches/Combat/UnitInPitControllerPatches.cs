using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Microsoft.Extensions.Logging;
using UnityEngine;
using WOTRMultiplayer.Abstractions.Random;
using WOTRMultiplayer.Extensions;
using WOTRMultiplayer.Services.GameInteraction;
using WOTRMultiplayer.Services.Random;

namespace WOTRMultiplayer.HarmonyPatches.Combat
{
    [HarmonyPatch]
    public class UnitInPitControllerPatches
    {
        private static readonly bool Trace = Environment.GetEnvironmentVariable("WOTR_TRACE_DELAYS") == "1";
        private static readonly string[] Sites = ["edge-center", "edge-retry", "climb-out"];
        internal const SeedKind PitSeeds = SeedKind.Session | SeedKind.LoadedSaveSeed | SeedKind.AreaSeed;

        [HarmonyPatch(typeof(UnitInPitController), nameof(UnitInPitController.TickOnUnit))]
        [HarmonyTranspiler]
        internal static IEnumerable<CodeInstruction> PatchTick(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator, MethodBase original)
        {
            var code = instructions.ToList();
            var sphere = AccessTools.PropertyGetter(typeof(UnityEngine.Random), nameof(UnityEngine.Random.onUnitSphere));
            var sites = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(sphere)).ToArray();
            var roundMethod = AccessTools.Method(typeof(RoundsExtension), nameof(RoundsExtension.Rounds));
            var rounds = code.FindIndex(x => x.Calls(roundMethod));
            var locals = original.GetMethodBody().LocalVariables;
            if (rounds < 3 || rounds + 10 >= code.Count ||
                !code[rounds - 3].Calls(AccessTools.PropertyGetter(typeof(UnitPartInPit), nameof(UnitPartInPit.CurrentRoundSeconds))) ||
                code[rounds + 9].opcode != OpCodes.Ceq || !code[rounds + 10].IsStloc() ||
                locals.Count < 2 || locals[1].LocalType != typeof(UnitPartInPit) ||
                sites.Length != Sites.Length || sites.Any(i => i <= rounds + 10 ||
                    i + 1 >= code.Count || (code[i + 1].operand as MethodInfo)?.Name != "ToXZ"))
            {
                if (Main.ServiceProvider != null)
                    Main.GetLogger<UnitInPitControllerPatches>().LogError("Unexpected pit controller IL. Leaving TickOnUnit unchanged.");
                return code;
            }

            // Each draw site owns a local stream for this invocation. LOS retries
            // consume only that stream, never the next climb or another unit's draws.
            var roll = AccessTools.Method(typeof(UnitInPitControllerPatches), nameof(RollUnitSphere));
            for (int i = sites.Length - 1; i >= 0; i--)
            {
                var at = sites[i];
                var stream = generator.DeclareLocal(typeof(System.Random));
                code[at] = new CodeInstruction(OpCodes.Ldarg_1).WithLabels(code[at].labels);
                code.InsertRange(at + 1, [
                    new CodeInstruction(OpCodes.Ldloc_1),
                    new CodeInstruction(OpCodes.Ldstr, Sites[i]),
                    new CodeInstruction(OpCodes.Ldloca, stream),
                    new CodeInstruction(OpCodes.Call, roll)
                ]);
            }

            // Keep the existing multiplayer threshold and the native timer reset.
            var check = new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(UnitInPitControllerPatches), nameof(CanTickRound)));
            check.WithLabels(code[rounds - 3].labels);
            code.RemoveRange(rounds - 3, 13);
            code.Insert(rounds - 3, check);
            return code;
        }

        internal static System.Random StartDraw(IValueGenerator rng, string area, string pit, string unit, string site)
        {
            var id = $"UnitInPitController:{area}:{pit}:{unit}:{site}";
            return new System.Random(rng.GetRandom(IdentifierLifetime.Area, id).Next());
        }

        private static Vector3 RollUnitSphere(UnitEntityData unit, UnitPartInPit part, string site, ref System.Random stream)
        {
            if (!Main.Multiplayer.IsActive)
                return UnityEngine.Random.onUnitSphere;

            if (stream == null)
            {
                var area = Main.Multiplayer.GetSeededContext(PitSeeds);
                stream = StartDraw(Main.Multiplayer.ValueGenerator, area.Id, part.AreaEffect.UniqueId, unit.UniqueId, site);
            }

            var point = DeterministicValueGenerator.SampleUnitSphere(stream);
            if (Trace)
                Main.GetLogger<UnitInPitControllerPatches>().LogInformation(
                    "Pit direction Pit={Pit} Unit={Unit} Site={Site} Point={Point}", part.AreaEffect.UniqueId, unit.UniqueId, site, point);
            return point.ToUnityVector3();
        }

        private static bool CanTickRound(UnitPartInPit part)
        {
            if (!Main.Multiplayer.IsActive)
                return part.CurrentRoundSeconds >= 1.Rounds().Seconds.TotalSeconds;

            var tick = part.CurrentRoundSeconds >= PitFloorClock.Interval;
            PitFloorClock.Observe(part, tick);
            if (tick && Trace)
                Main.GetLogger<UnitInPitControllerPatches>().LogInformation(
                    "Pit timer Pit={Pit} Unit={Unit} State={State} Elapsed={Elapsed} Target={Target} HP={HP} Seed={Seed}",
                    part.AreaEffect?.UniqueId, part.Owner.Unit.UniqueId, part.State, part.CurrentRoundSeconds,
                    part.TargetPosition, part.Owner.Unit.HPLeft, Main.Multiplayer.GetSeededContext().Id);
            return tick;
        }
    }
}
