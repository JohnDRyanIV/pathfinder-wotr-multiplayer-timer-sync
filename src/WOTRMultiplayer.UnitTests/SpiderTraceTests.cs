using System;
using System.Linq;
using HarmonyLib;
using Kingmaker.Blueprints;
using NUnit.Framework;
using WOTRMultiplayer.HarmonyPatches.Combat;

namespace WOTRMultiplayer.UnitTests
{
    [NonParallelizable]
    public class SpiderTraceTests
    {
        [TestCase("8728e884eeaa8b047be04197ecf1a0e4", "lifetime")]
        [TestCase("cce3b612cf9f4dc18b0b6a2ff7232951", "exclusion")]
        [TestCase("56f52d137c164c65a40afd0c02e0b782", null)]
        public void IdentifiesOnlySpiderLifecycleBuffs(string id, string kind)
        {
            Assert.That(SpiderTrace.Kind(BlueprintGuid.Parse(id)), Is.EqualTo(kind));
        }

        [Test]
        public void LifecyclePatchesInstallOnlyWithTracing()
        {
            const string variable = "WOTR_TRACE_DELAYS";
            var previous = Environment.GetEnvironmentVariable(variable);
            var harmony = new Harmony("test.wotr.spider.trace");
            try
            {
                Environment.SetEnvironmentVariable(variable, null);
                harmony.CreateClassProcessor(typeof(SpiderTrace)).Patch();
                Assert.That(harmony.GetPatchedMethods(), Is.Empty);
                Environment.SetEnvironmentVariable(variable, "1");
                harmony.CreateClassProcessor(typeof(SpiderTrace)).Patch();
                Assert.That(harmony.GetPatchedMethods().Select(x => x.Name),
                    Is.EquivalentTo(new[] { "OnTrigger", "OnTrigger", "CheckReduceBelowZero", "OnEventDidTrigger", "Remove", "OnRemove", "OnDeactivate" }));
            }
            finally
            {
                Environment.SetEnvironmentVariable(variable, previous);
                SpiderTrace.Prepare();
                harmony.UnpatchAll(harmony.Id);
            }
        }
    }
}
