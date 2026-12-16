// Loaded only by the disposable Acture fixture. Call from PairBridge on Unity's main thread.
// Command replacement can still raise native events. Discard the session after collecting the result.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using UnityEngine;
using TickExperiment;
using WOTRMultiplayer.Entities.Combat;

namespace InGameTests;

public static class NativeAttackProbe
{
    // Do not call UnitAttack.Start, OnRun or Tick. They can issue real attacks or send network input.
    // Model the interruptible interval after an act, with no animation handle, in a detached queue.
    private static UnitCommands Stage(UnitEntityData owner, UnitEntityData target, out UnitAttack attack)
    {
        var commands = new UnitCommands(owner, false);
        attack = new UnitAttack(target, null);
        var type = typeof(UnitCommand);
        type.GetProperty(nameof(UnitCommand.Executor)).SetValue(attack, owner);
        type.GetProperty(nameof(UnitCommand.IsStarted)).SetValue(attack, true);
        type.GetProperty(nameof(UnitCommand.IsActed)).SetValue(attack, true);
        var slots = (UnitCommand[])typeof(UnitCommands)
            .GetField("m_Commands", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(commands);
        slots[(int)attack.Type] = attack;
        if (!ReferenceEquals(commands.Standard, attack) || !attack.IsRunning || !attack.IsActed ||
            attack.Result != UnitCommand.ResultType.None || attack.InterruptAsSoonAsPossible)
            throw new InvalidOperationException("Could not stage an active standard command");
        return commands;
    }

    private static int Bit(bool value) => value ? 1 : 0;

    internal static Func<string> Pending;

    public static string Execute()
    {
        var profile = Environment.GetEnvironmentVariable("WOTR_PAIR_HOME");
        if (!Application.isBatchMode || string.IsNullOrEmpty(profile) ||
            !profile.StartsWith("WotR Pair ", StringComparison.Ordinal) ||
            Path.GetFileName(Application.persistentDataPath) != profile)
            return "ok=0\treason=requires disposable pair profile";

        var game = Game.Instance;
        if (game?.Player == null || game.CurrentlyLoadedArea == null || game.IsPaused ||
            game.Player.IsInCombat || game.TurnBasedCombatController.CurrentTurn != null)
            return "ok=0\treason=requires unpaused exploration";

        var party = game.Player.PartyAndPets.Where(u => u.IsInGame && u.View != null && u.State.IsConscious)
            .OrderBy(u => u.UniqueId, StringComparer.Ordinal).ToList();
        var owner = party.Where(u => u.Commands.Empty && u.IsDirectlyControllable)
            .OrderByDescending(u => u.UniqueId == "388F1").FirstOrDefault();
        var target = party.FirstOrDefault(u => u != owner);
        if (owner == null || target == null)
            return "ok=0\treason=requires an idle actor and a second party member";

        var original = owner.Commands;
        var control = Stage(owner, target, out var untouched);
        var test = Stage(owner, target, out var attack);
        var move = new UnitMoveTo(owner.Position) { CreatedByPlayer = true };
        test.Run(move);

        // Seven synthetic rule observations and a sealed nine-entry prefix.
        // Test whether applying the same move here replaces the native slot.
        var staged = Stage(owner, target, out var pending);
        var required = Enumerable.Repeat(target.UniqueId, 9).ToArray();
        var fence = new CommandFence(owner.UniqueId, 20);
        for (int i = 0; i < 7; i++) fence.Rule(owner.UniqueId, i, target.UniqueId);
        var gate = fence.Poll(owner.UniqueId, required, 8, pending.IsFinished, 0);
        if (gate == CommandFence.Result.Release)
            staged.Run(new UnitMoveTo(owner.Position) { CreatedByPlayer = true });
        var held = gate == CommandFence.Result.Hold && ReferenceEquals(staged.Standard, pending) &&
            pending.IsRunning && !pending.InterruptAsSoonAsPossible && pending.Result == UnitCommand.ResultType.None;
        // Native detached command queue, scripted rule/impact observations.
        // Never run the actor's real attack or fabricate live OnEnded callbacks.
        int start = Time.frameCount;
        var key = owner.UniqueId + "/" + start;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var barrier = new CompletionBarrier(key, 9, Array.Empty<string>(), () => timer.ElapsedMilliseconds, 5000);
        void Mark(int i, CompletionBarrier.Phase phase)
        {
            if (!barrier.Mark(key, i, phase)) throw new InvalidOperationException(barrier.Diagnostic);
        }
        for (int i = 1; i <= 9; i++)
        {
            Mark(i, CompletionBarrier.Phase.Received);
            Mark(i, CompletionBarrier.Phase.Queued);
            if (i > 7) continue;
            Mark(i, CompletionBarrier.Phase.Running);
            Mark(i, CompletionBarrier.Phase.Executed);
            Mark(i, CompletionBarrier.Phase.Resolved);
        }
        if (barrier.Commit(key, "early") || barrier.Release(key)) throw new InvalidOperationException("Early move");
        Pending = () =>
        {
            bool delayed = Time.frameCount >= start + 4 && pending.IsRunning &&
                ReferenceEquals(staged.Standard, pending) && !pending.InterruptAsSoonAsPossible;
            for (int i = 8; i <= 9; i++)
            {
                Mark(i, CompletionBarrier.Phase.Running);
                fence.Rule(owner.UniqueId, i-1, target.UniqueId);
                if (!barrier.Child(key, i, "impact", false)) throw new InvalidOperationException(barrier.Diagnostic);
                Mark(i, CompletionBarrier.Phase.Executed);
                if (barrier.Mark(key, i, CompletionBarrier.Phase.Resolved) || !barrier.Child(key, i, "impact", true))
                    throw new InvalidOperationException("Early resolution");
                Mark(i, CompletionBarrier.Phase.Resolved);
            }
            if (fence.Poll(owner.UniqueId, required, 12, pending.IsFinished, 0) != CommandFence.Result.Hold)
                throw new InvalidOperationException("Waiting for native end");
            // Supply the end observation on the detached fixture only.
            typeof(UnitCommand).GetProperty(nameof(UnitCommand.IsFinished)).SetValue(pending, true);
            var deferred = new UnitMoveTo(owner.Position) { CreatedByPlayer = true };
            if (fence.Poll(owner.UniqueId, required, 13, pending.IsFinished, 0) == CommandFence.Result.Release &&
                barrier.Commit(key, "ended") && barrier.Release(key))
                staged.Run(deferred);
            bool released = ReferenceEquals(staged.Move, deferred) && pending.Result != UnitCommand.ResultType.Interrupt &&
                ReferenceEquals(original, owner.Commands) && original.Empty;
            return $"\tdelayed={Bit(delayed)}\treleased={Bit(released)}\twaitMs={timer.ElapsedMilliseconds}\tframes={Time.frameCount-start}";
        };
        var intact = ReferenceEquals(original, owner.Commands) && original.Empty;
        var baseline = ReferenceEquals(control.Standard, untouched) && untouched.IsRunning &&
            untouched.Result == UnitCommand.ResultType.None && !untouched.InterruptAsSoonAsPossible;
        var interrupted = attack.IsFinished && attack.Result == UnitCommand.ResultType.Interrupt &&
            !ReferenceEquals(test.Standard, attack);
        return $"held={Bit(held)}\tok={Bit(intact && baseline)}\tunit={owner.UniqueId}\tcontrol={Bit(baseline)}" +
            $"\toriginalEmpty={Bit(intact)}\tresult={attack.Result}\tinterrupted={Bit(interrupted)}" +
            $"\tflagged={Bit(attack.InterruptAsSoonAsPossible)}\tmoveInstalled={Bit(ReferenceEquals(test.Move, move))}" +
            $"\tmoveQueued={Bit(test.Queue.Contains(move))}\tframe={Time.frameCount}";
    }
}
