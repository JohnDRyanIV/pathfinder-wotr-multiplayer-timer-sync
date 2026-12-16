using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Kingmaker.Armies.TacticalCombat;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Parts;
using WOTRMultiplayer.Services.Random;

namespace WOTRMultiplayer.HarmonyPatches.Combat
{
    [HarmonyPatch]
    internal static class EffectRollPatches
    {
        private static bool Active => Main.Multiplayer.IsActive && !TacticalCombatHelper.IsActive;

        // Unit entry checks resistance before it dispatches the action list.
        [HarmonyPatch(typeof(AreaEffectEntityData), "TryOvercomeSpellResistance")]
        [HarmonyPrefix]
        internal static void Resistance(AreaEffectEntityData __instance, out EffectRollScope __state) =>
            __state = Start(__instance, "resistance");

        internal static EffectRollScope Start(AreaEffectEntityData area, string phase) =>
            Active && !string.IsNullOrEmpty(area?.UniqueId)
                ? new EffectRollScope(area.Context, area.UniqueId, phase)
                : null;

        [HarmonyPatch(typeof(UnitInPitController), nameof(UnitInPitController.TickOnUnit))]
        [HarmonyPrefix]
        internal static void Pit(UnitEntityData unit, out EffectRollScope __state)
        {
            __state = null;
            if (!Active)
                return;

            var part = unit.Get<UnitPartInPit>();
            var pit = part?.AreaEffect;
            if (string.IsNullOrEmpty(pit?.UniqueId))
                return;

            // TickOnUnit can advance through several states in one invocation.
            // ReflexCheck has a separate scope below for the actual save.
            __state = new EffectRollScope(pit.Context, pit.UniqueId, "pit");
        }

        [HarmonyPatch(typeof(UnitInPitController), "TryClimbOut")]
        [HarmonyPrefix]
        internal static void Climb(UnitPartInPit __0, out EffectRollScope __state)
        {
            __state = null;
            if (!Active)
                return;

            var pit = __0.AreaEffect;
            if (!string.IsNullOrEmpty(pit?.UniqueId))
                __state = new EffectRollScope(pit.Context, pit.UniqueId, "climb", __0.Owner.Unit.UniqueId);
        }

        [HarmonyPatch(typeof(UnitInPitController), "TryClimbOut")]
        [HarmonyFinalizer]
        internal static void RestoreClimb(EffectRollScope __state) => __state?.Dispose();

        [HarmonyPatch(typeof(UnitInPitController), "ReflexCheck")]
        [HarmonyPrefix]
        internal static void Reflex(UnitPartInPit unitInPit, out EffectRollScope __state)
        {
            __state = null;
            if (!Active)
                return;

            var pit = unitInPit.AreaEffect;
            if (!string.IsNullOrEmpty(pit?.UniqueId))
                __state = new EffectRollScope(pit.Context, pit.UniqueId, unitInPit.IsOnEdge ? "edge" : "entry");
        }

        [HarmonyPatch(typeof(Buff), nameof(Buff.TickMechanics))]
        [HarmonyPrefix]
        internal static void BuffRound(Buff __instance, out EffectRollScope __state)
        {
            // Only area-linked buffs have a shared effect identity here.
            __state = Active && !string.IsNullOrEmpty(__instance.SourceAreaEffectId)
                ? new EffectRollScope(__instance.Context, __instance.SourceAreaEffectId, $"buff:{__instance.Blueprint.AssetGuid}")
                : null;
        }

        [HarmonyPatch(typeof(AreaEffectEntityData), "TryOvercomeSpellResistance")]
        [HarmonyFinalizer]
        internal static void RestoreResistance(EffectRollScope __state) => __state?.Dispose();

        [HarmonyPatch(typeof(UnitInPitController), nameof(UnitInPitController.TickOnUnit))]
        [HarmonyFinalizer]
        internal static void RestorePit(EffectRollScope __state) => __state?.Dispose();

        [HarmonyPatch(typeof(UnitInPitController), "ReflexCheck")]
        [HarmonyFinalizer]
        internal static void RestoreReflex(EffectRollScope __state) => __state?.Dispose();

        [HarmonyPatch(typeof(Buff), nameof(Buff.TickMechanics))]
        [HarmonyFinalizer]
        internal static void RestoreBuff(EffectRollScope __state) => __state?.Dispose();
    }

    [HarmonyPatch]
    internal static class AreaActionRollPatches
    {
        [HarmonyTargetMethods]
        internal static IEnumerable<MethodBase> Targets()
        {
            var type = typeof(AbilityAreaEffectLogic);
            yield return AccessTools.Method(type, nameof(AbilityAreaEffectLogic.HandleRound));
            yield return AccessTools.Method(type, nameof(AbilityAreaEffectLogic.HandleUnitEnter));
            yield return AccessTools.Method(type, nameof(AbilityAreaEffectLogic.HandleUnitMove));
            yield return AccessTools.Method(type, nameof(AbilityAreaEffectLogic.HandleUnitExit));
        }

        [HarmonyPrefix]
        internal static void Begin(AreaEffectEntityData areaEffect, MethodBase __originalMethod, out EffectRollScope __state) =>
            __state = EffectRollPatches.Start(areaEffect, __originalMethod.Name);

        [HarmonyFinalizer]
        internal static void Restore(EffectRollScope __state) => __state?.Dispose();
    }
}
