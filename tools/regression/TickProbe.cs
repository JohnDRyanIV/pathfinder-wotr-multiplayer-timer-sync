using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Kingmaker;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using TickExperiment;
using WOTRMultiplayer.Entities.Combat;
using WotR.Testing.Offline;
using Xunit;

namespace WotR.Testing.BattleTests
{
    internal static class TickProbe
    {
        private static string Env(string key) => Environment.GetEnvironmentVariable("PAIR_" + key);
        private static int Number(string key) => int.Parse(Env(key));
        private static TcpClient Connect(bool host)
        {
            string file = Path.Combine(Env("OUT"), "tick-port");
            if (!host)
            {
                if (!SpinWait.SpinUntil(() => File.Exists(file), 10000)) throw new TimeoutException("listener");
                return new TcpClient("127.0.0.1", int.Parse(File.ReadAllText(file)));
            }
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start(1);
            try
            {
                File.WriteAllText(file + ".tmp", ((IPEndPoint)listener.LocalEndpoint).Port.ToString());
                File.Move(file + ".tmp", file);
                if (!SpinWait.SpinUntil(listener.Pending, 10000)) throw new TimeoutException("peer");
                return listener.AcceptTcpClient();
            }
            finally { listener.Stop(); }
        }

        internal static void Run(OfflineBattle world, Func<string> membership, Func<bool, bool> hazard)
        {
            bool host = Env("ROLE") == "Host";
            int step = Number("STEP"), width = Number("WIDTH"), stall = Number("STALL");
            int frame = Number(host ? "HOST_FRAME" : "CLIENT_FRAME");
            string epoch = membership();
            var clock = new MechanicalWindow(epoch, step, width);
            var unit = world.Unit("mage");
            var source = world.Unit("a");
            var blueprint = OfflineGame.Blueprint<BlueprintBuff>("0e5ec4d781678234f83118df41fd27c3");
            var delta = TimeSpan.FromMilliseconds(step);
            TimeSpan Time() => Game.Instance.TimeController.GameTime;
            Buff Apply()
            {
                Buff added = null;
                RuleScope.Run("tick buff", () => added = unit.AddBuff(blueprint, unit, TimeSpan.FromTicks(delta.Ticks * 4)));
                Assert.NotNull(added);
                return added;
            }
            bool Has(Buff b) => unit.Buffs.Enumerable.Contains(b);
            using var log = new StreamWriter(Path.Combine(Env("OUT"), Env("ROLE") + ".ticks")) { AutoFlush = true };

            // Independent native control. Clock advancement alone need not service controllers.
            var initial = Time();
            var control = Apply();
            world.AdvanceGameTime(TimeSpan.FromTicks(delta.Ticks * 4));
            Assert.Equal(delta.Ticks * 4, (Time() - initial).Ticks);
            log.WriteLine("clockOnly present=" + Has(control));
            if (Has(control)) unit.Buffs.TickBuff(control, Time());
            Assert.False(Has(control));

            AreaTickProbe.Run(log, step, host, RunClock);

            void RunClock(Func<int, string> advanceAreas)
            {
                using var socket = Connect(host);
                socket.NoDelay = true;
                socket.ReceiveTimeout = socket.SendTimeout = 5000;
                using var stream = socket.GetStream();
                using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
                using var reader = new BinaryReader(stream, Encoding.UTF8, true);
                var jitter = new Random(host ? 7 : 11);
                int sent = 0, bytes = 0;
                string mode = Env("BARRIER") ?? "off";
                bool guarded = mode != "off";
                int pause = Number("PAUSE_MS");
                bool triggered = false;
                bool pipeline = Env("PIPELINE") == "1";
                long pacing = 0, waits = 0, tx = 0;
                long Ms() => (long)(Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency));
                void Send(string value, int through = 0)
                {
                    var data = Encoding.UTF8.GetBytes(value);
                    long begin = Ms();
                    Thread.Sleep(Math.Max(0, Number("LATENCY") + jitter.Next(-Number("JITTER"), Number("JITTER")+1)));
                    if (guarded && host)
                    {
                        writer.Write(through == 0 ? clock.Tick + width : through);
                        bytes += sizeof(int);
                        if (through == width || through == 0 && clock.Tick == 0) Thread.Sleep(Number("DELAY"));
                    }
                    tx += Ms() - begin;
                    writer.Write(data.Length);
                    writer.Write(data);
                    sent++;
                    bytes += 4 + data.Length;
                }
                string Receive()
                {
                    int size = reader.ReadInt32();
                    if (size < 1 || size > 4096) throw new InvalidDataException("Frame length");
                    var data = reader.ReadBytes(size);
                    if (data.Length != size) throw new EndOfStreamException();
                    return Encoding.UTF8.GetString(data);
                }
                var before = Time();
                var hp = unit.HPLeft;
                int hits = 0, heals = 0;
                Buff buff = null;
                using var process = Process.GetCurrentProcess();
                var cpu = process.TotalProcessorTime;
                var watch = Stopwatch.StartNew();
                log.WriteLine($"origin {Stopwatch.GetTimestamp()} {Stopwatch.Frequency}");
                long frameId = -1;
                int serviced = 0;
                long due = 0;
                bool accelerated = false;
                CompletionBarrier barrier = null;
                string key = null;
                int first = 0;
                void Mark(int id, CompletionBarrier.Phase phase)
                {
                    if (guarded && !barrier.Mark(key, id, phase)) throw new InvalidDataException(barrier.Diagnostic);
                }
                string Advance(int tick, string[] actions)
                {
                    if (membership() != epoch) throw new InvalidOperationException("Roster or area changed");
                    if (!host && tick == 7) Thread.Sleep(stall);
                    int id = tick - first;
                    Mark(id, CompletionBarrier.Phase.Running);
                    if (guarded) Assert.True(barrier.Child(key, id, "timers", false));
                    if (actions.Contains("pause"))
                    {
                        var paused = Time();
                        var remaining = buff.TimeLeft;
                        Thread.Sleep(pause);
                        due += pause;
                        Assert.Equal(paused, Time());
                        Assert.Equal(remaining, buff.TimeLeft);
                        log.WriteLine($"paused {tick} {pause} {remaining.Ticks}");
                    }
                    due += accelerated ? step / 2 : step;
                    long paceStart = Ms();
                    if (pipeline)
                    {
                        // Preserve every due step, but service at most three per
                        // poll. Anchor polls to elapsed time instead of adding
                        // a whole frame after every packet or callback.
                        while (true)
                        {
                            long elapsed = watch.ElapsedMilliseconds;
                            long poll = elapsed / frame;
                            if (frameId != poll) { serviced = 0; frameId = poll; }
                            if (poll * frame >= due && serviced < 3) { serviced++; break; }
                            long next = Math.Max(poll+1, (due+frame-1)/frame)*frame;
                            Thread.Sleep((int)Math.Max(1, next-elapsed));
                        }
                    }
                    else while (watch.ElapsedMilliseconds < due) Thread.Sleep(frame);
                    pacing += Ms() - paceStart;
                    world.AdvanceGameTime(delta);
                    Assert.Equal(delta.Ticks * tick, (Time() - before).Ticks);
                    foreach (string action in actions)
                    {
                        if (action == "pause") continue;
                        if (action == "arm") Assert.False(hazard(true));
                        else if (action == "fire")
                        {
                            Assert.False(triggered);
                            Assert.True(SpinWait.SpinUntil(() => hazard(false), 2500));
                            triggered = true;
                        }
                        else if (action == "apply") buff = Apply();
                        else if (action == "hit")
                        {
                            RuleScope.Run("tick hit", () => {
                                var damage = new DirectDamage(new DiceFormula(1, DiceType.One), 0);
                                Assert.Equal(1, Rulebook.Trigger(new RuleDealDamage(source, unit, damage)).Result);
                            });
                            hits++;
                        }
                        else if (action == "heal")
                        {
                            RuleScope.Run("tick heal", () => Rulebook.Trigger(new RuleHealDamage(unit, unit, 1)));
                            heals++;
                        }
                        else if (action == "fast") accelerated = true;
                        else if (action == "normal") accelerated = false;
                        else throw new InvalidDataException(action);
                    }
                    Mark(id, CompletionBarrier.Phase.Executed);
                    if (guarded) Assert.False(barrier.Mark(key, id, CompletionBarrier.Phase.Resolved));
                    if (buff != null && Has(buff) && (host || Env("TICK_FAULT") != "expiry" || tick != 6))
                        unit.Buffs.TickBuff(buff, Time());
                    bool active = buff != null && Has(buff);
                    var area = advanceAreas(tick);
                    if (guarded) Assert.True(barrier.Child(key, id, "timers", true));
                    Mark(id, CompletionBarrier.Phase.Resolved);
                    var state = $"unit={unit.UniqueId},{unit.HPLeft},{unit.TemporaryHP} buff={(active ? buff.TimeLeft.Ticks : -1)} events={hits},{heals} clock={(Time()-before).Ticks} areas={area} speed={(accelerated ? 2 : 1)}";
                    if (pause > 0) state += " hazard=" + (triggered ? 1 : 0);
                    log.WriteLine($"tick {tick} {watch.ElapsedMilliseconds} {string.Join(",", actions)} {state}");
                    return MechanicalWindow.Digest(string.Join("", state.Split(' ').Select(MechanicalWindow.Digest)));
                }

                var orders = new (int tick,int sequence,string action)[] { (2,1,"hit"), (2,0,"apply"), (10,0,"heal") };
                if (pause > 0)
                    orders = orders.Concat(new[] { (3,0,"arm"), (4,0,"pause"), (6,0,"fire") }).ToArray();
                if (Env("ACCELERATE") == "1" && !guarded)
                    orders = orders.Concat(new[] { (9, 0, "fast"), (17, 0, "normal") }).ToArray();
                int windows = 0;
                while (clock.Tick < 24)
                {
                    if (membership() != epoch) throw new InvalidOperationException("Stale grant");
                    var start = watch.ElapsedMilliseconds;
                    first = clock.Tick;
                    var grantStart = Ms();
                    System.Threading.Tasks.Task delivery = null;
                    if (guarded)
                    {
                        int through = host ? first + width : reader.ReadInt32();
                        Assert.Equal(first + width, through);
                        key = epoch + "/" + through;
                        barrier = new CompletionBarrier(key, through-first, host ? new[] { "client" } : Array.Empty<string>(),
                            () => watch.ElapsedMilliseconds, 5000);
                        Assert.False(barrier.Commit(key, "empty"));
                        log.WriteLine($"sealed {through} {watch.ElapsedMilliseconds} {barrier.Diagnostic}");
                    }
                    string packet;
                    if (host)
                    {
                        packet = clock.Seal(orders.Where(x => x.tick > clock.Tick && x.tick <= clock.Tick + width));
                        if (pipeline)
                        {
                            int through = first + width;
                            delivery = System.Threading.Tasks.Task.Run(() => Send(packet, through));
                        }
                        else Send(packet);
                    }
                    else { packet = Receive(); waits += Ms() - grantStart; }
                    if (guarded)
                    {
                        if (!host && first == 16 && mode == "disconnect")
                        {
                            socket.Client.Shutdown(SocketShutdown.Both);
                            Assert.False(barrier.Release(key));
                            log.WriteLine("abort disconnect 16");
                            return;
                        }
                        for (int id = 1; id <= width; id++)
                        {
                            if (!host && first == 16 && mode == "missing" && id == 2) continue;
                            Mark(id, CompletionBarrier.Phase.Received);
                            Assert.False(barrier.Mark(key, id, CompletionBarrier.Phase.Received));
                            Assert.False(barrier.Mark(key + "/old", id, CompletionBarrier.Phase.Queued));
                            Mark(id, CompletionBarrier.Phase.Queued);
                        }
                        log.WriteLine($"queued {first+width} {watch.ElapsedMilliseconds}");
                        if (!host && first == 16 && mode != "on")
                        {
                            Assert.False(barrier.Commit(key, "early"));
                            Assert.False(barrier.Release(key));
                            Send(mode == "missing" ? "missing" : "early");
                            log.WriteLine($"abort {mode} 16");
                            return;
                        }
                    }
                    string hash = clock.Execute(packet, Advance);
                    if (guarded && (membership() != epoch || !barrier.Commit(key, hash)))
                        throw new InvalidDataException(barrier.Diagnostic);
                    windows++;
                    if (host)
                    {
                        string receipt;
                        var ackStart = Ms();
                        delivery?.GetAwaiter().GetResult();
                        try { receipt = Receive(); waits += Ms() - ackStart; }
                        catch (IOException) when (mode == "disconnect")
                        {
                            barrier.Stop("lost client");
                            Assert.False(barrier.Release(key));
                            log.WriteLine("abort disconnect " + clock.Tick);
                            return;
                        }
                        if (guarded)
                        {
                            if (clock.Tick == 8 && Env("ACCELERATE") == "1")
                            {
                                Assert.EndsWith("/fast", receipt);
                                string requested = receipt.Substring(receipt.Length-4);
                                receipt = receipt.Substring(0, receipt.Length-5);
                                // Both request 2x. Coalesce at the host before sealing the next window.
                                var requests = new HashSet<string> { "fast", requested };
                                orders = orders.Concat(new[] { (9,0,requests.Single()), (17,0,"normal") }).ToArray();
                                if (Env("REPEAT_SPEED") == "1")
                                    orders = orders.Concat(new[] { (20,0,"fast"), (23,0,"normal") }).ToArray();
                                log.WriteLine("speed 2 requests 1 decision");
                            }
                            if (!barrier.Ack(key, "client", receipt))
                            {
                                Assert.True(mode == "missing" || mode == "premature", barrier.Diagnostic);
                                Assert.False(barrier.Release(key));
                                log.WriteLine($"abort {mode} {clock.Tick}");
                                return;
                            }
                        }
                        if (receipt != hash)
                        {
                            Send("stop");
                            Assert.Equal("expiry", Env("TICK_FAULT"));
                            log.WriteLine("stopped " + clock.Tick);
                            return;
                        }
                    }
                    else Send(guarded && clock.Tick == 8 && Env("ACCELERATE") == "1" ? hash + "/fast" : hash);
                    if (guarded && !barrier.Release(key)) throw new InvalidDataException(barrier.Diagnostic);
                    log.WriteLine($"window {clock.Tick} {watch.ElapsedMilliseconds-start} {hash}");
                    if (!host && Env("TICK_FAULT") == "expiry" && clock.Tick >= 6)
                    {
                        Assert.Equal("stop", Receive());
                        log.WriteLine("stopped " + clock.Tick);
                        return;
                    }
                }
                Assert.Equal(1, hits);
                Assert.Equal(1, heals);
                Assert.Equal(hp, unit.HPLeft);
                Assert.False(Has(buff));
                var elapsed = watch.ElapsedMilliseconds;
                var cpuMs = (long)(process.TotalProcessorTime - cpu).TotalMilliseconds;
                log.WriteLine($"cost cpuMs={cpuMs} waitMs={waits} pacingMs={pacing} txMs={tx}");
                log.WriteLine($"summary {clock.Tick} {elapsed} {windows} {sent} {bytes}");
            }
        }
    }
}
