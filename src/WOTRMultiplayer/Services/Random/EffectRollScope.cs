using System;
using Kingmaker.UnitLogic.Mechanics;
using WOTRMultiplayer.Entities.Rolls;

namespace WOTRMultiplayer.Services.Random
{
    // Only synchronous rules belonging to this effect use its stream. An attack
    // or a second spell triggered inside the callback keeps its own roll owner.
    internal sealed class EffectRollScope : IDisposable
    {
        internal const SeedKind Seeds = SeedKind.Session | SeedKind.LoadedSaveSeed | SeedKind.AreaSeed;
        [ThreadStatic] private static EffectRollScope _current;
        private readonly EffectRollScope _previous = _current;
        private readonly MechanicsContext _context;
        private readonly string _pitUnit;
        private readonly string _entryUnit;
        private readonly string _key;

        internal EffectRollScope(MechanicsContext context, string effectId, string phase, string pitUnit = null)
            : this(context, effectId, phase, pitUnit, null) { }

        internal EffectRollScope(MechanicsContext context, string effectId, string phase, string pitUnit, string entryUnit)
        {
            _context = context;
            _pitUnit = pitUnit;
            _entryUnit = entryUnit;
            _key = $"Effect:{effectId}:{phase}";
            _current = this;
        }

        // A newly spawned unit can cross a script zone before joining initiative.
        // Only its own synchronous activation has this exact context and owner.
        internal static bool IsEntryDamage(string initiator, string target, MechanicsContext context)
        {
            var scope = _current;
            return scope?._entryUnit != null && scope._entryUnit == initiator && initiator == target &&
                context != null && ReferenceEquals(scope._context, context);
        }

        internal static string KeyFor(NetworkDiceRollBase roll, MechanicsContext context)
        {
            var scope = _current;
            if (scope == null)
                return null;

            if (roll is SkillCheckRoll && scope._pitUnit != null && scope._pitUnit == roll.InitiatorId)
                return scope._key;

            if (roll is not (SavingThrowRoll or SpellResistanceCheckRoll or AbilityDamageRoll))
                return null;

            // Action lists may create a child mechanics context for a target.
            for (var i = 0; context != null && i < 16; i++, context = context.ParentContext)
            {
                if (ReferenceEquals(context, scope._context))
                    return scope._key;
                if (context is Kingmaker.UnitLogic.Abilities.AbilityExecutionContext)
                    break;
            }
            return null;
        }

        public void Dispose() => _current = _previous;
    }
}
