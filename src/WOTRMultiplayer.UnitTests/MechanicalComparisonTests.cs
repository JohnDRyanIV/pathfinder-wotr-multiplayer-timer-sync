using System;
using System.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using WOTRMultiplayer.Entities.Combat;
using WOTRMultiplayer.Services.GameInteraction;

namespace WOTRMultiplayer.UnitTests
{
    public class MechanicalComparisonTests
    {
        [Test]
        public void CorrectionMustMatchTheFieldBeforeItIsConsideredHidden()
        {
            string[] before = ["a/damage host=8 local=0", "b/damage host=1 local=0"];
            string[] after = ["b/damage host=1 local=2", "c/damage host=8 local=0"];
            Assert.That(MechanicalComparison.Concealed(before, after), Is.EqualTo(new[] { before[0] }));
        }

        private static NetworkCombatState Snapshot() => new()
        {
            Units =
            [
                new()
                {
                    Id = "caster",
                    Position = new(2, 3, 4),
                    CombatState = new()
                    {
                        OpportunityCount = 1,
                        EngagedBy = [new() { UnitId = "a" }, new() { UnitId = "b" }]
                    },
                    BuffCollection = new()
                    {
                        Buffs =
                        [
                            new() { BlueprintId = "fire", Rank = 2, TimeLeft = TimeSpan.FromSeconds(12), NextTickTime = TimeSpan.FromSeconds(3) },
                            new() { BlueprintId = "shield", IsPermanent = true, NextTickTime = TimeSpan.MaxValue }
                        ]
                    }
                },
                new() { Id = "summon" }
            ],
            AreaEffects = [new() { Id = "cloud", UnitsInside = ["caster", "summon"] }]
        };

        [Test]
        public void CollectionOrderAndMinorPositionNoiseAreIgnored()
        {
            var local = Snapshot();
            var unit = local.Units[0];
            local.Units.Reverse();
            unit.CombatState.EngagedBy.Reverse();
            unit.BuffCollection.Buffs.Reverse();
            local.AreaEffects[0].UnitsInside.Reverse();
            unit.Position.X += 0.01f;
            Assert.That(MechanicalComparison.Differences(Snapshot(), local), Is.Empty);

            unit.Position.X += 1;
            Assert.That(MechanicalComparison.Differences(Snapshot(), local).Single(), Does.Contain("caster/position"));
        }

        [TestCase(3, 3)]
        [TestCase(2, 5)]
        public void RankAndPendingTickAreComparedIndependently(int rank, int tick)
        {
            var local = Snapshot();
            var buff = local.Units[0].BuffCollection.Buffs[0];
            buff.Rank = rank;
            buff.NextTickTime = TimeSpan.FromSeconds(tick);
            Assert.That(MechanicalComparison.Differences(Snapshot(), local).Any(d => d.Contains("caster/buff")), Is.True);
        }

        [Test]
        public void ZeroOpportunitiesIsMeaningfulButAbsentLegacyCountIsUnknown()
        {
            var host = Snapshot();
            host.Units[0].CombatState.OpportunityCount = 0;
            Assert.That(MechanicalComparison.Differences(host, Snapshot()).Single(), Does.Contain("caster/opportunity"));
            host.Units[0].CombatState.OpportunityCount = null;
            Assert.That(MechanicalComparison.Differences(host, Snapshot()), Is.Empty);
        }

        [Test]
        public void MembershipMismatchIdentifiesAreaWithoutChangingLocalTargets()
        {
            var local = Snapshot();
            local.AreaEffects[0].UnitsInside.Remove("summon");
            Assert.That(MechanicalComparison.Differences(Snapshot(), local).Single(), Does.Contain("area/cloud"));
            Assert.That(local.AreaEffects[0].UnitsInside, Is.EqualTo(new[] { "caster" }));
        }

        [Test]
        public void FailedSnapshotDoesNotInterruptTurnSynchronization()
        {
            Assert.DoesNotThrow(() => MechanicalComparison.Report(NullLogger.Instance, "turn start", Snapshot(),
                () => throw new InvalidOperationException("unit disappeared")));
        }
    }
}
