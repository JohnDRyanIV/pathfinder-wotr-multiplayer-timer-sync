using System;
using HarmonyLib;
using Kingmaker.Designers.EventConditionActionSystem.Actions;
using Kingmaker.Designers.EventConditionActionSystem.Evaluators;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker.View.MapObjects.SriptZones;
using Microsoft.Extensions.Logging;
using WOTRMultiplayer.Services.Random;

namespace WOTRMultiplayer.HarmonyPatches.Combat
{
    // A script-zone callback can happen between turns. Bind only a direct
    // self buff's activation, never its later new-round or removal actions.
    [HarmonyPatch]
    internal sealed class ZoneEntry
    {
        internal static readonly bool Enabled = Environment.GetEnvironmentVariable("WOTR_EXPERIMENT_ZONE_ENTRY") == "1";
        [ThreadStatic] private static ZoneEntry active;
        private string zone, instance, effect;
        private UnitEntityData unit;

        [HarmonyPrepare]
        internal static bool Prepare() => Enabled;

        internal static string Effect(ScriptZone source) => EntryEffect(source?.Blueprint);

        internal static string EntryEffect(Kingmaker.Blueprints.Area.BlueprintScriptZone bp)
        {
            if (bp?.EnterActions?.Actions?.Length != 1 || bp.ExitActions?.Actions?.Length != 1 ||
                bp.EnterActions.Actions[0] is not AttachBuff { Target: ScriptZoneUnit, Duration: null } attach ||
                bp.ExitActions.Actions[0] is not DetachBuff { Target: ScriptZoneUnit } detach ||
                attach.Buff == null || attach.Buff != detach.Buff) return null;
            return attach.Buff.AssetGuid.ToString();
        }

        [HarmonyPatch(typeof(ScriptZone), "OnUnitEnter")]
        [HarmonyPrefix]
        private static void Begin(ScriptZone __instance, UnitEntityData __0, out ZoneEntry __state)
        {
            __state = active;
            active = null;
            if (Main.Multiplayer?.IsActive == true && Effect(__instance) is string effect)
                active = new ZoneEntry
                {
                    effect = effect, zone = __instance.Blueprint.AssetGuid.ToString(),
                    instance = __instance.Data?.UniqueId, unit = __0
                };
        }

        [HarmonyPatch(typeof(ScriptZone), "OnUnitEnter")]
        [HarmonyFinalizer]
        private static void End(ZoneEntry __state) => active = __state;

        [HarmonyPatch(typeof(AddFactContextActions), "OnActivate")]
        [HarmonyPrefix]
        private static void Activate(AddFactContextActions __instance, out EffectRollScope __state)
        {
            __state = null;
            var entry = active;
            if (entry == null || __instance.Fact is not Buff buff || buff.Context == null ||
                buff.Owner != entry.unit || buff.Blueprint.AssetGuid.ToString() != entry.effect) return;
            __state = new EffectRollScope(buff.Context, entry.zone, $"entry/{entry.effect}/{entry.unit.UniqueId}", pitUnit: null, entryUnit: entry.unit.UniqueId);
            Main.GetLogger<ZoneEntry>().LogInformation("Native zone entry. Zone={Zone} Unit={Unit} Effect={Effect} HP={HP} Instance={Instance} Frame={Frame}",
                entry.zone, entry.unit.UniqueId, entry.effect, entry.unit.HPLeft,
                entry.instance, UnityEngine.Time.frameCount);
        }

        [HarmonyPatch(typeof(AddFactContextActions), "OnActivate")]
        [HarmonyFinalizer]
        private static void EndActivation(EffectRollScope __state) => __state?.Dispose();
    }
}
