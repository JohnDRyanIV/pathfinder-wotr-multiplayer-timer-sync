using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Components.AreaEffects;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Microsoft.Extensions.Logging;
using WOTRMultiplayer.Abstractions.GameInteraction;
using WOTRMultiplayer.Entities.AreaEffects;
using WOTRMultiplayer.Services.Random;
using MechanicalEvent = WOTRMultiplayer.Networking.Messages.Contracts.MechanicalEvent;

namespace WOTRMultiplayer.Services.GameInteraction
{
    // Only HandleRound -> OnRound -> InGameUnitsInside participates. Never replace
    // the live area membership or issue synthetic enter/exit notifications here.
    internal sealed class AreaRoundExecution : IDisposable
    {
        [ThreadStatic] private static AreaRoundExecution _current;
        [ThreadStatic] private static AreaRoundExecution _permit;
        private readonly AreaRoundExecution _previous = _current;
        private readonly AreaEffectEntityData _area;
        private readonly NetworkAreaEffect _capture;
        private readonly MechanicalEvent _occurrence;
        private readonly int _combatSeed;
        private readonly IEnumerable<UnitEntityData> _targets;
        private bool _enumerated;
        private int _resolved;

        internal AreaRoundExecution(AreaEffectEntityData area, NetworkAreaEffect capture)
        {
            _area = area;
            _occurrence = capture.RoundAction;
            _combatSeed = capture.RoundCombatSeed;
            _capture = capture;
            _current = this;
        }

        private AreaRoundExecution(AreaEffectEntityData area, MechanicalEvent occurrence, int combatSeed, IEnumerable<UnitEntityData> targets)
        {
            _area = area;
            _occurrence = occurrence;
            _combatSeed = combatSeed;
            _targets = targets;
        }

        internal static AbilityAreaEffectRunAction ActionFor(AreaEffectEntityData area)
        {
            // Pilot only Sirocco. Other Round lists can independently choose a
            // random inner target, even with identical outer membership.
            if (area.Blueprint.AssetGuid.ToString() != "b21bc337e2beaa74b8823570cd45d6dd")
                return null;
            var components = area.Blueprint.ComponentsArray.OfType<AbilityAreaEffectLogic>().Take(2).ToArray();
            return components.Length == 1 && components[0] is AbilityAreaEffectRunAction action &&
                action.Round.HasActions ? action : null;
        }

        internal static bool TryEnterReplay(AreaEffectEntityData area, AbilityAreaEffectLogic component, out IDisposable scope)
        {
            scope = null;
            if (_permit == null || !ReferenceEquals(_permit._area, area) || !ReferenceEquals(ActionFor(area), component))
                return false;
            scope = _current = _permit;
            _permit = null;
            return true;
        }

        internal static IEnumerable<UnitEntityData> Targets(AreaEffectEntityData area)
        {
            var scope = _current;
            if (scope == null || !ReferenceEquals(scope._area, area))
                return area.InGameUnitsInside;
            return scope.Enumerate(scope._targets ?? area.InGameUnitsInside);
        }

        internal static string Phase(int combatSeed, long sequence) =>
            FormattableString.Invariant($"HandleRound:{combatSeed}:{sequence}");

        private IEnumerable<UnitEntityData> Enumerate(IEnumerable<UnitEntityData> units)
        {
            // The native foreach runs the action list between MoveNext calls.
            // Its finally disposes both enumerators on an early exit or exception.
            using var rolls = new EffectRollScope(_area.Context, _occurrence.SourceId, Phase(_combatSeed, _occurrence.Sequence));
            foreach (var unit in units)
            {
                if (_capture != null)
                    _occurrence.Targets.Add(unit.UniqueId);
                else
                    _resolved++;
                yield return unit;
            }
            _enumerated = true;
        }

        internal static bool Replay(MechanicalEvent occurrence, int combatSeed, IGameStateLookupService lookup, ILogger log)
        {
            var area = lookup.GetAreaEffect(new NetworkAreaEffect { Id = occurrence.SourceId });
            if (area == null || area.IsEnded || area.Blueprint.AssetGuid.ToString() != occurrence.BlueprintId ||
                ActionFor(area) is not { } action)
            {
                log.LogWarning("Skipped missing, ended or incompatible area. Effect={Effect}, Sequence={Sequence}",
                    occurrence.SourceId, occurrence.Sequence);
                return false;
            }

            var previous = _permit;
            try
            {
                var scope = new AreaRoundExecution(area, occurrence, combatSeed, Resolve(occurrence, lookup.GetUnitEntity,
                    u => u != null && u.IsInGame && u.IsInState, log));
                _permit = scope;
                action.HandleRound(area.m_Context, area);
                if (!scope._enumerated)
                    log.LogWarning("Area replay did not finish enumerating targets. Effect={Effect}, Sequence={Sequence}",
                        occurrence.SourceId, occurrence.Sequence);
                else if (MechanicalComparison.Enabled)
                    log.LogInformation("Client round. Sequence={Sequence}, Effect={Effect}, Targets={Targets}",
                        occurrence.Sequence, occurrence.SourceId, string.Join(",", occurrence.Targets));
                return scope._enumerated && scope._resolved == occurrence.Targets.Count;
            }
            finally { _permit = previous; }
        }

        internal static IEnumerable<T> Resolve<T>(MechanicalEvent occurrence, Func<string, T> lookup,
            Func<T, bool> available, ILogger log)
        {
            // Resolve lazily. An earlier action can remove a summon before its slot.
            foreach (var id in occurrence.Targets)
            {
                var target = lookup(id);
                if (available(target))
                    yield return target;
                else
                    log.LogWarning("Missing area target. Effect={Effect}, Sequence={Sequence}, Unit={Unit}",
                        occurrence.SourceId, occurrence.Sequence, id);
            }
        }

        internal void Failed()
        {
            if (_capture != null)
                _capture.RoundAction.Kind = 0; // Unsupported. Never rerun a partial host action.
        }

        public void Dispose()
        {
            _current = _previous;
            if (!_enumerated)
                Failed();
            if (_capture != null)
                _capture.Recording = false;
        }
    }
}
