// Disposable native players only. Sleep on the sampled main thread once to
// distinguish a long Unity frame from time spent waiting between commands.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Kingmaker;
using UnityEngine;
using WotR.Testing.InGame;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace InGameTests;

internal static class NativeClockProbe
{
    internal static object RequirePair()
    {
        string profile = Environment.GetEnvironmentVariable("WOTR_PAIR_HOME");
        if (!Application.isBatchMode || profile == null || !profile.StartsWith("WotR Pair ", StringComparison.Ordinal) ||
            Path.GetFileName(Application.persistentDataPath) != profile)
            throw new InvalidOperationException("Clock probe requires a disposable pair profile");
        var mp = Type.GetType("WOTRMultiplayer.Main, WOTRMultiplayer", true).GetProperty("Multiplayer").GetValue(null);
        if (mp == null || !(bool)mp.GetType().GetProperty("IsActive").GetValue(mp))
            throw new InvalidOperationException("Clock probe requires active multiplayer");
        return mp;
    }

    internal static string TogglePause()
    {
        RequirePair();
        var game = Game.Instance;
        var lobby = NativeLobby.Execute("lobby").Split(' ');
        bool resume = game != null && game.IsPaused;
        if (!new[] { resume ? "role=Client" : "role=Host", "players=2", "stage=Playing",
                resume ? "reason=Manual" : "pause=0", "combat=0", "loading=0" }.All(lobby.Contains) ||
            game?.Player == null || game.CurrentlyLoadedArea == null || game.Player.IsInCombat ||
            game.TurnBasedCombatController.CurrentTurn != null || TurnBased.Controllers.CombatController.IsInTurnBasedCombat() ||
            game.Player.PartyAndPets.Any(u => u.IsInGame && u.IsDirectlyControllable && !u.Commands.Empty))
            throw new InvalidOperationException("Requires idle host to start pause or client to resume a manual pause");
        bool wasPaused = game.IsPaused;
        game.PauseBind();
        return $"ok=1 before={(wasPaused ? 1 : 0)} paused={(game.IsPaused ? 1 : 0)}";
    }

    internal static async Task<string> Sample(InGameContext context, string request, int sequence)
    {
        context.AssertMainThread();
        var mp = RequirePair();
        var args = request.Split('\t');
        if (args.Length != 4 || !int.TryParse(args[1], out int rate) || (rate != 15 && rate != 60 && rate != 30 && rate != -1) ||
            !int.TryParse(args[2], out int duration) || duration < 1500 || duration > 60000 ||
            !int.TryParse(args[3], out int stall) || stall < 0 || stall > 1500 || stall * 2 >= duration)
            throw new ArgumentException("Expected rate, duration ms and stall ms shorter than half the sample");
        var game = Game.Instance;
        var area = game?.CurrentlyLoadedArea;
        if (area == null || game.Player == null || game.Player.IsInCombat)
            throw new InvalidOperationException("Clock probe requires loaded exploration");
        var active = mp.GetType().GetProperty("IsActive");
        var accelerated = mp.GetType().GetProperty("IsTurnAccelerated");
        var rows = new StringBuilder();
        rows.AppendLine("frame\tmonoMs\tunitySec\tunscaledSec\tdeltaSec\tunscaledDeltaSec\tmaximumSec\tscale\tgameTicks\tgameDeltaSec\tplayerScale\tpaused\taccelerated\tstallAfterMs");
        string file = $"clock-{sequence}.tsv";
        string path = Path.Combine(Environment.GetEnvironmentVariable("WOTR_PAIR_DIR"), file);
        int previousRate = Application.targetFrameRate;
        try
        {
            Application.targetFrameRate = rate;
            for (int i = 0; i < 4; ++i) await context.NextFrame();
            context.AssertMainThread();
            var controller = game.TimeController;
            int firstFrame = Time.frameCount;
            var firstGame = controller.GameTime;
            float peak = 0, unscaledPeak = 0;
            double stalledMs = 0;
            bool injected = false;
            int command = -1;
            NativeServiceTrace.StartSample();
            var watch = Stopwatch.StartNew();
            while (true)
            {
                context.AssertMainThread();
                var elapsed = watch.Elapsed.TotalMilliseconds;
                if (Game.Instance != game || game.CurrentlyLoadedArea != area || game.Player.IsInCombat ||
                    !(bool)active.GetValue(mp))
                    throw new InvalidOperationException("Exploration ended during observation");
                var delta = Time.deltaTime;
                var unscaled = Time.unscaledDeltaTime;
                if (Time.frameCount != firstFrame)
                {
                    peak = Math.Max(peak, delta);
                    unscaledPeak = Math.Max(unscaledPeak, unscaled);
                }
                if (command < 0 && (controller.GameTime - firstGame).TotalMilliseconds >= 1000)
                {
                    command = (int)elapsed;
                    RequirePair();
                }
                bool inject = !injected && stall > 0 && elapsed >= duration / (duration == 3960 ? 2 : 3);
                rows.AppendLine(FormattableString.Invariant(
                    $"{Time.frameCount}\t{elapsed:F4}\t{Time.time:R}\t{Time.unscaledTime:R}\t{delta:R}\t{unscaled:R}\t{Time.maximumDeltaTime:R}\t{Time.timeScale:R}\t{controller.GameTime.Ticks}\t{controller.GameDeltaTime:R}\t{controller.PlayerTimeScale:R}\t{game.IsPaused}\t{accelerated.GetValue(mp)}\t{(inject ? stall : 0)}"));
                if (inject)
                {
                    var start = watch.Elapsed.TotalMilliseconds;
                    Thread.Sleep(stall);
                    stalledMs = watch.Elapsed.TotalMilliseconds - start;
                    injected = true;
                }
                else if (elapsed >= duration)
                {
                    NativeServiceTrace.EndSample();
                    return FormattableString.Invariant(
                        $"ok=1 rate={rate} frames={Time.frameCount-firstFrame} ms={elapsed:F3} gameMs={(controller.GameTime-firstGame).TotalMilliseconds:F3} maxMs={Time.maximumDeltaTime*1000:F3} peakScaledMs={peak*1000:F3} peakUnscaledMs={unscaledPeak*1000:F3} stalledMs={stalledMs:F3} command={command} file={file}");
                }
                await context.NextFrame();
            }
        }
        finally
        {
            Application.targetFrameRate = previousRate;
            File.WriteAllText(path, rows.ToString());
        }
    }
}
