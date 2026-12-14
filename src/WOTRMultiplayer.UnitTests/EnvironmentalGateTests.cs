using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using Kingmaker.AreaLogic.Cutscenes;
using NUnit.Framework;
using WOTRMultiplayer.HarmonyPatches.GameInstance;
using WOTRMultiplayer.Services;
using WOTRMultiplayer.Services.Hashing;
using WOTRMultiplayer.Services.Random;

namespace WOTRMultiplayer.UnitTests
{
    public class EnvironmentalGateTests
    {
        private const string Left = "523ffffe2f1732341ba5b5833025acba:play:990fcee01e70a2a4c89fe7e4f8738128";
        private const string Right = "523ffffe2f1732341ba5b5833025acba:play:5f0ed6e532ed7f449bab20044805b9a7";

        private static DeterministicValueGenerator Generator() => new(null, null, new HashService());

        [Test]
        public void HostAndClientChooseIdenticalTracksDespiteDifferentInterleaving()
        {
            var host = new EnvironmentalDelaySync(-1272492673, (_, _) => Assert.Fail(), areaInstance: 42);
            var client = new EnvironmentalDelaySync(-1272492673, null, areaInstance: 42);
            var hostRandom = Generator();
            var clientRandom = Generator();
            var selected = new HashSet<int>();
            for (var i = 1; i <= 64; i++)
            {
                var left = host.SelectTrack(Left, 4, hostRandom);
                var right = host.SelectTrack(Right, 4, hostRandom);
                client.SelectTrack("other", 6, clientRandom);
                Assert.That(client.SelectTrack(Right, 4, clientRandom), Is.EqualTo(right));
                Assert.That(client.SelectTrack(Left, 4, clientRandom), Is.EqualTo(left));
                Assert.That(left.Sequence, Is.EqualTo(i));
                Assert.That(left.Index, Is.InRange(0, 3));
                selected.Add(left.Index);
            }
            Assert.That(selected, Has.Count.EqualTo(4));
        }

        [Test]
        public void ReloadWithSameSeedStartsANewStreamAndRespectsFilteredCounts()
        {
            var random = Generator();
            var original = new EnvironmentalDelaySync(7, null, areaInstance: 1);
            for (var i = 0; i < 10; i++)
                original.SelectTrack(Left, 4, random);

            var loaded = new EnvironmentalDelaySync(7, null, areaInstance: 2);
            var peer = new EnvironmentalDelaySync(7, null, areaInstance: 2);
            var fresh = Generator();
            foreach (var count in new[] { 1, 2, 6, 4, 3, 4 })
            {
                var result = loaded.SelectTrack(Left, count, random);
                Assert.That(result, Is.EqualTo(peer.SelectTrack(Left, count, fresh)));
                Assert.That(result.Index, Is.InRange(0, count - 1));
            }
        }

        [Test]
        public void TranspilerReplacesOnlyRandomLookupInShippedGameMethod()
        {
            var target = AccessTools.Method(typeof(CutscenePlayerGateData), "SelectTrackToStart");
            var instructions = PatchProcessor.GetOriginalInstructions(target).ToList();
            var original = instructions.Select(i => (i.opcode, i.operand)).ToArray();
            var range = AccessTools.Method(typeof(UnityEngine.Random), "Range", [typeof(int), typeof(int)]);
            var at = instructions.FindIndex(i => i.Calls(range));
            Assert.That(at, Is.GreaterThan(0));
            var patched = CutscenePatches.CutscenePlayerGateData_SelectTrackToStart_Transpiler(instructions).ToList();
            Assert.That(patched, Has.Count.EqualTo(original.Length));
            for (var i = 0; i < original.Length; i++)
            {
                if (i != at && i != at + 1)
                    Assert.That((patched[i].opcode, patched[i].operand), Is.EqualTo(original[i]));
            }
            Assert.That(patched[at].opcode, Is.EqualTo(OpCodes.Ldarg_0));
            Assert.That(patched[at + 1].Calls(AccessTools.Method(typeof(CutscenePatches), "SelectTrack")), Is.True);
        }
    }
}
