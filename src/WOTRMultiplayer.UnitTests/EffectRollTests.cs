using System;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using FakeItEasy;
using HarmonyLib;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic.Abilities;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using WOTRMultiplayer.Abstractions;
using WOTRMultiplayer.Entities.Rolls;
using WOTRMultiplayer.Entities.AreaEffects;
using WOTRMultiplayer.Extensions;
using WOTRMultiplayer.HarmonyPatches.Combat;
using WOTRMultiplayer.HarmonyPatches.RandomIdGeneration;
using WOTRMultiplayer.Services;
using WOTRMultiplayer.Services.Hashing;
using WOTRMultiplayer.Services.Random;

namespace WOTRMultiplayer.UnitTests
{
    [NonParallelizable]
    public class EffectRollTests
    {
        [Test]
        public void OpeningEffectUsesItsSaveStreamScopeOnlyWithinTheAuthorizedCallback()
        {
            var peer = A.Fake<IMultiplayer>();
            var local = new SeededContext { Id = "CombatSeed=1865743493", Lifetime = IdentifierLifetime.Area };
            A.CallTo(() => peer.GetSeededContext(SeedKind.All)).Returns(local);
            SeededContext Roll(bool enabled = true) => ContextValueHelperPatches.RollContext(peer, enabled);
            Assert.That(Roll(), Is.SameAs(local));
            using (new OpeningAreaEffect(new NetworkAreaEffect { Id = "AE_-719214860_1", OpeningSeedId = "CombatSeed=0" }))
            {
                Assert.That(Roll(false), Is.SameAs(local));
                Assert.That(Roll().Id, Is.EqualTo("OpeningAreaEffect:AE_-719214860_1:CombatSeed=0"));
                Assert.That(Roll(), Is.SameAs(OpeningAreaEffect.Current));
                using (new OpeningAreaEffect(new NetworkAreaEffect()))
                    Assert.That(Roll(), Is.SameAs(local));
                Assert.That(Roll(), Is.SameAs(OpeningAreaEffect.Current));
            }
            Assert.That(Roll(), Is.SameAs(local));
        }

        [TestCase("0", 16, 15, 12, 16)]
        [TestCase("1865743493", 14, 18, 14, 14)]
        [TestCase("excluded", 15, 19, 18, 18)]
        [TestCase("0", 14, 17, 17, 7, "OpeningAreaEffect:AE_-719214860_1:")]
        public void FrightfulPresenceReplaysFourOpeningDurations(string combatSeed, int a, int b, int c, int d, string scope = "")
        {
            var generator = new DeterministicValueGenerator(null, null, new HashService());
            var key = "ContextValueHelper:RollDice:Vavakia_Buff_FrightfulPresence:2D2149:2D2149::::5:D6_" + scope +
                $"Session=-1511365320,LoadedSaveSeed=1937995748,AreaSeed=-297710849,CombatSeed={combatSeed}," +
                "CombatTurnSeed=0,CrusadeArmyCombatAreaSeed=0,CrusadeArmyCombatSeed=0";
            var dice = new DiceFormula(5, DiceType.D6);
            var rolls = Enumerable.Range(0, 4).Select(_ => dice.Roll(generator.GetRandom(IdentifierLifetime.Area, key))).ToArray();
            Assert.That(rolls, Is.EqualTo(new[] { a, b, c, d }));
        }

        private static AbilityExecutionContext Context() =>
            (AbilityExecutionContext)FormatterServices.GetUninitializedObject(typeof(AbilityExecutionContext));

        private static SavingThrowRoll Save(string target) =>
            new SavingThrowRoll(target, "RuleSavingThrow", NetworkDiceRollType.Hit, 0) { StatType = "SaveReflex", DifficultyClass = 23 };

        [Test]
        public void GroupSeparationReplaysTheObservedDirectionWithoutSharingSingleDraws()
        {
            const string seed = "_Session=-1563753848,LoadedSaveSeed=808048904,AreaSeed=-1180822735,CombatSeed=-1624129019,CombatTurnSeed=-1529570158,CrusadeArmyCombatAreaSeed=0,CrusadeArmyCombatSeed=0";
            string Key(int count) => "Placement:" + PetPlacement.SummonSource(count,
                "3080312c-f217-4340-8c4c-4c4a8da45f98", "53e228ba7fe18104c93dc4b7294a1b30",
                "$ContextActionSpawnMonster$0de9e56b-6623-4dd0-b267-203e43fef563") + seed;
            var host = new DeterministicValueGenerator(null, null, new HashService());
            var client = new DeterministicValueGenerator(null, null, new HashService());
            const IdentifierLifetime turn = IdentifierLifetime.CombatTurn;
            client.GetRandomUnitCircle(turn, Key(1));
            client.GetRandomUnitCircle(turn, Key(2));
            var first = host.GetRandomUnitCircle(turn, Key(4));
            var other = client.GetRandomUnitCircle(turn, Key(4));
            Assert.That(first.X, Is.EqualTo(-0.50077f).Within(0.00001f));
            Assert.That(first.Y, Is.EqualTo(0.49677f).Within(0.00001f));
            Assert.That((first.X, first.Y), Is.EqualTo((other.X, other.Y)));
            var next = host.GetRandomUnitCircle(turn, Key(4));
            Assert.That((next.X, next.Y), Is.Not.EqualTo((first.X, first.Y)));
        }

        [Test]
        public void GroupPlacementSeparatesActionsCountsAndCasters()
        {
            string Source(int count, string caster = "unit", string action = "spawn") =>
                PetPlacement.SummonSource(count, caster, "blueprint", action);
            Assert.That(Source(1), Is.EqualTo("Summon:unit:blueprint:spawn"));
            Assert.That(Source(4), Is.Not.EqualTo(Source(1)));
            Assert.That(Source(4), Is.Not.EqualTo(Source(2)));
            Assert.That(Source(4), Is.Not.EqualTo(Source(4, "other")));
            Assert.That(Source(4), Is.Not.EqualTo(Source(4, action: "other")));
            Assert.That(Source(4, action: ""), Is.Null);
            Assert.That(Source(0), Is.Null);
        }

        [Test]
        public void ZoneActivationIsLimitedToSelfDamageInTheEnteringBuff()
        {
            var context = Context();
            bool Entry() => EffectRollScope.IsEntryDamage("a", "a", context);
            Assert.That(Entry(), Is.False);
            using (new EffectRollScope(context, "zone", "entry/buff/a", pitUnit: null, entryUnit: "a"))
            {
                Assert.That(Entry(), Is.True);
                Assert.That(EffectRollScope.IsEntryDamage("a", "b", context), Is.False);
                Assert.That(EffectRollScope.IsEntryDamage("b", "a", context), Is.False);
                Assert.That(EffectRollScope.IsEntryDamage("b", "b", context), Is.False);
                Assert.That(EffectRollScope.IsEntryDamage("a", "a", Context()), Is.False);
                Assert.That(Task.Run(Entry).Result, Is.False);
                using (new EffectRollScope(context, "zone", "round"))
                    Assert.That(Entry(), Is.False);
                Assert.That(Entry(), Is.True);
            }
            Assert.That(Entry(), Is.False);
        }

        [Test]
        public void ReversedRecipientsKeepTheSameAreaDamageStream()
        {
            const string seed = "_Session=-1570318245,LoadedSaveSeed=-2019817172,AreaSeed=317392742,CombatSeed=1383112212,CombatTurnSeed=1062960478,CrusadeArmyCombatAreaSeed=0,CrusadeArmyCombatSeed=0";
            const string action = "SharedArea/55d4e184b76c111429c4a4493e60a97c/$ContextActionDealDamage$85c00fa5-e065-4ce4-8f27-d3882ab2f5a0/10d6";
            string Id(string first, string shared) => new AbilityDamageRoll("2D2149", "RuleDealDamage", NetworkDiceRollType.Damage, 0)
            {
                AbilityName = "Vavakia_Ability_BreathWeapon", TargetId = first, SharedAction = shared
            }.GetIdString() + seed;
            int[] Casts(string first, string shared)
            {
                var generator = new DeterministicValueGenerator(null, null, new HashService());
                return Enumerable.Range(0, 3).Select(_ =>
                {
                    var random = generator.GetRandom(IdentifierLifetime.CombatTurn, Id(first, shared));
                    return Enumerable.Range(0, 10).Sum(i => random.Next(1, 7));
                }).ToArray();
            }
            Assert.That(Casts("55FD", null)[0], Is.EqualTo(40));
            Assert.That(Casts("388F1", null)[0], Is.EqualTo(34));
            var host = Casts("55FD", action);
            Assert.That(Casts("388F1", action), Is.EqualTo(host));
            Assert.That(host.Distinct().Count(), Is.GreaterThan(1));
            Assert.That(Id("55FD", action), Is.Not.EqualTo(Id("55FD", "other")));
        }

        [Test]
        public void SharedDamageHookBindsOnlyTheNativeCacheOverload()
        {
            const string flag = "WOTR_EXPERIMENT_SHARED_DAMAGE";
            var previous = Environment.GetEnvironmentVariable(flag);
            var harmony = new Harmony("test.wotr.sharedarea");
            try
            {
                Environment.SetEnvironmentVariable(flag, "1");
                harmony.CreateClassProcessor(typeof(WOTRMultiplayer.HarmonyPatches.Rolls.SharedAreaDamage)).Patch();
                var target = harmony.GetPatchedMethods().Single();
                Assert.That(target.Name, Is.EqualTo("GetDamageRule"));
                Assert.That(target.GetParameters()[0].ParameterType.Name, Is.EqualTo("DamageInfo"));
            }
            finally
            {
                Environment.SetEnvironmentVariable(flag, previous);
                harmony.UnpatchAll(harmony.Id);
            }
        }

        [Test]
        public void ScopedHooksInstallOnGameAssembly()
        {
            var harmony = new Harmony("test.wotr.effectrolls");
            try
            {
                harmony.CreateClassProcessor(typeof(UnitInPitControllerPatches)).Patch();
                harmony.CreateClassProcessor(typeof(AreaEffectEntityPatches)).Patch();
                harmony.CreateClassProcessor(typeof(EffectRollPatches)).Patch();
                harmony.CreateClassProcessor(typeof(AreaActionRollPatches)).Patch();
                Assert.That(harmony.GetPatchedMethods().Select(m => m.Name),
                    Is.EquivalentTo(new[] { "HandleRound", "HandleUnitEnter", "HandleUnitMove", "HandleUnitExit",
                        "TryOvercomeSpellResistance", "TickOnUnit", "ReflexCheck", "TryClimbOut", "TickMechanics" }));
            }
            finally { harmony.UnpatchAll(harmony.Id); }
        }

        [Test]
        public void ScopeRestoresOwnerAndExcludesUnrelatedRules()
        {
            var ctx = Context();
            var other = Context();
            using (new EffectRollScope(ctx, "pit", "climb", "spider"))
            {
                var key = EffectRollScope.KeyFor(Save("spider"), ctx);
                Assert.That(key, Is.Not.Null);
                Assert.That(EffectRollScope.KeyFor(new AbilityDamageRoll("caster", "damage", NetworkDiceRollType.Damage, 0), ctx), Is.EqualTo(key));
                Assert.That(EffectRollScope.KeyFor(new SpellResistanceCheckRoll("caster", "sr", NetworkDiceRollType.Hit, 0), ctx), Is.EqualTo(key));
                Assert.That(EffectRollScope.KeyFor(new AttackRoll("caster", "attack", NetworkDiceRollType.Hit, 0), ctx), Is.Null);
                Assert.That(EffectRollScope.KeyFor(Save("spider"), other), Is.Null);
                Assert.That(EffectRollScope.KeyFor(new SkillCheckRoll("spider", "skill", NetworkDiceRollType.Hit, 0), null), Is.EqualTo(key));
                Assert.That(EffectRollScope.KeyFor(new SkillCheckRoll("other", "skill", NetworkDiceRollType.Hit, 0), null), Is.Null);
                Assert.That(Task.Run(() => EffectRollScope.KeyFor(Save("spider"), ctx)).Result, Is.Null);
                Assert.Throws<InvalidOperationException>(() =>
                {
                    using var nested = new EffectRollScope(other, "second", "entry");
                    Assert.That(EffectRollScope.KeyFor(Save("spider"), other), Is.Not.EqualTo(key));
                    throw new InvalidOperationException();
                });
                Assert.That(EffectRollScope.KeyFor(Save("spider"), ctx), Is.EqualTo(key));
            }
            Assert.That(EffectRollScope.KeyFor(Save("spider"), ctx), Is.Null);
        }

        [Test]
        public void MechanicalOccurrenceRngRecoversAfterOneMissedTarget()
        {
            int[] Peer(bool skip)
            {
                var rng = new DeterministicValueGenerator(null, null, new HashService());
                var context = Context();
                var results = new int[4];
                for (var i = 0; i < results.Length; ++i)
                {
                    if (skip && i == 1)
                        continue;
                    var phase = WOTRMultiplayer.Services.GameInteraction.AreaRoundExecution.Phase(59, i + 1);
                    using var scope = new EffectRollScope(context, "cloud", phase);
                    var key = EffectRollScope.KeyFor(Save("spider"), context);
                    Assert.That(key, Does.EndWith($"HandleRound:59:{i + 1}"));
                    results[i] = rng.Range(IdentifierLifetime.Area, key, 1, 21);
                }
                return results;
            }
            var full = Peer(false);
            var missed = Peer(true);
            Assert.That(missed[1], Is.Zero);
            Assert.That(full[1], Is.Positive);
            Assert.That(missed.Skip(2), Is.EqualTo(full.Skip(2)));
        }

        [TestCase("entry")]
        [TestCase("HandleRound")]
        [TestCase("buff:slow")]
        public void DifferentTurnSeedsAndInterleavingKeepIndependentStreams(string phase)
        {
            int[] Peer(int seed, bool extra)
            {
                var actor = A.Fake<IMultiplayerActor>();
                var access = A.Fake<IMultiplayerActorAccessor>();
                A.CallTo(() => access.Current).Returns(actor);
                A.CallTo(() => actor.GetEnvironmentalCast(A<object>._)).Returns(null);
                A.CallTo(() => actor.GetSeededContext(SeedKind.All)).Returns(new SeededContext { Id = $"turn{seed}", Lifetime = IdentifierLifetime.CombatTurn });
                A.CallTo(() => actor.GetSeededContext(EffectRollScope.Seeds)).Returns(new SeededContext { Id = "same-area" });
                var rng = new DeterministicValueGenerator(NullLogger<DeterministicValueGenerator>.Instance, null, new HashService());
                var processor = new MultiplayerRollProcessor(NullLogger<MultiplayerRollProcessor>.Instance, null, null, access, rng);
                var ctx = Context();
                int Roll(string target) => processor.RollDice(Save(target), new DiceFormula(1, DiceType.D20), ctx);
                var sequence = new int[12];
                for (var i = 0; i < sequence.Length; i++)
                {
                    if (extra)
                    {
                        using (new EffectRollScope(ctx, "other", phase)) Roll("spider");
                        using (new EffectRollScope(ctx, "one", "edge")) Roll("spider");
                        rng.ResetSeededGenerators(IdentifierLifetime.CombatTurn);
                    }
                    using (new EffectRollScope(ctx, "one", phase))
                    {
                        if (extra) Roll("companion");
                        sequence[i] = Roll("spider");
                    }
                }
                return sequence;
            }
            var baseline = Peer(1, false);
            Assert.That(baseline.Distinct().Count(), Is.GreaterThan(1));
            Assert.That(Peer(2, true), Is.EqualTo(baseline));
        }
    }
}
