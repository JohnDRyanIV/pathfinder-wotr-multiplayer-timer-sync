using FakeItEasy;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using WOTRMultiplayer.Abstractions.GameInteraction;
using WOTRMultiplayer.Entities.AreaEffects;
using WOTRMultiplayer.Entities.Combat;
using WOTRMultiplayer.Entities.Units;
using WOTRMultiplayer.Services.GameInteraction;

namespace WOTRMultiplayer.UnitTests.Services
{
    [TestFixture]
    public class CombatInteractionServiceTests
    {
        [Test]
        public void OnlyIdleEndingPlayerCanReleaseHands()
        {
            bool Release(string id = "a", bool mount = false, bool ending = true, bool running = false,
                bool empty = true, bool controlled = true) =>
                CombatInteractionService.CanReleaseHands(id, "a", mount, ending, running, empty, controlled);
            Assert.That(Release(), Is.True);
            Assert.That(Release(null), Is.False);
            Assert.That(Release("b"), Is.False);
            Assert.That(Release(mount: true), Is.False);
            Assert.That(Release(ending: false), Is.False);
            Assert.That(Release(running: true), Is.False);
            Assert.That(Release(empty: false), Is.False);
            Assert.That(Release(controlled: false), Is.False);
        }

        [Test]
        public void OpeningDamageOnlyWaitsForRecipientsOfAvailableTriggeredAreas()
        {
            NetworkAreaEffect Area(string id, string unit) => new()
                { Id = id, Type = NetworkAreaEffectType.Common, UnitsInside = [unit] };
            var recipients = CombatInteractionService.OpeningRecipients(
                [Area("hit", "target"), Area("inactive", "other"), Area("unloaded", "missing")],
                [Area("hit", "stale"), Area("unloaded", "missing"), Area("absent", "unknown")],
                a => a.Id != "unloaded");
            Assert.That(recipients, Is.EquivalentTo(new[] { "target" }));
            Assert.That(CombatInteractionService.HasPendingDamage(recipients, "target", 0, 6), Is.True);
            Assert.That(CombatInteractionService.HasPendingDamage(recipients, "other", 0, 6), Is.False);
            Assert.That(CombatInteractionService.HasPendingDamage(recipients, "target", 6, 0), Is.False);
            Assert.That(CombatInteractionService.HasPendingDamage(recipients, "target", 6, 6), Is.False);
        }

        [Test]
        public void OpeningHealthNeedsGuardedFullSnapshotAndCommonRounds()
        {
            var state = new NetworkCombatState();
            var effects = new System.Collections.Generic.List<NetworkAreaEffect>();
            bool Defer(bool full = true, bool enabled = true) =>
                CombatInteractionService.DeferOpeningHealth(state, effects, full, enabled);
            Assert.That(Defer(), Is.False);
            effects.Add(new NetworkAreaEffect { Type = NetworkAreaEffectType.Common });
            Assert.That(Defer(), Is.False);
            state.StillCurrent = () => true;
            Assert.That(Defer(), Is.True);
            Assert.That(Defer(false), Is.False);
            Assert.That(Defer(enabled: false), Is.False);
            effects.Add(new NetworkAreaEffect { Type = NetworkAreaEffectType.Pit });
            Assert.That(Defer(), Is.False);
            effects.RemoveAt(1);
            state.Events.Add(new());
            Assert.That(Defer(), Is.False);
        }

        [Test]
        public void OnlyUnmixedGuardedTurnRoundsCanRunBeforeCorrection()
        {
            var state = new NetworkCombatState();
            var effects = new System.Collections.Generic.List<NetworkAreaEffect> { new() { Type = NetworkAreaEffectType.Common } };
            bool Early(bool full = false, bool enabled = true) => CombatInteractionService.ReplayCommonFirst(state, effects, full, enabled);
            Assert.That(Early(), Is.False);
            state.StillCurrent = () => true;
            Assert.That(Early(), Is.True);
            Assert.That(Early(true), Is.False);
            Assert.That(Early(enabled: false), Is.False);
            effects.Add(new NetworkAreaEffect { Type = NetworkAreaEffectType.Pit });
            Assert.That(Early(), Is.False);
            effects.RemoveAt(1);
            state.Events.Add(new());
            Assert.That(Early(), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TransitionStopsRemainingRoundWork(bool first)
        {
            string order = "";
            bool complete = CombatInteractionService.ApplyRoundAndSnapshot(first, () => order.Length == 0,
                () => order += "R", () => order += "S");
            Assert.That(complete, Is.False);
            Assert.That(order, Is.EqualTo(first ? "R" : "S"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MissingSummonDoesNotAbortEngagementsOrAreaEffects(bool full)
        {
            var lookup = A.Fake<IGameStateLookupService>();
            var logger = A.Fake<ILogger<CombatInteractionService>>();
            var service = new CombatInteractionService(logger, lookup, null, null, null, null);
            var pit = new NetworkAreaEffect { Id = "pit" };
            var snapshot = new NetworkCombatState
            {
                RoundNumber = 7,
                Units = [new NetworkUnit { Id = "spider" }],
                AreaEffects = [pit]
            };
            A.CallTo(() => lookup.GetUnitEntity("spider")).Returns(null);
            A.CallTo(() => lookup.GetAreaEffect(pit)).Returns(null);

            service.UpdateCombatState(snapshot, full);
            service.UpdateUnits(snapshot.Units, updatePosition: true);

            A.CallTo(() => lookup.GetUnitEntity("spider")).MustHaveHappenedTwiceExactly();
            A.CallTo(() => lookup.GetAreaEffect(pit)).MustHaveHappenedOnceExactly();
            Assert.That(snapshot.Units.Count, Is.EqualTo(1));
            Assert.That(Fake.GetCalls(logger), Has.None.Matches<FakeItEasy.Core.ICompletedFakeObjectCall>(
                call => call.Method.Name == "Log" && (LogLevel)call.Arguments[0] >= LogLevel.Error));
        }
    }
}
