// Developer-only Acture fixture. Invoke on the Unity thread in a disposable batch player.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Persistence;
using UnityEngine;

namespace InGameTests;

public static class NativeLobby
{
    const string Loopback = "127.0.0.1";
    static readonly Assembly Mod = AppDomain.CurrentDomain.GetAssemblies()
        .Single(a => a.GetName().Name == "WOTRMultiplayer");
    static Type ModType(string name) => Mod.GetType("WOTRMultiplayer." + name, true);
    static object Service(string name)
    {
        var services = (IServiceProvider)ModType("Main").GetProperty("ServiceProvider").GetValue(null);
        return services.GetService(ModType("Abstractions." + name)) ?? throw new InvalidOperationException(name);
    }

    static object Read(object obj, string name) => obj == null ? null :
        AccessTools.Property(obj.GetType(), name).GetValue(obj);

    static object Call(object obj, string method, params object[] args) =>
        AccessTools.Method(obj.GetType(), method).Invoke(obj, args);

    static object Actors => Service("IMultiplayerActorAccessor");
    static int listenPort;
    static string roleName;

    // Avoid changing any saved settings. Production DI, server and TCP protocol stay intact.
    static void Configure(object __result)
    {
        void Set(string name, object value) => __result.GetType().GetProperty(name).SetValue(__result, value);
        Set("PlayerName", roleName);
        Set("Host", Loopback);
        Set("UseIPv6", false);
        Set("HostPortRangeStart", listenPort);
        Set("HostPortRangeEnd", listenPort + 1);
    }

    // Disposable host only. Replay entropy inputs, never decisions or outcomes.
    private static int[] replay;
    private static int nextSeed;
    private static bool BeforeSeed(ref int __result)
    {
        int index = Interlocked.Increment(ref nextSeed) - 1;
        if (index >= replay.Length)
        {
            if (index == replay.Length) Debug.Log("Recorded seeds exhausted");
            return true;
        }
        __result = replay[index];
        Debug.Log($"Recorded seed index={index} value={__result}");
        return false;
    }

    static void Bind(string role, int port)
    {
        if (port < 1024 || port > 65534 || roleName != null || Read(Actors, "Current") != null)
            throw new InvalidOperationException("Use a fresh process and an unprivileged port");
        if (role == "Host" && Application.isBatchMode && Environment.GetEnvironmentVariable("WOTR_PAIR_SEEDS") == "1")
        {
            string file = Path.Combine(Environment.GetEnvironmentVariable("WOTR_PAIR_DIR"), "seeds.txt");
            replay = File.ReadAllLines(file).Select(int.Parse).ToArray();
            new Harmony("wotr.testing.native.replay").Patch(AccessTools.Method(ModType("Services.MultiplayerActorBase"),
                "CreateRandomSeed"), prefix: new HarmonyMethod(typeof(NativeLobby), nameof(BeforeSeed)));
        }
        roleName = role;
        listenPort = port;
        var provider = Service("Settings.IMultiplayerSettingsService");
        new Harmony("wotr.testing.native.loopback").Patch(
            AccessTools.Method(provider.GetType(), "GetSettings"),
            postfix: new HarmonyMethod(typeof(NativeLobby), nameof(Configure)));
        var config = Call(provider, "GetSettings");
        if ((string)Read(config, "Host") != Loopback || (bool)Read(config, "UseIPv6") ||
            (int)Read(config, "HostPortRangeStart") != port)
            throw new InvalidOperationException("Loopback configuration not applied");
    }

    static void Host(string stem, int port)
    {
        if (string.IsNullOrWhiteSpace(stem) || stem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("Expected a disposable save filename");
        var file = stem.EndsWith(".zks", StringComparison.OrdinalIgnoreCase) ? stem : stem + ".zks";
        var path = new[] { "Saved Games", "SavedGames", "Multiplayer" }
            .Select(dir => Path.Combine(Application.persistentDataPath, dir, file)).Single(File.Exists);
        var save = Game.Instance.SaveManager.LoadZipSave(path)
            ?? throw new InvalidDataException("SaveManager rejected the disposable save");

        // SaveSlotVM subscribes to its reactive mode in the constructor. Resolve UniRx
        // from the constructor so the test project needs no additional UI references.
        var slotType = typeof(Game).Assembly.GetType("Kingmaker.UI.MVVM._VM.SaveLoad.SaveSlotVM", true);
        var modeParameter = slotType.GetConstructors().Single().GetParameters()[1].ParameterType;
        var modeType = modeParameter.GetGenericArguments().Single();
        var reactive = modeParameter.Assembly.GetType("UniRx.ReactiveProperty`1", true)
            .MakeGenericType(modeType);
        using var mode = (IDisposable)Activator.CreateInstance(reactive, Enum.Parse(modeType, "Load"));
        using var slot = (IDisposable)Activator.CreateInstance(slotType, save, mode, null, null);
        var menu = Service("UI.Controllers.Menu.IHostMenuItemController");
        var pair = Call(menu, "CreateGameStartUp", slot);
        var id = pair.GetType().GetField("Item1").GetValue(pair);
        var startup = pair.GetType().GetField("Item2").GetValue(pair);
        if (!string.Equals((string)Read(startup, "SavePath"), path, StringComparison.OrdinalIgnoreCase)
            || (bool)Read(startup, "IsNewGameSequence"))
            throw new InvalidDataException("Save slot did not identify the requested disposable save");
        Bind("Host", port);
        Call(Read(Actors, "Host"), "Create", id, null, null, startup);
    }

    static string State(string command)
    {
        var actor = Read(Actors, "Current");
        if (actor == null)
        {
            if (command != "lobby") throw new InvalidOperationException("Inactive session");
            return "role=None players=0 ready=0 stage=None controls=0 area=- pause=0 combat=0 instance=0 seed=0 port=0";
        }
        var host = ReferenceEquals(actor, Read(Actors, "Host"));
        var gate = Read(actor, "ActionLock");
        if (!Monitor.TryEnter(gate, 50))
        {
            if (command == "lobby") return "role=Busy";
            throw new TimeoutException("Network actor lock unavailable");
        }
        try
        {
            var game = Read(actor, "Game");
            var controls = Convert.ToInt32(Read(Read(game, "FeatureControllers"), "Count")) > 0;
            var stage = Read(game, "Stage")?.ToString() ?? "None";
            // The client receives controls after the player list on this TCP stream.
            var players = host || controls ? (IList)Read(game, "Players") : null;
            var count = players?.Count ?? 0;
            var client = count == 2 ? players.Cast<object>().SingleOrDefault(p => !(bool)Read(p, "IsHost")) : null;
            var ready = client != null && (bool)Read(client, "IsReady");
            if (command != "lobby")
            {
                if (stage != "Lobby" || client == null || !controls)
                    throw new InvalidOperationException("Two players and a complete lobby required");
                if (command == "ready" && !host)
                {
                    if (!ready && !(bool)Call(actor, "ReadyChanged"))
                        throw new InvalidOperationException("Client failed to ready");
                }
                else if (command == "start" && host && ready)
                {
                    // HostMenuItemController enables Start only after every player readies.
                    var hostPlayer = players.Cast<object>().Single(p => (bool)Read(p, "IsHost"));
                    if (!(bool)Read(hostPlayer, "IsReady") && !(bool)Call(actor, "ReadyChanged"))
                        throw new InvalidOperationException("Host failed to ready");
                    if (!(bool)Call(actor, "Start"))
                        throw new InvalidOperationException("Host failed to start");
                }
                else throw new InvalidOperationException("Incorrect role or client not ready");
                return "ok";
            }

            var endpoint = Read(Read(game, "Connectivity"), "Endpoint") as IPEndPoint;
            var area = Read(game, "CurrentArea");
            var native = Game.Instance.CurrentlyLoadedArea;
            var loading = LoadingProcess.Instance.IsLoadingInProcess;
            return $"role={(host ? "Host" : "Client")} players={count} ready={(ready ? 1 : 0)} " +
                $"stage={stage} controls={(controls ? 1 : 0)} area={Read(area, "Id") ?? "-"} " +
                $"reason={Read(Read(game, "ForcedPause"), "Reason") ?? "-"} " +
                $"pause={(Read(game, "ForcedPause") == null ? 0 : 1)} combat={(Read(game, "Combat") == null ? 0 : 1)} " +
                $"instance={Read(game, "AreaInstance") ?? 0} seed={Read(area, "Seed") ?? 0} port={endpoint?.Port ?? 0} " +
                $"loading={(loading ? 1 : 0)} native={(native == null ? "-" : native.AssetGuid.ToString())} " +
                $"player={Read(game, "LocalPlayerId")} session={Read(game, "SessionSeed")} save={Read(game, "LoadedSaveSeed")}";
        }
        finally { Monitor.Exit(gate); }
    }

    public static string Execute(string command)
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Requires disposable batch player");
        var args = command.Split('\t');
        switch (args[0])
        {
            case "host" when args.Length == 3:
                Host(args[1], int.Parse(args[2]));
                return "ok";
            case "client" when args.Length == 2:
                var port = int.Parse(args[1]);
                Bind("Client", port);
                var client = Read(Actors, "Client");
                AccessTools.Method(client.GetType(), "Connect", new[] { typeof(string), typeof(int) })
                    .Invoke(client, new object[] { Loopback, port });
                return "ok";
            case "ready":
            case "start":
            case "lobby":
                return State(args[0]);
            default:
                throw new ArgumentException("Unknown lobby command");
        }
    }
}
