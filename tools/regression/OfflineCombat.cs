// Isolated Acture worker only. Applies exclusively to the disposable test world.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Kingmaker;
using Kingmaker.GameModes;
using WotR.Testing.Offline;

namespace WotR.Testing.BattleTests
{
    public static class OfflineCombat
    {
        private static readonly Type ActureGuard = typeof(BattleEnvironment).Assembly
            .GetType("WotR.Testing.Offline.BattleModeGuard", true);
        private static readonly Dictionary<PropertyInfo, object> Controllers = new();
        private static string Env(string key) => Environment.GetEnvironmentVariable("PAIR_" + key);
        private static void Log(string value) =>
            File.AppendAllText(Path.Combine(Env("OUT"), Env("ROLE") + ".combat"), value + "\n");

        // Only the AreaLoading transition may enter and leave Pause. Any other mode
        // still fails. No combat frame can run inside the pause.
        private static void Guard(GameModeType type)
        {
            if (type != GameModeType.Pause)
                throw new NotSupportedException("Unexpected area initialization mode " + type);
        }

        private static bool Restore()
        {
            if (Game.Instance.CurrentMode != GameModeType.Default) return true;
            // SetupPublicControllers dereferences the default pointer controller.
            // Acture's BattleLoop replaces that controller with a stand-in.
            foreach (var item in Controllers) item.Key.SetValue(Game.Instance, item.Value);
            return false;
        }

        // Separate command-path probe. Keep the pointer scenario as a control.
        internal static bool CastSirocco(BattleEnvironment __instance, BattleAction __0, ref string __result)
        {
            if (__0.Ability != "ability:Sirocco" || __0.Unit != "mage") return true;
            var mage = __instance.Battle.Unit("mage");
            var ability = mage.Abilities.Enumerable.Single(a =>
                a.Blueprint.AssetGuid.ToString() == "093ed1d67a539ad4c939d9d05cfe192c").Data;
            var target = __instance.Battle.Unit("a").Position;
            var helper = typeof(BattleEnvironment).Assembly.GetType("WotR.Testing.Offline.BattleAbilities", true);
            var wrapper = AccessTools.Method(helper, "TargetAt").Invoke(null, new object[] { ability, target });
            var command = (Kingmaker.UnitLogic.Commands.Base.UnitCommand)AccessTools.Method(helper, "CommandFor")
                .Invoke(null, new[] { (object)ability, wrapper });
            Log("direct command " + command.GetType().Name + " at " + target);
            mage.Commands.Run(command);
            __result = null;
            return false;
        }

        private static bool SkipView() => false;

        private static void Pump(bool entering)
        {
            var game = Game.Instance;
            var patch = new Harmony("paired.offline.pause");
            var restore = new List<Action>();
            try
            {
                // Neither camera rigs nor fog textures exist in the Acture world.
                patch.Patch(AccessTools.Method(typeof(Kingmaker.Controllers.Rest.CameraController), "Activate"),
                    prefix: new HarmonyMethod(typeof(OfflineCombat), nameof(SkipView)));
                patch.Patch(AccessTools.Method(typeof(Kingmaker.Controllers.FogOfWarController), "Deactivate"),
                    prefix: new HarmonyMethod(typeof(OfflineCombat), nameof(SkipView)));
                patch.Patch(AccessTools.Method(typeof(Game), "SetupPublicControllers"),
                    prefix: new HarmonyMethod(typeof(OfflineCombat), nameof(Restore)));
                foreach (var action in new[] { "Start", "Stop" })
                {
                    var target = AccessTools.Method(typeof(Game), "Do" + action + "Mode");
                    var guard = AccessTools.Method(ActureGuard, action);
                    var original = Harmony.GetPatchInfo(target).Prefixes.Single(p => p.PatchMethod == guard);
                    var owner = new Harmony(original.owner);
                    patch.Unpatch(target, guard);
                    restore.Add(() => owner.Patch(target, prefix: new HarmonyMethod(guard)));
                    patch.Patch(target, prefix: new HarmonyMethod(typeof(OfflineCombat), nameof(Guard)));
                }
                Log("before " + game.CurrentMode + " paused=" + game.IsPaused);
                AccessTools.Method(typeof(Game), "ExecuteBeforeTickActions").Invoke(game, null);
                Log("after " + game.CurrentMode + " paused=" + game.IsPaused);
                if (game.IsPaused != entering || game.CurrentMode != (entering ? GameModeType.Pause : GameModeType.Default))
                    throw new InvalidOperationException("Unexpected area pause transition: " + game.CurrentMode);
            }
            finally
            {
                patch.UnpatchAll(patch.Id);
                foreach (var reset in restore) reset();
                if (!entering) Controllers.Clear();
            }
        }

        public static void EnterPause()
        {
            Controllers.Clear();
            foreach (var name in new[] { "ClickEventsController", "SelectedAbilityHandler", "SelectedClicksObjectHandler",
                "PlaceRestMarkerHandler", "InteractionHighlightController", "CombatEngagementController",
                "HandsEquipmentController", "CameraController" })
            {
                var property = AccessTools.Property(typeof(Game), name);
                Controllers.Add(property, property.GetValue(Game.Instance));
            }
            Pump(true);
        }

        public static void Run(BattleEnvironment world, object actor, object game)
        {
            Pump(false);
            var timer = Stopwatch.StartNew();
            var inCombat = AccessTools.Property(actor.GetType(), "IsInCombat");
            bool InCombat() => (bool)inCombat.GetValue(actor);
            // A second hostile group can start combat after the first exit.
            var finished = Path.Combine(Env("OUT"), "host-finished");

            // The remote client does not issue duplicate attacks. Its game controllers,
            // network dispatch and AI replay continue to advance on independent frames.
            if (Env("ROLE") == "Client")
            {
                bool entered = false;
                while (timer.Elapsed.TotalSeconds < 75)
                {
                    if (entered && !InCombat() && WorldClockTrace.AwaitCredit())
                    {
                        Thread.Sleep(2);
                        continue;
                    }
                    world.Battle.Run(TimeSpan.FromSeconds(.5));
                    if (!entered && InCombat()) { entered = true; Log("entered"); }
                    if (entered && !InCombat() && (Env("DIRECT_CAST") != "1" || File.Exists(finished)))
                    { Log("exited"); return; }
                    if (entered && !InCombat()) Thread.Sleep(20);
                    Thread.Sleep(1);
                }
                throw new TimeoutException(entered ? "Client combat exit" : "Client combat initialization");
            }

            // A default ten simulated minutes can elapse before a real 200ms
            // network turn-end delay finishes. Preserve the real protocol delays.
            world.Options.TurnBasedStepLimit = TimeSpan.FromHours(2);
            var observation = world.Observe();
            bool cast = false;
            for (int i = 0; i < 60 && timer.Elapsed.TotalSeconds < 75; i++)
            {
                var actions = observation.Ready.Select(id =>
                {
                    if (i == 0) return BattleAction.Wait(id);
                    var allowed = observation.Candidates.Where(a => a.Unit == id).ToList();
                    if (!cast && Env("SIROCCO") == "1")
                    {
                        var opener = allowed.FirstOrDefault(a => a.Ability == "ability:Sirocco" && a.AnyPoint);
                        if (opener != null) { cast = true; return opener.At(observation.Units.Single(u => u.Id == "a").Position); }
                    }
                    // Separate cast-and-wait scenario isolates recurring effects
                    // from the fixture's long-range attack path to cultist c.
                    if (cast && Env("STATIONARY") == "1")
                        return allowed.FirstOrDefault(a => a.Kind == BattleActionKind.EndTurn) ?? BattleAction.Wait(id);
                    return allowed.FirstOrDefault(a => a.Kind == BattleActionKind.Attack)
                        ?? allowed.FirstOrDefault(a => a.Kind == BattleActionKind.EndTurn)
                        ?? BattleAction.Wait(id);
                }).ToArray();
                Log("step=" + i + " " + string.Join(",", actions.Select(a => a.ToString())));
                WorldClockTrace.Sample("step-" + i);
                var result = world.Step(actions);
                WorldClockTrace.Sample("return-" + i);
                observation = result.Observation;
                if (!result.Ended) continue;
                if (result.Truncated || result.Outcome == null) throw new TimeoutException("Battle truncated");
                if (!cast && Env("SIROCCO") == "1") throw new InvalidOperationException("Sirocco never available");
                Log("ended=" + result.Outcome);
                while (InCombat() && timer.Elapsed.TotalSeconds < 75)
                {
                    world.Battle.Run(TimeSpan.FromSeconds(.5));
                    Thread.Sleep(1);
                }
                if (InCombat()) throw new TimeoutException("Host combat exit");
                File.WriteAllText(finished, "done");
                Log("exited");
                return;
            }
            throw new TimeoutException("Host combat wall or step limit");
        }
    }
}
