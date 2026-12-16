using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kingmaker.UnitLogic.Commands;
using NUnit.Framework;
using WOTRMultiplayer.HarmonyPatches.Combat;

namespace WOTRMultiplayer.UnitTests
{
    [NonParallelizable]
    public class AttackTargetTests
    {
        [Test]
        public void ReversedAndRepeatedScansPreserveDistanceAndResolveOnlyExactTies()
        {
            var candidates = new[] { ("rider", 2f), ("mount", 2f), ("z", 1f), ("a", 2.000001f), ("other", 2f) };
            var units = candidates.ToList();
            for (int i = 0; i < 3; i++)
            {
                UnitCommandsPatches.SortWithStableTies(units, (a, b) => a.Item2.CompareTo(b.Item2), x => x.Item1);
                Assert.That(units.Select(x => x.Item1), Is.EqualTo(new[] { "z", "mount", "other", "rider", "a" }));
                units.Reverse();
            }
        }

        [Test]
        public void ShippedTargetScanPreservesNativeCandidateChecks()
        {
            var method = AccessTools.Method(typeof(UnitAttack), "UpdateTarget");
            var original = PatchProcessor.GetOriginalInstructions(method);
            var patched = UnitCommandsPatches.UnitAttack_UpdateTarget_Transpiler(original.Select(i => new CodeInstruction(i))).ToList();
            Assert.That(patched.Count, Is.EqualTo(original.Count + 3));
            int scan = patched.FindIndex(i => i.operand is MethodInfo m && m.Name == "NeedsTargetScan");
            Assert.That(patched[scan + 1].opcode, Is.EqualTo(System.Reflection.Emit.OpCodes.Brfalse));
            patched.RemoveRange(scan - 1, 2);
            int sort = patched.FindIndex(i => i.operand is MethodInfo m && m.Name == "SortAttackTargets");
            Assert.That(patched[sort - 1].opcode, Is.EqualTo(System.Reflection.Emit.OpCodes.Ldarg_0));
            patched.RemoveAt(sort - 1);
            var changes = Enumerable.Range(0, original.Count).Where(i => !Equals(original[i].operand, patched[i].operand)).ToArray();
            Assert.That(changes.Length, Is.EqualTo(1));
            Assert.That(((MethodInfo)original[changes[0]].operand).Name, Is.EqualTo("Sort"));
            Assert.That(((MethodInfo)patched[changes[0]].operand).Name, Is.EqualTo("SortAttackTargets"));
            Assert.That(((MethodInfo)original[changes[0]+1].operand).Name, Is.EqualTo("GetEnumerator"));
        }

        [Test]
        public void TraceIsOptionalAndBindsBothNativeMethods()
        {
            const string key = "WOTR_TRACE_ATTACKS";
            var old = Environment.GetEnvironmentVariable(key);
            var harmony = new Harmony("test.wotr.attack.trace");
            try
            {
                Environment.SetEnvironmentVariable(key, null);
                harmony.CreateClassProcessor(typeof(AttackTrace)).Patch();
                Assert.That(harmony.GetPatchedMethods(), Is.Empty);
                Environment.SetEnvironmentVariable(key, "1");
                harmony.CreateClassProcessor(typeof(AttackTrace)).Patch();
                Assert.That(harmony.GetPatchedMethods().Select(m => m.Name), Is.EquivalentTo(new[] { "UpdateTarget", "TriggerAttackRule" }));
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
                Environment.SetEnvironmentVariable(key, old);
            }
        }
    }
}
