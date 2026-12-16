// Blackwater audit only. Run on Unity's main thread. Never skip a dialog barrier.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using HarmonyLib;
using Kingmaker;

namespace InGameTests;

public static class NativeDialog
{
    const string Blackwater = "dc367bcff26b2294284f198e92918b59";
    static object Read(object target, string member) => target == null ? null :
        AccessTools.Property(target.GetType(), member).GetValue(target);

    public static string Execute(string command)
    {
        if (command != "dialog" && command != "advance") return "ok=0\treason=unsupported dialog command";
        var controller = Game.Instance?.DialogController;
        var dialog = controller?.Dialog;
        if (dialog == null || controller.CurrentCue == null)
            return command == "dialog" ? "ok=1\tactive=0\tready=0" : "ok=0\treason=no current cue";

        var id = dialog.AssetGuid.ToString();
        var cue = controller.CurrentCue.name;
        var answer = cue == "Cue_0001" ? "Answer_0019" : cue == "Cue_0020" ? "DefaultExit" : "";
        var info = $"ok=1\tactive=1\tid={id}\tcue={cue}\tanswer={answer}";
        if (id != Blackwater || dialog.name != "MageWithAHundredFaces_dialogue" || answer == "")
            return command == "dialog" ? info + "\twitnessed=0\tready=0" : "ok=0\treason=unapproved cue";

        var main = Type.GetType("WOTRMultiplayer.Main, WOTRMultiplayer", true);
        var services = (IServiceProvider)main.GetProperty("ServiceProvider").GetValue(null);
        var access = services.GetService(main.Assembly.GetType("WOTRMultiplayer.Abstractions.IMultiplayerActorAccessor", true));
        var actor = Read(access, "Current");
        var gate = Read(actor, "ActionLock");
        if (gate == null || !Monitor.TryEnter(gate, 50)) return "ok=0\treason=actor unavailable";
        try
        {
            var game = Read(actor, "Game");
            var state = Read(game, "DialogState");
            var host = ReferenceEquals(actor, Read(access, "Host"));
            var seen = (bool?)Read(state, "IsCueWitnessedByAll") == true;
            var witnesses = (ConcurrentDictionary<string, HashSet<long>>)Read(state, "CueViews");
            // A prior choice removes this exact witness entry even if the UI still shows the old cue.
            var current = host && seen && witnesses != null && witnesses.TryGetValue(cue, out var ids) && ids.Count == 2
                && (string)Read(state, "CurrentCueName") == cue && (string)Read(Read(state, "Dialog"), "Id") == id
                && Read(state, "Answer") == null && (bool)Read(state, "IsSelectingAnswer") == false;
            var choice = controller.Answers?.SingleOrDefault(a => a != null && a.name == answer);
            var feature = Enum.Parse(main.Assembly.GetType("WOTRMultiplayer.Entities.NetworkPlayerControlledFeature", true), "Dialogs");
            var ready = current && choice != null && (bool)AccessTools.Method(actor.GetType(), "HasControlOverFeature")
                .Invoke(actor, new[] { feature });
            if (command == "dialog")
                return info + "\twitnessed=" + (seen ? "1" : "0") + "\tready=" + (ready ? "1" : "0");
            if (!ready || !choice.CanSelect()) return "ok=0\treason=answer unavailable";
            // The existing DialogsPatches prefix and host select path notify the client.
            controller.SelectAnswer(choice, null);
            return $"ok=1\tsubmitted={answer}\tcue={cue}";
        }
        finally { Monitor.Exit(gate); }
    }
}

