using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using FakeItEasy;
using HarmonyLib;
using Kingmaker.Controllers.Combat;
using Kingmaker.UnitLogic.Mechanics.Actions;
using NUnit.Framework;
using WOTRMultiplayer.Abstractions;
using WOTRMultiplayer.HarmonyPatches.Combat;
using WOTRMultiplayer.HarmonyPatches.ContextActions;

namespace WOTRMultiplayer.UnitTests
{
    [NonParallelizable]
    public class OpportunityTraceTests
    {
        [TestCase(true, true, false)]
        [TestCase(true, false, true)]
        [TestCase(false, false, false)]
        public void OnlyActiveNonCombatHidingNeedsASeparateRequest(bool active, bool combat, bool expected)
        {
            var multiplayer = A.Fake<IMultiplayer>();
            A.CallTo(() => multiplayer.IsActive).Returns(active);
            A.CallTo(() => multiplayer.IsInCombat).Returns(combat);
            Assert.That(ContextActionHideInPlainSightPatches.NeedsStealthMessage(multiplayer), Is.EqualTo(expected));

            var method = AccessTools.Method(typeof(ContextActionHideInPlainSight), nameof(ContextActionHideInPlainSight.RunAction));
            var calls = PatchProcessor.GetOriginalInstructions(method).Select(x => x.operand).OfType<MethodInfo>();
            Assert.That(calls.Count(x => x.Name == "TickUnit"), Is.EqualTo(1));
        }

        [TestCase(nameof(UnitCombatState.AttackOfOpportunity), 15)]
        [TestCase(nameof(UnitCombatState.ShouldAttackOnDisengage), 5)]
        public void RecognizesFalseExitsInShippedAssembly(string name, int count)
        {
            var method = AccessTools.Method(typeof(UnitCombatState), name);
            var original = PatchProcessor.GetOriginalInstructions(method);
            var traced = OpportunityTrace.TraceExits(original, method).ToList();
            Assert.That(traced.Count(x => x.operand is MethodInfo m && m.Name == "Rejected"), Is.EqualTo(count));
            Assert.That(traced.Where(original.Contains), Is.EqualTo(original));
            // If one check disappears, never apply a partially matched table.
            var changed = original.Where(x => x.opcode != OpCodes.Ldc_I4_0).ToList();
            Assert.That(OpportunityTrace.TraceExits(changed, method), Is.EqualTo(changed));
        }

        [Test]
        public void EngagementCopiesTheOriginalConcealmentResult()
        {
            var method = AccessTools.Method(typeof(UnitEngagementExtension), nameof(UnitEngagementExtension.IsEngage));
            var original = PatchProcessor.GetOriginalInstructions(method);
            var traced = OpportunityTrace.TraceEngagement(original, method).ToList();
            var at = traced.FindIndex(x => x.operand is MethodInfo m && m.Name == "Calculate");
            Assert.That(at, Is.Positive);
            Assert.That(traced[at + 1].opcode, Is.EqualTo(OpCodes.Dup));
            Assert.That(traced[at + 5].operand, Is.EqualTo(AccessTools.Method(typeof(OpportunityTrace), "ConcealmentChecked")));
            traced.RemoveRange(at + 1, 5);
            Assert.That(traced, Is.EqualTo(original));
        }

        [Test]
        public void TracePatchesInstallOnlyWhenRequested()
        {
            const string variable = "WOTR_TRACE_AOO";
            var previous = Environment.GetEnvironmentVariable(variable);
            var harmony = new Harmony("test.wotr.opportunity.trace");
            try
            {
                Environment.SetEnvironmentVariable(variable, null);
                harmony.CreateClassProcessor(typeof(OpportunityTrace)).Patch();
                Assert.That(harmony.GetPatchedMethods(), Is.Empty);
                Environment.SetEnvironmentVariable(variable, "1");
                harmony.CreateClassProcessor(typeof(OpportunityTrace)).Patch();
                Assert.That(harmony.GetPatchedMethods().Select(x => x.Name), Is.EquivalentTo(new[] {
                    "AttackOfOpportunity", "ShouldAttackOnDisengage", "IsEngage",
                    "ForceAttackOfOpportunity", "ProvokeAttackOfOpportunity", "OnRun", "OnAction"
                }));
            }
            finally
            {
                Environment.SetEnvironmentVariable(variable, previous);
                harmony.UnpatchAll(harmony.Id);
            }
        }
    }
}
