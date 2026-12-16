using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TickExperiment;
using WOTRMultiplayer.Entities.Combat;
using WOTRMultiplayer.Networking.Messages.Game;
using Result = TickExperiment.CommandFence.Result;

namespace WOTRMultiplayer.UnitTests
{
    public class TickExperimentTests
    {
        [Test]
        public void SealedOrdersRunOnceAndInSequence()
        {
            var clock = new MechanicalWindow("area/turn", 50, 4);
            var packet = clock.Seal([(3, 0, "move"), (2, 1, "hit"), (2, 0, "apply")]);
            var seen = new List<string>();
            string Step(int tick, string[] orders)
            {
                seen.Add(tick + string.Join(",", orders));
                return "";
            }
            clock.Execute(packet, Step);
            Assert.That(seen, Is.EqualTo(new[] { "1", "2apply,hit", "3move", "4" }));
            Assert.Throws<InvalidDataException>(() => clock.Execute(packet, Step));
            Assert.That(seen.Count, Is.EqualTo(4));
        }

        [TestCase("epoch")]
        [TestCase("missing")]
        [TestCase("duplicate")]
        [TestCase("future")]
        [TestCase("damaged")]
        public void RejectBeforeExecutingAnything(string fault)
        {
            var clock = new MechanicalWindow("new", 50, 4);
            var packet = fault switch
            {
                "epoch" => new MechanicalWindow("old", 50, 4).Seal([]),
                "missing" => clock.Seal([(2, 1, "move")]),
                "duplicate" => clock.Seal([(1, 0, "hit"), (1, 0, "hit")]),
                "future" => clock.Seal([(5, 0, "move")]),
                _ => clock.Seal([(1, 0, "hit")]).Replace("hit", "heal")
            };
            Assert.Throws<InvalidDataException>(() => clock.Execute(packet, (_, _) => throw new Exception()));
            Assert.That(clock.Tick, Is.Zero);
            Assert.That(clock.Stopped, Is.True);
        }

        [Test]
        public void PartialExecutionCannotReplay()
        {
            var clock = new MechanicalWindow("area", 50, 4);
            var packet = clock.Seal([]);
            Assert.Throws<TimeoutException>(() => clock.Execute(packet, (t, _) => t == 3 ? throw new TimeoutException() : ""));
            Assert.That(clock.Tick, Is.EqualTo(2));
            Assert.Throws<InvalidOperationException>(() => clock.Execute(packet, (_, _) => ""));
        }

        [Test]
        public void RegillDecisionsAloneCannotReleaseMovement()
        {
            // H9625..9715. Index four retargets after death. C8588 approved index seven.
            var plan = Enumerable.Repeat("2CC0E8", 4).Concat(Enumerable.Repeat("2CE969", 5)).ToArray();
            var peer = new FullAttackSync("area", 12, "388F1");
            var host = new FullAttackSync("area", 12, "388F1",
                m => Assert.That(peer.Receive(ProtoBuf.Serializer.DeepClone(m)), Is.True));
            var send = host.Begin(plan[0], 9);
            var receive = peer.Begin(plan[0], 9);
            for (int i = 1; i < plan.Length; i++) send.Send(i, plan[i], i == 4);
            var fence = new CommandFence("area/12/388F1/1", 30);
            const string id = "area/12/388F1/1";
            fence.Rule(id, 0, plan[0]);
            for (int i = 1; i < plan.Length; i++)
            {
                if (i == 4)
                    Assert.That(receive.Poll(i, plan[i-1], false, TimeSpan.Zero, out _),
                        Is.EqualTo(FullAttackSync.Sequence.Outcome.Wait));
                Assert.That(receive.Poll(i, plan[i-1], i == 4, TimeSpan.Zero, out var decision),
                    Is.EqualTo(FullAttackSync.Sequence.Outcome.Ready));
                if (i >= 7)
                    Assert.That(fence.Poll(id, plan, i, false, 0), Is.EqualTo(Result.Hold));
                fence.Rule(id, i, decision.TargetId);
            }
            Assert.That(fence.Poll(id, plan, 9, false, 0), Is.EqualTo(Result.Hold));
            Assert.That(fence.Poll(id, plan, 10, true, 1), Is.EqualTo(Result.Hold));
            Assert.That(fence.Poll(id, plan, 11, true, 0), Is.EqualTo(Result.Release));
            Assert.That(fence.Poll(id, plan, 12, true, 0), Is.EqualTo(Result.Reject));
        }

        [Test]
        public void AuthorizedShortPrefixAndEarlyTerminationDiffer()
        {
            var gate = new CommandFence("turn", 5);
            gate.Rule("turn", 0, "a");
            Assert.That(gate.Poll("old", ["a"], 1, true, 0), Is.EqualTo(Result.Reject));
            Assert.That(gate.Poll("turn", ["a"], 1, false, 1, true), Is.EqualTo(Result.Hold));
            Assert.That(gate.Poll("turn", ["a"], 2, false, 0, true), Is.EqualTo(Result.Release));
            foreach (var fault in new[] { "timeout", "wrong", "short" })
            {
                gate = new CommandFence("turn", 5);
                gate.Rule("turn", 0, fault == "wrong" ? "b" : "a");
                Assert.That(gate.Poll("turn", ["a", "b"], fault == "timeout" ? 6 : 1, fault == "short", 0),
                    Is.EqualTo(Result.Stop));
            }
        }
    }
}
