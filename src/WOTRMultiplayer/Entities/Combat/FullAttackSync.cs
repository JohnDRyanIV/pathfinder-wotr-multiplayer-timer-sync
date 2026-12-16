using System;
using System.Collections.Concurrent;
using WOTRMultiplayer.Networking.Messages.Game;

namespace WOTRMultiplayer.Entities.Combat
{
    // One instance per negotiated turn. The network consumer only queues data.
    internal sealed class FullAttackSync(string stamp, int seed, string unit, Action<NotifyFullAttackDecision> publish = null)
    {
        private readonly ConcurrentDictionary<(int command, int index), NotifyFullAttackDecision> _received = new();
        private int _command;
        internal bool Disabled { get; private set; }
        internal bool Host => publish != null;

        internal bool Receive(NotifyFullAttackDecision m) =>
            !Host && m.Stamp == stamp && m.Seed == seed && m.UnitId == unit &&
            m.Command > 0 && m.Index > 0 && m.Index < m.Count &&
            !string.IsNullOrEmpty(m.PreviousTarget) && !string.IsNullOrEmpty(m.InitialTarget) && (m.Stop || !string.IsNullOrEmpty(m.TargetId)) &&
            _received.TryAdd((m.Command, m.Index), m);

        // Count only commands that actually reached a first attack rule, never AI plans or repeated scans.
        internal Sequence Begin(string initial, int count) => new(this, ++_command, initial, count);

        internal sealed class Sequence(FullAttackSync owner, int ordinal, string initial, int count)
        {
            internal FullAttackSync Owner => owner;
            internal int Ordinal => ordinal;
            private int _sent;
            private string _previous;

            internal void Send(int index, string target, bool previousDead = false)
            {
                if (index <= _sent || index >= count)
                    return;
                _sent = index;
                owner.Publish(ordinal, initial, count, index, target, _previous ?? initial, previousDead);
                _previous = target;
            }

            internal enum Outcome { Wait, Ready, Stop, Timeout, Conflict }

            internal Outcome Poll(int index, string previous, bool previousDead, TimeSpan waited, out NotifyFullAttackDecision decision)
            {
                decision = null;
                if (owner.Disabled)
                    return Outcome.Conflict;

                if (owner._received.TryGetValue((ordinal, index), out decision))
                {
                    if (decision.InitialTarget != initial || decision.Count != count || decision.PreviousTarget != previous)
                    {
                        owner.Disabled = true;
                        return Outcome.Conflict;
                    }
                    if (decision.Stop)
                        return Outcome.Stop;
                    if (!decision.PreviousDead || previousDead)
                        return Outcome.Ready;
                }

                if (waited < TimeSpan.FromSeconds(5))
                    return Outcome.Wait;
                owner.Disabled = true;
                return Outcome.Timeout;
            }
        }

        private void Publish(int ordinal, string initial, int count, int index, string target, string previous, bool previousDead) =>
            publish(new NotifyFullAttackDecision
            {
                Stamp = stamp, Seed = seed, UnitId = unit, Command = ordinal, InitialTarget = initial,
                Count = count, Index = index, TargetId = target, Stop = target == null, PreviousDead = previousDead,
                PreviousTarget = previous
            });
    }
}
