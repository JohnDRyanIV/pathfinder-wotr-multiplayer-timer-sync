// Disposable batch player diagnostics. No manual gameplay callbacks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Buffs;
using UnityEngine;
using WotR.Testing.InGame;

namespace InGameTests;

internal static class NativeServiceTrace
{
    private static readonly Dictionary<string, (int calls, int positive, double ms)> areas = new();
    private static readonly List<string> positiveSteps = new();
    private static readonly List<string> events = new();
    private static bool installed, active;
    private static long origin;
    private static void Area(AreaEffectEntityData __instance, float __0)
    {
        if (!active || __instance.UniqueId == null) return;
        if (trial && __0 > 0)
            positiveSteps.Add(FormattableString.Invariant($"{Game.Instance.TimeController.GameTime.Ticks-origin} {__instance.UniqueId} {__0:R}"));
        areas.TryGetValue(__instance.UniqueId, out var old);
        areas[__instance.UniqueId] = (old.calls+1, old.positive + (__0 > 0 ? 1 : 0), old.ms + __0*1000);
    }
    private static void Service(Buff __0, TimeSpan __1)
    {
        if (active) events.Add($"service {__0.UniqueId} {__1.Ticks-origin} {__0.EndTime.Ticks-origin}");
    }
    private static readonly List<string> attachments = new();
    private static readonly HashSet<string> tracedAttachments = new();
    private static readonly List<string> attachmentPaths = new();
    private static bool captureAttachments;
    private static void Change(Buff __instance, System.Reflection.MethodBase __originalMethod)
    {
        if (active && captureAttachments && __originalMethod.Name == "OnAttach")
        {
            // One example per effect on a generated unit. A blank area ID does
            // not tell whether an aura, a zone or a correction attached the buff.
            var guid = __instance.Blueprint.AssetGuid.ToString();
            if ((guid == "44469ce24e3102048bf64e14dd408cfc" || guid == "8ac5154eccfcc74438d6603ee3867dbb")
                && __instance.Owner?.Unit?.UniqueId?.StartsWith("UN_", StringComparison.Ordinal) == true
                && tracedAttachments.Add(guid))
            {
                var frames = new System.Diagnostics.StackTrace(false).GetFrames() ?? Array.Empty<System.Diagnostics.StackFrame>();
                var path = frames.Take(48).Select(f => f.GetMethod()).Where(m => m != null)
                    .Select(m => $"{m.DeclaringType?.Name}.{m.Name}");
                attachmentPaths.Add($"{events.Count} {Time.frameCount} {guid} {string.Join(">", path)}");
            }
            // Event index joins to the lifecycle stream before its area summary is prepended.
            attachments.Add($"{events.Count} {Time.frameCount} {Game.Instance.TimeController.GameTime.Ticks-origin} {__instance.Owner?.Unit?.UniqueId ?? "-"} {__instance.UniqueId} {__instance.Blueprint.AssetGuid} {__instance.SourceAreaEffectId ?? "-"}");
        }
        if (active) events.Add($"{__originalMethod.Name} {__instance.UniqueId} {Game.Instance.TimeController.GameTime.Ticks-origin} {__instance.Blueprint.AssetGuid}");
    }
    private static readonly List<string> membership = new();
    private static readonly List<string> visits = new();
    private static readonly Dictionary<string, string> visitBuffs = new();
    private static int startVisits = -1;
    private static bool Watching => startVisits >= 0 && Time.frameCount - startVisits < 256;
    private static void ZoneVisit(Kingmaker.View.MapObjects.SriptZones.ScriptZone __instance)
    {
        if (Watching && __instance.Blueprint != null)
            visits.Add($"{Time.frameCount-startVisits} {Game.Instance.TimeController.GameTime.Ticks} zone {__instance.Blueprint.AssetGuid} {__instance.Data?.UniqueId}");
    }
    private static readonly Dictionary<string, string> previous = new();
    private static bool observeMembership;
    private static readonly HashSet<AreaEffectEntityData> updated = new();
    internal static bool Visited(AreaEffectEntityData area) => updated.Contains(area);

    // Observe only native visits. Keep the first sample and changes of membership.
    private static void Members(AreaEffectEntityData __instance)
    {
        if (!observeMembership || __instance.UniqueId == null) return;
        if (Watching)
        {
            var id = __instance.Blueprint.AssetGuid.ToString();
            if (!visitBuffs.TryGetValue(id, out var buffs))
            {
                buffs = string.Join(",", __instance.Blueprint.ComponentsArray
                    .OfType<Kingmaker.UnitLogic.Abilities.Components.AreaEffects.AbilityAreaEffectBuff>()
                    .Select(c => c.Buff?.AssetGuid.ToString()));
                visitBuffs[id] = buffs;
            }
            visits.Add($"{Time.frameCount-startVisits} {Game.Instance.TimeController.GameTime.Ticks} area {id} {buffs}");
        }
        updated.Add(__instance);
        var a = __instance;
        string members = string.Join(",", a.InGameUnitsInside.Select(u => u.UniqueId).OrderBy(x => x));
        if (previous.TryGetValue(a.UniqueId, out var old) && old == members) return;
        previous[a.UniqueId] = members;
        membership.Add(FormattableString.Invariant($"members {Game.Instance.TimeController.GameTime.Ticks} {Time.frameCount} {a.UniqueId} {a.Blueprint.AssetGuid} {a.Context?.MaybeCaster?.UniqueId} {a.Position.x:R},{a.Position.z:R} {members}"));
    }

    private static void Round(AreaEffectEntityData __instance)
    {
        if (observeMembership)
            membership.Add($"round {Game.Instance.TimeController.GameTime.Ticks} {Time.frameCount} {__instance.UniqueId}");
    }

    internal static void ObserveLoad()
    {
        Install();
        previous.Clear();
        updated.Clear();
        membership.Clear();
        observeMembership = true;
    }

    private static void RecordAuras(string stage) => membership.AddRange(AuraRows(stage));

    internal static IEnumerable<string> AuraRows(string stage)
    {
        foreach (var unit in Game.Instance.State.Units.All.Where(u => u.IsInGame))
        {
            var auras = unit.Buffs.Enumerable.Where(b => b.IsPermanent && b.Context?.MaybeCaster != null)
                .Select(b => $"{b.Blueprint.AssetGuid}@{b.Context.MaybeCaster.UniqueId}").OrderBy(x => x);
            yield return FormattableString.Invariant($"{stage} {unit.UniqueId} {unit.Blueprint.AssetGuid} {unit.Position.x:R},{unit.Position.z:R} {unit.View != null} {string.Join(",", auras)}");
        }
    }

    internal static async Task<string> Single(InGameContext context, string request)
    {
        context.AssertMainThread();
        var args = request.Split('\t');
        if (Environment.GetEnvironmentVariable("WOTR_PAIR_SINGLE") != "1" ||
            AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "WOTRMultiplayer") ||
            Path.GetFileName(args[1]) != args[1] || !Application.isBatchMode)
            throw new InvalidOperationException("Requires isolated single-player profile");
        int fps = int.Parse(args[2]);
        var path = Path.Combine(Application.persistentDataPath, "Saved Games", args[1] + ".zks");
        var game = Game.Instance;
        var save = game.SaveManager.LoadZipSave(path) ?? throw new InvalidDataException("Missing control save");
        Install();
        var directory = Environment.GetEnvironmentVariable("WOTR_PAIR_DIR");
        var opening = Environment.GetEnvironmentVariable("WOTR_OBSERVE_OPENING") == "1";
        int oldRate = Application.targetFrameRate;
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        observeMembership = active = true;
        try
        {
            object root = AccessTools.Property(typeof(Game), "RootUiContext").GetValue(game);
            object menu = AccessTools.Property(root.GetType(), "MainMenuVM").GetValue(root);
            AccessTools.Method(menu.GetType(), "EnterLoadGame").Invoke(menu, new object[] { save });
            do
            {
                await context.NextFrame();
                if (deadline.Elapsed.TotalSeconds > 120) throw new TimeoutException("Single player load");
            } while ((game.CurrentMode.ToString() != "Default" && !(opening && game.Player?.IsInCombat == true)) || game.CurrentlyLoadedArea == null || game.IsLoadingSave || game.Player == null ||
                     game.Player.MainCharacter.Value == null || !game.Player.MainCharacter.Value.IsInGame);
            Application.targetFrameRate = fps;
            if (game.IsPaused) game.PauseBind();
            if (opening)
            {
                visits.Clear();
                startVisits = Time.frameCount;
                var initial = game.TimeController.GameTime.Ticks;
                var openingWall = System.Diagnostics.Stopwatch.StartNew();
                bool resumed = false;
                while (Watching && openingWall.Elapsed.TotalSeconds < 24)
                {
                    await context.NextFrame();
                    if (!resumed && game.Player.IsInCombat && game.IsPaused && game.CurrentMode.ToString() == "Pause")
                    {
                        resumed = true;
                        game.PauseBind();
                    }
                }
                if (Watching || visits.Count == 0 || !game.Player.IsInCombat)
                    throw new InvalidOperationException($"Opening not sampled. Mode={game.CurrentMode} visits={visits.Count}");
                return $"ok=1 mode={game.CurrentMode} combat=1 resumed={resumed} frames={Time.frameCount-startVisits} start={initial} end={game.TimeController.GameTime.Ticks}";
            }
            RecordAuras("loaded");
            var start = game.TimeController.GameTime;
            int frame = Time.frameCount;
            var wall = System.Diagnostics.Stopwatch.StartNew();
            while ((game.TimeController.GameTime-start).TotalSeconds < 24)
            {
                if (wall.Elapsed.TotalSeconds > 60 || game.Player.IsInCombat)
                    throw new InvalidOperationException($"Single player control interrupted. Mode={game.CurrentMode} Paused={game.IsPaused}");
                await context.NextFrame();
            }
            RecordAuras("end");
            return FormattableString.Invariant($"ok=1 fps={fps} frames={Time.frameCount-frame} wall={wall.ElapsedMilliseconds} start={start.Ticks} end={game.TimeController.GameTime.Ticks} areas={areas.Count}");
        }
        finally
        {
            active = observeMembership = false;
            Application.targetFrameRate = oldRate;
            startVisits = -1;
            if (opening) File.WriteAllLines(Path.Combine(directory, "opening-visits.txt"), visits);
            File.WriteAllLines(Path.Combine(directory, "membership.txt"), membership);
            Flush(Path.Combine(directory, "single-services.txt"));
        }
    }

    // Disposable experiment. Let both native controllers run in their usual order
    // with one full pool budget in the next frame. Never call Tick ourselves.
    private static readonly HashSet<int> scanFrames = new();
    private static readonly List<string> scans = new();
    private static void RequestedScan(Kingmaker.RuleSystem.Rules.RuleSummonUnit __instance)
    {
        if (!active || !captureAttachments || __instance.SummonedUnit == null || !Game.Instance.Player.IsInCombat) return;
        scanFrames.Add(Time.frameCount + 1);
        scans.Add($"{Time.frameCount} summon {__instance.SummonedUnit.UniqueId}");
    }

    private sealed class Budget
    {
        internal object Pool;
        internal System.Reflection.PropertyInfo Limit;
        internal int Previous;
    }

    private static void BeginScan(object __instance, out Budget __state)
    {
        __state = null;
        if (!scanFrames.Contains(Time.frameCount) || !Game.Instance.Player.IsInCombat) return;
        var type = __instance.GetType();
        var pool = AccessTools.Field(type, __instance is Kingmaker.Controllers.AreaEffectsController
            ? "m_EffectsToTick" : "m_ScriptZonesToTick").GetValue(__instance);
        if (pool == null) return;
        var limit = AccessTools.Property(pool.GetType(), "MaxFramesForTick");
        var old = (int)limit.GetValue(pool);
        __state = new Budget { Pool = pool, Limit = limit, Previous = old };
        limit.SetValue(pool, 1);
        scans.Add($"{Time.frameCount} {type.Name} {old} {limit.GetValue(pool)}");
    }

    private static void EndScan(Budget __state)
    {
        if (__state == null) return;
        __state.Limit.SetValue(__state.Pool, __state.Previous);
        scans.Add($"{Time.frameCount} restored {__state.Limit.GetValue(__state.Pool)}");
    }

    private static void Install()
    {
        if (installed) return;
        var patch = new Harmony("dev.paired.services");
        void Hook(Type type, string method, string body) =>
            patch.Patch(AccessTools.Method(type, method), prefix:new HarmonyMethod(typeof(NativeServiceTrace), body));
        Hook(typeof(AreaEffectEntityData), "HandleTimeChanged", nameof(Area));
        Hook(typeof(BuffCollection), "TickBuff", nameof(Service));
        Hook(typeof(Buff), "OnRemove", nameof(Change));
        Hook(typeof(Buff), "OnAttach", nameof(Change));
        patch.Patch(AccessTools.Method(typeof(AreaEffectEntityData), "UpdateViewAndUnits"),
            postfix:new HarmonyMethod(typeof(NativeServiceTrace), nameof(Members)));
        Hook(typeof(AreaEffectEntityData), "TickRound", nameof(Round));
        if (Environment.GetEnvironmentVariable("WOTR_OBSERVE_OPENING") == "1")
            Hook(typeof(Kingmaker.View.MapObjects.SriptZones.ScriptZone), "Tick", nameof(ZoneVisit));
        if (Environment.GetEnvironmentVariable("WOTR_PAIR_SUMMON_SCAN") == "1")
        {
            patch.Patch(AccessTools.Method(typeof(Kingmaker.RuleSystem.Rules.RuleSummonUnit), "OnTrigger"),
                postfix:new HarmonyMethod(typeof(NativeServiceTrace), nameof(RequestedScan)));
            foreach (var controller in new[] { typeof(Kingmaker.Controllers.AreaEffectsController),
                typeof(Game).Assembly.GetType("Kingmaker.Controllers.MapObjects.ScriptZoneController", true) })
                patch.Patch(AccessTools.Method(controller, "Tick"),
                    prefix:new HarmonyMethod(typeof(NativeServiceTrace), nameof(BeginScan)),
                    finalizer:new HarmonyMethod(typeof(NativeServiceTrace), nameof(EndScan)));
        }
        installed = true;
    }

    internal static string Capture(bool begin, string label = "timers")
    {
        NativeClockProbe.RequirePair();
        if (begin)
        {
            Install();
            areas.Clear();
            events.Clear();
            origin = Game.Instance.TimeController.GameTime.Ticks;
            attachments.Clear();
            attachmentPaths.Clear();
            scans.Clear();
            scanFrames.Clear();
            tracedAttachments.Clear();
            captureAttachments = label == "timers";
            active = true;
        }
        var game = Game.Instance;
        var now = game.TimeController.GameTime.Ticks;
        var directory = Environment.GetEnvironmentVariable("WOTR_PAIR_DIR");
        var units = game.State.Units.All.Where(u => u.IsInGame).ToList();
        var buffs = units.SelectMany(u => u.Buffs.Enumerable.Where(b => !b.IsPermanent)
            .Select(b => $"{u.UniqueId} {u.Blueprint.AssetGuid} {b.UniqueId} {b.Blueprint.AssetGuid} {b.EndTime.Ticks-now}"));
        File.WriteAllLines(Path.Combine(directory, $"{label}-{now}.txt"), buffs);
        Flush(Path.Combine(directory, "lifecycle.txt"));
        if (captureAttachments)
        {
            File.WriteAllLines(Path.Combine(directory, "attachments.txt"), attachments);
            File.WriteAllLines(Path.Combine(directory, "attachment-paths.txt"), attachmentPaths);
            if (scans.Count > 0) File.WriteAllLines(Path.Combine(directory, "summon-scans.txt"), scans);
        }
        return $"ok=1 elapsed={(now-origin)/10000} units={units.Count} events={events.Count}";
    }

    private static void Flush(string path)
    {
        File.WriteAllLines(path, areas.Select(p =>
            FormattableString.Invariant($"area {p.Key} {p.Value.calls} {p.Value.positive} {p.Value.ms:F3}")).Concat(events));
    }

    private static bool trial;
    private static int firstFrame;
    private static TimeSpan cpuStart;
    private static long cpuMs;
    private static int frames;

    internal static void EndSample()
    {
        if (!trial) return;
        active = false;
        frames = Time.frameCount-firstFrame;
        cpuMs = (long)(process.TotalProcessorTime-cpuStart).TotalMilliseconds;
    }
    private static System.Diagnostics.Process process;

    internal static void StartSample()
    {
        if (!trial) return;
        firstFrame = Time.frameCount;
        cpuStart = process.TotalProcessorTime;
        origin = Game.Instance.TimeController.GameTime.Ticks;
        active = true;
    }

    internal static async Task<string> Trial(InGameContext context, string request, int sequence)
    {
        context.AssertMainThread();
        NativeClockProbe.RequirePair();
        Install();
        areas.Clear();
        events.Clear();
        positiveSteps.Clear();
        var args = request.Split('\t');
        int index = int.Parse(args[3]);
        string file = $"service-{index}.txt";
        var directory = Environment.GetEnvironmentVariable("WOTR_PAIR_DIR");
        if (observeMembership) RecordAuras($"start-{index}");
        process = System.Diagnostics.Process.GetCurrentProcess();
        trial = true;
        try
        {
            string result = args[1] == "raw"
                ? await NativeClockProbe.Sample(context, $"clock-probe\t{args[2]}\t3960\t{args[4]}", sequence)
                : await NativeClockWindow.Run(context, request);
            return result + $" service={file} cpuMs={cpuMs} sampledFrames={frames}";
        }
        finally
        {
            active = trial = false;
            process.Dispose();
            if (observeMembership)
            {
                RecordAuras($"end-{index}");
                File.WriteAllLines(Path.Combine(directory, "membership.txt"), membership);
            }
            Flush(Path.Combine(directory, file));
            File.WriteAllLines(Path.Combine(directory, $"steps-{index}.txt"), positiveSteps);
        }
    }
}
