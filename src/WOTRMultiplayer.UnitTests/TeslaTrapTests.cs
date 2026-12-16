using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using FakeItEasy;
using HarmonyLib;
using Kingmaker.Designers.EventConditionActionSystem.Actions;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic.Abilities;
using Microsoft.Extensions.Logging;
using WOTRMultiplayer.Abstractions;
using WOTRMultiplayer.Entities.Rolls;
using Kingmaker.Designers.EventConditionActionSystem.Evaluators;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Utility;
using NUnit.Framework;
using WOTRMultiplayer.HarmonyPatches.MapObjects;
using WOTRMultiplayer.Services;
using WOTRMultiplayer.Services.Hashing;
using WOTRMultiplayer.Services.Random;

namespace WOTRMultiplayer.UnitTests
{
    public class TeslaTrapTests
    {
        [Test]
        public void PatchesOnlyTheFilteredPartyDrawInShippedAssembly()
        {
            var method = AccessTools.Method(typeof(RandomPartyUnit), "GetValueInternal");
            var code = PatchProcessor.GetOriginalInstructions(method).ToList();
            var before = code.Select(i => (i.opcode, i.operand)).ToList();
            Func<IList<UnitEntityData>, UnitEntityData> random = LinqExtensions.Random;
            var at = code.FindIndex(i => i.Calls(random.Method));
            Assert.That(at, Is.Positive);
            var patched = TeslaTrapPatches.ReplaceRandomChoice(code).ToList();
            Assert.That(patched[at].opcode, Is.EqualTo(OpCodes.Ldarg_0));
            Assert.That(patched[at + 1].Calls(AccessTools.Method(typeof(TeslaTrapPatches), "SelectTarget")), Is.True);
            patched.RemoveRange(at, 2);
            before.RemoveAt(at);
            Assert.That(patched.Select(i => (i.opcode, i.operand)), Is.EqualTo(before));
        }

        [Test]
        public void CapturesShippedTrapCastWithoutReplacingIt()
        {
            var method = AccessTools.Method(typeof(TrapCastSpell), nameof(TrapCastSpell.RunAction));
            var code = PatchProcessor.GetOriginalInstructions(method).ToList();
            var ctor = AccessTools.Constructor(typeof(RuleCastSpell), [typeof(AbilityData), typeof(TargetWrapper)]);
            var at = code.FindIndex(i => Equals(i.operand, ctor));
            Assert.That(at, Is.Positive);
            var patched = TeslaTrapPatches.CaptureCast(code).ToList();
            Assert.That(patched[at + 1].opcode, Is.EqualTo(OpCodes.Dup));
            Assert.That(patched[at + 2].opcode, Is.EqualTo(OpCodes.Ldarg_0));
            Assert.That(patched[at + 3].Calls(AccessTools.Method(typeof(TeslaTrapPatches), "RegisterCast")), Is.True);
            patched.RemoveRange(at + 1, 3);
            Assert.That(patched, Is.EqualTo(code));
        }

        [Test]
        public void OverlappingCastsAreIndependentAndReloadDropsOldContexts()
        {
            var area = new EnvironmentalDelaySync(8, null, areaInstance: 17);
            var first = new object();
            var second = new object();
            area.RegisterEnvironmentalCast(first, "trap4", "bolt");
            area.RegisterEnvironmentalCast(first, "trap4", "bolt");
            area.RegisterEnvironmentalCast(new object(), "trap3", "bolt");
            area.RegisterEnvironmentalCast(second, "trap4", "bolt");
            Assert.That(area.GetEnvironmentalCast(second).Id, Does.EndWith(":trap4:bolt:2"));
            Assert.That(area.GetEnvironmentalCast(first).Id, Does.EndWith(":trap4:bolt:1"));
            var reload = new EnvironmentalDelaySync(8, null, areaInstance: 18);
            Assert.That(reload.GetEnvironmentalCast(first), Is.Null);
            reload.RegisterEnvironmentalCast(first, "trap4", "bolt");
            Assert.That(reload.GetEnvironmentalCast(first).Id, Is.Not.EqualTo(area.GetEnvironmentalCast(first).Id));
        }

        [Test]
        public void TeslaRollsSurviveTurnChangeWhileOrdinaryCastsUseCurrentTurn()
        {
            // Exercise the game's SourceAbilityContext getter without loading a scene.
            AbilityExecutionContext NewCast() => (AbilityExecutionContext)
                FormatterServices.GetUninitializedObject(typeof(AbilityExecutionContext));

            int[] Simulate(int turnSeed, bool reset)
            {
                var area = new EnvironmentalDelaySync(1982425872, null, areaInstance: 17);
                var cast = NewCast();
                area.RegisterEnvironmentalCast(cast, "trap4", "bolt");
                var actor = A.Fake<IMultiplayerActor>();
                var actors = A.Fake<IMultiplayerActorAccessor>();
                A.CallTo(() => actors.Current).Returns(actor);
                A.CallTo(() => actor.GetEnvironmentalCast(A<object>._)).ReturnsLazily((object key) => area.GetEnvironmentalCast(key));
                A.CallTo(() => actor.GetSeededContext(SeedKind.All)).Returns(new SeededContext
                    { Id = $"CombatTurnSeed={turnSeed}", Lifetime = IdentifierLifetime.CombatTurn });
                var rng = new DeterministicValueGenerator(A.Fake<ILogger<DeterministicValueGenerator>>(), null, new HashService());
                var processor = new MultiplayerRollProcessor(A.Fake<ILogger<MultiplayerRollProcessor>>(), null, null, actors, rng);
                var checks = new NetworkDiceRollBase[]
                {
                    new SpellResistanceCheckRoll("trap4", "resist", NetworkDiceRollType.Hit, 0) { TargetId = "55FD" },
                    new SavingThrowRoll("55FD", "save", NetworkDiceRollType.Hit, 0) { ReasonCasterId = "trap4" },
                    new AbilityDamageRoll("trap4", "damage", NetworkDiceRollType.Damage, 0) { TargetId = "55FD" }
                };
                var results = new List<int>();
                foreach (var roll in checks)
                {
                    var dice = roll is AbilityDamageRoll ? new DiceFormula(10, DiceType.D6) : new DiceFormula(1, DiceType.D20);
                    results.Add(processor.RollDice(roll, dice, cast));
                    if (reset)
                        rng.ResetSeededGenerators(IdentifierLifetime.CombatTurn);
                    results.Add(processor.RollDice(roll, dice, cast));
                }
                A.CallTo(() => actor.GetSeededContext(SeedKind.All)).MustNotHaveHappened();
                processor.RollDice(checks[1], new DiceFormula(1, DiceType.D20), NewCast());
                A.CallTo(() => actor.GetSeededContext(SeedKind.All)).MustHaveHappenedOnceExactly();
                return results.ToArray();
            }

            Assert.That(Simulate(-567504263, false), Is.EqualTo(Simulate(-1544424140, true)));
        }

        [Test]
        public void OppositePartyAndTrapOrdersChooseTheSameUnits()
        {
            var names = new[] {
                "$RandomPartyUnit$313f1f7b-0fe1-41c1-a8cb-ba2a3d2cc2a2",
                "$RandomPartyUnit$51f14816-2d74-48cb-80e9-7db0acc33eef",
                "$RandomPartyUnit$b7115ffd-37f7-4c02-af64-c66d6f78fb05",
                "$RandomPartyUnit$6d6052aa-4e47-4aac-a934-4e0351d0eb41"
            };
            Assert.That(names.All(TeslaTrapPatches.IsTeslaTarget), Is.True);
            Assert.That(TeslaTrapPatches.IsTeslaTarget(names[0] + "other"), Is.False);
            var host = new EnvironmentalDelaySync(42, (_, _) => Assert.Fail(), areaInstance: 5);
            var peer = new EnvironmentalDelaySync(42, null, areaInstance: 5);
            var h = new DeterministicValueGenerator(null, null, new HashService());
            var p = new DeterministicValueGenerator(null, null, new HashService());
            var party = new[] { "a", "B", "101", "2" };
            var left = TeslaTrapPatches.OrderCandidates(party, id => id);
            var right = TeslaTrapPatches.OrderCandidates(Enumerable.Reverse(party), id => id);
            Assert.That(left, Is.EqualTo(new[] { "101", "2", "B", "a" }));
            for (var cycle = 1; cycle <= 32; cycle++)
            {
                var targets = names.ToDictionary(n => n, n => left[host.SelectTrack("TeslaAim:" + n, left.Length, h).Index]);
                foreach (var name in Enumerable.Reverse(names))
                {
                    var choice = peer.SelectTrack("TeslaAim:" + name, right.Length, p);
                    Assert.That(choice.Sequence, Is.EqualTo(cycle));
                    Assert.That(right[choice.Index], Is.EqualTo(targets[name]));
                }
            }
        }
    }
}
