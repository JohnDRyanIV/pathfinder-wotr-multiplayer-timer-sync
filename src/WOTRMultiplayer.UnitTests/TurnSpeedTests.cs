using System.Linq;
using HarmonyLib;
using Kingmaker.UI;
using NUnit.Framework;
using WOTRMultiplayer.HarmonyPatches.Combat;

namespace WOTRMultiplayer.UnitTests
{
    [NonParallelizable]
    public class TurnSpeedTests
    {
        [Test]
        public void HooksOnlySpeedCommandsAndNativeSpeedSelection()
        {
            var harmony = new Harmony("test.wotr.turn.speed");
            try
            {
                var read = AccessTools.Method(typeof(TurnSpeedScalePatches), nameof(TurnSpeedScalePatches.IsAccelerated));
                foreach (var getter in TurnSpeedScalePatches.Targets())
                {
                    var original = PatchProcessor.GetOriginalInstructions(getter);
                    Assert.That(TurnSpeedScalePatches.ReadTurnSpeed(original).Count(op => op.Calls(read)), Is.EqualTo(1));
                }
                harmony.CreateClassProcessor(typeof(PlayerUISettingsPatches)).Patch();
                harmony.CreateClassProcessor(typeof(TurnSpeedScalePatches)).Patch();
                Assert.That(harmony.GetPatchedMethods().Select(m => m.Name), Is.EquivalentTo(new[]
                {
                    "DoSpeedUp", "StopSpeedup", "get_TimeScaleInPlayerTurn", "get_TimeScaleInNonPlayerTurn"
                }));
                var settings = (PlayerUISettings)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(PlayerUISettings));
                settings.IsTBMSpeedUp = true;
                Assert.That(TurnSpeedScalePatches.IsAccelerated(settings), Is.True);
            }
            finally { harmony.UnpatchAll(harmony.Id); }
        }
    }
}
