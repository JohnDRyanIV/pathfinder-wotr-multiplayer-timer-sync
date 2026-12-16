using HarmonyLib;
using WOTRMultiplayer.Abstractions;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace WOTRMultiplayer.HarmonyPatches.ContextActions
{
    [HarmonyPatch]
    public class ContextActionHideInPlainSightPatches
    {
        [HarmonyPatch(typeof(ContextActionHideInPlainSight), nameof(ContextActionHideInPlainSight.RunAction))]
        [HarmonyPrefix]
        public static void ContextActionHideInPlainSight_RunAction_Prefix(ContextActionHideInPlainSight __instance)
        {
            // Combat replays the ability on every peer. RunAction itself ticks
            // stealth, so a second network request would roll it again.
            if (!NeedsStealthMessage(Main.Multiplayer))
            {
                return;
            }

            Main.Multiplayer.OnSetUnitStealthEnabled(__instance.Target.Unit.UniqueId, isEnabled: true, isForced: true);
        }

        internal static bool NeedsStealthMessage(IMultiplayer multiplayer) =>
            multiplayer.IsActive && !multiplayer.IsInCombat;
    }
}
