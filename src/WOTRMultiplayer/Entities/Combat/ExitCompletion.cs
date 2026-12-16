using System;
using System.Collections.Generic;
using System.Diagnostics;
using Phase = WOTRMultiplayer.Entities.Combat.CompletionBarrier.Phase;

namespace WOTRMultiplayer.Entities.Combat
{
    // Serialized by ActionLock. A replay receipt is not a native teardown notification.
    internal sealed class ExitCompletion
    {
        private readonly Queue<Action<Func<bool>>> waiting = new();
        private readonly CompletionBarrier barrier;
        private readonly string key;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly long area;
        private readonly int save;
        private readonly NetworkGame game;
        private readonly Func<NetworkGame> current;
        private readonly int count;
        internal string Diagnostic => $"{barrier.Diagnostic} waiting={waiting.Count} elapsedMs={clock.ElapsedMilliseconds}";

        internal ExitCompletion(NetworkGame game, Func<NetworkGame> current, string key, int count)
        {
            this.game = game;
            this.current = current;
            this.key = key;
            this.count = count;
            area = game.AreaInstance;
            save = game.LoadedSaveSeed;
            barrier = new CompletionBarrier(key, count, Array.Empty<string>(), () => clock.ElapsedMilliseconds, 5000);
            for (int id = 1; id <= count; id++) barrier.Mark(key, id, Phase.Received);
        }

        internal void Queued()
        {
            for (int id = 1; id <= count; id++) barrier.Mark(key, id, Phase.Queued);
        }

        internal bool Begin(int id) => barrier.Mark(key, id, Phase.Running);
        internal bool Executed(int id) => barrier.Mark(key, id, Phase.Executed) && barrier.Mark(key, id, Phase.Resolved);
        internal bool Replayed() => barrier.Commit(key, "enumerated");
        internal void Fail(string reason)
        {
            barrier.Stop(reason);
            waiting.Clear();
        }

        internal bool Hold(Action<Func<bool>> post)
        {
            if (barrier.Failure != null || clock.ElapsedMilliseconds >= 5000 || waiting.Count >= 32)
            {
                Fail("command limit or timeout");
                return false;
            }
            waiting.Enqueue(post);
            return true;
        }

        private bool Current() => current() == game && game.AreaInstance == area && game.LoadedSaveSeed == save &&
            game.Combat == null && ReferenceEquals(game.LastExit, this) && clock.ElapsedMilliseconds < 5000;

        internal bool Retire()
        {
            if (!Current() || !barrier.Release(key))
            {
                Fail("stale or incomplete exit");
                return false;
            }
            while (waiting.Count > 0) waiting.Dequeue()(Current);
            return true;
        }
    }
}
