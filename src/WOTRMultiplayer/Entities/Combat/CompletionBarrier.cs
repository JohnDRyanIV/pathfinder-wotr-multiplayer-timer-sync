using System;
using System.Collections.Generic;

namespace WOTRMultiplayer.Entities.Combat
{
    // Single-owner state machine. Epoch includes roster, area and transition ordinal.
    // A sealed prefix names actions actually issued, including a legitimate short attack.
    internal sealed class CompletionBarrier
    {
        internal enum Phase { Missing, Received, Queued, Running, Executed, Resolved }
        private readonly string scope;
        private readonly Func<long> now;
        private readonly long deadline;
        private readonly Phase[] slots;
        private readonly HashSet<string> peers;
        private readonly HashSet<string> children = new HashSet<string>();
        private readonly HashSet<string> settled = new HashSet<string>();
        private string outcome;
        private bool released;
        internal int Through { get; private set; }
        internal string Failure { get; private set; }
        internal string Diagnostic => $"{scope} through={Through}/{slots.Length} next={(Through < slots.Length ? slots[Through].ToString() : "ack")} children={string.Join(",",children)} peers={string.Join(",",peers)} {Failure}";

        internal CompletionBarrier(string scope, int count, IEnumerable<string> peers, Func<long> now, long timeoutMs)
        {
            if (string.IsNullOrEmpty(scope) || count < 0 || count > 4096 || timeoutMs < 1)
                throw new ArgumentException("Invalid seal");
            this.scope = scope;
            this.now = now;
            deadline = checked(now() + timeoutMs);
            slots = new Phase[count];
            this.peers = new HashSet<string>(peers);
        }

        internal bool Stop(string reason)
        {
            if (!released && Failure == null) Failure = reason ?? "stopped";
            return false;
        }

        private bool Alive(string key) => key == scope && !released && Failure == null &&
            (now() < deadline || Stop("timeout"));

        internal bool Mark(string key, int id, Phase phase)
        {
            if (!Alive(key)) return false;
            if (id < 1 || id > slots.Length) return Stop("outside seal " + id);
            var previous = slots[id - 1];
            if (phase <= previous) return false; // Never dispatch twice.
            if ((int)phase != (int)previous + 1 || phase > Phase.Resolved) return Stop("skipped phase " + id);
            if (phase >= Phase.Running && id != Through + 1) return false;
            if (phase == Phase.Resolved && children.Count != 0) return false;
            slots[id - 1] = phase;
            if (phase == Phase.Resolved) Through++;
            return true;
        }

        // Register dependent callbacks before returning from the parent. Long-lived
        // effects resolve on successful registration with their world owner.
        internal bool Child(string key, int id, string name, bool done)
        {
            if (!Alive(key) || id != Through + 1 || id > slots.Length || string.IsNullOrEmpty(name)) return false;
            string token = id + "/" + name;
            if (done) return children.Remove(token) && settled.Add(token);
            return (slots[id - 1] == Phase.Running || children.Count > 0) &&
                !settled.Contains(token) && children.Add(token);
        }

        internal bool Commit(string key, string digest)
        {
            if (!Alive(key) || Through != slots.Length || outcome != null || string.IsNullOrEmpty(digest)) return false;
            outcome = digest;
            return true;
        }

        internal bool Ack(string key, string peer, string digest)
        {
            if (!Alive(key) || outcome == null || !peers.Contains(peer)) return false;
            return digest == outcome ? peers.Remove(peer) : Stop("outcome mismatch " + peer);
        }

        internal bool Release(string key)
        {
            if (!Alive(key) || outcome == null || peers.Count != 0) return false;
            released = true;
            return true;
        }
    }
}
