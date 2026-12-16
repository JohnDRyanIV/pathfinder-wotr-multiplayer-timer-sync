using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Components.AreaEffects;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using WOTRMultiplayer.HarmonyPatches.Combat;
using WOTRMultiplayer.Networking.Messages.Contracts;
using WOTRMultiplayer.Services.GameInteraction;

namespace WOTRMultiplayer.UnitTests
{
    [NonParallelizable]
    public class AreaRoundExecutionTests
    {
        [Test]
        public void NativeRoundUsesScopedEnumerationAlongsideRollAndReplayHooks()
        {
            var harmony = new Harmony("test.wotr.area-round-execution");
            try
            {
                var round = AccessTools.Method(typeof(AbilityAreaEffectRunAction), "OnRound");
                var handle = AccessTools.Method(typeof(AbilityAreaEffectLogic), nameof(AbilityAreaEffectLogic.HandleRound));
                var getter = AccessTools.PropertyGetter(typeof(AreaEffectEntityData), nameof(AreaEffectEntityData.InGameUnitsInside));
                var replacement = AccessTools.Method(typeof(AreaRoundExecution), nameof(AreaRoundExecution.Targets));
                Assert.That(PatchProcessor.GetOriginalInstructions(round).Count(i => i.Calls(getter)), Is.EqualTo(1));

                harmony.CreateClassProcessor(typeof(AreaEffectEntityPatches)).Patch();
                harmony.CreateClassProcessor(typeof(EffectRollPatches)).Patch();
                harmony.CreateClassProcessor(typeof(AreaActionRollPatches)).Patch();
                harmony.CreateClassProcessor(typeof(AreaRoundTargetPatch)).Patch();

                var hooks = Harmony.GetPatchInfo(handle);
                Assert.That(hooks.Prefixes.Count(p => p.owner == harmony.Id), Is.EqualTo(2));
                Assert.That(hooks.Finalizers.Count(p => p.owner == harmony.Id), Is.EqualTo(2));
                var patched = PatchProcessor.GetCurrentInstructions(round);
                Assert.That(patched.Count(i => i.Calls(replacement)), Is.EqualTo(1));
                Assert.That(patched.Any(i => i.Calls(getter)), Is.False);
            }
            finally { harmony.UnpatchAll(harmony.Id); }
        }

        [Test]
        public void SiroccoSaveProxyUsesHostOrderAndExcludesClientOnlyTarget()
        {
            // Blackwater 02:57:49, seed 748859424. Saves are a proxy for a
            // candidate target set. The old logs did not record native membership.
            var host = new MechanicalEvent { Targets = ["202504", "202704", "UN_2134083577_1", "UN_-1513681920_2"] };
            var client = new[] { "2025C4", "UN_-1513681920_2", "UN_2134083577_1", "202704", "202504" };
            var resolved = AreaRoundExecution.Resolve(host, id => client.FirstOrDefault(x => x == id),
                unit => unit != null, NullLogger.Instance);
            Assert.That(resolved, Is.EqualTo(host.Targets));
        }

        [Test]
        public void RemovedSummonAndUnavailableEntityAreSkippedWhenTheirSlotsArrive()
        {
            var action = new MechanicalEvent { Targets = ["first", "summon", "inactive", "last"] };
            var available = new HashSet<string>(action.Targets);
            var lookups = new List<string>();
            string Lookup(string id)
            {
                lookups.Add(id);
                return available.Contains(id) ? id : null;
            }

            using var targets = AreaRoundExecution.Resolve(action, Lookup,
                unit => unit != null && unit != "inactive", NullLogger.Instance).GetEnumerator();
            Assert.That(targets.MoveNext(), Is.True);
            Assert.That(targets.Current, Is.EqualTo("first"));
            Assert.That(lookups, Is.EqualTo(new[] { "first" }));
            available.Remove("summon");
            Assert.That(targets.MoveNext(), Is.True);
            Assert.That(targets.Current, Is.EqualTo("last"));
            Assert.That(targets.MoveNext(), Is.False);
            Assert.That(lookups, Is.EqualTo(action.Targets));
        }
    }
}
