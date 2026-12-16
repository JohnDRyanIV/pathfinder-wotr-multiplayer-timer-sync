using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker.RuleSystem.Rules.Damage;
using Microsoft.Extensions.Logging;
using WOTRMultiplayer.Entities.Units;

namespace WOTRMultiplayer.HarmonyPatches.Combat
{
    [HarmonyPatch]
    internal sealed class SpiderTrace
    {
        private static readonly BlueprintGuid Spider = BlueprintGuid.Parse("a027b1b189e95c64a9323da021bd7a9a");
        private static readonly BlueprintGuid Lifetime = BlueprintGuid.Parse("8728e884eeaa8b047be04197ecf1a0e4");
        private static readonly BlueprintGuid Exclusion = BlueprintGuid.Parse("cce3b612cf9f4dc18b0b6a2ff7232951");
        private static readonly BlueprintGuid Effect = BlueprintGuid.Parse("44469ce24e3102048bf64e14dd408cfc");
        private static readonly BlueprintGuid LastStand = BlueprintGuid.Parse("13e02bd5d2514687bf9a27eeb11b9914");
        private static readonly BlueprintGuid OnSpawn = BlueprintGuid.Parse("56f52d137c164c65a40afd0c02e0b782");
        private static readonly BlueprintGuid Diehard = BlueprintGuid.Parse("86669ce8759f9d7478565db69b8c19ad");
        private static readonly BlueprintGuid LastStandEffect = BlueprintGuid.Parse("f419534f15255be49a4f0117bc727cad");
        private static bool _enabled;

        // The life controller may poll the same dead entity every frame.
        // Preserve transitions and periodic evidence without a stack walk per poll.
        private sealed class DeathSamples
        {
            public int Count;
            public bool Final;
            public int HP;
        }
        private static readonly ConditionalWeakTable<UnitEntityData, DeathSamples> Deaths = new();

        [HarmonyPrepare]
        internal static bool Prepare()
        {
            _enabled = Environment.GetEnvironmentVariable("WOTR_TRACE_DELAYS") == "1";
            return _enabled;
        }

        private static bool IsSpider(UnitEntityData unit) =>
            _enabled && unit?.Blueprint?.AssetGuid == Spider && Main.Multiplayer?.IsActive == true;

        internal static string Kind(BlueprintGuid id) =>
            id == Lifetime ? "lifetime" : id == Exclusion ? "exclusion" : null;

        [HarmonyPatch(typeof(RuleDealDamage), nameof(RuleDealDamage.OnTrigger))]
        [HarmonyPrefix]
        internal static void DamageBefore(RuleDealDamage __instance) =>
            Recipient("before", __instance.Target, __instance);

        [HarmonyPatch(typeof(AddIncomingDamageTrigger), "CheckReduceBelowZero", typeof(RuleDealDamage))]
        [HarmonyPostfix]
        internal static void Threshold(AddIncomingDamageTrigger __instance, RuleDealDamage __0, bool __result)
        {
            if (__instance.OwnerBlueprint?.AssetGuid == Effect)
                Recipient("threshold", __0.Target, __0, __result);
        }

        [HarmonyPatch(typeof(AddIncomingDamageTrigger), "OnEventDidTrigger", typeof(RuleDealDamage))]
        [HarmonyPostfix]
        internal static void Triggered(AddIncomingDamageTrigger __instance, RuleDealDamage __0)
        {
            if (__instance.OwnerBlueprint?.AssetGuid == Effect)
                Recipient("after", __0.Target, __0);
        }

        private static void Recipient(string stage, UnitEntityData target, RuleDealDamage damage = null, bool? crossing = null)
        {
            if (!_enabled || target == null || Main.Multiplayer?.IsActive != true)
                return;
            try
            {
                var buffs = target.Buffs.Enumerable;
                Buff Find(BlueprintGuid guid) => buffs.FirstOrDefault(b => b.Blueprint?.AssetGuid == guid);
                var effect = Find(Effect);
                if (effect == null && stage == "before")
                    return;
                Main.GetLogger<SpiderTrace>().LogInformation(
                    "Clemency recipient Stage={Stage} Unit={Unit} Source={Source} Attack={Attack} HP={HP} Temp={Temp} Result={Result} Crossing={Crossing} Effect={Effect} Caster={Caster} Diehard={Diehard} LastStandEffect={LastStandEffect} Exclusion={Exclusion} LastStand={LastStand} OnSpawn={OnSpawn}",
                    stage, target.UniqueId, damage?.Initiator?.UniqueId, damage?.AttackRoll?.RuleAttackWithWeapon?.AttackNumber,
                    target.HPLeft, target.TemporaryHP, stage == "before" ? null : damage?.Result, crossing,
                    effect?.UniqueId, effect?.Context?.MaybeCaster?.UniqueId,
                    target.Descriptor.Facts.List.Any(f => f.Blueprint?.AssetGuid == Diehard),
                    Find(LastStandEffect)?.UniqueId, Find(Exclusion)?.UniqueId, Find(LastStand)?.UniqueId, Find(OnSpawn)?.UniqueId);
            }
            catch (Exception ex)
            {
                Main.GetLogger<SpiderTrace>().LogWarning("Clemency trace unavailable Stage={Stage} Error={Error}", stage, ex.GetType().Name);
            }
        }

        [HarmonyPatch(typeof(RuleSummonUnit), nameof(RuleSummonUnit.OnTrigger))]
        [HarmonyPostfix]
        internal static void Created(RuleSummonUnit __instance)
        {
            var unit = __instance.SummonedUnit;
            Record(unit, "spawn", initiator: __instance.Initiator?.UniqueId);
        }

        // Explicit Remove can overwrite the deadline before OnRemove runs.
        [HarmonyPatch(typeof(Buff), nameof(Buff.Remove))]
        [HarmonyPrefix]
        internal static void Requested(Buff __instance) => BuffEvent(__instance, "remove-request");

        [HarmonyPatch(typeof(Buff), "OnRemove")]
        [HarmonyPrefix]
        internal static void Removed(Buff __instance) => BuffEvent(__instance, "remove");

        [HarmonyPatch(typeof(Buff), "OnDeactivate")]
        [HarmonyPrefix]
        internal static void Deactivated(Buff __instance) => BuffEvent(__instance, "deactivate");

        private static void BuffEvent(Buff buff, string stage)
        {
            if (buff.Blueprint?.AssetGuid == LastStand || buff.Blueprint?.AssetGuid == OnSpawn)
                Recipient((buff.Blueprint.AssetGuid == LastStand ? "laststand-" : "onspawn-") + stage, buff.Owner?.Unit);
            if (buff.Blueprint == null || Kind(buff.Blueprint.AssetGuid) == null)
                return;

            Record(buff.Owner?.Unit, stage, buff);
        }

        internal static void Snapshot(UnitEntityData unit, NetworkUnitBuffCollection snapshot)
        {
            if (!IsSpider(unit))
                return;

            // Snapshot construction may run off the game thread. Read the mapped
            // lifetime directly, without walking live buffs or reading game time.
            var lifetime = snapshot.Buffs.FirstOrDefault(b =>
                string.Equals(b.BlueprintId, Lifetime.ToString(), StringComparison.OrdinalIgnoreCase));
            Main.GetLogger<SpiderTrace>().LogInformation(
                "Clemency spider Stage=snapshot Unit={Unit} LifetimePresent={Present} Id={Id} Left={Left}",
                unit.UniqueId, lifetime != null, lifetime?.Id, lifetime?.TimeLeft);
        }

        internal static void Record(UnitEntityData unit, string stage, Buff buff = null,
            NetworkBuff remote = null, string initiator = null)
        {
            if (!_enabled)
                return;

            try
            {
                if (!IsSpider(unit) || (buff != null && Kind(buff.Blueprint.AssetGuid) == null))
                    return;

                int polls = 0;
                if (stage == "death")
                {
                    var sample = Deaths.GetOrCreateValue(unit);
                    polls = ++sample.Count;
                    if (sample.Final == unit.State.IsFinallyDead && sample.HP == unit.HPLeft &&
                        (polls & (polls - 1)) != 0) return;
                    sample.Final = unit.State.IsFinallyDead;
                    sample.HP = unit.HPLeft;
                }
                var lifetime = unit.Buffs.Enumerable.FirstOrDefault(b => b.Blueprint?.AssetGuid == Lifetime);
                buff ??= lifetime;
                var path = stage is "spawn" or "sync-before" or "sync-after" ? null :
                    string.Join(" > ", new StackTrace(false).GetFrames()?.Skip(1).Take(16)
                        .Select(frame => frame.GetMethod())
                        .Select(method => $"{method?.DeclaringType?.Name}.{method?.Name}") ?? []);
                Main.GetLogger<SpiderTrace>().LogInformation(
                    "Clemency spider Stage={Stage} Unit={Unit} Initiator={Initiator} GameTime={GameTime} HP={HP} Life={Life} FinallyDead={FinallyDead} Buff={Buff} Id={Id} End={End} Left={Left} LifetimeEnd={LifetimeEnd} HostId={HostId} HostLeft={HostLeft} Position={Position} DeathPolls={Polls} Path={Path}",
                    stage, unit.UniqueId, initiator, Game.Instance.TimeController.GameTime, unit.HPLeft,
                    unit.State.LifeState, unit.State.IsFinallyDead, buff == null ? null : Kind(buff.Blueprint.AssetGuid),
                    buff?.UniqueId, buff?.EndTime, buff?.TimeLeft, lifetime?.EndTime, remote?.Id, remote?.TimeLeft, unit.Position.ToString("F4"), polls, path);
            }
            catch (Exception ex)
            {
                // A partially disposed entity must not interrupt the original game call.
                Main.GetLogger<SpiderTrace>().LogWarning("Spider trace unavailable Stage={Stage} Unit={Unit} Error={Error}",
                    stage, unit?.UniqueId, ex.GetType().Name);
            }
        }
    }
}
