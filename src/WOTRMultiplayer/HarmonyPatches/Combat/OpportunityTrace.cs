using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Kingmaker.Controllers.Combat;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Parts;
using Microsoft.Extensions.Logging;
using UnityEngine;

namespace WOTRMultiplayer.HarmonyPatches.Combat
{
    [HarmonyPatch]
    internal class OpportunityTrace
    {
        [HarmonyPrepare]
        internal static bool Enabled() => Environment.GetEnvironmentVariable("WOTR_TRACE_AOO") == "1";

        // Guard each return site against the shipped method's preceding call. If an
        // update changes the layout, leave the original code and keep the postfixes.
        private static readonly (string call, string reason)[] AttackExits =
        [
            ("op_Implicit", "disengage immunity"),
            ("get_PreventAttacksOfOpporunityNextFrame", "position correction suppression"),
            ("get_IsDead", "target dead"),
            ("get_CanAct", "attacker cannot act or lacks opportunities"),
            ("get_ProvokeAttackOfOpportunity", "forced movement does not provoke"),
            ("CommandTargetUntargetable", "untargetable"),
            ("Get", "attacker moving or forced movement"),
            ("GetThreatHand", "no threat hand"),
            ("get_AttackOfOpportunityCount", "no remaining opportunities"),
            ("Contains", "attacker absent from target memory"),
            ("Abs", "outside allowed facing angle"),
            ("HasCondition", "target immune"),
            ("Contains", "already attacked this tick"),
            ("CheckMobility", "defensive mobility"),
            ("ForceAttackOfOpportunity", "disengage mobility")
        ];

        private static readonly (string call, string reason)[] DisengageExits =
        [
            ("get_ImmuneAttackOfOpportunityOnDisengage", "turn immunity"),
            ("get_HasMotionThisTick", "attacker moved this tick"),
            ("Contains", "already processed disengagement"),
            ("Calculate", "total concealment"),
            ("op_GreaterThan", "engagement timing")
        ];

        [HarmonyPatch(typeof(UnitCombatState), nameof(UnitCombatState.AttackOfOpportunity))]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> TraceAttack(IEnumerable<CodeInstruction> instructions, MethodBase original) =>
            TraceExits(instructions, original);

        [HarmonyPatch(typeof(UnitCombatState), nameof(UnitCombatState.ShouldAttackOnDisengage))]
        [HarmonyTranspiler]
        internal static IEnumerable<CodeInstruction> TraceExits(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var attack = original.Name == nameof(UnitCombatState.AttackOfOpportunity);
            var exits = attack ? AttackExits : DisengageExits;
            var code = instructions.ToList();
            var sites = new List<int>();
            string lastCall = null;
            for (int i = 0; i + 2 < code.Count; i++)
            {
                if (code[i].operand is MethodInfo method)
                    lastCall = method.Name;

                if (code[i].opcode != OpCodes.Ldc_I4_0 || !code[i + 1].IsStloc() ||
                    (code[i + 2].opcode != OpCodes.Leave && code[i + 2].opcode != OpCodes.Leave_S))
                    continue;

                if (sites.Count >= exits.Length || lastCall == null || !lastCall.Contains(exits[sites.Count].call))
                    return Unsupported(original, code);
                sites.Add(i);
            }

            if (sites.Count != exits.Length)
                return Unsupported(original, code);

            // Insert after the constant so incoming branches still land on it.
            // The original false value remains on the stack for the game's stloc.
            var log = AccessTools.Method(typeof(OpportunityTrace), nameof(Rejected));
            for (int i = sites.Count - 1; i >= 0; i--)
            {
                code.InsertRange(sites[i] + 1, [
                    new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                    new CodeInstruction(attack ? OpCodes.Ldarg_3 : OpCodes.Ldarg_2),
                    new CodeInstruction(OpCodes.Ldstr, original.Name + " / " + exits[i].reason),
                    new CodeInstruction(OpCodes.Call, log)
                ]);
            }
            return code;
        }

        private static List<CodeInstruction> Unsupported(MethodBase method, List<CodeInstruction> code)
        {
            var logger = Main.ServiceProvider?.GetService(typeof(ILogger<OpportunityTrace>)) as ILogger<OpportunityTrace>;
            logger?.LogWarning("AoO trace skipped for changed IL in {Method}", method.Name);
            return code;
        }

        private static void Rejected(UnitCombatState state, UnitEntityData target, bool simulate, string reason)
        {
            if (!simulate)
                Write(state.Unit, target, reason);
        }

        [HarmonyPatch(typeof(UnitCombatState), nameof(UnitCombatState.AttackOfOpportunity))]
        [HarmonyPostfix]
        private static void Attack(UnitCombatState __instance, UnitEntityData target, bool tricksterAttack,
            bool simulate, bool disengaging, bool afterDefensivelyFail, bool __result)
        {
            if (simulate)
                return;
            var kind = tricksterAttack ? "trickster" : disengaging ? "disengage" :
                afterDefensivelyFail ? "failed defensive casting" : "other";
            Write(__instance.Unit, target, kind + (__result ? " accepted" : " rejected"));
        }

        [HarmonyPatch(typeof(UnitCombatEngagementController), nameof(UnitCombatEngagementController.ForceAttackOfOpportunity))]
        [HarmonyPrefix]
        private static void Forced(UnitEntityData attacker, UnitEntityData target, bool tricksterAttack) =>
            Write(attacker, target, tricksterAttack ? "force requested (trickster)" : "force requested");

        [HarmonyPatch(typeof(UnitAttackOfOpportunity), nameof(UnitAttackOfOpportunity.OnRun))]
        [HarmonyPrefix]
        private static void Started(UnitAttackOfOpportunity __instance) =>
            Write(__instance.Executor, __instance.Target, "command started");

        [HarmonyPatch(typeof(UnitAttackOfOpportunity), nameof(UnitAttackOfOpportunity.OnAction))]
        [HarmonyPrefix]
        private static void Executing(UnitAttackOfOpportunity __instance) =>
            Write(__instance.Executor, __instance.Target, "command action entered");

        [HarmonyPatch(typeof(UnitCombatEngagementController), nameof(UnitCombatEngagementController.ProvokeAttackOfOpportunity))]
        [HarmonyPrefix]
        private static void Provoke(UnitEntityData unit) => Write(null, unit, "provoke requested");

        // Capture the actual concealment result without running Calculate a second time.
        [HarmonyPatch(typeof(UnitEngagementExtension), nameof(UnitEngagementExtension.IsEngage))]
        [HarmonyTranspiler]
        internal static IEnumerable<CodeInstruction> TraceEngagement(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var at = code.FindIndex(x => x.operand is MethodInfo m && m.DeclaringType == typeof(UnitPartConcealment)
                && m.Name == nameof(UnitPartConcealment.Calculate) && m.ReturnType == typeof(Concealment));
            if (at < 0)
                return Unsupported(original, code);
            code.InsertRange(at + 1, [
                new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldarg_3),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(OpportunityTrace), nameof(ConcealmentChecked)))
            ]);
            return code;
        }

        private static void ConcealmentChecked(Concealment result, UnitEntityData attacker, UnitEntityData target, float range)
        {
            if (attacker?.CombatState?.m_EngagedUnits?.ContainsKey(target) != (result != Concealment.Total))
                Write(attacker, target, "engagement concealment=" + result, range);
        }

        [HarmonyPatch(typeof(UnitEngagementExtension), nameof(UnitEngagementExtension.IsEngage))]
        [HarmonyPostfix]
        private static void Engagement(UnitEntityData unit, UnitEntityData enemy, bool canEngage, float threatRange, bool __result)
        {
            if (!__result && unit?.CombatState?.m_EngagedUnits?.ContainsKey(enemy) == true)
                Write(unit, enemy, canEngage ? "lost reach or concealed" : "cannot engage", threatRange);
        }

        private static void Write(UnitEntityData attacker, UnitEntityData target, string decision, float? range = null)
        {
            try
            {
                if (Main.Multiplayer?.IsActive != true || !Main.Multiplayer.IsInCombat)
                    return;
                var state = attacker?.CombatState;
                Main.GetLogger<OpportunityTrace>().LogInformation(
                    "AoO {Decision} Attacker={Attacker} Target={Target} Frame={Frame} Distance={Distance} ThreatRange={Range} Engaged={Engaged} Remaining={Remaining} Moving={Moving} TargetMoving={TargetMoving} Suppressed={Suppressed} TargetSuppressed={TargetSuppressed} AlreadyAttacked={AlreadyAttacked} Seed={Seed}",
                    decision, attacker?.UniqueId, target?.UniqueId, Time.frameCount,
                    attacker == null || target == null ? (float?)null : Vector3.Distance(attacker.Position, target.Position),
                    range, state?.m_EngagedUnits?.ContainsKey(target), state?.AttackOfOpportunityCount, attacker?.HasMotionThisTick, target?.HasMotionThisTick,
                    state?.PreventAttacksOfOpporunityNextFrame, target?.CombatState.PreventAttacksOfOpporunityNextFrame,
                    state?.DisengageAttackTargets.Contains(target), Main.Multiplayer.GetSeededContext()?.Id);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }
    }
}
