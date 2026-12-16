// Disposable headless fixture only. Never invoke from the player mod.
using System;
using System.IO;
using System.Linq;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Buffs;
using UnityEngine;

namespace InGameTests;

public static class NativeClemencyProbe
{
    private const string Effect = "44469ce24e3102048bf64e14dd408cfc";
    private const string LastStand = "13e02bd5d2514687bf9a27eeb11b9914";
    private const string OnSpawn = "56f52d137c164c65a40afd0c02e0b782";
    private const string Spider = "a027b1b189e95c64a9323da021bd7a9a";
    private const string Lifetime = "8728e884eeaa8b047be04197ecf1a0e4";
    private static bool used;
    private static readonly System.Diagnostics.Stopwatch Clock = new System.Diagnostics.Stopwatch();
    private static string trace;
    private static bool edgeMode, beforeCombat, afterCombat;
    private static Buff tracked;
    private static string spiderId;
    private static long due, expired;
    private static int edgeFrame, edges;

    private static void Record(string phase, UnitEntityData spider)
    {
        if (trace == null) return;
        var game = Game.Instance;
        var now = game.TimeController.GameTime.Ticks;
        File.AppendAllText(trace, FormattableString.Invariant(
            $"{phase}\t{Clock.Elapsed.TotalMilliseconds:F3}\t{Time.frameCount}\t{Time.time:R}\t{Time.unscaledTime:R}\t{Time.deltaTime:R}\t{Time.unscaledDeltaTime:R}\t{Time.maximumDeltaTime:R}\t{Time.timeScale:R}\t{now}\t{due}\t{game.IsPaused}\t{game.Player.IsInCombat}\t{spider?.IsInCombat}\t{spiderId}\t{tracked?.UniqueId}\n"));
    }

    private static void InstallClock()
    {
        edgeMode = Environment.GetEnvironmentVariable("WOTR_PAIR_SUMMON_EDGE") == "1";
        if (!edgeMode && Environment.GetEnvironmentVariable("WOTR_PAIR_SUMMON_TRACE") != "1") return;
        trace = Path.Combine(Environment.GetEnvironmentVariable("WOTR_PAIR_DIR"), "summon-clock.tsv");
        File.WriteAllText(trace, "phase\tms\tframe\tscaled\tunscaled\tdelta\trawDelta\tmaxDelta\tscale\tgameTicks\tdue\tpaused\tpartyCombat\tunitCombat\tunitId\tbuffId\n");
        Clock.Start();
        // Only these disposable processes load the bridge. Use the actual expiry
        // dispatch, without modifying GameTime, deadlines, or the native tick.
        new Harmony("dev.paired.summon-clock").Patch(AccessTools.Method(typeof(BuffCollection), "TickBuff"),
            prefix: new HarmonyMethod(typeof(NativeClemencyProbe), nameof(BeforeTick)),
            finalizer: new HarmonyMethod(typeof(NativeClemencyProbe), nameof(AfterTick)));
        Record("hit", null);
    }

    private static void BeforeTick(Buff __0, TimeSpan __1, out UnitEntityData __state)
    {
        __state = null;
        if (tracked == null || !ReferenceEquals(tracked, __0) || __1 < __0.EndTime) return;
        var spider = __0.Owner.Unit;
        if (spider.UniqueId != spiderId || __0.EndTime.Ticks != due || edges != 0 ||
            Game.Instance.TimeController.GameTime.Ticks < due)
            throw new InvalidOperationException("Unexpected summon expiry identity, deadline or count");
        Record("due", spider);
        beforeCombat = Game.Instance.Player.IsInCombat;
        if (edgeMode && (beforeCombat || spider.IsInCombat || Game.Instance.IsPaused ||
            Game.Instance.TurnBasedCombatController.CurrentTurn != null))
            throw new InvalidOperationException("Summon edge requires idle exploration");
        __state = spider;
        // Per-unit transition only. The lifetime controller remains on stack
        // through the join and leave, so no AI turn or party command is issued.
        if (edgeMode)
        {
            spider.JoinCombat(true);
            if (!spider.IsInCombat) throw new InvalidOperationException("Spider did not join");
            Record("joined", spider);
        }
    }

    private static void AfterTick(UnitEntityData __state, Exception __exception)
    {
        if (__state == null) return;
        try
        {
            if (__exception != null) return;
            if (__state.Buffs.Enumerable.Any(b => ReferenceEquals(tracked, b)))
                throw new InvalidOperationException("Lifetime remained after deadline service");
            expired = Game.Instance.TimeController.GameTime.Ticks;
            edgeFrame = Time.frameCount;
            Record("expired", __state);
            edges++;
        }
        finally
        {
            if (edgeMode && __state.IsInCombat) __state.LeaveCombat();
            afterCombat = Game.Instance.Player.IsInCombat;
            Record("after", __state);
        }
        if (edgeMode && (__state.IsInCombat || afterCombat != beforeCombat))
            throw new InvalidOperationException("Combat state did not restore");
    }

    public static string Execute(bool hit)
    {
        var home = Environment.GetEnvironmentVariable("WOTR_PAIR_HOME");
        if (!Application.isBatchMode || string.IsNullOrEmpty(home) ||
            !home.StartsWith("WotR Pair ", StringComparison.Ordinal) ||
            Path.GetFileName(Application.persistentDataPath) != home ||
            Environment.GetEnvironmentVariable("WOTR_PAIR_CLEMENCY") != "1")
            throw new InvalidOperationException("Disposable Clemency pair required");

        var game = Game.Instance;
        var target = game.Player.PartyAndPets.Single(u => u.UniqueId == "2CE969");
        var attacker = game.Player.PartyAndPets.Single(u => u.UniqueId == "388F1");
        Buff Find(string id) => target.Buffs.Enumerable.SingleOrDefault(b => b.Blueprint.AssetGuid.ToString() == id);
        string damage = "-";
        if (hit)
        {
            if (used || game.IsPaused || game.Player.IsInCombat || target.HPLeft < 2 ||
                Find(Effect) == null || Find(LastStand) != null || Find(OnSpawn) != null ||
                game.State.Units.All.Any(u => u.Blueprint.AssetGuid.ToString() == Spider))
                throw new InvalidOperationException("Unexpected starting state");
            used = true;
            InstallClock();
            int Deal(int amount) => Rulebook.Trigger(new RuleDealDamage(attacker, target,
                new DirectDamage(new DiceFormula(1, DiceType.One), amount - 1))).Result;
            // HPLeft excludes the pool consumed by TemporaryHitPoints.HandleDamage.
            var before = checked(target.HPLeft + target.TemporaryHP);
            var first = Deal(before - 1);
            if (first != before - 1 || target.HPLeft != 1 || target.TemporaryHP != 0 ||
                Find(LastStand) != null || Find(OnSpawn) != null)
                throw new InvalidOperationException($"Unexpected control hp={target.HPLeft} first={first} before={before}");
            damage = $"{first},{Deal(1)}";
        }
        var spiders = game.State.Units.All.Where(u => u.Blueprint.AssetGuid.ToString() == Spider && u.IsInGame).ToArray();
        var single = spiders.SingleOrDefault();
        var lifetime = single?.Buffs.Enumerable.SingleOrDefault(b => b.Blueprint.AssetGuid.ToString() == Lifetime);
        if (trace != null && tracked == null && lifetime != null)
        {
            tracked = lifetime;
            spiderId = single.UniqueId;
            due = lifetime.EndTime.Ticks;
            Record("observed", single);
        }
        if (trace != null && !hit) Record("sample", single);
        var timing = trace == null ? "" :
            $" edge={edges} due={due} expired={expired} edgeFrame={edgeFrame} edgeDelay={expired-due} beforeCombat={beforeCombat} afterCombat={afterCombat}";
        return $"hp={target.HPLeft} temp={target.TemporaryHP} damage={damage} caster={Find(Effect)?.Context?.MaybeCaster?.UniqueId ?? "-"} " +
            $"stand={Find(LastStand)?.UniqueId ?? "-"} ticks={Find(LastStand)?.TimeLeft.Ticks ?? -1} " +
            $"marker={Find(OnSpawn)?.UniqueId ?? "-"} spider={single?.UniqueId ?? "-"} " +
            $"lifetime={lifetime?.UniqueId ?? "-"} left={lifetime?.TimeLeft.Ticks ?? -1} " +
            $"time={game.TimeController.GameTime.Ticks} paused={game.IsPaused}" + timing;
    }
}
