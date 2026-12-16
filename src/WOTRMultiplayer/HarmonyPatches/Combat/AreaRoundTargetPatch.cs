using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Components.AreaEffects;
using WOTRMultiplayer.Services.GameInteraction;

namespace WOTRMultiplayer.HarmonyPatches.Combat
{
    [HarmonyPatch(typeof(AbilityAreaEffectRunAction), "OnRound")]
    internal static class AreaRoundTargetPatch
    {
        [HarmonyTranspiler]
        internal static IEnumerable<CodeInstruction> ReplaceEnumeration(IEnumerable<CodeInstruction> instructions)
        {
            var getter = AccessTools.PropertyGetter(typeof(AreaEffectEntityData), nameof(AreaEffectEntityData.InGameUnitsInside));
            var count = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(getter))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(AreaRoundExecution), nameof(AreaRoundExecution.Targets));
                    count++;
                }
                yield return instruction;
            }
            if (count != 1)
                throw new InvalidOperationException("Unexpected area action enumeration count " + count);
        }
    }
}
