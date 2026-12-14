using System.Collections.Generic;
using HarmonyLib;
using Kingmaker;
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.AreaLogic.Cutscenes.Commands;
using Kingmaker.Blueprints;
using Kingmaker.Controllers;

namespace WOTRMultiplayer.HarmonyPatches.GameInstance
{
    [HarmonyPatch]
    public class CutscenePatches
    {
        // These gameplay tracks are not marked IsBackground. Match the cutscene
        // blueprint, not the entire map, so dialogue and camera timing stay local.
        private static readonly HashSet<BlueprintGuid> EnvironmentalScenes = new()
        {
            // Blackwater (KohhDungeon) TeslaTrap 1-4 and ChemicalLabFire
            BlueprintGuid.Parse("0cc91e65c4cdefa4fa1620143be2ff6d"),
            BlueprintGuid.Parse("c55089d520e862740922af189be02c7c"),
            BlueprintGuid.Parse("e10085c13eee4823ac81ec7ffeb12d48"),
            BlueprintGuid.Parse("f9b0344736ba4e0da4b5feaacd715f4e"),
            BlueprintGuid.Parse("931f4cc4358b00147898944e1d936fc8"),
            // The Enigma (AreshkagalDungeon) FlavorTrap tracks
            BlueprintGuid.Parse("eaec488abc2985f4b56200634326a7a3"),
            BlueprintGuid.Parse("37275bc2c9e2f0149cfb268db5abb72c"),
            BlueprintGuid.Parse("9f4f468fc3044d64095546ea21f8038e"),
            BlueprintGuid.Parse("523ffffe2f1732341ba5b5833025acba"),
            BlueprintGuid.Parse("e305f3eaa4c38b24a8ede7979786b283"),
            // Infinite mummy controller, boss and both summon packs
            BlueprintGuid.Parse("ff08f893740bf4542b12005115e8bbe6"),
            BlueprintGuid.Parse("5790103178ad51f43b66d0b1a363779e"),
            BlueprintGuid.Parse("439d43bef0dc7514b9751b7baee695b2"),
            BlueprintGuid.Parse("cd9ed548ced3b43480d07ed0be50f35a"),
            // Drezen catapult tracks. TrapCastSpellPatches still suppresses damage.
            BlueprintGuid.Parse("9faa85e38fd323a4abe217c90a05f827"),
            BlueprintGuid.Parse("8b3077c854e5adf404ccdf84eb285219")
        };

        // The track reads Finished immediately after SetTime and advances on true.
        // Leave explicit interrupts and cinematic skips to the game.
        [HarmonyPatch(typeof(CommandDelay), nameof(CommandDelay.SetTime))]
        [HarmonyPostfix]
        public static void CommandDelay_SetTime_Postfix(CommandDelay __instance, double time, CutscenePlayerData player)
        {
            if (!Main.Multiplayer.IsActive || CutsceneController.Skipping ||
                !EnvironmentalScenes.Contains(player.Cutscene.AssetGuid))
                return;

            var data = player.GetCommandData<CommandDelay.Data>(__instance);
            if (data.Time <= 0.0001f)
                return;

            var id = $"{player.Cutscene.AssetGuid}:{player.PlayActionId}:{__instance.AssetGuid}";
            var maximum = __instance.Random ? System.Math.Max(__instance.Time, __instance.MaxTime) : __instance.Time;
            data.Finished = Main.Multiplayer.TickEnvironmentalDelay(id, data.Finished, time - maximum);
        }

        [HarmonyPatch(typeof(Game), nameof(Game.SkipCutscene))]
        [HarmonyPrefix]
        public static void Game_SkipCutscene_Prefix(out CutsceneSkipState __state)
        {
            if (!Main.Multiplayer.IsActive)
            {
                __state = null;
                return;
            }

            __state = new CutsceneSkipState
            {
                ShouldStartSkipping = CutsceneController.s_ShouldStartSkipping,
                Skipping = CutsceneController.Skipping
            };
        }

        [HarmonyPatch(typeof(Game), nameof(Game.SkipCutscene))]
        [HarmonyPostfix]
        public static void Game_SkipCutscene_Postfix(CutsceneSkipState __state)
        {
            if (!Main.Multiplayer.IsActive)
            {
                return;
            }

            // player can spam skip (enter keypress) which should be filtered to avoid spamming network messages
            if (!__state.ShouldStartSkipping && CutsceneController.s_ShouldStartSkipping || !__state.Skipping && CutsceneController.Skipping)
            {
                Main.Multiplayer.OnCutsceneSkip();
            }
        }


        public class CutsceneSkipState
        {
            public bool ShouldStartSkipping { get; set; }

            public bool Skipping { get; set; }
        }
    }
}
