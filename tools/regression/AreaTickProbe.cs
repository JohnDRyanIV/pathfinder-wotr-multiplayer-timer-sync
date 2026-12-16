using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using HarmonyLib;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using WotR.Testing.Offline;
using Xunit;

namespace WotR.Testing.BattleTests
{
    // Count native dispatch on detached instances. Never run blueprint actions
    // on an unregistered area without a real MechanicsContext and membership.
    internal static class AreaTickProbe
    {
        static AreaEffectEntityData a, b;
        static readonly List<string> Events = new List<string>();
        static int tick;

        static bool Observe(AreaEffectEntityData __1)
        {
            if (!ReferenceEquals(__1, a) && !ReferenceEquals(__1, b)) return true;
            Events.Add((ReferenceEquals(__1, a) ? "A" : "B") + tick);
            return false;
        }

        internal static void Run(TextWriter log, int step, bool host, Action<Func<int, string>> experiment)
        {
            var bp = OfflineGame.Blueprint<BlueprintAbilityAreaEffect>("b21bc337e2beaa74b8823570cd45d6dd");
            Assert.NotNull(bp);
            var type = typeof(AreaEffectEntityData);
            var remaining = AccessTools.Field(type, "m_TimeToNextRound");
            var change = AccessTools.Method(type, "HandleTimeChanged");
            AreaEffectEntityData Area()
            {
                var item = (AreaEffectEntityData)FormatterServices.GetUninitializedObject(type);
                AccessTools.Field(type, "m_Blueprint").SetValue(item, bp);
                return item;
            }
            a = Area();
            b = Area();
            var patch = new Harmony("dev.paired.round-count");
            try
            {
                patch.Patch(AccessTools.Method(typeof(BlueprintAbilityAreaEffect), "HandleRound"),
                    prefix: new HarmonyMethod(typeof(AreaTickProbe), nameof(Observe)));
                string RunFrames(int count, float seconds)
                {
                    Events.Clear();
                    remaining.SetValue(a, 1f);
                    remaining.SetValue(b, 2f);
                    for (tick = 1; tick <= count; ++tick)
                    {
                        change.Invoke(a, new object[] { seconds });
                        change.Invoke(b, new object[] { seconds });
                    }
                    return string.Join(",", Events);
                }

                var raw = RunFrames(host ? 13 : 1, host ? 1f : 13f);
                log.WriteLine("raw " + raw);
                Assert.Equal(host ? "A1,B2,A7,B8,A13" : "A1,B1", raw);
                // Exactly the same 13 seconds as both controls. Floating point
                // round countdowns may make the last boundary one tick late.
                var fixedSteps = RunFrames(13000 / step, step / 1000f);
                log.WriteLine("fixed " + fixedSteps);
                Assert.Contains(string.Concat(Events.Select(s => s[0])), new[] { "ABAB", "ABABA" });
                log.WriteLine("extended " + RunFrames(15000 / step, step / 1000f));
                Assert.Equal("ABABAB", string.Concat(Events.Select(s => s[0])));

                // Detached round-only alternative. Let the scheduler own the
                // countdown and deliver each elapsed period exactly once.
                foreach (int quantum in new[] { 25, 50, 100 })
                {
                    Events.Clear();
                    remaining.SetValue(a, 1f);
                    remaining.SetValue(b, 2f);
                    int nextA = 1000, nextB = 2000, previousA = 0, previousB = 0;
                    void Service(AreaEffectEntityData item, ref int next, ref int previous)
                    {
                        if (tick < next) return;
                        change.Invoke(item, new object[] { (next - previous) / 1000f });
                        previous = next;
                        next += 6000;
                    }
                    for (tick = quantum; tick <= 13000; tick += quantum)
                    {
                        Service(a, ref nextA, ref previousA);
                        Service(b, ref nextB, ref previousB);
                    }
                    var exact = string.Join(",", Events);
                    log.WriteLine("deadline " + quantum + " " + exact);
                    Assert.Equal("A1000,B2000,A7000,B8000,A13000", exact);
                }

                // Start two partly elapsed rounds inside the actual grants.
                Events.Clear();
                remaining.SetValue(a, 1.5f * step / 1000f);
                remaining.SetValue(b, 4.5f * step / 1000f);
                experiment(i =>
                {
                    tick = i;
                    change.Invoke(a, new object[] { step / 1000f });
                    change.Invoke(b, new object[] { step / 1000f });
                    return string.Join(",", Events);
                });
                Assert.Equal("A2,B5", string.Join(",", Events));
            }
            finally
            {
                patch.UnpatchAll(patch.Id);
                a = b = null;
            }
        }
    }
}
