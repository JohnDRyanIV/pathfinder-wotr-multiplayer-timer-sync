using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Armies.TacticalCombat;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Microsoft.Extensions.Logging;
using WOTRMultiplayer.Entities.Combat;
using WOTRMultiplayer.Networking.Messages.Game;

namespace WOTRMultiplayer.HarmonyPatches.Combat
{
    [HarmonyPatch]
    internal class FullAttackPatches
    {
        private sealed class Binding(FullAttackSync.Sequence sequence)
        {
            internal readonly FullAttackSync.Sequence Sequence = sequence;
            internal TimeSpan Wait;
            internal NotifyFullAttackDecision Approved;
        }

        internal static int? BoundCommand(UnitAttack attack) =>
            Commands.TryGetValue(attack, out var binding) ? binding.Sequence.Ordinal : null;

        // Unity thread only. No command or entity reference enters the network queue.
        private static readonly ConditionalWeakTable<UnitAttack, Binding> Commands = new();

        [HarmonyPatch(typeof(UnitAttack), nameof(UnitAttack.TriggerAttackRule))]
        [HarmonyPrefix]
        private static void Commit(UnitAttack __instance)
        {
            var attack = __instance;
            if (!attack.IsAttackFull || attack.OverrideAction != null || attack.AllAttacks.Count < 2 ||
                !Main.Multiplayer.IsActive || TacticalCombatHelper.IsActive || TurnControllerPatches.IsSimulation.Value)
                return;

            int index = attack.GetAttackIndex();
            if (index == 0)
            {
                var turn = Main.Multiplayer.AttackTurn;
                if (turn == null || turn.Attacks.Disabled || turn.UnitId != attack.Executor.UniqueId)
                    return;
                Commands.Remove(attack);
                Commands.Add(attack, new Binding(turn.Attacks.Begin(attack.Target.UniqueId, attack.AllAttacks.Count)));
                return;
            }

            if (!Commands.TryGetValue(attack, out var binding))
                return;
            if (binding.Sequence.Owner.Host)
                binding.Sequence.Send(index, attack.Target.UniqueId, attack.LastAttackRule?.Target?.State.IsDead == true);
            else if (binding.Approved?.Index != index)
                Main.GetLogger<FullAttackPatches>().LogInformation("Grouped attack without a separate target scan. Command={Command} Index={Index}",
                    binding.Sequence.Ordinal, index);
        }

        // OnAction can provide several attacks without returning to Tick. Never suspend
        // inside that loop. Only defer a new target scan, before native command time advances.
        [HarmonyPatch(typeof(UnitCommand), nameof(UnitCommand.Tick))]
        [HarmonyPrefix]
        private static bool BeforeTick(UnitCommand __instance)
        {
            if (__instance is not UnitAttack attack || !Commands.TryGetValue(attack, out var binding) ||
                binding.Sequence.Owner.Host || !attack.IsRunning || attack.PlannedAttack == null ||
                attack.Target is { IsInState: false })
                return true;

            if (Main.Multiplayer?.AttackTurn?.Attacks != binding.Sequence.Owner)
            {
                Commands.Remove(attack);
                return true;
            }

            int index = attack.GetAttackIndex();
            if (index == 0 || binding.Approved?.Index == index)
                return true;

            var outcome = binding.Sequence.Poll(index, attack.LastAttackRule?.Target?.UniqueId,
                attack.LastAttackRule?.Target?.State.IsDead == true,
                binding.Wait, out var decision);
            if (outcome == FullAttackSync.Sequence.Outcome.Wait)
            {
                if (!Game.Instance.IsPaused)
                    binding.Wait += TimeSpan.FromSeconds(UnityEngine.Time.unscaledDeltaTime);
                return false;
            }
            if (outcome is FullAttackSync.Sequence.Outcome.Timeout or FullAttackSync.Sequence.Outcome.Conflict)
            {
                Main.GetLogger<FullAttackPatches>().LogWarning(
                    "Full attack sync disabled. Reason={Reason} Unit={Unit} Command={Command} Index={Index}",
                    outcome, attack.Executor.UniqueId, binding.Sequence.Ordinal, index);
                Commands.Remove(attack);
                if (decision == null || outcome == FullAttackSync.Sequence.Outcome.Conflict)
                    return true; // No further decisions for this command, including late packets.
                attack.Interrupt(true);
                return false;
            }

            if (AttackTrace.Enabled())
                Main.GetLogger<FullAttackPatches>().LogInformation(
                    "Full attack decision. Unit={Unit} Command={Command} Index={Index} Target={Target} Stop={Stop} WaitMs={WaitMs}",
                    decision.UnitId, decision.Command, index, decision.TargetId, decision.Stop, (int)binding.Wait.TotalMilliseconds);
            binding.Wait = TimeSpan.Zero;
            if (outcome == FullAttackSync.Sequence.Outcome.Stop)
            {
                attack.Interrupt(true);
                return false;
            }

            binding.Approved = decision;
            return true;
        }

        internal static string Preferred(UnitAttack attack) =>
            Commands.TryGetValue(attack, out var binding) && binding.Approved?.Index == attack.GetAttackIndex()
                ? binding.Approved.TargetId : null;

        // Preserve native membership, consciousness, untargetability and reach tests.
        // A different locally legal target must never silently replace the host choice.
        [HarmonyPatch(typeof(UnitAttack), nameof(UnitAttack.UpdateTarget))]
        [HarmonyPostfix]
        private static void Validate(UnitAttack __instance, ref bool __result)
        {
            var preferred = Preferred(__instance);
            if (preferred == null || (__result && __instance.Target?.UniqueId == preferred))
                return;
            Main.GetLogger<FullAttackPatches>().LogWarning(
                "Full attack target unavailable. Unit={Unit} Index={Index} Expected={Expected} Local={Local}",
                __instance.Executor.UniqueId, __instance.GetAttackIndex(), preferred, __instance.Target?.UniqueId);
            __result = false;
        }

        [HarmonyPatch(typeof(UnitCommand), nameof(UnitCommand.OnEnded))]
        [HarmonyPrefix]
        private static void Finish(UnitCommand __instance)
        {
            if (__instance is not UnitAttack attack || !Commands.TryGetValue(attack, out var binding))
                return;
            Commands.Remove(attack);
            if (binding.Sequence.Owner.Host)
                binding.Sequence.Send(attack.GetAttackIndex(), null);
            AttackTrace.RecordEnd(attack, binding.Sequence.Ordinal, binding.Approved?.Index);
        }
    }
}
