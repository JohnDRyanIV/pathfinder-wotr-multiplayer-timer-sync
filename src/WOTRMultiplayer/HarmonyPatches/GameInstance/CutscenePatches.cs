using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using Kingmaker;
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.AreaLogic.Cutscenes.Commands;
using Kingmaker.Blueprints;
using Kingmaker.Controllers;
using Kingmaker.Designers.EventConditionActionSystem.Actions;
using Microsoft.Extensions.Logging;

namespace WOTRMultiplayer.HarmonyPatches.GameInstance
{
    [HarmonyPatch]
    public class CutscenePatches
    {
        // These gameplay tracks are not marked IsBackground. Match the cutscene
        // blueprint, not the entire map, so dialogue and camera timing stay local.
        private static readonly HashSet<BlueprintGuid> TrapScenes = new()
        {
            BlueprintGuid.Parse("81a90c6441e2437f87db3105720ee2cf"), // DLC5_FreezingHellRain
            BlueprintGuid.Parse("ca5bb1659f1f40f683076dc28c63b92d"), // DLC5_FreezingRainControl
            BlueprintGuid.Parse("59d6ab94fca44f5c954aaa0971fabce1"), // DLC5_MiniFreezingRainControl
            BlueprintGuid.Parse("15dffebf30dd44e9996e4a2a7114cc7e"), // DLC5_SithhudSwordHand
            BlueprintGuid.Parse("02670f182f1018046bb7c97a79b7f54a"), // ActivateCycleTrap1
            BlueprintGuid.Parse("5abfc2ed7d64cdf47af38036daa022e6"), // ActivateCycleTrap2
            BlueprintGuid.Parse("d662705950e214f4b91a5ef4cbc5dc45"), // MinotaurAltarTrap
            BlueprintGuid.Parse("94b16b6932704515b5697fc00a7c6766"), // SuperTrapActivated
            BlueprintGuid.Parse("a5768091c2b82fb468af2c595271c446"), // LabyrinthTrapsController
            BlueprintGuid.Parse("90fe21742e9d4ec7a270747d440ec632"), // magic_scroll_activate
        };

        // Named actions can be copied across parallel tracks. Include the owning command.
        internal static string TrapActionId(Kingmaker.ElementsSystem.Element element)
        {
            var player = CommandAction.PlayerData.Current?.Player;
            if (player?.Cutscene == null || !TrapScenes.Contains(player.Cutscene.AssetGuid) ||
                element.Owner is not CommandAction command || CutsceneController.Skipping)
                return null;

            return $"{player.Cutscene.AssetGuid}:{player.PlayActionId}:{command.AssetGuid}:{element.name}";
        }

        private static readonly HashSet<BlueprintGuid> EnvironmentalScenes = new(TrapScenes)
        {
            // Blackwater (KohhDungeon) TeslaTrap 1-4 and ChemicalLabFire
            BlueprintGuid.Parse("0cc91e65c4cdefa4fa1620143be2ff6d"),
            BlueprintGuid.Parse("c55089d520e862740922af189be02c7c"),
            BlueprintGuid.Parse("e10085c13eee4823ac81ec7ffeb12d48"),
            BlueprintGuid.Parse("f9b0344736ba4e0da4b5feaacd715f4e"),
            BlueprintGuid.Parse("931f4cc4358b00147898944e1d936fc8"),
            // Blackwater LastBossAddsSpawn1-4 each start with a random 2-10 second delay.
            BlueprintGuid.Parse("7d100b36500268643a4f1b8933eb9c5f"),
            BlueprintGuid.Parse("71c08530a8bf0874497c2b0dfa443694"),
            BlueprintGuid.Parse("0eab2a3ddd2c02f46bf674cd4e461d72"),
            BlueprintGuid.Parse("c6fe4ed122ff29b4fad095062b71e06a"),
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

        // Keep the native candidate list, condition checks, FirstTrack branch
        // and list-pool cleanup. Only the random list lookup changes.
        [HarmonyPatch(typeof(CutscenePlayerGateData), nameof(CutscenePlayerGateData.SelectTrackToStart))]
        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> CutscenePlayerGateData_SelectTrackToStart_Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var range = AccessTools.Method(typeof(UnityEngine.Random), nameof(UnityEngine.Random.Range), [typeof(int), typeof(int)]);
            var getItem = AccessTools.PropertyGetter(typeof(List<CutscenePlayerTrackData>), "Item");
            var i = code.FindIndex(x => x.Calls(range));
            if (i < 0 || i + 1 >= code.Count || !code[i + 1].Calls(getItem) || code.FindLastIndex(x => x.Calls(range)) != i)
            {
                Main.GetLogger<CutscenePatches>().LogError("Environmental gate selection patch skipped: unexpected SelectTrackToStart IL");
                return code;
            }

            // Stack before Range is [eligible tracks, min, max]. Retain labels
            // and exception boundaries on the existing instructions.
            code[i].opcode = OpCodes.Ldarg_0;
            code[i].operand = null;
            code[i + 1].opcode = OpCodes.Call;
            code[i + 1].operand = AccessTools.Method(typeof(CutscenePatches), nameof(SelectTrack));
            return code;
        }

        private static CutscenePlayerTrackData SelectTrack(List<CutscenePlayerTrackData> eligible, int min, int max, CutscenePlayerGateData gate)
        {
            var player = gate.Player;
            if (Main.Multiplayer.IsActive && !CutsceneController.Skipping && player?.Cutscene != null &&
                gate.Gate.ActivationMode == Gate.ActivationModeType.RandomTrack &&
                EnvironmentalScenes.Contains(player.Cutscene.AssetGuid))
            {
                var id = $"{player.Cutscene.AssetGuid}:{player.PlayActionId}:{gate.Gate.AssetGuid}";
                var choice = Main.Multiplayer.SelectEnvironmentalTrack(id, max - min);
                if (choice.HasValue)
                {
                    var track = eligible[min + choice.Value.Index];
                    if (System.Environment.GetEnvironmentVariable("WOTR_TRACE_DELAYS") == "1")
                    {
                        var command = track.Track.Commands?.FirstOrDefault();
                        var spell = (command as CommandAction)?.Action?.Actions?.OfType<TrapCastSpell>().FirstOrDefault()?.Spell;
                        Main.GetLogger<CutscenePatches>().LogInformation(
                            "Gate selected {GateId} activation {Sequence} track {TrackIndex} of {Count} command {Command} spell {Spell}",
                            id, choice.Value.Sequence, track.TrackIndex, eligible.Count, command?.AssetGuid, spell?.name);
                    }
                    return track;
                }
            }

            return eligible[UnityEngine.Random.Range(min, max)];
        }

        // StartCommand clears the per-player data on each new run. Reserve its
        // sequence before completion order can differ between overlapping tracks.
        [HarmonyPatch(typeof(CommandDelay), nameof(CommandDelay.OnRun))]
        [HarmonyPostfix]
        public static void CommandDelay_OnRun_Postfix(CommandDelay __instance, CutscenePlayerData player, bool skipping)
        {
            if (!skipping)
                SyncDelay(__instance, player, 0, starting: true);
        }

        // The track reads Finished immediately after SetTime and advances on true.
        // Leave explicit interrupts and cinematic skips to the game.
        [HarmonyPatch(typeof(CommandDelay), nameof(CommandDelay.SetTime))]
        [HarmonyPostfix]
        public static void CommandDelay_SetTime_Postfix(CommandDelay __instance, double time, CutscenePlayerData player)
            => SyncDelay(__instance, player, time, starting: false);

        private static void SyncDelay(CommandDelay __instance, CutscenePlayerData player, double time, bool starting)
        {
            if (!Main.Multiplayer.IsActive || CutsceneController.Skipping ||
                !EnvironmentalScenes.Contains(player.Cutscene.AssetGuid))
                return;

            var data = player.GetCommandData<CommandDelay.Data>(__instance);
            if (data.Time <= 0.0001f)
                return;

            var id = $"{player.Cutscene.AssetGuid}:{player.PlayActionId}:{__instance.AssetGuid}";
            var maximum = __instance.Random ? System.Math.Max(__instance.Time, __instance.MaxTime) : __instance.Time;
            var finished = Main.Multiplayer.TickEnvironmentalDelay(id, data, data.Finished, time - maximum, starting);
            if (!starting)
                data.Finished = finished;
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
