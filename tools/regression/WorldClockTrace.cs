using System;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Kingmaker;
using UnityEngine;
using WotR.Testing.Offline;

namespace WotR.Testing.BattleTests
{
    // Only sample the main thread. Offline Unity clocks are Acture's deterministic
    // substitutes. Reading Time.frameCount between frames changes that fixture.
    internal static class WorldClockTrace
    {
        static string Env(string key) => Environment.GetEnvironmentVariable("PAIR_" + key);
        static string path;
        static int exits, entries, frame;
        static long last;
        static Kingmaker.EntitySystem.Entities.UnitEntityData mage;
        static object mp;
        static PropertyInfo accelerated;
        static bool exploring;
        static void Frame()
        {
            frame++;
            if (exploring && last != Game.Instance.TimeController.GameTime.Ticks) Sample("frame");
        }

        internal static void Sample(string phase)
        {
            if (path == null) return;
            var game = Game.Instance;
            var tc = game.TimeController;
            last = tc.GameTime.Ticks;
            var row = FormattableString.Invariant($"{Stopwatch.GetTimestamp()} {phase} {frame} {last} {Time.time:R} {Time.unscaledTime:R} {Time.deltaTime:R} {Time.unscaledDeltaTime:R} {Time.timeScale:R} {tc.GameDeltaTime:R} {tc.PlayerTimeScale:R} {game.IsPaused} {accelerated?.GetValue(mp)} {mage.State.Prone.Active} {mage.View.IsGetUp} {mage.Commands.Standard?.GetType().Name ?? "-"} {mage.Commands.Move?.GetType().Name ?? "-"}");
            File.AppendAllText(path, row + Environment.NewLine);
        }

        private static long exitStart;
        private static Stopwatch holding;
        private static string Credit => Path.Combine(Env("OUT"),"next-command-sealed");

        // Only the two-fight fixture knows that a command immediately follows.
        // Bound speculative client progression between offline frame batches.
        internal static bool AwaitCredit()
        {
            if (Env("EXIT_CREDIT") != "1" || !exploring || exits != 1 ||
                Game.Instance.TimeController.GameTime.Ticks - exitStart < TimeSpan.TicksPerSecond)
                return false;
            if (File.Exists(Credit))
            {
                if (holding != null) { Sample("credit-received"); holding = null; }
                return false;
            }
            if (holding == null) { holding = Stopwatch.StartNew(); Sample("credit-exhausted"); }
            if (holding.Elapsed.TotalSeconds >= 3) throw new TimeoutException("Missing fixture grant");
            return true;
        }

        static void Boundary(MethodBase __originalMethod)
        {
            var method = __originalMethod.Name == "FinishCombatExit" ? "CombatEnded" : __originalMethod.Name;
            if (method == "CombatStarted") { exploring = false; entries++; }
            if (method == "CombatEnded") { exits++; exploring = exits == 1; }
            Sample(method);
            if (method == "CombatEnded") exitStart = last;
            if (method == "OnUnitAttackCommandStarted" && exploring && exits == 1 &&
                Env("EXIT_CREDIT") == "1" && Env("ROLE") == "Host" && !File.Exists(Credit))
            {
                File.WriteAllText(Credit, last.ToString());
                Sample("credit-sent");
            }
            if (method == "CombatEnded" && exits == 1 && Env("ROLE") == "Host" &&
                int.TryParse(Env("HOST_STALL"), out int ms) && ms > 0)
            {
                System.Threading.Thread.Sleep(ms);
                Sample("afterHostStall");
            }
        }

        // Fixture-only, seed 17. Never block a live game thread on transport.
        // The host publishes the actual ordered occurrence as soon as its
        // enumerator completes. The ordinary turn batch must confirm it.
        static string Grant => Path.Combine(Env("OUT"), "early-round.txt");
        static object admitted;
        static bool confirmed;
        static object Read(object obj, string name) => AccessTools.Property(obj.GetType(), name).GetValue(obj);
        static string Signature(int seed, object action) =>
            $"{seed}/{Read(action, "Sequence")}/{Read(action, "Kind")}/{Read(action, "SourceId")}/{Read(action, "BlueprintId")}/" +
            string.Join(",", (List<string>)Read(action, "Targets"));

        static void Publish(object __instance)
        {
            if (entries != 2 || exits != 1) return;
            var capture = AccessTools.Field(__instance.GetType(), "_capture").GetValue(__instance);
            if (capture == null) return;
            var line = Signature((int)Read(capture, "RoundCombatSeed"), Read(capture, "RoundAction"));
            if (!line.StartsWith("18198519/1/1/") || !line.EndsWith("/wotr-battle:paired:mage,wotr-battle:paired:c")) return;
            File.WriteAllText(Grant + ".tmp", line);
            File.Move(Grant + ".tmp", Grant);
            Sample("published");
        }

        static void Admit(object __0, ref bool __result)
        {
            if (__result || entries != 2 || exits != 1 || admitted != null) return;
            var action = Read(__0, "RoundAction");
            if (action == null) return;
            var watch = Stopwatch.StartNew();
            if (Env("NO_ROUND_WAIT") != "1")
                while (!File.Exists(Grant) && watch.ElapsedMilliseconds < 3000) System.Threading.Thread.Sleep(2);
            if (!File.Exists(Grant)) { Sample("missed-grant"); return; }
            var grant = File.ReadAllText(Grant);
            if (!grant.StartsWith($"18198519/1/1/{Read(action, "SourceId")}/{Read(action, "BlueprintId")}/")) return;
            AccessTools.Property(action.GetType(), "Sequence").SetValue(action, 1L);
            AccessTools.Property(__0.GetType(), "RoundCombatSeed").SetValue(__0, 18198519);
            AccessTools.Field(__0.GetType(), "Recording").SetValue(__0, true);
            admitted = action;
            Sample("admitted");
            __result = true;
        }

        static void ObserveConsequence(object __0, string __result)
        {
            if (entries == 2 && exits == 1 && confirmed && (int)Read(__0,"RoundCombatSeed") == 18198519)
                Sample(__result == null ? "consequence-clear" : "consequence-pending");
        }

        static bool Confirm(object __0, int __1, ref bool __result)
        {
            if (admitted == null || __1 != 18198519 || (long)Read(__0, "Sequence") != 1) return true;
            var seal = File.ReadAllText(Grant);
            __result = !confirmed && Signature(__1, admitted) == seal && Signature(__1, __0) == seal;
            Sample(__result ? "confirmed" : "invalid-confirmation");
            confirmed = true;
            return false;
        }

        static void PathFailure()
        {
            Sample("path-error");
            var frames = new StackTrace(false).GetFrames();
            using var writer = File.AppendText(path+".path");
            writer.WriteLine($"frame={frame} entries={entries} exits={exits}");
            for (int i=1; i < Math.Min(frames.Length,12); ++i)
            {
                var method = frames[i].GetMethod();
                writer.WriteLine(method.DeclaringType?.FullName+"."+method.Name);
            }
        }

        static IEnumerable<CodeInstruction> TracePath(IEnumerable<CodeInstruction> code)
        {
            int found=0;
            foreach (var instruction in code)
            {
                if (instruction.operand is string message &&
                    message.StartsWith("Seems like a bad path was computed", StringComparison.Ordinal))
                {
                    if (instruction.labels.Count != 0) throw new InvalidDataException("Path branch changed");
                    ++found;
                    yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Call,
                        AccessTools.Method(typeof(WorldClockTrace), nameof(PathFailure)));
                }
                yield return instruction;
            }
            if (found != 1) throw new InvalidDataException("Unexpected path diagnostic count");
        }

        internal static void Install(Harmony h, Assembly mod, BattleEnvironment world)
        {
            mage = world.Battle.Unit("mage");
            path = Path.Combine(Env("OUT"), Env("ROLE") + ".clock");
            File.WriteAllText(path, "frequency " + Stopwatch.Frequency + Environment.NewLine);
            mp = AccessTools.Property(mod.GetType("WOTRMultiplayer.Main"), "Multiplayer").GetValue(null);
            accelerated = AccessTools.Property(mp.GetType(), "IsTurnAccelerated");
            var loop = typeof(BattleEnvironment).Assembly.GetType("WotR.Testing.Offline.BattleLoop", true);
            h.Patch(AccessTools.Method(loop, "Frame"), postfix:new HarmonyMethod(typeof(WorldClockTrace), nameof(Frame)));
            void Hook(string type, string method)
            {
                h.Patch(AccessTools.Method(mod.GetType("WOTRMultiplayer.Services." + type, true), method),
                    prefix:new HarmonyMethod(typeof(WorldClockTrace), nameof(Boundary)));
            }
            if (Env("TRACE_PATH") == "1")
            {
                var visualizer = typeof(Game).Assembly.GetType("Kingmaker.TurnBasedMode.PathVisualizer", true);
                h.Patch(AccessTools.Method(visualizer, "CalculatePathForCommand"),
                    transpiler:new HarmonyMethod(typeof(WorldClockTrace), nameof(TracePath)));
            }
            if (Env("EARLY_ROUND") == "1")
            {
                var execution = mod.GetType("WOTRMultiplayer.Services.GameInteraction.AreaRoundExecution", true);
                if (Env("ROLE") == "Host")
                    h.Patch(AccessTools.Method(execution, "Dispose"), postfix:new HarmonyMethod(typeof(WorldClockTrace), nameof(Publish)));
                else
                {
                    var client = mod.GetType("WOTRMultiplayer.Services.MultiplayerClient", true);
                    h.Patch(AccessTools.Method(client, "OnAreaEffectTriggered"), postfix:new HarmonyMethod(typeof(WorldClockTrace), nameof(Admit)));
                    h.Patch(AccessTools.Method(execution, "Replay"), prefix:new HarmonyMethod(typeof(WorldClockTrace), nameof(Confirm)));
                    var interaction = mod.GetType("WOTRMultiplayer.Services.GameInteraction.CombatInteractionService", true);
                    h.Patch(AccessTools.Method(interaction, "PendingRoundConsequence"),
                        postfix:new HarmonyMethod(typeof(WorldClockTrace), nameof(ObserveConsequence)));
                }
            }
            Hook("MultiplayerActorBase", "CombatStarted");
            // Inject the same delay after the announcement, before the exit lock.
            var actor = mod.GetType("WOTRMultiplayer.Services.MultiplayerActorBase", true);
            Hook("MultiplayerActorBase", AccessTools.DeclaredMethod(actor,"FinishCombatExit") == null
                ? "CombatEnded" : "FinishCombatExit");
            Hook("MultiplayerActorBase", "OnUnitAttackCommandStarted");
            Hook("GameInteraction.CombatInteractionService", "RunUnitAttackCommand");
            Hook("GameInteraction.CombatInteractionService", "ReplayExitRound");
        }
    }
}
