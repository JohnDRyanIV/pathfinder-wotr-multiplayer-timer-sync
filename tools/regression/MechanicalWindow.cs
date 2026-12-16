using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace TickExperiment
{
    // Compiled by the workers and unit tests only. One sealed grant may be in flight.
    internal sealed class MechanicalWindow
    {
        private readonly string epoch;
        private readonly int width;
        private readonly int step;
        private bool stopped;
        internal int Tick { get; private set; }
        internal bool Stopped => stopped;

        internal MechanicalWindow(string epoch, int step, int width)
        {
            if (string.IsNullOrEmpty(epoch) || epoch.Contains("|") || step < 1 || step > 100 || width < 1 || width > 32)
                throw new ArgumentException("Invalid clock");
            this.epoch = epoch;
            this.step = step;
            this.width = width;
        }

        internal static string Digest(string value)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
        }

        internal string Seal(IEnumerable<(int tick, int sequence, string action)> orders)
        {
            var payload = string.Join(",", orders.OrderBy(x => x.tick).ThenBy(x => x.sequence)
                .Select(x => FormattableString.Invariant($"{x.tick}:{x.sequence}:{x.action}")));
            var body = FormattableString.Invariant($"{epoch}|{Tick+1}|{step}|{width}|{payload}");
            return body + "|" + Digest(body);
        }

        internal string Execute(string packet, Func<int, string[], string> advance)
        {
            if (stopped) throw new InvalidOperationException("Stopped clock");
            stopped = true; // Never replay partially committed native actions.
            var p = packet.Split('|');
            if (p.Length != 6 || p[0] != epoch || int.Parse(p[1]) != Tick + 1 || int.Parse(p[2]) != step ||
                int.Parse(p[3]) != width || Digest(packet.Substring(0, packet.LastIndexOf('|'))) != p[5])
                throw new InvalidDataException("Unexpected window at " + (Tick + 1));

            var slots = Enumerable.Range(0, width).Select(_ => new List<string>()).ToArray();
            int last = Tick;
            if (p[4].Length != 0)
            foreach (var order in p[4].Split(','))
            {
                var bits = order.Split(':');
                int t = int.Parse(bits[0]);
                if (bits.Length != 3 || t < last || t <= Tick || t > Tick + width ||
                    int.Parse(bits[1]) != slots[t - Tick - 1].Count || bits[2].Length == 0)
                    throw new InvalidDataException("Noncontiguous order " + order);
                slots[t - Tick - 1].Add(bits[2]);
                last = t;
            }

            var hashes = new List<string>();
            foreach (var slot in slots)
            {
                hashes.Add(advance(Tick + 1, slot.ToArray()));
                Tick++;
            }
            stopped = false;
            return Digest(packet + "|" + string.Join("|", hashes));
        }
    }
}
