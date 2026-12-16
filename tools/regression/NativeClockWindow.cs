// Disposable local pair only. Compare fixed batches and paced grants.
// Never write GameTime or re-enter the game loop.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using System.Threading.Tasks;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers;
using Kingmaker.EntitySystem.Entities;
using UnityEngine;
using WotR.Testing.InGame;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace InGameTests;

internal static class NativeClockWindow
{
    private static Func<float, float> select;
    private static Harmony loadGate;
    private static Stopwatch gateAge;
    private static bool HoldExploration => loadGate != null && gateAge.Elapsed.TotalSeconds < 300 &&
        Game.Instance?.CurrentlyLoadedArea != null && Game.Instance.Player != null &&
        !Game.Instance.Player.IsInCombat;

    // Tick normally advances the rotating area pool even on a zero-delta
    // frame. Only the opt-in disposable load gate can suspend that rotation.
    private static bool priming;
    private static AreaEffectsController observed;
    private static bool ServiceAreas(AreaEffectsController __instance)
    {
        if (priming) observed = __instance;
        return priming || !HoldExploration || (select != null && Game.Instance.TimeController.GameDeltaTime > 0);
    }

    // Wait for a stable native rotation, without synthesizing membership or
    // prescribing how many frames Owlcat should need for a particular area.
    private static string Phase(out int oldest)
    {
        oldest = int.MaxValue;
        if (observed == null) return null;
        object Field(object obj, string name) => AccessTools.Field(obj.GetType(), name).GetValue(obj);
        var pool = Field(observed, "m_EffectsToTick");
        if (pool == null) return null;
        var sequence = (LinkedList<AreaEffectEntityData>)Field(pool, "m_ProlongedUpdates");
        var next = (LinkedListNode<AreaEffectEntityData>)Field(pool, "m_NextToUpdate");
        if (sequence.Count == 0 || next == null) return null;
        var rows = new List<string> { "next " + next.Value.UniqueId };
        foreach (var a in sequence)
        {
            if (a == null || a.IsEnded || string.IsNullOrEmpty(a.UniqueId)) return null;
            oldest = Math.Min(oldest, (int)Field(a, "<LastTickFrame>k__BackingField"));
            if (oldest < 0) return null;
            var members = string.Join(",", a.InGameUnitsInside.Select(u => u.UniqueId).OrderBy(x => x));
            var delay = (float)Field(a, "m_TimeToNextRound");
            rows.Add(FormattableString.Invariant($"pool {a.UniqueId} {a.Blueprint.AssetGuid} {a.Position.x:R},{a.Position.z:R} {delay:R} {NativeServiceTrace.Visited(a)} {members}"));
        }
        // Include pending changes and active effects outside the rotating list.
        var world = Game.Instance.State.AreaEffects.ToList();
        if (world.Count != sequence.Count || world.Any(a => !sequence.Contains(a))) return null;
        if (!sequence.Any(NativeServiceTrace.Visited)) return null;
        rows.AddRange(NativeServiceTrace.AuraRows("unit").OrderBy(x => x, StringComparer.Ordinal));
        return string.Join("\n", rows);
    }

    // Allow native membership initialization at the frozen load time.
    // Keep the original eight-frame control separate from readiness.
    internal static async Task<string> Prime(InGameContext context, bool ready)
    {
        context.AssertMainThread();
        NativeClockProbe.RequirePair();
        if (!HoldExploration || priming || select != null ||
            Environment.GetEnvironmentVariable("WOTR_PAIR_AREA_STEPS") != "1")
            throw new InvalidOperationException("Requires idle, gated area test");
        var clock = Game.Instance.TimeController;
        var start = clock.GameTime;
        NativeServiceTrace.Capture(true, "before-prime");
        observed = null;
        priming = true;
        var phases = new Dictionary<string, (int index, int frame)>();
        var directory = Environment.GetEnvironmentVariable("WOTR_PAIR_DIR");
        try
        {
            for (int n = 0; n < (ready ? 90 : 8); n++)
            {
                await context.NextFrame();
                context.AssertMainThread();
                if (!HoldExploration || start != clock.GameTime)
                    throw new InvalidOperationException("Unexpected progression during initialization");
                if (!ready) continue;
                var phase = Phase(out var oldest);
                if (phase == null) { phases.Clear(); continue; }
                File.WriteAllText(Path.Combine(directory, "area-ready.txt"), phase);
                if (!phases.TryGetValue(phase, out var first))
                    phases[phase] = (n, Time.frameCount);
                else if (oldest > first.frame)
                    return NativeServiceTrace.Capture(false, "after-prime") + $" frames={n+1} cycle={n-first.index}";
            }
            if (ready) throw new InvalidOperationException("No stable native area rotation within 90 frames");
            return NativeServiceTrace.Capture(false, "after-prime");
        }
        finally { priming = false; observed = null; }
    }

    private static float Delta(float original)
    {
        if (select != null) return select(original);
        if (HoldExploration) return 0;
        return original;
    }

    // Disposable sustained runs only. Hold exploration while either peer
    // loads and between samples. Never reset a clock that already advanced.
    internal static string Gate(bool enable)
    {
        var method = AccessTools.Method(typeof(TimeController), "Tick");
        if (enable)
        {
            NativeClockProbe.RequirePair();
            if (loadGate != null || select != null)
                throw new InvalidOperationException("Clock already armed");
            NativeServiceTrace.ObserveLoad();
            gateAge = Stopwatch.StartNew();
            loadGate = new Harmony("dev.paired.loadgate");
            loadGate.Patch(method, transpiler:new HarmonyMethod(typeof(NativeClockWindow), nameof(Replace)));
            if (Environment.GetEnvironmentVariable("WOTR_PAIR_AREA_STEPS") == "1")
                loadGate.Patch(AccessTools.Method(typeof(AreaEffectsController), "Tick"),
                    prefix:new HarmonyMethod(typeof(NativeClockWindow), nameof(ServiceAreas)));
        }
        else if (loadGate != null)
        {
            loadGate.Unpatch(AccessTools.Method(typeof(AreaEffectsController), "Tick"),
                HarmonyPatchType.Prefix, loadGate.Id);
            loadGate.Unpatch(method, HarmonyPatchType.Transpiler, loadGate.Id);
            loadGate = null;
        }
        return "ok=1";
    }

    private static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var setter = AccessTools.PropertySetter(typeof(TimeController), "DeltaTime");
        var matches = code.Where(i => i.Calls(setter)).ToList();
        int index = code.IndexOf(matches.First());
        if (matches.Count != 2 || index < 1 || matches[0].labels.Count != 0 ||
            !code[index-1].Calls(AccessTools.Method(typeof(Math), "Min", new[] { typeof(float), typeof(float) })))
            throw new InvalidOperationException("Unexpected TimeController.Tick structure");
        code.Insert(index, new CodeInstruction(OpCodes.Call,
            AccessTools.Method(typeof(NativeClockWindow), nameof(Delta))));
        return code;
    }

    internal static async Task<string> Run(InGameContext context, string request)
    {
        context.AssertMainThread();
        NativeClockProbe.RequirePair();
        var game = Game.Instance;
        var area = game.CurrentlyLoadedArea;
        var player = game.Player;
        bool Idle() => Game.Instance == game && player != null && game.Player == player &&
            area != null && game.CurrentlyLoadedArea == area && !game.IsPaused && !player.IsInCombat &&
            !TurnBased.Controllers.CombatController.IsInTurnBasedCombat() &&
            !player.PartyAndPets.Any(u => u.IsInGame && u.IsDirectlyControllable && !u.Commands.Empty);
        string folder = Environment.GetEnvironmentVariable("WOTR_PAIR_DIR");
        string role = Path.GetFileName(folder);
        bool host = role == "Host";
        if (!Idle() || (!host && role != "Client") || select != null ||
            !NativeLobby.Execute("lobby").Split(' ').Contains("role=" + role))
            throw new InvalidOperationException("Requires idle disposable pair");
        var args = request.Split('\t');
        bool benchmark = args.Length > 1;
        bool sustained = benchmark && args[1] == "sustained";
        if (loadGate != null && (!sustained || gateAge.Elapsed.TotalSeconds >= 300))
            throw new InvalidOperationException("Invalid load gate");
        bool fast = sustained || benchmark && args[1] == "paced";
        int rate = benchmark ? int.Parse(args[2]) : host ? 60 : 15;
        int series = benchmark ? int.Parse(args[3]) : 0;
        int stall = benchmark ? int.Parse(args[4]) : 0;
        int total = sustained ? 156 : fast ? 52 : 120;
        int duration = sustained ? 12000 : 3960;
        if (!new[] { -1, 15, 30, 60 }.Contains(rate) || stall < 0 || stall > 1000)
            throw new ArgumentException("Unsupported trial");
        int Due(int n) => fast ? Math.Min(duration, TickExperiment.ExplorationPace.Due(n)) : n * 33;
        string Marker(string name, int n) => Path.Combine(Path.GetDirectoryName(folder), $"window-{series}-{name}-{n}");
        var harmony = new Harmony("dev.paired.window");
        var method = AccessTools.Method(typeof(TimeController), "Tick");
        var old = Application.targetFrameRate;
        try
        {
            Application.targetFrameRate = rate;
            if (benchmark) for (int i = 0; i < 4; i++) await context.NextFrame();
            context.AssertMainThread();
            if (loadGate == null) harmony.Patch(method, transpiler: new HarmonyMethod(typeof(NativeClockWindow), nameof(Replace)));
            var clock = game.TimeController;
            var start = clock.GameTime;
            NativeServiceTrace.StartSample();
            var watch = Stopwatch.StartNew();
            int ticks = 0, limit = 0, announced = -1, wait = 0, frame = -1;
            int blocked = 0, grants = 0, remote = 0, command = -1;
            long ready = -1, last = -1, blockedMs = 0;
            bool invalid = false, injected = false;
            select = original =>
            {
                if (frame == Time.frameCount || !Idle() || watch.ElapsedMilliseconds > 30000)
                {
                    invalid = true;
                    return original;
                }
                frame = Time.frameCount;
                if (ticks == limit && ticks < total && watch.ElapsedMilliseconds >= Due(ticks + 1))
                {
                    if (ready < 0) ready = watch.ElapsedMilliseconds;
                    blocked++;
                }
                if (ticks == limit || watch.ElapsedMilliseconds < Due(ticks + 1))
                {
                    ++wait;
                    return 0f;
                }
                if (ready >= 0) { blockedMs += watch.ElapsedMilliseconds - ready; ready = -1; }
                ++ticks;
                if (ticks == total) last = watch.ElapsedMilliseconds;
                return (Due(ticks) - Due(ticks-1)) / 1000f;
            };
            while (true)
            {
                await context.NextFrame();
                context.AssertMainThread();
                if (invalid || !Idle() || watch.ElapsedMilliseconds > 30000 ||
                    (clock.GameTime - start).Ticks != Due(ticks) * 10000L)
                    throw new InvalidOperationException($"Clock mismatch at step {ticks}, elapsed {clock.GameTime-start}");
                if (ticks > 0 && command < 0 && Due(ticks) >= 1000)
                {
                    // A read-only sentinel queued for the first step at or after one second.
                    command = (int)watch.ElapsedMilliseconds;
                    NativeClockProbe.RequirePair();
                }
                if (!injected && stall > 0 && ticks >= total/2)
                {
                    injected = true;
                    System.Threading.Thread.Sleep(stall);
                }
                if (fast)
                {
                    // Publish completed prefixes, retaining at most four
                    // unacknowledged steps. The client needs a host grant.
                    if (ticks % 2 == 0 && ticks != announced)
                    {
                        NativeClockProbe.RequirePair();
                        File.WriteAllText(Marker(role, ticks), ticks.ToString());
                        announced = ticks;
                    }
                    if (host)
                    {
                        if (!File.Exists(Marker("Client", 0))) continue;
                        while (remote < total && File.Exists(Marker("Client", remote + 2))) remote += 2;
                        while (limit < total && limit + 2 <= Math.Min(ticks, remote) + 4)
                        {
                            limit += 2;
                            File.WriteAllText(Marker("grant", limit), limit.ToString());
                            grants++;
                        }
                        if (remote == total && ticks == total && !File.Exists(Marker("done", total)))
                            File.WriteAllText(Marker("done", total), "done");
                    }
                    else while (limit < total && File.Exists(Marker("grant", limit + 2))) limit += 2;
                    if (ticks != total || !File.Exists(Marker("done", total))) continue;
                }
                if (ticks != limit) continue;
                if (announced != ticks)
                {
                    NativeClockProbe.RequirePair();
                    File.WriteAllText(Marker(role, ticks), ticks.ToString());
                    announced = ticks;
                }
                if (!fast && host && File.Exists(Marker("Client", ticks)) && !File.Exists(Marker("grant", ticks)))
                    File.WriteAllText(Marker("grant", ticks), ticks.ToString());
                if (!File.Exists(Marker("grant", ticks))) continue;
                if (ticks == total)
                {
                    NativeServiceTrace.EndSample();
                    return $"ok=1 ticks={ticks} ms={(clock.GameTime-start).Ticks/10000} wall={watch.ElapsedMilliseconds} originTicks={start.Ticks} wait={wait} blocked={blocked} blockedMs={blockedMs} last={last} command={command} grants={grants}";
                }
                limit += 8;
            }
        }
        finally
        {
            select = null;
            Application.targetFrameRate = old;
            if (loadGate == null) harmony.Unpatch(method, HarmonyPatchType.Transpiler, harmony.Id);
        }
    }
}
