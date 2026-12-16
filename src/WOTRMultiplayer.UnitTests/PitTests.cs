using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using AutoMapper;
using HarmonyLib;
using ProtoBuf;
using WOTRMultiplayer.Config.Mapping;
using WOTRMultiplayer.Entities.Units;
using WOTRMultiplayer.Services.GameInteraction;
using Kingmaker.Controllers.Units;
using Kingmaker.UnitLogic.Parts;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using WOTRMultiplayer.HarmonyPatches.Combat;
using WOTRMultiplayer.Services.Hashing;
using WOTRMultiplayer.Services.Random;

namespace WOTRMultiplayer.UnitTests
{
    [NonParallelizable]
    public class PitTests
    {
        [Test]
        public void TwoClientsAlignUntilOneHasAlreadyTicked()
        {
            var host = new NetworkUnit { PitFloorId = "pit", PitFloorSeconds = 2.2f };
            foreach (var elapsed in new[] { 1.3f, 3.4f })
            {
                var clock = new PitFloorClock();
                var part = new UnitPartInPit { CurrentRoundSeconds = elapsed };
                clock.Record(part, "pit", false);
                Assert.That(clock.TryAlign(part, host), Is.True);
                Assert.That(part.CurrentRoundSeconds, Is.EqualTo(2.2f));
                Assert.That(clock.TryAlign(new UnitPartInPit(), host), Is.False);
                if (elapsed > 3)
                {
                    clock.Record(part, "pit", true);
                    part.CurrentRoundSeconds = 0.1f;
                    Assert.That(clock.TryAlign(part, host), Is.False);
                    Assert.That(part.CurrentRoundSeconds, Is.EqualTo(0.1f));
                }
            }
        }

        [Test]
        public void FloorSnapshotResetsOnTickAndReplacement()
        {
            var clock = new PitFloorClock();
            var snapshot = new NetworkUnit();
            var part = new UnitPartInPit { CurrentRoundSeconds = 3.1f };
            clock.Record(part, "pit", false);
            clock.CopyTo(snapshot);
            Assert.That(snapshot.PitFloorSeconds, Is.EqualTo(3.1f));
            clock.Record(part, "pit", true);
            clock.CopyTo(snapshot);
            Assert.That(snapshot.PitFloorSeconds, Is.Zero);
            Assert.That(snapshot.PitFloorTicks, Is.EqualTo(1));
            clock.Record(part, "pit", false);
            clock.CopyTo(snapshot);
            Assert.That(snapshot.PitFloorTicks, Is.EqualTo(1));
            clock.Record(new UnitPartInPit(), "pit", false);
            clock.CopyTo(snapshot);
            Assert.That(snapshot.PitFloorTicks, Is.Zero);
            clock.Record(part, "pit", true);
            clock.Record(part, "second", false);
            clock.CopyTo(snapshot);
            Assert.That(snapshot.PitFloorId, Is.EqualTo("second"));
            Assert.That(snapshot.PitFloorTicks, Is.Zero);
        }

        [Test]
        public void FloorClockSurvivesCombatSnapshotRoundTrip()
        {
            var mapper = new MapperConfiguration(cfg => cfg.AddProfile<NetworkMessagesProfile>()).CreateMapper();
            var unit = new NetworkUnit { Id = "spider", PitFloorId = "pit", PitFloorTicks = 2, PitFloorSeconds = 3.25f };
            var wire = mapper.Map<Networking.Messages.Contracts.NetworkUnit>(unit);
            var host = mapper.Map<NetworkUnit>(Serializer.DeepClone(wire));

            Assert.That(host.Id, Is.EqualTo(unit.Id));
            Assert.That(host.PitFloorSeconds, Is.EqualTo(3.25f));
            Assert.That(PitFloorClock.CanAlign(host, "pit", 2), Is.True);
            Assert.That(PitFloorClock.CanAlign(host, "pit", 3), Is.False);
            Assert.That(PitFloorClock.CanAlign(host, "pit", 1), Is.False);
            Assert.That(PitFloorClock.CanAlign(host, "other", 2), Is.False);
            Assert.That(PitFloorClock.CanAlign(new NetworkUnit(), "pit", 0), Is.False);
        }

        [TestCase(-1f)]
        [TestCase(3.5f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void FloorClockRejectsInvalidElapsedTime(float elapsed)
        {
            var host = new NetworkUnit { PitFloorId = "pit", PitFloorSeconds = elapsed };
            Assert.That(PitFloorClock.CanAlign(host, "pit", 0), Is.False);
        }

        [Test]
        public void PatchesAllThreeDrawsAndRetainsTimerResetAndBranches()
        {
            var method = AccessTools.Method(typeof(UnitInPitController), "TickOnUnit");
            var code = PatchProcessor.GetOriginalInstructions(method, out var generator);
            var sphere = AccessTools.PropertyGetter(typeof(UnityEngine.Random), nameof(UnityEngine.Random.onUnitSphere));
            var draws = code.Where(i => i.Calls(sphere)).ToList();
            Assert.That(draws, Has.Count.EqualTo(3));
            var patched = UnitInPitControllerPatches.PatchTick(code, generator, method).ToList();
            Assert.That(patched.Any(i => i.Calls(sphere)), Is.False);
            var calls = patched.Where(i => i.operand is MethodInfo m && m.DeclaringType == typeof(UnitInPitControllerPatches)).ToArray();
            Assert.That(calls.Select(i => ((MethodInfo)i.operand).Name), Is.EqualTo(new[] {
                "CanTickRound", "RollUnitSphere", "RollUnitSphere", "RollUnitSphere"
            }));
            var indices = calls.Skip(1).Select(i => patched.IndexOf(i)).ToList();
            Assert.That(indices.Select(i => patched[i - 2].operand), Is.EqualTo(new[] { "edge-center", "edge-retry", "climb-out" }));
            Assert.That(indices.Select(i => patched[i - 1].operand).Distinct().Count(), Is.EqualTo(3));
            for (int i = 0; i < draws.Count; i++)
                Assert.That(patched[indices[i] - 4].labels, Is.EqualTo(draws[i].labels));
            Assert.That(patched.Where(i => i.operand is MethodInfo m && m.Name == "set_CurrentRoundSeconds"),
                Is.EqualTo(code.Where(i => i.operand is MethodInfo m && m.Name == "set_CurrentRoundSeconds")));
            var changed = code.Where(i => i != draws[2]).ToList();
            Assert.That(UnitInPitControllerPatches.PatchTick(changed, generator, method), Is.EqualTo(changed));
        }

        [Test]
        public void HarmonyCanInstallOnTheShippedController()
        {
            var harmony = new Harmony("test.wotr.pit");
            try
            {
                harmony.CreateClassProcessor(typeof(UnitInPitControllerPatches)).Patch();
                Assert.That(harmony.GetPatchedMethods().Single().Name, Is.EqualTo("TickOnUnit"));
                // JoinCombat on the same patch class requires Unity's internal calls.
                harmony.Patch(AccessTools.Method(typeof(Kingmaker.EntitySystem.Entities.UnitEntityData), "OnDispose"),
                    prefix: new HarmonyMethod(typeof(UnitEntityDataPatches), nameof(UnitEntityDataPatches.TracePitDisposal)));
                Assert.That(harmony.GetPatchedMethods().Any(method => method.Name == "OnDispose"), Is.True);
            }
            finally { harmony.UnpatchAll(harmony.Id); }
        }

        [Test]
        public void DifferentRetryCountsAndTurnTransitionsDoNotShiftLaterClimbs()
        {
            Assert.That(UnitInPitControllerPatches.PitSeeds,
                Is.EqualTo(SeedKind.Session | SeedKind.LoadedSaveSeed | SeedKind.AreaSeed));
            var host = new DeterministicValueGenerator(NullLogger<DeterministicValueGenerator>.Instance, null, new HashService());
            var peer = new DeterministicValueGenerator(NullLogger<DeterministicValueGenerator>.Instance, null, new HashService());
            Random Draw(DeterministicValueGenerator rng, string pit = "pit", string unit = "a", string site = "climb-out") =>
                UnitInPitControllerPatches.StartDraw(rng, "area", pit, unit, site);
            for (int activation = 0; activation < 3; activation++)
            {
                Draw(host, site: "edge-center");
                Draw(host, site: "edge-retry");
                Draw(host, unit: "b");
                Draw(peer, pit: "other");
                var left = Draw(host);
                peer.ResetSeededGenerators(IdentifierLifetime.CombatTurn);
                var right = Draw(peer);
                for (int i = 0; i < 3; i++)
                {
                    var a = DeterministicValueGenerator.SampleUnitSphere(left);
                    var b = DeterministicValueGenerator.SampleUnitSphere(right);
                    Assert.That((a.X, a.Y, a.Z), Is.EqualTo((b.X, b.Y, b.Z)));
                    Assert.That(a.X * a.X + a.Y * a.Y + a.Z * a.Z, Is.EqualTo(1).Within(0.00001));
                }
                for (int i = 0; i < 98; i++)
                    DeterministicValueGenerator.SampleUnitSphere(left);
            }
        }
    }
}
