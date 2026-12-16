using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace WOTRMultiplayer.HarmonyPatches.Rolls
{
    // Owlcat's AoEDamage cache belongs to a damage action in a mechanics
    // context. The recipient which happens to fill it is not the roll owner.
    [HarmonyPatch]
    internal static class SharedAreaDamage
    {
        private sealed class Origin(string action, DiceFormula dice)
        {
            internal readonly string Action = action;
            internal readonly DiceFormula Dice = dice;
        }
        private static readonly ConditionalWeakTable<RuleDealDamage, Origin> Origins = new();

        [HarmonyPrepare]
        internal static bool Prepare() => Environment.GetEnvironmentVariable("WOTR_EXPERIMENT_SHARED_DAMAGE") == "1";

        [HarmonyTargetMethod]
        internal static MethodBase TargetMethod() => AccessTools.Method(typeof(ContextActionDealDamage), "GetDamageRule",
            [typeof(ContextActionDealDamage.DamageInfo), typeof(int).MakeByRefType()]);

        [HarmonyPostfix]
        internal static void Remember(ContextActionDealDamage __instance, ContextActionDealDamage.DamageInfo __0, RuleDealDamage __result)
        {
            if (__result == null || !__instance.IsAoE || __instance.ReadPreRolledFromSharedValue ||
                __0.PreRolledValue.HasValue || __0.CriticalModifier.HasValue || __0.Empower || __0.Maximize ||
                string.IsNullOrWhiteSpace(__instance.name) || __result.DamageBundle.First?.PreRolledValue != null)
                return;

            Origins.GetValue(__result, _ => new Origin(__instance.name, __0.Dices));
        }

        internal static string Key(RuleCalculateDamage calculation, DiceFormula dice)
        {
            if (calculation.ParentRule is not RuleDealDamage parent || !Origins.TryGetValue(parent, out var origin) ||
                dice.Rolls != origin.Dice.Rolls || dice.Dice != origin.Dice.Dice ||
                calculation.DamageBundle.Count() != 1 || calculation.Reason.Ability?.Blueprint == null)
                return null;
            return $"SharedArea/{calculation.Reason.Ability.Blueprint.AssetGuid}/{origin.Action}/{dice.Rolls}d{(int)dice.Dice}";
        }
    }
}
