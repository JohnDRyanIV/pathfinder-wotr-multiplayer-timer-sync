using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NUnit.Framework;
using ProtoBuf;
using WOTRMultiplayer.Entities.Combat;
using WOTRMultiplayer.HarmonyPatches.Combat;
using WOTRMultiplayer.Networking.Messages.Game;
using Outcome = WOTRMultiplayer.Entities.Combat.FullAttackSync.Sequence.Outcome;

namespace WOTRMultiplayer.UnitTests
{
    [NonParallelizable]
    public class FullAttackSyncTests
    {
        [Test]
        public void BalorPrefersBarglottoOverLocallyCloserSpiderForBothRemainingHits()
        {
            const string spider = "UN_-881944178_1", party = "2CC0E8", original = "388F1";
            var peer = new FullAttackSync("area", -97524826, "373C9E");
            var actor = new FullAttackSync("area", -97524826, "373C9E", m => Assert.That(peer.Receive(Serializer.DeepClone(m))));
            var host = actor.Begin(original, 7);
            var client = peer.Begin(original, 7);
            for (int i = 1; i < 5; ++i)
                host.Send(i, original);
            host.Send(5, party, true);
            host.Send(6, party);
            foreach (var index in new[] { 5, 5, 6 })
            {
                Assert.That(client.Poll(index, index == 5 ? original : party, index == 5, TimeSpan.Zero,
                    out var decision), Is.EqualTo(Outcome.Ready));
                var local = new List<string> { spider, party };
                int Distance(string id) => id == spider ? 1 : 2;
                UnitCommandsPatches.SortWithStableTies(local, (a,b) => Distance(a).CompareTo(Distance(b)), x => x);
                Assert.That(local[0], Is.EqualTo(spider));
                UnitCommandsPatches.SortWithStableTies(local, (a,b) => Distance(a).CompareTo(Distance(b)), x => x, decision.TargetId);
                Assert.That(local[0], Is.EqualTo(party));
            }
        }

        [Test]
        public void ArchersSecondShotWaitsForBothHostAndFirstImpact()
        {
            const string first = "373BCC";
            var fast = new FullAttackSync("area", 1007908091, "F8C33");
            var slow = new FullAttackSync("area", 1007908091, "F8C33");
            var client = fast.Begin(first, 6);
            var host = new FullAttackSync("area", 1007908091, "F8C33", m =>
            {
                Assert.That(fast.Receive(Serializer.DeepClone(m)));
                Assert.That(slow.Receive(Serializer.DeepClone(m)));
                Assert.That(fast.Receive(Serializer.DeepClone(m)), Is.False);
            }).Begin(first, 6);
            Assert.That(client.Poll(1, first, false, TimeSpan.Zero, out _), Is.EqualTo(Outcome.Wait));
            host.Send(1, "373C9E", true);
            host.Send(1, first);
            Assert.That(client.Poll(1, first, false, TimeSpan.FromMilliseconds(218), out _), Is.EqualTo(Outcome.Wait));
            foreach (var seq in new[] { client, slow.Begin(first, 6) })
            {
                Assert.That(seq.Poll(1, first, true, TimeSpan.FromMilliseconds(727), out var m), Is.EqualTo(Outcome.Ready));
                Assert.That(m.TargetId, Is.EqualTo("373C9E"));
            }
        }

        [Test]
        public void InterruptedCommandAndStaleDecisionCannotAdvanceAnotherAttack()
        {
            var peer = new FullAttackSync("a", 1, "u");
            var host = new FullAttackSync("a", 1, "u", m =>
            {
                Assert.That(new FullAttackSync("b", 1, "u").Receive(m), Is.False);
                Assert.That(new FullAttackSync("a", 2, "u").Receive(m), Is.False);
                Assert.That(new FullAttackSync("a", 1, "v").Receive(m), Is.False);
                Assert.That(peer.Receive(Serializer.DeepClone(m)));
            });
            host.Begin("a", 3).Send(1, null);
            Assert.That(peer.Begin("a", 3).Poll(1, "a", false, TimeSpan.Zero, out _), Is.EqualTo(Outcome.Stop));
            var second = peer.Begin("a", 3);
            Assert.That(second.Poll(1, "a", false, TimeSpan.Zero, out _), Is.EqualTo(Outcome.Wait));
            Assert.That(second.Poll(1, "a", false, TimeSpan.FromSeconds(5), out _), Is.EqualTo(Outcome.Timeout));
            host.Begin("a", 3).Send(1, "late");
            Assert.That(second.Poll(1, "a", false, TimeSpan.Zero, out _), Is.EqualTo(Outcome.Conflict));
            Assert.That(peer.Disabled);
        }

        [TestCase("other", 4, "a")]
        [TestCase("a", 3, "a")]
        [TestCase("a", 4, "other")]
        public void MismatchedChainDisablesFurtherDecisions(string initial, int count, string previous)
        {
            var peer = new FullAttackSync("a", 1, "u");
            var host = new FullAttackSync("a", 1, "u", m => peer.Receive(m));
            host.Begin("a", 4).Send(1, "new");
            Assert.That(peer.Begin(initial, count).Poll(1, previous, false, TimeSpan.Zero, out _), Is.EqualTo(Outcome.Conflict));
            Assert.That(peer.Disabled);
        }

        [Test]
        public void InstallsWithNativeScanAndTrace()
        {
            var harmony = new Harmony("test.wotr.full.attack");
            var old = Environment.GetEnvironmentVariable("WOTR_TRACE_ATTACKS");
            try
            {
                Environment.SetEnvironmentVariable("WOTR_TRACE_ATTACKS", "1");
                harmony.CreateClassProcessor(typeof(AttackTrace)).Patch();
                harmony.CreateClassProcessor(typeof(FullAttackPatches)).Patch();
                harmony.Patch(AccessTools.Method(typeof(Kingmaker.UnitLogic.Commands.UnitAttack), "UpdateTarget"),
                    transpiler: new HarmonyMethod(typeof(UnitCommandsPatches), nameof(UnitCommandsPatches.UnitAttack_UpdateTarget_Transpiler)));
                Assert.That(harmony.GetPatchedMethods().Select(m => m.Name),
                    Is.EquivalentTo(new[] { "Tick", "OnEnded", "TriggerAttackRule", "UpdateTarget" }));
            }
            finally
            {
                Environment.SetEnvironmentVariable("WOTR_TRACE_ATTACKS", old);
                harmony.UnpatchAll(harmony.Id);
            }
        }
    }
}
