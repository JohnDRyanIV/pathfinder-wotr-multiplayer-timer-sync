using System;
using System.Collections.Generic;
using System.Linq;
using AutoMapper;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Root;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Parts;
using Microsoft.Extensions.Logging;
using WOTRMultiplayer.Abstractions.GameInteraction;
using WOTRMultiplayer.Abstractions.GameInteraction.CombatLog;
using WOTRMultiplayer.Config.Mapping;
using WOTRMultiplayer.Entities.Units;
using WOTRMultiplayer.Extensions;
using WOTRMultiplayer.HarmonyPatches.Combat;

namespace WOTRMultiplayer.Services.GameInteraction
{
    public class BuffInteractionService : IBuffInteractionService
    {
        private readonly ILogger<BuffInteractionService> _logger;
        private readonly IPlayerNotificationService _playerNotificationService;
        private readonly IGameStateLookupService _gameStateLookupService;
        private readonly IMapper _mapper;

        private readonly Dictionary<string, List<ChainedBuff>> _recreatableBuffs = new()
        {
            { "6ffd93355fb3bcf4592a5d976b1d32a9", [] }, // fighting defensively
            { "a0bc0525895932b42bfd47f1544e6e35", // Archon's Aura
                [
                    new ChainedBuff { BlueprintId = "94d278269422cb54a8d456f38004e2f9", IsExclusive = true } // Archon's Aura Immunity
                ]
            },
        };

        private static readonly bool TraceStacks = Environment.GetEnvironmentVariable("WOTR_TRACE_STACKS") == "1";

        private TimeSpan BuffBaseTime => Game.Instance.TimeController.GameTime;

        public BuffInteractionService(
            ILogger<BuffInteractionService> logger,
            IPlayerNotificationService playerNotificationService,
            IGameStateLookupService gameStateLookupService,
            IMapper mapper)
        {
            _logger = logger;
            _playerNotificationService = playerNotificationService;
            _gameStateLookupService = gameStateLookupService;
            _mapper = mapper;
        }

        public NetworkUnitBuffCollection GetUnitBuffs(UnitEntityData unit)
        {
            var syncableBuffs = GetSyncableUnitBuffs(unit);
            var collection = new NetworkUnitBuffCollection
            {
                Buffs = _mapper.Map<List<NetworkBuff>>(syncableBuffs, x => x.Items[GameProfile.BuffBaseTimeItem] = BuffBaseTime),
                NegativeLevels = _mapper.Map<List<NetworkUnitNegativeLevelsData>>(unit.Get<UnitPartNegativeLevels>()?.m_LevelsData ?? [], x => x.Items[GameProfile.BuffBaseTimeItem] = BuffBaseTime)
            };
            SpiderTrace.Snapshot(unit, collection);
            return collection;
        }

        public void UpdateUnitBuffs(UnitEntityData unit, NetworkUnitBuffCollection unitBuffCollection)
        {
            var buffBaseTime = BuffBaseTime;
            var localUnitBuffs = GetSyncableUnitBuffs(unit);
            var remoteUnitBuffs = unitBuffCollection.Buffs.ToList();
            var matches = MatchInstances(localUnitBuffs, remoteUnitBuffs);

            for (int i = remoteUnitBuffs.Count - 1; i >= 0; i--)
            {
                var networkBuff = remoteUnitBuffs[i];
                var buff = matches[i];

                if (buff == null)
                {
                    _logger.LogWarning("Unable to find buff to update. UnitId={UnitId}, Id={Id}, Rank={Rank}, BlueprintId={BlueprintId}, Name={Name}, Duration={Duration}", unit.UniqueId, networkBuff.Id, networkBuff.Rank, networkBuff.BlueprintId, networkBuff.Name, networkBuff.TimeLeft);
                    continue;
                }

                SpiderTrace.Record(unit, "sync-before", buff, networkBuff);
                var before = TraceStacks ? buff.TimeLeft : default;
                UpdateExistingUnitBuff(unit, buff, buffBaseTime, networkBuff);
                if (TraceStacks && unitBuffCollection.Buffs.Any(other => other != networkBuff &&
                    string.Equals(other.BlueprintId, networkBuff.BlueprintId, StringComparison.OrdinalIgnoreCase)))
                    _logger.LogInformation("Stack sync Unit={Unit} Buff={Buff} HostId={HostId} LocalId={LocalId} HostTime={HostTime} Before={Before} After={After}",
                        unit.UniqueId, networkBuff.BlueprintId, networkBuff.Id, buff.UniqueId, networkBuff.TimeLeft, before, buff.TimeLeft);
                SpiderTrace.Record(unit, "sync-after", buff, networkBuff);
                remoteUnitBuffs.RemoveAt(i);
            }

            RemoveUnitBuffs(unit, localUnitBuffs);

            CreateUnitBuffs(unit, remoteUnitBuffs, buffBaseTime);

            UpdateNegativeLevels(unit, unitBuffCollection.NegativeLevels);

            unit.Buffs.UpdateNextEvent();
            _logger.LogDebug("Unit buffs have been updated. UnitId={UnitId}", unit.UniqueId);
        }

        private enum MatchBy { Id, UnchangedStack, CasterAndLifetime, Caster, Blueprint }

        // Reserve IDs first. When IDs were regenerated, prefer an unchanged stack
        // over overwriting another instance from the same caster. Compare before
        // applying any durations. Time alone is never an identity.
        private static Buff[] MatchInstances(List<Buff> remaining, List<NetworkBuff> remote)
        {
            var matches = new Buff[remote.Count];
            var comparer = StringComparer.OrdinalIgnoreCase;
            for (var pass = MatchBy.Id; pass <= MatchBy.Blueprint && remaining.Count != 0; pass++)
            {
                for (int i = 0; i < remote.Count; i++)
                {
                    if (matches[i] != null) continue;
                    var requested = remote[i];
                    for (int j = 0; j < remaining.Count; j++)
                    {
                        var candidate = remaining[j];
                        if (pass == MatchBy.Id && (string.IsNullOrEmpty(requested.Id) ||
                            !comparer.Equals(candidate.UniqueId, requested.Id)))
                            continue;
                        if (!comparer.Equals(candidate.Blueprint.AssetGuid.ToString(), requested.BlueprintId))
                            continue;
                        if (pass is not (MatchBy.Id or MatchBy.Blueprint) && (string.IsNullOrEmpty(requested.CasterId) ||
                            !comparer.Equals(candidate.Context?.MaybeCaster?.UniqueId, requested.CasterId)))
                            continue;
                        if (pass is MatchBy.UnchangedStack or MatchBy.CasterAndLifetime &&
                            candidate.IsPermanent != requested.IsPermanent)
                            continue;
                        if (pass == MatchBy.UnchangedStack &&
                            (candidate.Rank != requested.Rank || candidate.TimeLeft != requested.TimeLeft))
                            continue;

                        matches[i] = candidate;
                        remaining.RemoveAt(j);
                        break;
                    }
                }
            }
            return matches;
        }

        private void UpdateNegativeLevels(UnitEntityData unit, List<NetworkUnitNegativeLevelsData> negativeLevels)
        {
            if (negativeLevels.Count == 0)
            {
                unit.Remove<UnitPartNegativeLevels>();
                return;
            }
        }

        private void CreateUnitBuffs(UnitEntityData unit, List<NetworkBuff> remoteUnitBuffs, TimeSpan buffBaseTime)
        {
            var addedBuffs = new List<string>();
            foreach (var buffToAdd in remoteUnitBuffs)
            {
                // TODO: straightforward buff creation is unstable af with a lot of caveats.
                // Something like the 'Burning' DoT or 'FightingDefensively' works fine, but many buffs either have an underlying `UnitPart` or produce side effects that need to be synced as well.
                if (!_recreatableBuffs.TryGetValue(buffToAdd.BlueprintId, out var chainedBuffs))
                {
                    continue;
                }

                var caster = string.IsNullOrEmpty(buffToAdd.CasterId) ? unit :
                    _gameStateLookupService.GetUnitEntity(buffToAdd.CasterId);
                var buff = ResourcesLibrary.TryGetBlueprint<BlueprintBuff>(buffToAdd.BlueprintId);
                if (buff == null)
                {
                    _logger.LogError("Missing blueprint for a buff. BlueprintId={BlueprintId}", buffToAdd.BlueprintId);
                    continue;
                }

                MechanicsContext parent = GetBuffParentContext(unit, buffToAdd);
                if (caster == null || (buffToAdd.SourceAbility != null && (parent == null || parent.MaybeCaster != caster)))
                {
                    _logger.LogWarning("Unresolved buff source. UnitId={UnitId}, BlueprintId={BlueprintId}, CasterId={CasterId}",
                        unit.UniqueId, buffToAdd.BlueprintId, buffToAdd.CasterId);
                    continue;
                }

                RemoveExclusiveChainedBuffs(unit, buff.AssetGuid.ToString(), chainedBuffs);
                // The parent overload clones the supplied context for this buff.
                // Supplying a context for the buff itself trips CheckMechanicsContextLoop.
                TimeSpan? duration = buffToAdd.IsPermanent ? null : buffToAdd.TimeLeft;
                var newBuff = parent == null ? unit.Buffs.AddBuff(buff, caster, duration)
                    : unit.Buffs.AddBuff(buff, parent, duration);
                if (newBuff == null)
                {
                    _logger.LogWarning("Buff application rejected. UnitId={UnitId}, BlueprintId={BlueprintId}, Id={Id}",
                        unit.UniqueId, buffToAdd.BlueprintId, buffToAdd.Id);
                    continue;
                }
                newBuff.NextTickTime = buffToAdd.NextTickTime == TimeSpan.MaxValue ? TimeSpan.MaxValue : buffBaseTime.SafeAdd(buffToAdd.NextTickTime);
                if (buffToAdd.Rank > 0 && newBuff.Rank != buffToAdd.Rank)
                {
                    newBuff.SetRank(buffToAdd.Rank);
                }

                _logger.LogInformation("Buff has been added. UnitId={UnitId}, Id={Id}, Rank={Rank}, BlueprintId={BlueprintId}, Name={Name}, IsPermanent={IsPermanent}, PlannedDuration={PlannedDuration}", unit.UniqueId, newBuff.UniqueId, newBuff.Rank, buffToAdd.BlueprintId, newBuff.NameForAcronym, newBuff.IsPermanent, newBuff.PlannedDuration);
            }

            if (addedBuffs.Count > 0)
            {
                _playerNotificationService.AddCombatText(WellKnownKeys.GameNotifications.Combat.Buffs.AddedBuffs.Key, CombatTextSeverity.Critical, new UnitLogParameter(unit.UniqueId), string.Join(", ", remoteUnitBuffs.Select(x => x.Name)));
            }
        }

        private MechanicsContext GetBuffParentContext(UnitEntityData unit, NetworkBuff buffToAdd)
        {
            if (buffToAdd.SourceAbility == null)
            {
                return null;
            }

            var abilityCaster = _gameStateLookupService.GetUnitEntity(buffToAdd.SourceAbilityCasterId);
            if (abilityCaster == null)
            {
                _logger.LogError("Unable to find caster unit for buff context. UnitId={UnitId}", buffToAdd.SourceAbilityCasterId);
                return null;
            }

            var ability = _gameStateLookupService.FindAbility(abilityCaster, buffToAdd.SourceAbility);
            if (ability == null)
            {
                _logger.LogError("Unable to find ability for buff context. UnitId={UnitId}, AbilityBlueprintId={AbilityBlueprintId}, AbilityName={AbilityName}", buffToAdd.SourceAbilityCasterId, buffToAdd.SourceAbility.BlueprintId, buffToAdd.SourceAbility.Name);
                return null;
            }

            var abilityParams = _mapper.Map<AbilityParams>(buffToAdd.SourceAbilityParams);
            var context = new AbilityExecutionContext(ability, abilityParams, new Kingmaker.Utility.TargetWrapper(unit));
            return context;
        }

        private List<Buff> GetSyncableUnitBuffs(UnitEntityData unit)
        {
            // negative levels are handled separately
            var buffs = unit.Buffs.Enumerable.Where(x => x.Blueprint != BlueprintRoot.Instance.SystemMechanics.NegativeLevelsBuff).ToList();
            return buffs;
        }

        private void RemoveUnitBuffs(UnitEntityData unit, List<Buff> unitBuffs)
        {
            var removedBuffs = new List<string>();
            foreach (var buffToRemove in unitBuffs)
            {
                if (buffToRemove.Hidden)
                {
                    continue;
                }

                removedBuffs.Add(buffToRemove.NameForAcronym);
                unit.RemoveFact(buffToRemove);
                _logger.LogInformation("Buff has been removed. UnitId={UnitId}, Id={Id}, Name={Name}", unit.UniqueId, buffToRemove.UniqueId, buffToRemove.NameForAcronym);

                RemoveExclusiveChainedBuffs(unit, buffToRemove.Blueprint.AssetGuid.ToString());
            }

            if (removedBuffs.Count > 0)
            {
                _playerNotificationService.AddCombatText(WellKnownKeys.GameNotifications.Combat.Buffs.RemovedBuffs.Key, CombatTextSeverity.Debug, new UnitLogParameter(unit.UniqueId), string.Join(", ", removedBuffs));
            }
        }

        private void UpdateExistingUnitBuff(UnitEntityData unit, Buff buff, TimeSpan buffBaseTime, NetworkBuff networkBuff)
        {
            try
            {
                if (buff.IsPermanent != networkBuff.IsPermanent || (!buff.IsPermanent && networkBuff.TimeLeft == TimeSpan.MaxValue))
                {
                    _logger.LogWarning("Incompatible buff lifetime. UnitId={UnitId}, BlueprintId={BlueprintId}, HostId={HostId}, LocalId={LocalId}",
                        unit.UniqueId, networkBuff.BlueprintId, networkBuff.Id, buff.UniqueId);
                    return;
                }
                if (!buff.IsPermanent)
                {
                    var duration = networkBuff.OverdueTicks.HasValue &&
                        Environment.GetEnvironmentVariable("WOTR_EXPERIMENT_OVERDUE") == "1"
                        ? networkBuff.ExistingDuration(buff.UniqueId, buff.Context?.MaybeCaster?.UniqueId,
                            buff.TimeLeft, buffBaseTime)
                        : networkBuff.TimeLeft;
                    if (duration < TimeSpan.Zero && duration != networkBuff.TimeLeft)
                        _logger.LogInformation("Preserving overdue buff. Id={Id} AgeTicks={Ticks}", buff.UniqueId, -duration.Ticks);
                    buff.SetDuration(duration);
                    if (!buff.Hidden && buff.Rank != networkBuff.Rank)
                    {
                        buff.SetRank(networkBuff.Rank);
                    }
                }

                buff.NextResourceSpendingTime = networkBuff.NextResourceSpendingTime == TimeSpan.MaxValue ? TimeSpan.MaxValue : buffBaseTime.SafeAdd(networkBuff.NextResourceSpendingTime);
                buff.NextTickTime = networkBuff.NextTickTime == TimeSpan.MaxValue ? TimeSpan.MaxValue : buffBaseTime.SafeAdd(networkBuff.NextTickTime);

                _logger.LogDebug("Updated buff. UnitId={UnitId}, Id={Id}, Name={Name}, Duration={Duration}, Rank={Rank}, IsHidden={IsHidden}, NextResourceSpendingTime={NextResourceSpendingTime}, NextTickTime={NextTickTime}, BuffBaseTime={BuffBaseTime} NetworkNextTickTime={NetworkNextTickTime}, NetworkNextPendingTime={NetworkNextPendingTime}",
                    unit.UniqueId, buff.UniqueId, buff.NameForAcronym, networkBuff.TimeLeft, networkBuff.Rank, networkBuff.IsHidden, buff.NextResourceSpendingTime, buff.NextTickTime, buffBaseTime, networkBuff.NextTickTime, networkBuff.NextResourceSpendingTime);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while updating buff. UnitId={UnitId}, Id={Id}, Name={Name}, Duration={Duration}, NextResourceSpendingTime={NextResourceSpendingTime}, NextTickTime={NextTickTime}",
                    unit.UniqueId, buff.UniqueId, buff.NameForAcronym, networkBuff.TimeLeft, buff.NextResourceSpendingTime, buff.NextTickTime);
            }
        }

        private void RemoveExclusiveChainedBuffs(UnitEntityData unit, string parentBlueprintId, List<ChainedBuff> chainedBuffs)
        {
            foreach (var chained in chainedBuffs)
            {
                if (!chained.IsExclusive)
                {
                    return;
                }

                var chainedBuffToRemove = unit.Buffs.Enumerable.FirstOrDefault(x => string.Equals(x.Blueprint.AssetGuid.ToString(), chained.BlueprintId, StringComparison.OrdinalIgnoreCase));
                if (chainedBuffToRemove != null)
                {
                    GameHelper.RemoveBuff(unit, chainedBuffToRemove.Blueprint);
                    _logger.LogInformation("Chained Buff has been removed. UnitId={UnitId}, Id={Id}, Name={Name}", unit.UniqueId, chainedBuffToRemove.UniqueId, chainedBuffToRemove.NameForAcronym);
                }
            }
        }

        private void RemoveExclusiveChainedBuffs(UnitEntityData unit, string parentBlueprintId)
        {
            if (!_recreatableBuffs.TryGetValue(parentBlueprintId, out var chainedBuffs))
            {
                return;
            }

            RemoveExclusiveChainedBuffs(unit, parentBlueprintId, chainedBuffs);
        }

        private class ChainedBuff
        {
            public string BlueprintId { get; set; }

            public bool IsExclusive { get; set; }
        }
    }
}
