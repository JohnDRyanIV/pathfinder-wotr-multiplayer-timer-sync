using System;
using System.Collections.Generic;
using HarmonyLib;
using Kingmaker.Controllers.Combat;
using Kingmaker.EntitySystem.Entities;
using Microsoft.Extensions.Logging;

namespace WOTRMultiplayer.HarmonyPatches.Combat
{
    [HarmonyPatch(typeof(UnitCombatEngagementController), "TickUnit")]
    internal sealed class RetiredEngagements
    {
        [HarmonyPrepare]
        internal static bool Prepare() => Environment.GetEnvironmentVariable("WOTR_EXPERIMENT_RETIRED_EDGES") == "1";

        [HarmonyPrefix]
        private static void Before(UnitEntityData __0)
        {
            if (Main.Multiplayer?.IsActive == true && __0?.CombatState != null)
                RemoveRetired(__0);
        }

        // Native reach dereferences the target view. A disposed target left in
        // this dictionary aborts the scan for all the remaining live targets.
        internal static void RemoveRetired(UnitEntityData unit)
        {
            var edges = unit.CombatState.m_EngagedUnits;
            List<UnitEntityData> retired = null;
            foreach (var target in edges.Keys)
            {
                if ((target.IsDisposed || target.Destroyed) && target.View == null)
                    (retired ??= []).Add(target);
            }
            if (retired == null) return;

            foreach (var target in retired)
            {
                // Mirror graph teardown. Disengage would provoke a new attack.
                edges.Remove(target);
                target.CombatState?.m_EngagedBy.Remove(unit);
                Main.GetLogger<RetiredEngagements>().LogInformation(
                    "Removed retired engagement. Attacker={Attacker}, Target={Target}", unit.UniqueId, target.UniqueId);
            }
        }
    }
}
