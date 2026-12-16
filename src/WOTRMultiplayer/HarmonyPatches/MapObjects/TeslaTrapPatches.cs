using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using Kingmaker.Controllers;
using WOTRMultiplayer.HarmonyPatches.GameInstance;
using Kingmaker.Designers.EventConditionActionSystem.Actions;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.Designers.EventConditionActionSystem.Evaluators;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Utility;
using Microsoft.Extensions.Logging;

namespace WOTRMultiplayer.HarmonyPatches.MapObjects
{
    [HarmonyPatch]
    public class TeslaTrapPatches
    {
        // Serialized TargetPoint.Unit names in KohhDungeon/TeslaTrap[1-4]/CommandAction1.
        internal static bool IsTeslaTarget(string name) => name is
            "$RandomPartyUnit$313f1f7b-0fe1-41c1-a8cb-ba2a3d2cc2a2" or
            "$RandomPartyUnit$51f14816-2d74-48cb-80e9-7db0acc33eef" or
            "$RandomPartyUnit$b7115ffd-37f7-4c02-af64-c66d6f78fb05" or
            "$RandomPartyUnit$6d6052aa-4e47-4aac-a934-4e0351d0eb41";

        [HarmonyPatch(typeof(RandomPartyUnit), "GetValueInternal")]
        [HarmonyTranspiler]
        internal static IEnumerable<CodeInstruction> ReplaceRandomChoice(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            Func<IList<UnitEntityData>, UnitEntityData> random = LinqExtensions.Random;
            var index = code.FindIndex(i => i.Calls(random.Method));
            if (index < 0 || code.FindLastIndex(i => i.Calls(random.Method)) != index)
            {
                Main.GetLogger<TeslaTrapPatches>().LogError("Tesla targeting patch skipped: unexpected RandomPartyUnit IL");
                return code;
            }

            // The game has already filtered the party and handled an empty list.
            // Preserve labels on the first instruction and the original fallback after the call.
            code[index].opcode = OpCodes.Ldarg_0;
            code[index].operand = null;
            code.Insert(index + 1, new CodeInstruction(OpCodes.Call,
                AccessTools.Method(typeof(TeslaTrapPatches), nameof(SelectTarget))));
            return code;
        }

        [HarmonyPatch(typeof(TrapCastSpell), nameof(TrapCastSpell.RunAction))]
        [HarmonyTranspiler]
        internal static IEnumerable<CodeInstruction> CaptureCast(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var ctor = AccessTools.Constructor(typeof(RuleCastSpell), [typeof(AbilityData), typeof(TargetWrapper)]);
            var index = code.FindIndex(i => i.opcode == OpCodes.Newobj && Equals(i.operand, ctor));
            if (index < 0 || code.Count(i => i.opcode == OpCodes.Newobj && Equals(i.operand, ctor)) != 1)
            {
                Main.GetLogger<TeslaTrapPatches>().LogError("Tesla cast patch skipped: unexpected TrapCastSpell IL");
                return code;
            }

            // Keep the original RuleCastSpell on the stack for Rulebook.Trigger.
            code.InsertRange(index + 1, [
                new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(TeslaTrapPatches), nameof(RegisterCast)))
            ]);
            return code;
        }

        private static void RegisterCast(RuleCastSpell cast, TrapCastSpell action)
        {
            if (!Main.Multiplayer.IsActive || CutsceneController.Skipping || cast.Context == null)
                return;

            var id = action.TargetPoint is UnitPosition { Unit: RandomPartyUnit unit } && IsTeslaTarget(unit.name)
                ? unit.name : CutscenePatches.TrapActionId(action);
            if (id != null)
                Main.Multiplayer.RegisterEnvironmentalCast(cast.Context, id, action.Spell.AssetGuid.ToString());
        }

        internal static T[] OrderCandidates<T>(IEnumerable<T> candidates, Func<T, string> id)
            => candidates.OrderBy(id, StringComparer.Ordinal).ToArray();

        private static UnitEntityData SelectTarget(IList<UnitEntityData> candidates, RandomPartyUnit evaluator)
        {
            if (!Main.Multiplayer.IsActive || CutsceneController.Skipping)
                return candidates.Random();

            var id = IsTeslaTarget(evaluator.name) ? "TeslaAim:" + evaluator.name : CutscenePatches.TrapActionId(evaluator);
            if (id == null)
                return candidates.Random();

            var choice = Main.Multiplayer.SelectEnvironmentalTrack(id, candidates.Count);
            if (!choice.HasValue)
                return candidates.Random();

            var ordered = OrderCandidates(candidates, unit => unit.UniqueId);
            var target = ordered[choice.Value.Index];
            if (Environment.GetEnvironmentVariable("WOTR_TRACE_DELAYS") == "1")
            {
                var point = target.Position;
                Main.GetLogger<TeslaTrapPatches>().LogInformation(
                    "Trap aim {Evaluator} activation {Sequence} candidates {Candidates} target {UnitId} position ({X},{Y},{Z})",
                    id, choice.Value.Sequence, string.Join(",", ordered.Select(u => u.UniqueId)),
                    target.UniqueId, point.x, point.y, point.z);
            }
            return target;
        }
    }
}
