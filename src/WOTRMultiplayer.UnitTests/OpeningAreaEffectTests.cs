using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FakeItEasy;
using Kingmaker.RuleSystem;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using WOTRMultiplayer.Abstractions;
using WOTRMultiplayer.Entities.AreaEffects;
using WOTRMultiplayer.Entities.Rolls;
using WOTRMultiplayer.HarmonyPatches.Combat;
using WOTRMultiplayer.HarmonyPatches.ContextActions;
using WOTRMultiplayer.Services;
using WOTRMultiplayer.Services.Hashing;
using WOTRMultiplayer.Services.Random;

namespace WOTRMultiplayer.UnitTests
{
    public class OpeningAreaEffectTests
    {
        // Issue 71. The host rolled before finalization and the client after.
        private static SeededContext Seed(int combat) => new()
        {
            Id = $"Session=-1935983343,LoadedSaveSeed=-1570475826,AreaSeed=-1977467907,CombatSeed={combat},CombatTurnSeed=0,CrusadeArmyCombatAreaSeed=0,CrusadeArmyCombatSeed=0",
            Lifetime = IdentifierLifetime.Area
        };

        // The shipped Nabasu action has two unweighted entries, Fortitude then empty.
        [TestCase(0, "110001101")]
        [TestCase(43607484, "100011000")]
        public void OriginalUnscopedActionStreamMatchesIssue71(int combat, string logged)
        {
            var seed = Seed(combat);
            var rng = new DeterministicValueGenerator(null, null, new HashService());
            var key = ContextActionRandomizePatches.ActionIdentifier(null, null, null, -1, seed);
            var choices = Enumerable.Range(0, 9).Select(_ => rng.Range(seed.Lifetime, key, 0, 2));
            Assert.That(string.Concat(choices), Is.EqualTo(logged));
        }

        [Test]
        public void OpeningChoicesAndFortitudeRollsMatchAcrossCombatSeedAndTargetOrder()
        {
            var targets = new[] { "CBU_473618726_1", "25AECF", "CBU_262534292_1", "UN_-860141071_1" };
            Dictionary<string, (int action, int save)> Run(int combat, IEnumerable<string> order)
            {
                var actor = A.Fake<IMultiplayerActor>();
                var actors = A.Fake<IMultiplayerActorAccessor>();
                A.CallTo(() => actors.Current).Returns(actor);
                A.CallTo(() => actor.GetSeededContext(SeedKind.All)).Returns(Seed(combat));
                var rng = new DeterministicValueGenerator(A.Fake<ILogger<DeterministicValueGenerator>>(), null, new HashService());
                var rolls = new MultiplayerRollProcessor(A.Fake<ILogger<MultiplayerRollProcessor>>(), null, null, actors, rng);
                int Save(string id) => rolls.RollDice(new SavingThrowRoll(id, "RuleSavingThrow", NetworkDiceRollType.Hit, 0)
                {
                    StatType = "SaveFortitude", DifficultyClass = 35, ReasonCasterId = "UN_526450814_1"
                }, new DiceFormula(1, DiceType.D20));

                var results = new Dictionary<string, (int, int)>();
                using (new OpeningAreaEffect(new NetworkAreaEffect { Id = "AE_176268609_1", OpeningSeedId = Seed(0).Id }))
                {
                    var seed = OpeningAreaEffect.Current;
                    foreach (var target in order)
                    {
                        var key = ContextActionRandomizePatches.ActionIdentifier(null, target, null, -1, seed);
                        Assert.That(key, Does.Contain($":{target}:"));
                        results[target] = (rng.Range(seed.Lifetime, key, 0, 2), Save(target));
                    }
                }
                // With no open scope the two original logged results must still differ.
                Assert.That(Save(targets[0]), Is.EqualTo(combat == 0 ? 10 : 1));
                return results;
            }

            Assert.That(Run(43607484, Enumerable.Reverse(targets)), Is.EqualTo(Run(0, targets)));
        }

        [Test]
        public void NestedAndFailedRoundsRestoreContextWithoutCrossThreadLeakage()
        {
            Assert.That(OpeningAreaEffect.Current, Is.Null);
            using (new OpeningAreaEffect(new NetworkAreaEffect { Id = "first", OpeningSeedId = "host" }))
            {
                var outer = OpeningAreaEffect.Current;
                SeededContext other = outer;
                var thread = new Thread(() => other = OpeningAreaEffect.Current);
                thread.Start();
                thread.Join();
                Assert.That(other, Is.Null);
                using (new OpeningAreaEffect(new NetworkAreaEffect()))
                    Assert.That(OpeningAreaEffect.Current, Is.Null);
                Assert.Throws<InvalidOperationException>(() =>
                {
                    var nested = new OpeningAreaEffect(new NetworkAreaEffect { Id = "second", OpeningSeedId = "host" });
                    try
                    {
                        Assert.That(OpeningAreaEffect.Current.Id, Is.Not.EqualTo(outer.Id));
                        throw new InvalidOperationException();
                    }
                    finally { AreaEffectEntityPatches.RestoreRoundContext(nested); }
                });
                Assert.That(OpeningAreaEffect.Current, Is.SameAs(outer));
            }
            Assert.That(OpeningAreaEffect.Current, Is.Null);
        }
    }
}
