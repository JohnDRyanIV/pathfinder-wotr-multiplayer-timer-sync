using System;
using System.IO;
using System.Linq;
using System.Net;
using HarmonyLib;
using Kingmaker;
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Blueprints;
using Kingmaker.GameModes;
using Kingmaker.RuleSystem.Rules.Abilities;
using UnityModManagerNet;
using WOTRMultiplayer.Abstractions;
using WOTRMultiplayer.Entities;
using WOTRMultiplayer.Networking.Channels.TCP;
using WOTRMultiplayer.Networking.Configuration;
using MP = WOTRMultiplayer.Main;

namespace LocalRegression
{
    public static class Driver
    {
        static string dir, role, stage = "menu";
        static bool host;
        static float next;
        static IMultiplayerActorAccessor actors;
        static string FileFor(string name) => Path.Combine(dir, name);
        static void Log(string text) => File.AppendAllText(FileFor(role + ".trace"), DateTime.UtcNow.ToString("O") + " " + text + "\n");

        public static bool Load(UnityModManager.ModEntry entry)
        {
            dir = Environment.GetEnvironmentVariable("WOTR_PAIR_RUN");
            if (string.IsNullOrEmpty(dir)) return true;
            role = new DirectoryInfo(UnityEngine.Application.dataPath).Parent.Name;
            host = role == "Host";
            if ((!host && role != "Client") || !File.Exists(FileFor("active"))) return false;
            Log("driver loaded");
            var harmony = new Harmony(entry.Info.Id);
            harmony.Patch(AccessTools.Method(typeof(NetworkServer), "Start"),
                prefix: new HarmonyMethod(typeof(Driver), nameof(Loopback)));
            harmony.Patch(AccessTools.Method(typeof(RuleCastSpell), "OnTrigger"),
                prefix: new HarmonyMethod(typeof(Driver), nameof(Observe)));
            actors = (IMultiplayerActorAccessor)MP.ServiceProvider.GetService(typeof(IMultiplayerActorAccessor));
            entry.OnUpdate = Tick;
            return true;
        }

        static void Loopback(NetworkServerConfiguration __0)
        {
            __0.Host = "127.0.0.1";
            __0.UseIPv6 = false;
        }

        static void Observe(RuleCastSpell __instance)
        {
            var id = __instance.Initiator?.UniqueId;
            if (id == null || !id.EndsWith("_TrapActor")) return;
            var pt = __instance.SpellTarget.Point;
            Log(FormattableString.Invariant($"cast {id} {__instance.Spell.Blueprint.AssetGuid} {pt.x:R} {pt.y:R} {pt.z:R}"));
        }

        static void Advance(string value, float seconds = 0.25f)
        {
            stage = value;
            next = UnityEngine.Time.realtimeSinceStartup + seconds;
            Log(stage);
        }

        static void Tick(UnityModManager.ModEntry entry, float delta)
        {
            if (stage == "quit") return;
            if (File.Exists(FileFor("stop")))
            {
                stage = "quit";
                UnityEngine.Application.Quit();
                return;
            }
            if (stage == "done" || stage == "failed" || UnityEngine.Time.realtimeSinceStartup < next) return;
            next = UnityEngine.Time.realtimeSinceStartup + 0.25f;
            try { Step(); }
            catch (Exception ex) { Log("failure " + ex); Advance("failed"); }
        }

        static void Step()
        {
            var game = Game.Instance;
            switch (stage)
            {
                case "menu":
                    if (game?.RootUiContext?.MainMenuVM == null) return;
                    Advance(host ? "create" : "join", 3);
                    break;
                case "create":
                    string path = File.ReadAllText(FileFor("save")).Trim();
                    var save = game.SaveManager.LoadZipSave(path);
                    var characters = save.PartyPortraits.Where(p => p != null).Select((p,i) =>
                        new NetworkCharacter { Index = i, Portrait = p.Data.SmallPortrait.name,
                            Name = p.Data.IsCustom ? p.Data.CustomId : p.Data.SmallPortrait.name,
                            CustomPortraitId = p.Data.CustomId }).ToList();
                    actors.Host.Create(save.GameId, null, null, new NetworkGameStartUp {
                        SavePath = path, Title = save.Name, Characters = characters });
                    Advance("listen");
                    break;
                case "listen":
                    var endpoint = actors.Host.GetGameConnectivity()?.Endpoint as IPEndPoint;
                    if (endpoint == null) return;
                    File.WriteAllText(FileFor("port"), endpoint.Port.ToString());
                    Advance("start");
                    break;
                case "join":
                    if (!File.Exists(FileFor("port")) || !int.TryParse(File.ReadAllText(FileFor("port")), out int port)) return;
                    actors.Client.Connect("127.0.0.1", port);
                    Advance("ready");
                    break;
                case "ready":
                    if (!actors.Client.IsInLobby || actors.Client.GetPlayers().Count != 2) return;
                    if (!actors.Client.GetPlayers().Single(p => !p.IsHost).IsReady) actors.Client.ReadyChanged();
                    Advance("load");
                    break;
                case "start":
                    var players = actors.Host.GetPlayers();
                    if (players.Count != 2 || !players.Any(p => !p.IsHost && p.IsReady)) return;
                    if (!actors.Host.Start()) throw new InvalidOperationException("Lobby start rejected");
                    Advance("load");
                    break;
                case "load":
                    if (game.CurrentlyLoadedArea?.name != "KohhDungeon" || game.IsLoadingSave ||
                        game.CurrentMode != GameModeType.Default || game.IsPaused || !MP.Multiplayer.IsActive) return;
                    File.WriteAllText(FileFor(role + ".ready"), "ok");
                    Advance("barrier");
                    break;
                case "barrier":
                    if (!File.Exists(FileFor((host ? "Client" : "Host") + ".ready"))) return;
                    Advance("trigger", 1);
                    break;
                case "trigger":
                    foreach (var id in new[] { "e10085c13eee4823ac81ec7ffeb12d48", "f9b0344736ba4e0da4b5feaacd715f4e" })
                    {
                        var scene = ResourcesLibrary.TryGetBlueprint<Cutscene>(id);
                        if (scene == null) throw new InvalidOperationException("Missing trap " + id);
                        CutscenePlayerView.Play(scene);
                    }
                    Advance("observe", 18);
                    break;
                case "observe":
                    foreach (var unit in game.Player.Party)
                        Log("hp " + unit.UniqueId + " " + unit.HPLeft);
                    Advance("done");
                    break;
            }
        }
    }
}

