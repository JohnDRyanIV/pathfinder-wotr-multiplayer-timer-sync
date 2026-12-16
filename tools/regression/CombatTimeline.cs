// Installed only in disposable paired Acture workers. No mutation, RNG or extra ticks.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using WotR.Testing.Offline;

namespace WotR.Testing.BattleTests
{
    internal static class CombatTimeline
    {
        static UnitEntityData[] units;
        static AreaEffectEntityData area;
        static string path;
        static int sequence;
        static readonly object writer = new object();
        static readonly FieldInfo members = AccessTools.Field(typeof(AreaEffectEntityData), "m_UnitsInside");
        static readonly FieldInfo reference = AccessTools.Field(members.FieldType.GetGenericArguments()[0], "Reference");
        static readonly PropertyInfo id = AccessTools.Property(reference.FieldType, "UniqueId");

        // Read the same raw references as GameProfile. Resolving them or
        // enumerating InGameUnitsInside would filter unavailable targets.
        static string Members()
        {
            if (area == null || members.GetValue(area) is not IEnumerable list) return "-";
            return area.UniqueId + "[" + string.Join(",", list.Cast<object>()
                .Select(x => (string)id.GetValue(reference.GetValue(x)))) + "]";
        }

        static readonly FieldInfo created = AccessTools.Field(typeof(AreaEffectEntityData), "m_CreationTime");
        static readonly FieldInfo duration = AccessTools.Field(typeof(AreaEffectEntityData), "m_Duration");
        static readonly FieldInfo round = AccessTools.Field(typeof(AreaEffectEntityData), "m_TimeToNextRound");

        static string Lifetime(long now)
        {
            if (area == null || !(duration.GetValue(area) is TimeSpan span)) return "";
            long origin = ((TimeSpan)created.GetValue(area)).Ticks;
            return FormattableString.Invariant($" origin={origin} duration={span.Ticks} left={origin+span.Ticks-now} round={round.GetValue(area)}");
        }

        static void Boundary(MethodBase __originalMethod) => Record(__originalMethod.Name);

        static string State(UnitEntityData u)
        {
            var p = u.Position;
            var prone = u.State.Prone;
            return FormattableString.Invariant($"{u.UniqueId} xyz={p.x:R},{p.y:R},{p.z:R} hp={u.HPLeft} life={u.State.LifeState} inCombat={u.IsInCombat} prone={prone.Active}/{prone.ShouldBeActive}/{prone.Duration.Ticks}");
        }

        static void Record(string phase, UnitEntityData unit = null, string detail = "")
        {
            if (unit != null && !units.Contains(unit)) return;
            var now = Game.Instance.TimeController.GameTime.Ticks;
            var line = $"{now} {phase} {detail} {Members()} " +
                (unit == null ? "" : State(unit)) + Lifetime(now) + Environment.NewLine;
            lock (writer) File.AppendAllText(path, $"{++sequence} " + line);
        }

        static readonly FieldInfo outgoing = AccessTools.Field(typeof(Kingmaker.Controllers.Combat.UnitCombatState), "m_EngagedUnits");

        static void Relationships(string phase)
        {
            var now = Game.Instance.TimeController.GameTime;
            foreach (var source in units)
            {
                if (source.CombatState == null) continue;
                var edges = (System.Collections.Generic.Dictionary<UnitEntityData,TimeSpan>)outgoing.GetValue(source.CombatState);
                Record(phase, source, "ages=" + string.Join(",", edges.Select(pair =>
                    pair.Key.UniqueId + "/" + (now - pair.Value).Ticks)));
            }
        }

        static void Restored() => Relationships("restored");

        static void Snapshot(MethodBase __originalMethod)
        {
            Relationships("edges-" + __originalMethod.Name);
            foreach (var u in units)
                Record(__originalMethod.Name, u, "buffs=" + string.Join(",", u.Buffs.Enumerable
                    .Select(b => b.Blueprint.AssetGuid.ToString()).OrderBy(x => x, StringComparer.Ordinal)));
        }

        static void Compare(string phase) => Record("before-correction", detail: phase);

        static void Position(UnitEntityData __instance) => Record("position", __instance);

        static void BeforeLife(UnitEntityData __0, UnitLifeState __1, out bool __state)
        {
            __state = __0.State.LifeState != __1;
            if (__state) Record("life-before", __0, __1.ToString());
        }
        static void AfterLife(UnitEntityData __0, bool __state)
        {
            if (__state) Record("life-after", __0);
        }

        static void Prone(ProneState __instance, MethodBase __originalMethod, bool __0)
        {
            var u = units.FirstOrDefault(x => ReferenceEquals(x.State.Prone, __instance));
            if (u == null || (__originalMethod.Name == "set_Active" ? __instance.Active : __instance.ShouldBeActive) == __0)
                return;
            Record("prone-before", u, __originalMethod.Name + "=" + __0);
        }

        // Tiny property setters may already have been inlined by Mono.
        static void BeforeProneTick(UnitEntityData __0, out bool __state) => __state = __0.State.Prone.Active;
        static void AfterProneTick(UnitEntityData __0, bool __state)
        {
            if (__state != __0.State.Prone.Active) Record("prone-controller", __0);
        }

        static void Fact(Buff __instance, MethodBase __originalMethod)
        {
            var u = __instance.Owner?.Unit;
            if (u == null) return;
            Record(__originalMethod.Name, u, __instance.Blueprint.AssetGuid + "/" + __instance.UniqueId +
                " due=" + __instance.EndTime.Ticks);
            if (__originalMethod.Name == "OnRemove" && __instance.Blueprint.AssetGuid.ToString() == "24cf3deb078d3df4d92ba24b176bda97")
                Record("removal-stack", u, string.Join(",", new System.Diagnostics.StackTrace().GetFrames()
                    .Take(22).Select(f => f.GetMethod().DeclaringType?.Name + "." + f.GetMethod().Name)));
        }

        static void TickBuff(Buff __0, TimeSpan __1)
        {
            if (__0.Blueprint.AssetGuid.ToString() != "24cf3deb078d3df4d92ba24b176bda97") return;
            Record("service", __0.Owner.Unit, $"buff={__0.UniqueId} now={__1.Ticks} due={__0.EndTime.Ticks}");
        }

        static void Save(RuleSavingThrow __instance) => Record("save", __instance.Initiator,
            $"{__instance.Type} roll={__instance.RollResult} passed={__instance.IsPassed}");
        static void Damage(RuleDealDamage __instance) => Record("damage", __instance.Target, "amount=" + __instance.Result);

        static void Crossing(AreaEffectEntityData __1, UnitEntityData __2, MethodBase __originalMethod)
        {
            area = __1;
            Record(__originalMethod.Name, __2);
        }

        static void BeforeRound(AreaEffectEntityData __1)
        {
            area = __1;
            Record("round-request");
        }

        static void AfterRound(bool __runOriginal) => Record("round-return", detail: "executed=" + __runOriginal);

        static void BeforeUpdate(AreaEffectEntityData __instance, out string __state)
        {
            area = __instance;
            __state = Members();
        }

        static void AfterUpdate(AreaEffectEntityData __instance, string __state)
        {
            area = __instance;
            if (Members() != __state) Record("membership", detail: "was=" + __state);
        }

        internal static void Install(Harmony patch, BattleEnvironment world)
        {
            units = new[] { "mage", "a", "b", "c" }.Select(key => world.Battle.Unit(key)).ToArray();
            path = Path.Combine(Environment.GetEnvironmentVariable("PAIR_OUT"),
                Environment.GetEnvironmentVariable("PAIR_ROLE") + ".timeline");
            var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "WOTRMultiplayer");
            Type Service(string name) => mod.GetType("WOTRMultiplayer.Services.GameInteraction." + name, true);
            HarmonyMethod Hook(string name) => name == null ? null : new HarmonyMethod(typeof(CombatTimeline), name);
            void Observe(Type type, string method, string before = null, string after = null)
            {
                var target = AccessTools.Method(type, method) ?? throw new MissingMethodException(type.FullName, method);
                patch.Patch(target, prefix: Hook(before), postfix: Hook(after));
            }
            var actor = mod.GetType("WOTRMultiplayer.Services.MultiplayerActorBase", true);
            Observe(actor, "CombatStarted", nameof(Boundary));
            Observe(actor, "CombatEnded", nameof(Boundary));
            Observe(typeof(UnitEntityData), "set_Position", after: nameof(Position));
            Observe(typeof(UnitLifeController), "SetLifeState", nameof(BeforeLife), nameof(AfterLife));
            Observe(typeof(ProneState), "set_Active", nameof(Prone));
            Observe(typeof(ProneState), "set_ShouldBeActive", nameof(Prone));
            Observe(typeof(UnitProneController), "TickOnUnit", nameof(BeforeProneTick), nameof(AfterProneTick));
            Observe(typeof(BuffCollection), "TickBuff", nameof(TickBuff));
            Observe(typeof(Buff), "OnAttach", after: nameof(Fact));
            Observe(typeof(Buff), "OnRemove", nameof(Fact));
            Observe(typeof(RuleSavingThrow), "OnTrigger", after: nameof(Save));
            Observe(typeof(RuleDealDamage), "OnTrigger", after: nameof(Damage));
            Observe(typeof(BlueprintAbilityAreaEffect), "HandleUnitEnter", nameof(Crossing));
            Observe(typeof(BlueprintAbilityAreaEffect), "HandleUnitExit", nameof(Crossing));
            Observe(typeof(AbilityAreaEffectLogic), "HandleRound", nameof(BeforeRound), nameof(AfterRound));
            Observe(typeof(AreaEffectEntityData), "UpdateUnits", nameof(BeforeUpdate), nameof(AfterUpdate));
            Observe(Service("MechanicalComparison"), "Report", nameof(Compare));
            Observe(Service("CombatInteractionService"), "GetUnitsInCombat", nameof(Snapshot));
            Observe(Service("CombatInteractionService"), "UpdateUnits", nameof(Snapshot));
            Observe(Service("CombatInteractionService"), "UpdateEngagements", after: nameof(Restored));
            foreach (var unit in units) Record("initial", unit);
        }
    }
}
