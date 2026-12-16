using System;
using System.Linq;
using HarmonyLib;
using Kingmaker.Armies.TacticalCombat;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Commands;
using Microsoft.Extensions.Logging;
using UnityEngine;

namespace WOTRMultiplayer.HarmonyPatches.Combat
{
    [HarmonyPatch]
    internal class AttackTrace
    {
        [HarmonyPrepare]
        internal static bool Enabled() => Environment.GetEnvironmentVariable("WOTR_TRACE_ATTACKS") == "1";

        [HarmonyPatch(typeof(UnitAttack), nameof(UnitAttack.UpdateTarget))]
        [HarmonyPrefix]
        private static void BeforeTarget(UnitAttack __instance, out UnitEntityData __state)
        {
            try { __state = __instance.Target; }
            catch (Exception) { __state = null; }
        }

        [HarmonyPatch(typeof(UnitAttack), nameof(UnitAttack.UpdateTarget))]
        [HarmonyPostfix]
        private static void AfterTarget(UnitAttack __instance, UnitEntityData __state, bool __result)
        {
            Record(__instance, __result ? "retarget" : "failed", __state);
        }

        [HarmonyPatch(typeof(UnitAttack), nameof(UnitAttack.TriggerAttackRule))]
        [HarmonyPrefix]
        private static void BeforeRule(UnitAttack __instance) => Record(__instance, "rule", null);

        internal static UnitAttack BeforeMove(UnitEntityData unit, string requestedMode)
        {
            try
            {
                if (unit.Commands.Standard is UnitAttack attack && Enabled() && attack.IsAttackFull)
                {
                    RecordMove(unit, attack, "before", requestedMode);
                    return attack;
                }
            }
            catch (Exception) { }
            return null;
        }

        internal static void RecordMove(UnitEntityData unit, UnitAttack attack, string stage, string requestedMode)
        {
            try
            {
                Main.GetLogger<AttackTrace>().LogInformation(
                    "Full attack move. Stage={Stage} Unit={Unit} Command={Command} Index={Index} LastRule={LastRule} Running={Running} InterruptRequested={InterruptRequested} Standard={Standard} Mode={Mode} Requested={Requested} Frame={Frame}",
                    stage, unit.UniqueId, FullAttackPatches.BoundCommand(attack), attack.GetAttackIndex(),
                    attack.LastAttackRule?.AttackNumber, attack.IsRunning, attack.InterruptAsSoonAsPossible,
                    ReferenceEquals(unit.Commands.Standard, attack), Kingmaker.Game.Instance.TurnBasedCombatController.CurrentTurn?.m_AttackMode,
                    requestedMode, Time.frameCount);
            }
            catch (Exception)
            {
                // Movement cannot depend on the old command surviving replacement.
            }
        }

        internal static void RecordEnd(UnitAttack attack, int command, int? approved)
        {
            try
            {
                if (!Enabled()) return;
                var index = attack.GetAttackIndex();
                var planned = attack.AllAttacks.Count;
                // Capture callers only for short commands. Rule entry, roll and impact are separate.
                var path = index >= planned ? null : string.Join(" > ",
                    new System.Diagnostics.StackTrace(false).GetFrames()?.Skip(1).Take(16)
                        .Select(frame => frame.GetMethod())
                        .Select(method => $"{method?.DeclaringType?.Name}.{method?.Name}") ?? []);
                Main.GetLogger<AttackTrace>().LogInformation(
                    "Full attack end. Unit={Unit} Command={Command} Index={Index} Planned={Planned} Approved={Approved} LastRule={LastRule} Result={Result} InterruptRequested={InterruptRequested} Frame={Frame} Path={Path}",
                    attack.Executor?.UniqueId, command, index, planned, approved, attack.LastAttackRule?.AttackNumber,
                    attack.Result, attack.InterruptAsSoonAsPossible, Time.frameCount, path);
            }
            catch (Exception)
            {
                // Teardown must never depend on diagnostics.
            }
        }

        private static void Record(UnitAttack command, string stage, UnitEntityData previous)
        {
            try
            {
                if (!Main.Multiplayer.IsActive || TurnControllerPatches.IsSimulation.Value || TacticalCombatHelper.IsActive)
                    return;

                if (stage == "retarget" && ReferenceEquals(previous, command.Target))
                    return;
                if (stage == "rule")
                    previous = command.LastAttackRule?.Target;

                var animation = command.PlannedAttack?.AnimationHandle;
                Main.GetLogger<AttackTrace>().LogInformation(
                    "Attack trace Stage={Stage} Unit={Unit} Index={Index} NextRule={NextRule} Launched={Launched} HitFlags={HitFlags} Target={Target} Previous={Previous} Dead={Dead} Unconscious={Unconscious} Frame={Frame} Elapsed={Elapsed} Variant={Variant} Clip={Clip} Scale={Scale}",
                    stage, command.Executor?.UniqueId, command.GetAttackIndex(), (command.LastAttackRule?.AttackNumber ?? -1) + 1,
                    command.LaunchedProjectiles?.Count, command.LaunchedProjectiles?.Count(p => p.IsHit),
                    command.Target?.UniqueId, previous?.UniqueId, previous?.State.IsDead, previous?.State.IsUnconscious,
                    Time.frameCount, command.TimeSinceStart, animation?.Variant, animation?.AnimationClipWrapper != null, Time.timeScale);
            }
            catch (Exception)
            {
                // Optional tracing must also be safe during logger teardown.
            }
        }
    }
}
