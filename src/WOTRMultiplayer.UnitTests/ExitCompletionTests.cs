using System;
using System.Collections.Generic;
using NUnit.Framework;
using WOTRMultiplayer.Entities;
using WOTRMultiplayer.Entities.Combat;

namespace WOTRMultiplayer.UnitTests
{
    public class ExitCompletionTests
    {
        [TestCase("area")]
        [TestCase("save")]
        [TestCase("combat")]
        [TestCase("session")]
        [TestCase("nextExit")]
        public void CommandsAreOrderedAndRecheckIdentityAfterPosting(string change)
        {
            var game = new NetworkGame(null) { Combat = new NetworkCombat() };
            var gate = new ExitCompletion(game, () => game, "end", 2);
            var posted = new List<Func<bool>>();
            var order = new List<int>();
            Assert.That(gate.Hold(check => { posted.Add(check); order.Add(1); }), Is.True);
            gate.Queued();
            Assert.That(gate.Begin(1) && gate.Executed(1), Is.True);
            Assert.That(gate.Replayed(), Is.False);
            Assert.That(gate.Hold(check => { posted.Add(check); order.Add(2); }), Is.True);
            Assert.That(gate.Begin(2) && gate.Executed(2) && gate.Replayed(), Is.True);
            Assert.That(posted, Is.Empty);
            game.Combat = null;
            game.LastExit = gate;
            Assert.That(gate.Retire(), Is.True);
            Assert.That(order, Is.EqualTo(new[] { 1, 2 }));
            Assert.That(posted.TrueForAll(check => check()), Is.True);
            switch (change)
            {
                case "area": game.AreaInstance++; break;
                case "save": game.LoadedSaveSeed++; break;
                case "combat": game.Combat = new NetworkCombat(); break;
                case "session": game = new NetworkGame(null); break;
                case "nextExit": game.LastExit = null; break;
            }
            Assert.That(posted.TrueForAll(check => !check()), Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void IncompleteExitNeverReleasesQueuedWork(bool failed)
        {
            var game = new NetworkGame(null);
            var gate = game.LastExit = new ExitCompletion(game, () => game, "end", 1);
            gate.Queued();
            Assert.That(gate.Begin(1), Is.True);
            gate.Hold(_ => Assert.Fail("Executed during failed replay"));
            if (failed) gate.Fail("missing target");
            Assert.That(gate.Retire(), Is.False);
            Assert.That(gate.Executed(1), Is.False);
            Assert.That(gate.Hold(_ => Assert.Fail()), Is.False);
        }
    }
}
