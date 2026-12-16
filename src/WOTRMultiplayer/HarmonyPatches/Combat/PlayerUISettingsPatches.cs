using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Kingmaker.UI;

namespace WOTRMultiplayer.HarmonyPatches.Combat
{
    [HarmonyPatch]
    public class PlayerUISettingsPatches
    {
        [HarmonyPatch(typeof(PlayerUISettings), nameof(PlayerUISettings.DoSpeedUp))]
        [HarmonyPrefix]
        public static bool PlayerUISettings_DoSpeedUp_Prefix()
        {
            if (!Main.Multiplayer.IsActive)
                return true;

            Main.Multiplayer.RequestTurnSpeedUp();
            return false;
        }

        [HarmonyPatch(typeof(PlayerUISettings), nameof(PlayerUISettings.StopSpeedup))]
        [HarmonyPostfix]
        internal static void OnStop() => Main.Multiplayer?.StopTurnSpeedUp();
    }

    // Read the network flag only where the game chooses its native time scale.
    // No synthetic Space press, persistent UI setting or global time scale write.
    [HarmonyPatch]
    internal static class TurnSpeedScalePatches
    {
        [HarmonyTargetMethods]
        internal static IEnumerable<MethodBase> Targets()
        {
            yield return AccessTools.PropertyGetter(typeof(PlayerUISettings), nameof(PlayerUISettings.TimeScaleInPlayerTurn));
            yield return AccessTools.PropertyGetter(typeof(PlayerUISettings), nameof(PlayerUISettings.TimeScaleInNonPlayerTurn));
        }

        [HarmonyTranspiler]
        internal static IEnumerable<CodeInstruction> ReadTurnSpeed(IEnumerable<CodeInstruction> instructions)
        {
            var field = AccessTools.Field(typeof(PlayerUISettings), nameof(PlayerUISettings.IsTBMSpeedUp));
            foreach (var instruction in instructions)
            {
                if (instruction.LoadsField(field))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(TurnSpeedScalePatches), nameof(IsAccelerated));
                }
                yield return instruction;
            }
        }

        internal static bool IsAccelerated(PlayerUISettings settings) =>
            Main.Multiplayer?.IsActive == true ? Main.Multiplayer.IsTurnAccelerated : settings.IsTBMSpeedUp;
    }
}
