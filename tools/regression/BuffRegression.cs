// Runs against the selected mod DLL and actual game buff collection in Acture Mono.
using System;
using System.Linq;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using TickExperiment;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using WotR.Testing.Offline;
using Xunit;

namespace WotR.Testing.BattleTests
{
    [Collection("battles")]
    public sealed class BuffRegression
    {
        private readonly BattleGame game;
        public BuffRegression(BattleGame fixture) => game = fixture;

        private static RuleCalculateDamage observedEntry;
        private static bool admittedEntry;

        private static bool IsAdmitted(RuleCalculateDamage damage)
        {
            var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "WOTRMultiplayer");
            var processor = mod.GetType("WOTRMultiplayer.Services.MultiplayerRollProcessor", true);
            return (bool)AccessTools.Method(processor, "IsUnjoinedEntry").Invoke(null, new object[] { damage });
        }

        private static void ObserveEntryDamage(RuleDealDamage __instance)
        {
            if (__instance.Reason.Fact?.Blueprint.AssetGuid.ToString() != "8ac5154eccfcc74438d6603ee3867dbb") return;
            observedEntry = __instance.Calculate;
            admittedEntry = IsAdmitted(observedEntry);
        }

        [Fact]
        public void UnjoinedZoneRecipientUsesOnlyItsActivationScope()
        {
            game.RequireGame();
            var scenario = new BattleScenario("early-zone") { MainCharacter = "a", Area = Guids.KenabresBurning };
            scenario.Unit("a", "party", Guids.Fighter).At(47.2f, 40, -65.2f);
            scenario.Unit("b", "enemies", Guids.Cultist).At(62, 40, -75);
            using var battle = OfflineBattle.Start(scenario, seed: 11);
            var unit = battle.Unit("b");
            Assert.False(unit.IsInCombat);
            var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "WOTRMultiplayer");
            var type = mod.GetType("WOTRMultiplayer.HarmonyPatches.Combat.ZoneEntry", true);
            var active = AccessTools.Field(type, "active");
            var previous = active.GetValue(null);
            var entry = Activator.CreateInstance(type, true);
            const string effect = "8ac5154eccfcc74438d6603ee3867dbb";
            AccessTools.Field(type, "effect").SetValue(entry, effect);
            AccessTools.Field(type, "unit").SetValue(entry, unit);
            AccessTools.Field(type, "zone").SetValue(entry, "eee9b8a9f5d98884ca9d0d6dce86fc6b");
            var hook = new Harmony("dev.paired.zone-damage");
            var method = AccessTools.Method(typeof(RuleDealDamage), "OnTrigger");
            try
            {
                hook.Patch(method, postfix:new HarmonyMethod(typeof(BuffRegression), nameof(ObserveEntryDamage)));
                active.SetValue(null, entry);
                var buff = OfflineGame.Blueprint<BlueprintBuff>(effect);
                RuleScope.Run("early entry", () => unit.AddBuff(buff, unit, TimeSpan.FromSeconds(6)));
                Assert.NotNull(observedEntry);
                Assert.True(admittedEntry);
                Assert.False(IsAdmitted(observedEntry));
            }
            finally
            {
                active.SetValue(null, previous);
                hook.Unpatch(method, HarmonyPatchType.Postfix, hook.Id);
                observedEntry = null;
                admittedEntry = false;
            }
        }

        [Fact]
        public void NativeZonePairRecognizesPermanentSelfBuff()
        {
            game.RequireGame();
            var bp = OfflineGame.Blueprint<Kingmaker.Blueprints.Area.BlueprintScriptZone>("eee9b8a9f5d98884ca9d0d6dce86fc6b");
            var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "WOTRMultiplayer");
            var effect = AccessTools.Method(mod.GetType("WOTRMultiplayer.HarmonyPatches.Combat.ZoneEntry", true), "EntryEffect");
            Assert.Null(effect.Invoke(null, new object[] { null }));
            Assert.Equal("8ac5154eccfcc74438d6603ee3867dbb", (string)effect.Invoke(null, new object[] { bp }));
        }

        private static readonly System.Collections.Generic.List<UnitEntityData> departures = new();

        private static bool ObserveDeparture(UnitEntityData __0)
        {
            departures.Add(__0);
            return false; // Stop before a command can be queued in the offline fixture.
        }

        [Fact]
        public void RetiredViewDoesNotAbortRealEngagementScan()
        {
            game.RequireGame();
            var scenario = new BattleScenario("retired-scan") { MainCharacter = "a", Area = Guids.KenabresBurning };
            scenario.Unit("a", "party", Guids.Fighter).At(47.2f, 40, -65.2f);
            scenario.Unit("b", "enemies", Guids.Cultist).At(52, 40, -68);
            scenario.Unit("c", "enemies", Guids.Cultist).At(62, 40, -75);
            using var battle = OfflineBattle.Start(scenario, seed: 11);
            var actor = battle.Unit("a");
            var retired = battle.Unit("b");
            var live = battle.Unit("c");
            var controller = typeof(Kingmaker.Controllers.Combat.UnitCombatEngagementController);
            var tick = AccessTools.Method(controller, "TickUnit");
            var disengage = AccessTools.Method(actor.CombatState.GetType(), "Disengage");
            void Visit() => tick.Invoke(Activator.CreateInstance(controller), new object[] { actor });
            var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "WOTRMultiplayer");
            var clean = AccessTools.Method(mod.GetType("WOTRMultiplayer.HarmonyPatches.Combat.RetiredEngagements", true), "RemoveRetired");
            var edges = (IDictionary)AccessTools.Field(actor.CombatState.GetType(), "m_EngagedUnits").GetValue(actor.CombatState);
            var disposed = AccessTools.PropertySetter(typeof(Kingmaker.EntitySystem.EntityDataBase), "IsDisposed");
            var view = AccessTools.Field(typeof(Kingmaker.EntitySystem.EntityDataBase), "<View>k__BackingField");
            var previous = view.GetValue(retired);
            var hook = new Harmony("dev.paired.retired-scan");
            try
            {
                hook.Patch(disengage, prefix:new HarmonyMethod(typeof(BuffRegression), nameof(ObserveDeparture)));
                edges[retired] = edges[live] = TimeSpan.Zero;
                view.SetValue(retired, null);
                disposed.Invoke(retired, new object[] { true });
                var error = Assert.Throws<TargetInvocationException>(Visit);
                Assert.IsType<NullReferenceException>(error.InnerException);
                Assert.Contains("IsAttackOfOpportunityReach", error.InnerException.StackTrace);
                Assert.Empty(departures);
                clean.Invoke(null, new object[] { actor });
                Visit();
                Assert.Same(live, Assert.Single(departures));
            }
            finally
            {
                hook.Unpatch(disengage, HarmonyPatchType.Prefix, hook.Id);
                disposed.Invoke(retired, new object[] { false });
                view.SetValue(retired, previous);
                edges.Clear();
                departures.Clear();
            }
        }

        [Fact]
        public void RetiredEdgesLeaveLiveTargetsAndHistoryIntact()
        {
            game.RequireGame();
            var scenario = new BattleScenario("retired-edges") { MainCharacter = "a", Area = Guids.KenabresBurning };
            scenario.Unit("a", "party", Guids.Fighter).At(47.2f, 40, -65.2f);
            scenario.Unit("b", "enemies", Guids.Cultist).At(52, 40, -68);
            scenario.Unit("c", "enemies", Guids.Cultist).At(53, 40, -68);
            using var battle = OfflineBattle.Start(scenario, seed: 11);
            var actor = battle.Unit("a");
            var stale = battle.Unit("b");
            var live = battle.Unit("c");
            IDictionary Edges(UnitEntityData u, string field) =>
                (IDictionary)AccessTools.Field(u.CombatState.GetType(), field).GetValue(u.CombatState);
            var outgoing = Edges(actor, "m_EngagedUnits");
            var incoming = Edges(stale, "m_EngagedBy");
            var keep = Edges(live, "m_EngagedBy");
            outgoing[stale] = incoming[actor] = TimeSpan.Zero;
            outgoing[live] = keep[actor] = TimeSpan.FromSeconds(3);
            actor.CombatState.DisengageAttackTargets.Add(live);
            var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "WOTRMultiplayer");
            var clean = AccessTools.Method(mod.GetType("WOTRMultiplayer.HarmonyPatches.Combat.RetiredEngagements", true), "RemoveRetired");
            void Scan() => clean.Invoke(null, new object[] { actor });
            var disposed = AccessTools.PropertySetter(typeof(Kingmaker.EntitySystem.EntityDataBase), "IsDisposed");
            Assert.NotNull(disposed);
            var view = AccessTools.Field(typeof(Kingmaker.EntitySystem.EntityDataBase), "<View>k__BackingField");
            var previous = view.GetValue(stale);
            try
            {
                view.SetValue(stale, null);
                Scan();
                Assert.True(outgoing.Contains(stale)); // Temporary view loss is insufficient.
                disposed.Invoke(stale, new object[] { true });
                Scan();
                Scan();
                Assert.False(outgoing.Contains(stale));
                Assert.False(incoming.Contains(actor));
                Assert.Equal(TimeSpan.FromSeconds(3), outgoing[live]);
                Assert.Equal(TimeSpan.FromSeconds(3), keep[actor]);
                Assert.Same(live, actor.CombatState.DisengageAttackTargets.Single());
            }
            finally
            {
                disposed.Invoke(stale, new object[] { false });
                view.SetValue(stale, previous);
                outgoing.Clear();
                incoming.Clear();
                keep.Clear();
                actor.CombatState.DisengageAttackTargets.Clear();
            }
        }

        private static int requestedOpportunities;
        private static bool CountRequest()
        {
            requestedOpportunities++;
            return false; // Observe native admission, never queue a real combat command here.
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SnapshotReplayDoesNotReopenAnAlreadyConsumedDeparture(bool preserve)
        {
            game.RequireGame();
            var scenario = new BattleScenario("history-replay") { MainCharacter = "a", Area = Guids.KenabresBurning };
            scenario.Unit("a", "party", Guids.Fighter).At(47.2f, 40, -65.2f);
            scenario.Unit("b", "enemies", Guids.Cultist).At(62, 40, -75);
            using var battle = OfflineBattle.Start(scenario, seed: 11);
            var actor = battle.Unit("a");
            var target = battle.Unit("b");
            AccessTools.PropertySetter(typeof(UnitEntityData), "PreviousPosition").Invoke(actor, new object[] { actor.Position });
            Assert.False(actor.HasMotionThisTick);
            var state = actor.CombatState;
            var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "WOTRMultiplayer");
            var reset = AccessTools.Method(mod.GetType("WOTRMultiplayer.Services.GameInteraction.CombatInteractionService",true), "ResetEngagements");
            var tick = AccessTools.Method(typeof(Kingmaker.Controllers.Combat.UnitCombatEngagementController), "TickUnit");
            var controller = Activator.CreateInstance(tick.DeclaringType);
            var opportunity = AccessTools.Method(state.GetType(), "AttackOfOpportunity");
            var hook = new Harmony("dev.paired.history-replay");
            void RestoreAndVisit()
            {
                reset.Invoke(null, new object[] { state, preserve });
                reset.Invoke(null, new object[] { target.CombatState, preserve });
                state.Engage(target);
                tick.Invoke(controller, new object[] { actor });
            }
            try
            {
                hook.Patch(opportunity, prefix:new HarmonyMethod(typeof(BuffRegression), nameof(CountRequest)));
                state.DisengageAttackTargets.Add(target);
                RestoreAndVisit();
                RestoreAndVisit();
                Assert.Equal(preserve ? 0 : 2, requestedOpportunities);
                int start = requestedOpportunities;
                state.DisengageAttackTargets.Clear();
                RestoreAndVisit();
                Assert.Equal(start + 1, requestedOpportunities);
            }
            finally
            {
                hook.Unpatch(opportunity, HarmonyPatchType.Prefix, hook.Id);
                requestedOpportunities = 0;
                state.DisengageAttackTargets.Clear();
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void EngagementRefreshKeepsNativeHistoryOnlyWhenRequested(bool preserve)
        {
            game.RequireGame();
            var scenario = new BattleScenario("disengage-history") { MainCharacter = "a", Area = Guids.KenabresBurning };
            scenario.Unit("a", "party", Guids.Fighter).At(47.2f, 40, -65.2f);
            scenario.Unit("b", "enemies", Guids.Cultist).At(52, 40, -68);
            using var battle = OfflineBattle.Start(scenario, seed: 11);
            var attacker = battle.Unit("a");
            // A freshly placed offline unit still has its spawn displacement.
            AccessTools.PropertySetter(typeof(UnitEntityData), "PreviousPosition").Invoke(attacker, new object[] { attacker.Position });
            Assert.False(attacker.HasMotionThisTick);
            var state = attacker.CombatState;
            var target = battle.Unit("b");
            var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "WOTRMultiplayer");
            var reset = AccessTools.Method(mod.GetType("WOTRMultiplayer.Services.GameInteraction.CombatInteractionService",true),
                "ResetEngagements");
            var outgoing = (IDictionary)AccessTools.Field(state.GetType(), "m_EngagedUnits").GetValue(state);
            var incoming = (IDictionary)AccessTools.Field(state.GetType(), "m_EngagedBy").GetValue(state);
            var shouldAttack = AccessTools.Method(state.GetType(), "ShouldAttackOnDisengage");
            Assert.Empty(state.DisengageAttackTargets);
            state.DisengageAttackTargets.Add(target);
            for (int n=0; n<2; ++n)
            {
                outgoing[target] = TimeSpan.Zero;
                incoming[target] = TimeSpan.Zero;
                reset.Invoke(null,new object[]{state,preserve});
                Assert.Empty(outgoing);
                Assert.Empty(incoming);
                Assert.Equal(preserve ? 1 : 0,state.DisengageAttackTargets.Count);
                if (preserve) Assert.Same(target,state.DisengageAttackTargets.Single());
            }
            outgoing[target] = TimeSpan.Zero;
            bool Eligible() => (bool)shouldAttack.Invoke(state, new object[] { target, false });
            Assert.Equal(!preserve, Eligible());
            var bypass = attacker.Descriptor.State.Features.DuelistNoRetreat;
            bypass.Retain();
            try { Assert.True(Eligible()); }
            finally { bypass.Release(); }
            Assert.Equal(!preserve, Eligible());
            // Model the history clear performed by native Prepare on the next turn.
            state.DisengageAttackTargets.Clear();
            Assert.True(Eligible());
            outgoing.Clear();
            state.DisengageAttackTargets.Clear();
        }

        private static AreaEffectEntityData cadenceArea;
        private static int calls;
        private static int spawnRequests;
        private static bool ObserveSpawn()
        {
            spawnRequests++;
            return false; // no Unity summon assets in an offline battle
        }
        private static bool Pulse(AreaEffectEntityData __1)
        {
            if (!ReferenceEquals(__1, cadenceArea)) return true;
            calls++;
            return false; // count native dispatch, never run a detached blueprint
        }

        private static bool ForceInside(ref bool __result) { __result = true; return false; }
        private static bool ObserveMove() { moveCalls++; return false; }
        private static int moveCalls;

        [Fact]
        public void SnapshotPreservesNativeAreaMovementOnlyForContinuousMembers()
        {
            game.RequireGame();
            var scenario = new BattleScenario("area-motion") { MainCharacter = "a", Area = Guids.KenabresBurning };
            scenario.Unit("a", "party", Guids.Fighter).At(47.2f, 40, -65.2f);
            scenario.Unit("b", "enemies", Guids.Cultist).At(52, 40, -68);
            using var battle = OfflineBattle.Start(scenario, seed: 11);
            var actor = battle.Unit("a");
            var other = battle.Unit("b");
            var type = typeof(AreaEffectEntityData);
            var area = (AreaEffectEntityData)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
            AccessTools.Field(type, "m_Blueprint").SetValue(area,
                OfflineGame.Blueprint<BlueprintAbilityAreaEffect>("b21bc337e2beaa74b8823570cd45d6dd"));
            var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "WOTRMultiplayer");
            var apply = AccessTools.Method(mod.GetType("WOTRMultiplayer.Services.GameInteraction.CombatInteractionService", true), "ApplyAreaMembership");
            void Sync(bool keep, params UnitEntityData[] units) => apply.Invoke(null, new object[] { area, units, keep });
            var previous = AccessTools.Field(typeof(UnitEntityData), "<PreviousPosition>k__BackingField");
            var saved = previous.GetValue(actor);
            var update = AccessTools.Method(type, "UpdateUnit");
            void Step(float meters)
            {
                previous.SetValue(actor, actor.Position - UnityEngine.Vector3.right * meters);
                update.Invoke(area, new object[] { actor });
            }
            var hook = new Harmony("dev.paired.area-motion");
            try
            {
                hook.Patch(AccessTools.Method(type, "ShouldUnitBeInside"), prefix:new HarmonyMethod(typeof(BuffRegression), nameof(ForceInside)));
                hook.Patch(AccessTools.Method(typeof(BlueprintAbilityAreaEffect), "HandleUnitMove"), prefix:new HarmonyMethod(typeof(BuffRegression), nameof(ObserveMove)));
                foreach (var mode in new[] { "native", "reset", "keep", "reenter" })
                {
                    moveCalls = 0;
                    Sync(false, actor, other);
                    Step(1f);
                    Assert.Equal(0, moveCalls);
                    if (mode == "reenter") Sync(true, other);
                    if (mode != "native") Sync(mode != "reset", other, actor);
                    Step(.6f);
                    int expected = mode == "native" || mode == "keep" ? 1 : 0;
                    Assert.Equal(expected, moveCalls);
                    Step(.1f);
                    Assert.Equal(expected, moveCalls);
                }
            }
            finally
            {
                hook.UnpatchAll(hook.Id);
                previous.SetValue(actor, saved);
            }
        }

        [Fact]
        public void ExplorationCadenceServicesEveryRound()
        {
            game.RequireGame();
            var type = typeof(AreaEffectEntityData);
            var patch = new Harmony("dev.paired.cadence");
            try
            {
                var blueprint = OfflineGame.Blueprint<BlueprintAbilityAreaEffect>("b21bc337e2beaa74b8823570cd45d6dd");
                cadenceArea = (AreaEffectEntityData)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
                AccessTools.Field(type, "m_Blueprint").SetValue(cadenceArea, blueprint);
                var timer = AccessTools.Field(type, "m_TimeToNextRound");
                var advance = AccessTools.Method(type, "HandleTimeChanged");
                patch.Patch(AccessTools.Method(typeof(BlueprintAbilityAreaEffect), "HandleRound"),
                    prefix:new HarmonyMethod(typeof(BuffRegression), nameof(Pulse)));
                for (int phase = 0; phase < 78; phase++)
                {
                    calls = 0;
                    timer.SetValue(cadenceArea, 6f);
                    for (int n = 0; n < 156; n++)
                    {
                        advance.Invoke(cadenceArea, new object[] { ExplorationPace.Duration(phase+n)/1000f });
                        Assert.Equal((n+1)/78, calls);
                    }
                    Assert.Equal(12000, ExplorationPace.Due(phase+156)-ExplorationPace.Due(phase));
                }
                foreach (int ms in new[] { 75, 80 })
                {
                    calls = 0;
                    timer.SetValue(cadenceArea, 6f);
                    for (int n = 0; n < 6000/ms; n++) advance.Invoke(cadenceArea, new object[] { ms/1000f });
                    Assert.Equal(0, calls);
                    advance.Invoke(cadenceArea, new object[] { ms/1000f });
                    Assert.Equal(1, calls);
                }
            }
            finally { patch.UnpatchAll(patch.Id); cadenceArea = null; }
        }

        private const string Defensive = "6ffd93355fb3bcf4592a5d976b1d32a9";
        private static int rejections;

        private static void RejectDefensive(RuleCanApplyBuff __instance)
        {
            if (__instance.Blueprint.AssetGuid.ToString() != Defensive) return;
            rejections++;
            __instance.CanApply = false;
        }

        private static object Service()
        {
            var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "WOTRMultiplayer");
            var provider = (IServiceProvider)mod.GetType("WOTRMultiplayer.Main").GetProperty("ServiceProvider").GetValue(null);
            return provider.GetService(mod.GetType("WOTRMultiplayer.Abstractions.GameInteraction.IBuffInteractionService", true));
        }

        [Theory]
        [InlineData(true, false, false)]
        [InlineData(false, false, false)]
        [InlineData(false, true, false)]
        [InlineData(false, false, true)]
        public void RecreateDefensive(bool reject, bool permanent, bool missingCaster)
        {
            game.RequireGame();
            var scenario = new BattleScenario("rejection") { MainCharacter = "a", Area = Guids.KenabresBurning };
            scenario.Unit("a", "party", Guids.Fighter).At(47.2f, 40, -65.2f);
            scenario.Unit("b", "enemies", Guids.Cultist).At(52, 40, -68);
            using var battle = OfflineBattle.Start(scenario, seed: 11);
            var unit = battle.Unit("a");
            var service = Service();
            var snapshot = service.GetType().GetMethod("GetUnitBuffs").Invoke(service, new object[] { unit });
            var list = (IList)snapshot.GetType().GetProperty("Buffs").GetValue(snapshot);
            var type = list.GetType().GetGenericArguments().Single();
            var request = Activator.CreateInstance(type);
            type.GetProperty("BlueprintId").SetValue(request, Defensive);
            type.GetProperty("CasterId").SetValue(request, missingCaster ? "missing-caster" : unit.UniqueId);
            type.GetProperty("IsPermanent").SetValue(request, permanent);
            type.GetProperty("TimeLeft").SetValue(request, permanent ? TimeSpan.MaxValue : TimeSpan.FromSeconds(6));
            type.GetProperty("NextTickTime").SetValue(request, TimeSpan.MaxValue);
            type.GetProperty("Rank").SetValue(request, 1);
            list.Add(request);
            var original = unit.Buffs.Enumerable.ToArray();
            var patch = new Harmony("paired.offline.rejectbuff");
            rejections = 0;
            try
            {
                if (reject)
                    patch.Patch(AccessTools.Method(typeof(RuleCanApplyBuff), "OnTrigger"),
                        postfix: new HarmonyMethod(typeof(BuffRegression), nameof(RejectDefensive)));
                RuleScope.Run("defensive recreation", () => service.GetType().GetMethod("UpdateUnitBuffs")
                    .Invoke(service, new[] { unit, snapshot }));
                Assert.Equal(reject ? 1 : 0, rejections);
                if (reject || missingCaster)
                {
                    Assert.Equal(original, unit.Buffs.Enumerable.ToArray());
                    return;
                }
                var created = Assert.Single(unit.Buffs.Enumerable, b => b.Blueprint.AssetGuid.ToString() == Defensive);
                Assert.Null(created.Context.ParentContext);
                Assert.Same(unit, created.Context.MaybeCaster);
                Assert.Equal(permanent, created.IsPermanent);
                Assert.Equal(permanent ? TimeSpan.MaxValue : TimeSpan.FromSeconds(6), created.TimeLeft);
            }
            finally { patch.UnpatchAll(patch.Id); }
        }

        [Fact]
        public void PrecombatBuffKeepsItsOriginalDeadlineAcrossSnapshots()
        {
            game.RequireGame();
            var scenario = new BattleScenario("prebuff") { MainCharacter = "a", Area = Guids.KenabresBurning };
            scenario.Unit("a", "party", Guids.Fighter).At(47.2f, 40, -65.2f);
            scenario.Unit("b", "enemies", Guids.Cultist).At(62, 40, -75);
            using var battle = OfflineBattle.Start(scenario, seed: 11);
            var unit = battle.Unit("a");
            Assert.False(unit.IsInCombat);
            var blueprint = OfflineGame.Blueprint<BlueprintBuff>("0e5ec4d781678234f83118df41fd27c3");
            var service = Service();
            var get = service.GetType().GetMethod("GetUnitBuffs");
            var apply = service.GetType().GetMethod("UpdateUnitBuffs");
            TimeSpan Now() => Kingmaker.Game.Instance.TimeController.GameTime;
            var deadline = Now() + TimeSpan.FromSeconds(5);
            RuleScope.Run("precombat cast", () => unit.AddBuff(blueprint, unit, TimeSpan.FromSeconds(5)));
            var original = Assert.Single(unit.Buffs.Enumerable, b => b.Blueprint == blueprint);
            var context = original.Context;
            var id = original.UniqueId;
            foreach (int elapsed in new[] { 125, 2750, 2124 })
            {
                battle.AdvanceGameTime(TimeSpan.FromMilliseconds(elapsed));
                unit.Buffs.TickBuff(original, Now());
                // Capture the current remaining duration each time. An old snapshot
                // describes a different instant and must not be reused across advances.
                var snapshot = get.Invoke(service, new object[] { unit });
                var list = (IList)snapshot.GetType().GetProperty("Buffs").GetValue(snapshot);
                Assert.Single(list.Cast<object>(), b => (string)b.GetType().GetProperty("Id").GetValue(b) == id);
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    RuleScope.Run("precombat snapshot", () => apply.Invoke(service, new[] { unit, snapshot }));
                    var current = Assert.Single(unit.Buffs.Enumerable, b => b.Blueprint == blueprint);
                    Assert.Same(original, current);
                    Assert.Equal(id, current.UniqueId);
                    Assert.Same(context, current.Context);
                    Assert.Same(unit, current.Context.MaybeCaster);
                    Assert.Equal(deadline, current.EndTime);
                    Assert.Equal(deadline - Now(), current.TimeLeft);
                }
            }
            Assert.False(unit.IsInCombat);
            Assert.Equal(TimeSpan.FromMilliseconds(1), original.TimeLeft);
            battle.AdvanceGameTime(TimeSpan.FromMilliseconds(1));
            unit.Buffs.TickBuff(original, Now());
            Assert.DoesNotContain(unit.Buffs.Enumerable, b => b.Blueprint == blueprint);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CorrectedDamageBeforeRepeatedCrossing(bool snapshotFirst)
        {
            game.RequireGame();
            var scenario = new BattleScenario("damage-order") { MainCharacter = "a", Area = Guids.KenabresBurning };
            scenario.Unit("a", "party", Guids.Fighter).WithFact("86669ce8759f9d7478565db69b8c19ad").At(47.2f, 40, -65.2f);
            scenario.Unit("b", "enemies", Guids.Cultist).At(62, 40, -75);
            using var battle = OfflineBattle.Start(scenario, seed: 11);
            var target = battle.Unit("a");
            var attacker = battle.Unit("b");
            var effect = OfflineGame.Blueprint<BlueprintBuff>("44469ce24e3102048bf64e14dd408cfc");
            var stand = OfflineGame.Blueprint<BlueprintBuff>("13e02bd5d2514687bf9a27eeb11b9914");
            var marker = OfflineGame.Blueprint<BlueprintBuff>("56f52d137c164c65a40afd0c02e0b782");
            Buff Find(BlueprintBuff bp) => target.Buffs.Enumerable.SingleOrDefault(b => b.Blueprint == bp);
            RuleScope.Run("recipient", () => target.AddBuff(effect, target, TimeSpan.FromMinutes(1)));
            void Hit(int amount) => RuleScope.Run("damage", () =>
            {
                var damage = new DirectDamage(new DiceFormula(1, DiceType.One), amount - 1);
                Assert.Equal(amount, Rulebook.Trigger(new RuleDealDamage(attacker, target, damage)).Result);
            });
            Hit(target.HPLeft);
            var original = Find(stand);
            Assert.NotNull(original);
            RuleScope.Run("recover", () => Rulebook.Trigger(new RuleHealDamage(target, target, 1)));
            if (Find(marker) != null) RuleScope.Run("reset marker", () => Find(marker).Remove());
            Assert.Equal(1, target.HPLeft);
            Assert.Null(Find(marker));

            var hook = new Harmony("dev.paired.clemency-snapshot");
            var spawn = AccessTools.Method(typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionSpawnMonster), "RunAction");
            spawnRequests = 0;
            try
            {
                hook.Patch(spawn, prefix:new HarmonyMethod(typeof(BuffRegression), nameof(ObserveSpawn)));
                // Small hits avoid killing the fixture while retaining both threshold paths.
                var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "WOTRMultiplayer");
                var provider = (IServiceProvider)mod.GetType("WOTRMultiplayer.Main").GetProperty("ServiceProvider").GetValue(null);
                var service = provider.GetService(mod.GetType("WOTRMultiplayer.Abstractions.GameInteraction.ICombatInteractionService", true));
                var health = AccessTools.Method(service.GetType(), "UpdateUnitHealth");
                var remote = Activator.CreateInstance(health.GetParameters()[1].ParameterType);
                var descriptor = remote.GetType().GetProperty("Descriptor");
                var data = Activator.CreateInstance(descriptor.PropertyType);
                data.GetType().GetProperty("Damage").SetValue(data, target.Damage + 2);
                descriptor.SetValue(remote, data);
                int calls = 0;
                Action replay = () =>
                {
                    ++calls;
                    Assert.Equal(snapshotFirst ? -1 : 1, target.HPLeft);
                    Assert.Same(original, Find(stand));
                    Hit(2);
                };
                Action correct = () => health.Invoke(service, new object[] { target, remote });
                var apply = AccessTools.Method(service.GetType(), "ApplyRoundAndSnapshot");
                Assert.True((bool)apply.Invoke(null, new object[] { !snapshotFirst, new Func<bool>(() => true), replay, correct }));
                Assert.Equal(1, calls);
                Assert.Equal(snapshotFirst ? -3 : -1, target.HPLeft);
                Assert.Equal(snapshotFirst ? 0 : 1, spawnRequests);
                Assert.Equal(!snapshotFirst, Find(marker) != null);
                var remaining = Find(stand);
                Assert.NotNull(remaining);
                Assert.Equal(snapshotFirst, ReferenceEquals(original, remaining));
                RuleScope.Run("stand expires", () => remaining.Remove());
                Assert.Equal(snapshotFirst ? 1 : 2, spawnRequests);
            }
            finally
            {
                hook.Unpatch(spawn, HarmonyPatchType.Prefix, hook.Id);
                RuleScope.Run("heal", () => Rulebook.Trigger(new RuleHealDamage(target, target, 5)));
            }
        }

        // Synthetic lifetime on a real recipient effect. No equipment, aura refresh
        // or claim that the historical missing ring children were caused by time.
        [Theory]
        [InlineData(4703, 0, true)]
        [InlineData(4703, 297, false)]
        [InlineData(5000, 0, false)]
        [InlineData(4999, 0, true)]
        [InlineData(4923, 0, true, true)]
        [InlineData(5000, 0, false, true)]
        [InlineData(5000, 0, true, true, true)]
        public void ExplorationExpiryBeforeDamage(int initialMs, int additionalMs, bool expectChildren,
            bool paced = false, bool deferLastService = false)
        {
            game.RequireGame();
            var scenario = new BattleScenario("expiry-hit") { MainCharacter = "a", Area = Guids.KenabresBurning };
            scenario.Unit("a", "party", Guids.Fighter).WithFact("86669ce8759f9d7478565db69b8c19ad").At(47.2f, 40, -65.2f);
            scenario.Unit("b", "enemies", Guids.Cultist).At(62, 40, -75);
            using var battle = OfflineBattle.Start(scenario, seed: 11);
            var target = battle.Unit("a");
            var attacker = battle.Unit("b");
            var effect = OfflineGame.Blueprint<BlueprintBuff>("44469ce24e3102048bf64e14dd408cfc");
            var stand = OfflineGame.Blueprint<BlueprintBuff>("13e02bd5d2514687bf9a27eeb11b9914");
            var marker = OfflineGame.Blueprint<BlueprintBuff>("56f52d137c164c65a40afd0c02e0b782");
            Buff Find(BlueprintBuff bp) => target.Buffs.Enumerable.SingleOrDefault(b => b.Blueprint == bp);
            TimeSpan Now() => Kingmaker.Game.Instance.TimeController.GameTime;
            var start = Now();
            RuleScope.Run("timed recipient", () => target.AddBuff(effect, target, TimeSpan.FromSeconds(5)));
            var original = Find(effect);
            Assert.NotNull(original);
            Assert.Equal(start + TimeSpan.FromSeconds(5), original.EndTime);
            // Service expiry at each actual time advance, including a possible
            // 297 ms of independent exploration before accepting the same hit.
            void Advance(int ms)
            {
                battle.AdvanceGameTime(TimeSpan.FromMilliseconds(ms));
                target.Buffs.TickBuff(original, Now());
            }
            if (paced)
            {
                // The 65th step reaches exactly five seconds. In the late
                // service control, only the crossing hit precedes TickBuff.
                for (var i = 0; ExplorationPace.Due(i) < initialMs; i++)
                {
                    int step = ExplorationPace.Duration(i);
                    if (deferLastService && ExplorationPace.Due(i+1) == initialMs)
                        battle.AdvanceGameTime(TimeSpan.FromMilliseconds(step));
                    else Advance(step);
                }
                if (deferLastService) Assert.Equal(TimeSpan.Zero, original.TimeLeft);
            }
            else Advance(initialMs);
            if (additionalMs > 0)
            {
                Assert.Same(original, Find(effect));
                Advance(additionalMs);
            }
            Assert.False(target.IsInCombat);
            Assert.Equal(start + TimeSpan.FromMilliseconds(initialMs + additionalMs), Now());
            Assert.Equal(expectChildren, Find(effect) != null);
            Assert.Null(Find(stand));
            Assert.Null(Find(marker));

            var hp = target.HPLeft;
            Assert.True(hp > 1);
            RuleScope.Run("damage at expiry boundary", () =>
            {
                var damage = new DirectDamage(new DiceFormula(1, DiceType.One), hp - 1);
                Assert.Equal(hp, Rulebook.Trigger(new RuleDealDamage(attacker, target, damage)).Result);
            });
            Assert.Equal(0, target.HPLeft);
            Assert.Equal(expectChildren, Find(stand) != null);
            Assert.Equal(expectChildren, Find(marker) != null);

            if (deferLastService)
            {
                // Restrict the probe to removal of this one parent at zero
                // HP. Record entry into the action before Unity asset lookup.
                var firstMarker = Find(marker);
                var hook = new Harmony("dev.paired.clemency-expiry");
                var spawn = AccessTools.Method(typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionSpawnMonster),
                    "RunAction");
                spawnRequests = 0;
                try
                {
                    hook.Patch(spawn, prefix:new HarmonyMethod(typeof(BuffRegression), nameof(ObserveSpawn)));
                    target.Buffs.TickBuff(original, Now());
                    Assert.Equal(1, spawnRequests);
                }
                finally { hook.Unpatch(spawn, HarmonyPatchType.Prefix, hook.Id); }
                Assert.Null(Find(effect));
                Assert.Null(Find(stand));
                Assert.NotNull(Find(marker));
                Assert.NotSame(firstMarker, Find(marker));
            }

            // Leave the fixture alive so cleanup cannot request a Unity summon asset.
            RuleScope.Run("heal before cleanup", () => Rulebook.Trigger(new RuleHealDamage(target, target, 2)));
            Assert.True(target.HPLeft > 0);
            if (expectChildren && !deferLastService)
                RuleScope.Run("remove after heal", () => Find(stand).Remove());
        }

        [Theory]
        [InlineData(false, 0)]
        [InlineData(true, 0)]
        [InlineData(false, 1)]
        [InlineData(false, 2)]
        [InlineData(false, 2, true)]
        [InlineData(false, 2, true, true)]
        [InlineData(false, 2, true, false, true)]
        [InlineData(false, 2, true, true, true)]
        [InlineData(false, 2, true, false, false, true)]
        public void PreserveStackInstances(bool removeSecond, int regeneratedIds, bool sameCaster = false,
            bool reverse = false, bool permanent = false, bool removeFirst = false)
        {
            game.RequireGame();
            var scenario = new BattleScenario("stacks") { MainCharacter = "a", Area = Guids.KenabresBurning };
            scenario.Unit("a", "party", Guids.Fighter).At(47.2f, 40, -65.2f);
            scenario.Unit("b", "enemies", Guids.Cultist).At(52, 40, -68);
            using var battle = OfflineBattle.Start(scenario, seed: 11);
            var unit = battle.Unit("a");
            var blueprint = OfflineGame.Blueprint<BlueprintBuff>("0e5ec4d781678234f83118df41fd27c3");
            var service = Service();
            var get = service.GetType().GetMethod("GetUnitBuffs");
            var apply = service.GetType().GetMethod("UpdateUnitBuffs");
            RuleScope.Run("stacked buffs", () =>
            {
                unit.AddBuff(blueprint, unit, TimeSpan.FromSeconds(12));
                unit.AddBuff(blueprint, sameCaster ? unit : battle.Unit("b"), permanent ? null : TimeSpan.FromSeconds(48));
            });
            Buff[] Stacks() => unit.Buffs.Enumerable.Where(b => b.Blueprint == blueprint).ToArray();
            var original = Stacks();
            Assert.Equal(2, original.Length);
            Assert.NotEqual(original[0].UniqueId, original[1].UniqueId);
            Assert.Equal(permanent, original[1].IsPermanent);
            Assert.Equal(sameCaster, original[0].Context.MaybeCaster == original[1].Context.MaybeCaster);
            var snapshot = get.Invoke(service, new object[] { unit });
            var list = (IList)snapshot.GetType().GetProperty("Buffs").GetValue(snapshot);
            var stacks = list.Cast<object>().Where(b => (string)b.GetType().GetProperty("BlueprintId").GetValue(b) == blueprint.AssetGuid.ToString()).ToArray();
            Assert.Equal(2, stacks.Length);
            Assert.Equal(original[0].UniqueId, stacks[0].GetType().GetProperty("Id").GetValue(stacks[0]));
            for (int i = 0; i < regeneratedIds; i++)
                stacks[1-i].GetType().GetProperty("Id").SetValue(stacks[1-i], "remote-" + i);
            if (removeSecond) list.Remove(stacks[1]);
            if (removeFirst) list.Remove(stacks[0]);
            if (reverse)
            {
                var first = list.IndexOf(stacks[0]);
                var second = list.IndexOf(stacks[1]);
                list[first] = stacks[1];
                list[second] = stacks[0];
            }
            for (int repeat = 0; repeat < 2; repeat++)
            {
                RuleScope.Run("apply snapshot", () => apply.Invoke(service, new[] { unit, snapshot }));
                Assert.Equal(removeSecond || removeFirst ? 1 : 2, Stacks().Length);
                Assert.Same(original[removeFirst ? 1 : 0], Stacks()[0]);
                if (!removeFirst) Assert.Equal(TimeSpan.FromSeconds(12), original[0].TimeLeft);
                if (!removeSecond) Assert.Equal(permanent ? TimeSpan.MaxValue : TimeSpan.FromSeconds(48), original[1].TimeLeft);
            }
        }
    }
}
