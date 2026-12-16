using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Commands;
using Microsoft.Extensions.Logging;
using UnityEngine;

namespace WOTRMultiplayer.HarmonyPatches.Combat
{
    // IDs join callbacks within one player only. Compare actor/ability/target
    // occurrences across peers, never the local object numbers.
    [HarmonyPatch]
    internal sealed class ResolutionTrace
    {
        private static int next;
        private sealed class LocalId { internal readonly int Value = Interlocked.Increment(ref next); }
        private static readonly ConditionalWeakTable<object, LocalId> Ids = new();
        private static int? Id(object instance) => instance == null ? null : Ids.GetOrCreateValue(instance).Value;

        [HarmonyPrepare]
        internal static bool Prepare() => Environment.GetEnvironmentVariable("WOTR_TRACE_RESOLUTION") == "1";

        [HarmonyPatch(typeof(UnitUseAbility), "OnRun")]
        [HarmonyPostfix]
        private static void TraceOnRun(UnitUseAbility __instance, MethodBase __originalMethod) => Command(__instance, __originalMethod);

        [HarmonyPatch(typeof(UnitUseAbility), "OnStart")]
        [HarmonyPostfix]
        private static void TraceOnStart(UnitUseAbility __instance, MethodBase __originalMethod) => Command(__instance, __originalMethod);

        [HarmonyPatch(typeof(UnitUseAbility), "OnAction")]
        [HarmonyPostfix]
        private static void TraceOnAction(UnitUseAbility __instance, MethodBase __originalMethod) => Command(__instance, __originalMethod);

        [HarmonyPatch(typeof(UnitUseAbility), "OnEnded")]
        [HarmonyPostfix]
        private static void TraceOnEnded(UnitUseAbility __instance, MethodBase __originalMethod) => Command(__instance, __originalMethod);

        private static void Command(UnitUseAbility __instance, MethodBase __originalMethod)
        {
            try
            {
                if (Main.Multiplayer?.IsActive != true) return;
                var c = __instance;
                Main.GetLogger<ResolutionTrace>().LogInformation(
                    "Ability lifecycle. Stage={Stage} Actor={Actor} Ability={Ability} Target={Target} Command={Command} Cast={Cast} Started={Started} Frame={Frame}",
                    __originalMethod.Name, c.Executor?.UniqueId, c.Ability?.Blueprint?.AssetGuid, c.TargetUnit?.UniqueId,
                    Id(c), Id(c.ExecutionProcess?.Context), c.IsStarted, Time.frameCount);
            }
            catch (Exception error) { System.Diagnostics.Debug.WriteLine(error); }
        }

        [HarmonyPatch(typeof(RuleDealDamage), nameof(RuleDealDamage.OnTrigger))]
        [HarmonyPrefix]
        private static void Before(RuleDealDamage __instance) => Report(__instance, "before");

        [HarmonyPatch(typeof(RuleDealDamage), nameof(RuleDealDamage.OnTrigger))]
        [HarmonyPostfix]
        private static void After(RuleDealDamage __instance) => Report(__instance, "after");

        private static void Report(RuleDealDamage damage, string stage)
        {
            try
            {
                if (Main.Multiplayer?.IsActive != true || damage.Target == null) return;
                var target = damage.Target;
                var context = damage.Reason.Context;
                Main.GetLogger<ResolutionTrace>().LogInformation(
                    "Damage lifecycle. Stage={Stage} Actor={Actor} Target={Target} Ability={Ability} Fact={Fact} Area={Area} Attack={Attack} Cast={Cast} Rule={Rule} HP={HP} Temp={Temp} Damage={Damage} Life={Life} Position={Position} Frame={Frame}",
                    stage, damage.Initiator?.UniqueId, target.UniqueId, damage.Reason.Ability?.Blueprint?.AssetGuid,
                    damage.Reason.Fact?.Blueprint?.AssetGuid, damage.SourceArea?.AssetGuid,
                    damage.AttackRoll?.RuleAttackWithWeapon?.AttackNumber, Id(context?.SourceAbilityContext), Id(damage),
                    target.HPLeft, target.TemporaryHP, target.Damage, target.State.LifeState, target.Position.ToString("F4"), Time.frameCount);
            }
            catch (Exception error) { System.Diagnostics.Debug.WriteLine(error); }
        }
    }
}
