using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using FakeItEasy;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic.Abilities;
using Microsoft.Extensions.Logging;
using WOTRMultiplayer.Abstractions;
using WOTRMultiplayer.Entities.Combat;
using WOTRMultiplayer.Entities.Rolls;
#if CURRENT
using WOTRMultiplayer.Entities;
using WOTRMultiplayer.Networking.Messages.Contracts;
#else
using WOTRMultiplayer.Entities.AreaEffects;
#endif
using WOTRMultiplayer.Services;
using WOTRMultiplayer.Services.Hashing;
using WOTRMultiplayer.Services.Random;

internal static class BlackwaterReplay
{
    const int Before = -567504263, After = -1544424140;
    const string Trap = "a8b6981c-98bf-4305-8bce-6c7ba99bceed_TrapActor";
    const string Target = "55FD", Spell = "LightningBolt";

    // Inputs from the paired 16:07:00.762 / .771 logs, in resistance, save, damage order.
    static NetworkDiceRollBase[] Rolls() => new NetworkDiceRollBase[]
    {
        new SpellResistanceCheckRoll(Trap, "RuleSpellResistanceCheck", NetworkDiceRollType.Hit, 0)
        {
            SpellPenetration = 20, SchoolType = "Evocation", AbilityType = "Spell",
            TargetId = Target, ActionType = "Standard"
        },
        new SavingThrowRoll(Target, "RuleSavingThrow", NetworkDiceRollType.Hit, 0)
        {
            StatType = "SaveReflex", ReasonAbilityName = Spell, ReasonCasterId = Trap, DifficultyClass = 22
        },
        new AbilityDamageRoll(Trap, "RuleDealDamage", NetworkDiceRollType.Damage, 0)
        {
            TargetId = Target, AbilityName = Spell
        }
    };

    // Each peer owns its actor, context, counters and random streams. No Unity scene or sockets.
    static int[] Replay(int turn, bool register)
    {
        var actor = A.Fake<IMultiplayerActor>();
        var actors = A.Fake<IMultiplayerActorAccessor>();
        A.CallTo(() => actors.Current).Returns(actor);
        A.CallTo(() => actor.GetSeededContext(SeedKind.All)).Returns(new SeededContext
        {
            Id = FormattableString.Invariant($"Session=972001340,LoadedSaveSeed=-38898104,AreaSeed=1982425872,CombatSeed=-1908905791,CombatTurnSeed={turn},CrusadeArmyCombatAreaSeed=0,CrusadeArmyCombatSeed=0"),
            Lifetime = IdentifierLifetime.CombatTurn
        });
        var rng = new DeterministicValueGenerator(A.Fake<ILogger<DeterministicValueGenerator>>(), null, new HashService());
        var processor = new MultiplayerRollProcessor(A.Fake<ILogger<MultiplayerRollProcessor>>(), null, null, actors, rng);
#if LEGACY
        var method = typeof(MultiplayerRollProcessor).GetMethod("RollDice", BindingFlags.Instance | BindingFlags.NonPublic);
        int Roll(NetworkDiceRollBase roll, DiceFormula dice) => (int)method.Invoke(processor, new object[] { roll, dice });
#else
        var cast = (AbilityExecutionContext)FormatterServices.GetUninitializedObject(typeof(AbilityExecutionContext));
        var area = new EnvironmentalDelaySync(1982425872, null, areaInstance: 17);
        if (register)
            area.RegisterEnvironmentalCast(cast, Trap, Spell);
        A.CallTo(() => actor.GetEnvironmentalCast(A<object>._)).ReturnsLazily((object key) => area.GetEnvironmentalCast(key));
        int Roll(NetworkDiceRollBase roll, DiceFormula dice) => processor.RollDice(roll, dice, cast);
#endif
        return Rolls().Select(r => Roll(r, r is AbilityDamageRoll
            ? new DiceFormula(10, DiceType.D6) : new DiceFormula(1, DiceType.D20))).ToArray();
    }

    static void Check(string label, int[] actual, int[] expected)
    {
        Console.WriteLine($"{label}: {string.Join(", ", actual)}");
        if (!actual.SequenceEqual(expected))
            throw new InvalidOperationException($"{label} expected {string.Join(", ", expected)}");
    }

#if !LEGACY || FIRST_TIMER
    // Two callbacks for one command followed by the next command. Synthetic
    // service-level stress case, not a claim about Unity callback frequency.
    static void ReplayTimer()
    {
        var sent = new System.Collections.Generic.List<int>();
        Action<string, long> publish = (_, sequence) => sent.Add(checked((int)sequence));
        var host = new EnvironmentalDelaySync(7, publish);
#if FIRST_TIMER
        bool Finish(object run) => host.Tick("trap", true, 0);
        var expected = new[] { 1, 2, 3 };
#else
        bool Finish(object run) => host.Tick("trap", true, 0, run);
        var expected = new[] { 1, 2 };
#endif
        var first = new object();
        if (!Finish(first) || !Finish(first) || !Finish(new object()))
            throw new InvalidOperationException("Host blocked a finished timer");
        Check("Timer sequences for A, A, B", sent.ToArray(), expected);
    }
#endif

    // First spider entering Spiked Pit at 02:51:59.013 and .126, before and
    // after the client installed the incoming turn seed. No game objects tick.
    static int SpiderSave(int turn, bool scoped)
    {
        var actor = A.Fake<IMultiplayerActor>();
        var actors = A.Fake<IMultiplayerActorAccessor>();
        A.CallTo(() => actors.Current).Returns(actor);
        const string area = "Session=-959525619,LoadedSaveSeed=-1060436779,AreaSeed=-1622873857";
        A.CallTo(() => actor.GetSeededContext(SeedKind.All)).Returns(new SeededContext
        {
            Id = area + FormattableString.Invariant($",CombatSeed=879889828,CombatTurnSeed={turn},CrusadeArmyCombatAreaSeed=0,CrusadeArmyCombatSeed=0"),
            Lifetime = IdentifierLifetime.CombatTurn
        });
        var rng = new DeterministicValueGenerator(A.Fake<ILogger<DeterministicValueGenerator>>(), null, new HashService());
        var processor = new MultiplayerRollProcessor(A.Fake<ILogger<MultiplayerRollProcessor>>(), null, null, actors, rng);
        var save = new SavingThrowRoll("UN_-1513681920_1", "RuleSavingThrow", NetworkDiceRollType.Hit, 0)
        {
            StatType = "SaveReflex", ReasonAbilityName = "SpikedPit",
            ReasonCasterId = "3080312c-f217-4340-8c4c-4c4a8da45f98", DifficultyClass = 23
        };
        var dice = new DiceFormula(1, DiceType.D20);
#if CURRENT
        A.CallTo(() => actor.GetSeededContext(EffectRollScope.Seeds)).Returns(new SeededContext
        {
            Id = area + ",CombatSeed=excluded,CombatTurnSeed=excluded,CrusadeArmyCombatAreaSeed=excluded,CrusadeArmyCombatSeed=excluded",
            Lifetime = IdentifierLifetime.Area
        });
        var context = (AbilityExecutionContext)FormatterServices.GetUninitializedObject(typeof(AbilityExecutionContext));
        A.CallTo(() => actor.GetEnvironmentalCast(A<object>._)).Returns(null);
        using (scoped ? new EffectRollScope(context, "AE_1701132073_1", "entry") : null)
            return processor.RollDice(save, dice, context);
#else
        var method = typeof(MultiplayerRollProcessor).GetMethod("RollDice", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return (int)method.Invoke(processor, method.GetParameters().Length == 2
            ? new object[] { save, dice } : new object[] { save, dice, null });
#endif
    }

    // Synthetic storage test. Two rounds of A straddle a round of B in one
    // turn-start batch. This does not measure how often Unity emits that pattern.
    static void ReplayAreaRounds()
    {
        var combat = new NetworkCombat();
        var ids = new[] { "A", "B", "A" };
#if CURRENT
        foreach (var id in ids)
            combat.Events.Record(new MechanicalEvent
            {
                Kind = MechanicalEvent.AreaRound, SourceId = id, BlueprintId = "same-spell"
            });
        combat.Turn = new NetworkCombatTurn { UnitId = "next" };
        var batch = combat.Events.Drain(new NetworkGame(null) { Combat = combat });
        if (!batch.Events.Select(e => e.SourceId).SequenceEqual(ids))
            throw new InvalidOperationException("Area round order or count changed");
        Check("Area round sequences for A, B, A", batch.Events.Select(e => checked((int)e.Sequence)).ToArray(), new[] { 1, 2, 3 });
#else
        // Use the archived assembly's own set and NetworkAreaEffect equality.
        var added = ids.Select(id => combat.TriggeredAreaEffects.Add(new NetworkAreaEffect { Id = id }) ? 1 : 0);
        Check("Archived area round insertions for A, B, A", added.ToArray(), new[] { 1, 1, 0 });
#endif
    }

    static int Main()
    {
        try
        {
            ReplayAreaRounds();
            const int outgoing = 1941462157, incoming = -1509790946;
            Check("Spiked Pit control", new[] { SpiderSave(outgoing, false), SpiderSave(incoming, false) }, new[] { 2, 12 });
#if CURRENT
            var first = SpiderSave(outgoing, true);
            Check("Spiked Pit scoped host and client", new[] { first, SpiderSave(incoming, true) }, new[] { first, first });
            if (first < 1 || first > 20) throw new InvalidOperationException("Invalid Reflex roll");
#endif
            var before = new[] { 3, 3, 25 };
            var after = new[] { 16, 12, 33 };
            Check("Unregistered before", Replay(Before, false), before);
            Check("Unregistered after", Replay(After, false), after);
            var host = Replay(Before, true);
            var client = Replay(After, true);
#if LEGACY
            Check("Legacy host", host, before);
            Check("Legacy client", client, after);
            Console.WriteLine("REPRODUCED historical turn divergence");
#else
            Check("Same-turn peer", Replay(Before, true), host);
            Check("Next-turn peer", client, host);
            if (host.Any(x => x <= 0)) throw new InvalidOperationException("Invalid roll");
            Console.WriteLine("Registered cast matched across turns");
#endif
#if !LEGACY || FIRST_TIMER
            ReplayTimer();
#endif
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}

