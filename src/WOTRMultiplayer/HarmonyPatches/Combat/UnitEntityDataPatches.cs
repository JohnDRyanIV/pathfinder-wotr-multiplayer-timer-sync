using HarmonyLib;
using Kingmaker.EntitySystem.Entities;
using WOTRMultiplayer.Services.GameInteraction;

namespace WOTRMultiplayer.HarmonyPatches.Combat
{
    [HarmonyPatch]
    public class UnitEntityDataPatches
    {
        [HarmonyPatch(typeof(UnitEntityData), "OnDispose")]
        [HarmonyPrefix]
        internal static void TracePitDisposal(UnitEntityData __instance)
        {
            SpiderTrace.Record(__instance, "dispose");
            PitFloorClock.TraceDisposal(__instance);
        }

        [HarmonyPatch(typeof(UnitEntityData), nameof(UnitEntityData.JoinCombat))]
        [HarmonyPrefix]
        public static bool UnitEntityData_JoinCombat_Prefix(UnitEntityData __instance)
        {
            if (!Main.Multiplayer.IsActive)
            {
                return true;
            }

            var canContinue = Main.Multiplayer.CanUnitJoinCombat(__instance.UniqueId, __instance.GroupId);
            return canContinue;
        }
    }
}
