using System;
using NUnit.Framework;
using WOTRMultiplayer.Entities.Combat;
using Phase = WOTRMultiplayer.Entities.Combat.CompletionBarrier.Phase;

namespace WOTRMultiplayer.UnitTests
{
    public class CompletionBarrierTests
    {
        private const string Scope = "session/area/turn/1";
        private static void Run(CompletionBarrier barrier, int id)
        {
            foreach (Phase p in new[] { Phase.Received, Phase.Queued, Phase.Running, Phase.Executed, Phase.Resolved })
                Assert.That(barrier.Mark(Scope, id, p), Is.True, barrier.Diagnostic);
        }

        [TestCase(9)]
        [TestCase(7)]
        [TestCase(0)]
        public void OnlyHostExecutedPrefixCanReleaseMovement(int executed)
        {
            var b = new CompletionBarrier(Scope, executed, new[] { "client" }, () => 0, 5000);
            Assert.That(b.Release(Scope), Is.False);
            for (int i = 1; i <= executed; i++)
            {
                Assert.That(b.Commit(Scope, "premature"), Is.False);
                Run(b, i);
            }
            string digest = executed == 9 ? "complete" : "cancel/" + executed;
            Assert.That(b.Ack(Scope, "client", digest), Is.False);
            Assert.That(b.Commit(Scope, digest), Is.True);
            Assert.That(b.Ack("old", "client", digest), Is.False);
            Assert.That(b.Ack(Scope, "other", digest), Is.False);
            Assert.That(b.Release(Scope), Is.False);
            Assert.That(b.Ack(Scope, "client", digest), Is.True);
            Assert.That(b.Release(Scope), Is.True);
            Assert.That(b.Release(Scope), Is.False);
        }

        [Test]
        public void CreationTriggersMustSettleBeforeRemoval()
        {
            var b = new CompletionBarrier(Scope, 2, Array.Empty<string>(), () => 0, 3000);
            foreach (int id in new[] {2, 1})
            {
                Assert.That(b.Mark(Scope, id, Phase.Received), Is.True);
                Assert.That(b.Mark(Scope, id, Phase.Received), Is.False);
                Assert.That(b.Mark(Scope, id, Phase.Queued), Is.True);
            }
            Assert.That(b.Mark(Scope, 2, Phase.Running), Is.False);
            Assert.That(b.Mark(Scope, 1, Phase.Running), Is.True);
            Assert.That(b.Child(Scope, 1, "spawn", false), Is.True);
            Assert.That(b.Mark(Scope, 1, Phase.Executed), Is.True);
            Assert.That(b.Child(Scope, 1, "registerLifetime", false), Is.True);
            Assert.That(b.Child(Scope, 1, "spawn", true), Is.True);
            Assert.That(b.Mark(Scope, 1, Phase.Resolved), Is.False);
            Assert.That(b.Child(Scope, 1, "registerLifetime", true), Is.True);
            Assert.That(b.Mark(Scope, 1, Phase.Resolved), Is.True);
            Assert.That(b.Mark(Scope, 2, Phase.Running), Is.True);
        }

        [TestCase("timeout")]
        [TestCase("disconnect")]
        [TestCase("mismatch")]
        [TestCase("skip")]
        public void InconsistentOrExpiredScopeCannotBeRevived(string fault)
        {
            long ms = 0;
            var b = new CompletionBarrier(Scope, 1, new[] { "a", "b" }, () => ms, 5000);
            if (fault == "skip") Assert.That(b.Mark(Scope, 1, Phase.Executed), Is.False);
            else
            {
                Run(b, 1);
                Assert.That(b.Commit(Scope, "ok"), Is.True);
                Assert.That(b.Ack(Scope, "a", "ok"), Is.True);
                if (fault == "timeout") ms = 5000;
                if (fault == "disconnect") b.Stop("lost b");
                if (fault == "mismatch") Assert.That(b.Ack(Scope, "b", "wrong"), Is.False);
            }
            Assert.That(b.Ack(Scope, "b", "ok"), Is.False);
            Assert.That(b.Release(Scope), Is.False);
            Assert.That(b.Failure, Is.Not.Null);
        }
    }
}
