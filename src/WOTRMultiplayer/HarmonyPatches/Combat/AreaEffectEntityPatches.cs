using System;
using HarmonyLib;
using Kingmaker.Armies.TacticalCombat;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using WOTRMultiplayer.Entities.AreaEffects;
using WOTRMultiplayer.Services.GameInteraction;
using MechanicalEvent = WOTRMultiplayer.Networking.Messages.Contracts.MechanicalEvent;
using WOTRMultiplayer.Services.Random;

namespace WOTRMultiplayer.HarmonyPatches.Combat
{
    [HarmonyPatch]
    public class AreaEffectEntityPatches
    {
        [HarmonyPatch(typeof(AbilityAreaEffectLogic), nameof(AbilityAreaEffectLogic.HandleRound))]
        [HarmonyPrefix]
        internal static bool AbilityAreaEffectLogic_HandleRound_Prefix(AbilityAreaEffectLogic __instance, AreaEffectEntityData areaEffect, out IDisposable __state)
        {
            __state = null;
            if (!Main.Multiplayer.IsActive || TacticalCombatHelper.IsActive)
            {
                return true;
            }

            if (AreaRoundExecution.TryEnterReplay(areaEffect, __instance, out __state))
                return true;

            var networkAreaEffect = Main.Mapper.Map<NetworkAreaEffect>(areaEffect);
            if (AreaRoundExecution.ActionFor(areaEffect) == __instance)
                networkAreaEffect.RoundAction = new MechanicalEvent
                {
                    Kind = MechanicalEvent.AreaRound, SourceId = areaEffect.UniqueId,
                    BlueprintId = areaEffect.Blueprint.AssetGuid.ToString()
                };
            if (!Main.Multiplayer.OnAreaEffectTriggered(networkAreaEffect))
                return false;

            if (networkAreaEffect.Recording)
                __state = new AreaRoundExecution(areaEffect, networkAreaEffect);
            else if (networkAreaEffect.OpeningSeedId != null || OpeningAreaEffect.Current != null)
                __state = new OpeningAreaEffect(networkAreaEffect);
            return true;
        }

        [HarmonyPatch(typeof(AbilityAreaEffectLogic), nameof(AbilityAreaEffectLogic.HandleRound))]
        [HarmonyFinalizer]
        internal static void RestoreRoundContext(IDisposable __state, Exception __exception = null)
        {
            if (__exception != null && __state is AreaRoundExecution round)
                round.Failed();
            __state?.Dispose();
        }
    }
}
