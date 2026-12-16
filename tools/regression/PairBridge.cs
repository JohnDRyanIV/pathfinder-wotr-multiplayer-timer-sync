using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using WotR.Testing.InGame;
using Xunit;

namespace InGameTests;

[Trait("WotrMode","ingame")]
[Collection("In-game")]
public sealed class PairBridge
{
    readonly InGameFixture fixture;
    public PairBridge(InGameFixture game) => fixture=game;

    static string Env(string key) => Environment.GetEnvironmentVariable("WOTR_PAIR_"+key);

    [Fact]
    public async Task Serve()
    {
        await new MenuProbe(fixture).VerifyMenu();
        await fixture.OnMainThread(async context => {
            Assert.True(Application.isBatchMode);
            Assert.Equal(Env("HOME"),Path.GetFileName(Application.persistentDataPath));
            var directory=Env("DIR");
            File.WriteAllText(Path.Combine(directory,"online"),Application.persistentDataPath);
            var clock=System.Diagnostics.Stopwatch.StartNew();
            int sequence=0;
            int deadline = Env("EXTENDED") == "1" ? 1160 : 680;
            while(clock.Elapsed.TotalSeconds<deadline)
            {
                var stem=Path.Combine(directory,(++sequence).ToString());
                while(!File.Exists(stem+".cmd"))
                {
                    if(clock.Elapsed.TotalSeconds>deadline) throw new TimeoutException("Waiting for command "+sequence);
                    await context.NextFrame();
                }
                string request=null;
                for(int attempt=0;request==null;attempt++)
                {
                    try { request=File.ReadAllText(stem+".cmd"); }
                    catch(IOException) when(attempt<120) { }
                    if(request==null) await context.NextFrame();
                }
                if(request=="exit") return;
                string reply;
                try
                {
                    context.AssertMainThread();
                    switch(request.Split('\t')[0])
                    {
                        case "single-control":
                            reply=await NativeServiceTrace.Single(context, request);
                            break;
                        case "prime-areas":
                        case "ready-areas":
                            reply=await NativeClockWindow.Prime(context, request == "ready-areas");
                            break;
                        case "gate-load":
                        case "release-load":
                            reply=NativeClockWindow.Gate(request=="gate-load");
                            break;
                        case "watch-begin":
                        case "watch-sample":
                            reply=NativeServiceTrace.Capture(request == "watch-begin");
                            break;
                        case "clock-trial":
                            reply=await NativeServiceTrace.Trial(context, request, sequence);
                            break;
                        case "clock-window":
                            reply=await NativeClockWindow.Run(context, request);
                            break;
                        case "clock-pause":
                            reply=NativeClockProbe.TogglePause();
                            break;
                        case "clock-probe":
                            reply=await NativeClockProbe.Sample(context, request, sequence);
                            break;
                        case "sample-frames":
                            int rate = int.Parse(request.Split('\t')[1]);
                            if (rate != 60 && rate != 15) throw new InvalidOperationException("Unsupported frame rate");
                            Application.targetFrameRate = rate;
                            int startFrame = Time.frameCount;
                            var sample = System.Diagnostics.Stopwatch.StartNew();
                            while (sample.ElapsedMilliseconds < 1500) await context.NextFrame();
                            reply = $"rate={rate} frames={Time.frameCount-startFrame} ms={sample.ElapsedMilliseconds}";
                            break;
                        case "attack-probe":
                            reply=NativeAttackProbe.Execute();
                            if (NativeAttackProbe.Pending != null)
                            {
                                var resume = NativeAttackProbe.Pending;
                                NativeAttackProbe.Pending = null;
                                for (int f = 0; f < 4; f++) await context.NextFrame();
                                context.AssertMainThread();
                                reply += resume();
                            }
                            break;
                        case "ring-hit": case "ring-status":
                            reply=NativeClemencyProbe.Execute(request == "ring-hit");
                            break;
                        case "host":
                            // SaveSlotVM reads the menu player's calendar before loading.
                            var wait = System.Diagnostics.Stopwatch.StartNew();
                            while (Kingmaker.Game.Instance?.Player == null && wait.ElapsedMilliseconds < 30000)
                                await context.NextFrame();
                            if (Kingmaker.Game.Instance?.Player == null)
                                throw new InvalidOperationException("Menu player not initialized");
                            reply=NativeLobby.Execute(request);
                            break;
                        case "lobby": case "client": case "ready": case "start":
                            reply=NativeLobby.Execute(request);
                            break;
                        case "dialog": case "advance":
                            reply=NativeDialog.Execute(request);
                            break;
                        default:
                            reply=NativeCommands.Execute(request);
                            break;
                    }
                }
                catch(Exception ex)
                {
                    Debug.LogWarning("PairBridge "+request+" "+ex);
                    reply="error="+ex.GetBaseException().Message;
                }
                File.WriteAllText(stem+".tmp",Time.frameCount+"\t"+reply.Replace("\r"," ").Replace("\n"," "));
                File.Move(stem+".tmp",stem+".reply");
                await context.NextFrame();
            }
            throw new TimeoutException("Pair command session expired");
        });
    }
}
