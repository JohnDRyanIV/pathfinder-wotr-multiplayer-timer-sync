// Diagnostic-only bridge compiled by the disposable Acture InGameTests project.
// Invoke on Unity's main thread. Submission is distinct from command completion.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Kingmaker;
using Kingmaker.Controllers.Clicks.Handlers;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using UnityEngine;

namespace InGameTests;

public static class NativeCommands
{
    private static string Bit(bool value) => value ? "1" : "0";
    private static string Clean(string value) => value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
    private static string Label(string value) => Clean(value ?? "").Replace('|', ' ').Replace(';', ' ')
        .Replace('=', ' ').Replace(',', ' ');
    private static string Fail(string reason) => "ok=0\treason=" + Clean(reason);
    private static string Sent(string action, string id) => $"ok=1\tsubmitted={action}\tunit={id}\tframe={Time.frameCount}";

    private static bool Local(object multiplayer, UnitEntityData unit) =>
        unit != null && unit.IsDirectlyControllable && (bool)multiplayer.GetType()
            .GetMethod("IsControlledByLocalPlayer", new[] { typeof(string) })
            .Invoke(multiplayer, new object[] { unit.UniqueId });

    private static IEnumerable<AbilityData> Abilities(UnitEntityData unit)
    {
        foreach (var fact in unit.Abilities.Enumerable)
            if (fact.Data != null) yield return fact.Data;
        foreach (var book in unit.Spellbooks)
        {
            if (book.Blueprint.Spontaneous)
            {
                foreach (var spell in book.GetAllKnownSpells()) yield return spell;
            }
            else
            {
                foreach (var slot in book.GetAllMemorizedSpells())
                    if (slot.Available && slot.SpellShell != null) yield return slot.SpellShell;
            }
        }
    }

    private static bool Attackable(UnitEntityData actor, UnitEntityData target) =>
        actor != null && target != null && target.IsInGame && target.IsVisibleForPlayer &&
        target.State.IsConscious && target.View != null && actor.IsEnemy(target) && actor.CanAttack(target);

    // Automated attacks never rely on a cursor path that the batch player did not build.
    private static bool InReach(UnitEntityData unit, UnitEntityData target)
    {
        var candidate = UnitAttack.CreateAttackCommand(unit, target);
        if (candidate == null) return false;
        candidate.Init(unit);
        return candidate.IsUnitCloseEnough();
    }

    private static string Submit(UnitEntityData unit, UnitCommand command, string action)
    {
        if (command == null) return Fail("no command");
        if (unit.CombatState.HasCooldownForCommand(command.Type)) return Fail("command on cooldown");
        command.CreatedByPlayer = true;
        unit.Commands.Run(command);
        return Sent(action, unit.UniqueId);
    }

    private static string Move(UnitEntityData unit, string[] coordinates)
    {
        var xyz = coordinates.Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        if (xyz.Length != 3 || xyz.Any(v => float.IsNaN(v) || float.IsInfinity(v)))
            return Fail("expected three world coordinates");
        var point = new Vector3(xyz[0], xyz[1], xyz[2]);
        if ((point - unit.Position).sqrMagnitude > 10000) return Fail("outside local movement range");
        // RunCommand is intercepted in ClicksPatches. Direct UnitMoveTo would omit this dispatch.
        var run = typeof(ClickGroundHandler).GetMethod("RunCommand", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        var settings = new ClickGroundHandler.CommandSettings {
            Destination = point, Orientation = unit.Orientation
        };
        run.Invoke(null, new object[] { unit, settings });
        return Sent("move", unit.UniqueId);
    }

    private static string Describe(UnitEntityData unit, bool detailed)
    {
        var core = FormattableString.Invariant(
            $"{unit.UniqueId}|{unit.Blueprint.AssetGuid}|{unit.Descriptor.HPLeft}|{Bit(unit.IsInCombat)}|{Bit(unit.State.IsDead)}|{unit.Position.x:R},{unit.Position.y:R},{unit.Position.z:R}");
        if (!detailed) return core;
        var buffs = unit.Buffs.Enumerable.Select(b => b.Blueprint.AssetGuid.ToString() + ":" + b.GetRank())
            .OrderBy(s => s, StringComparer.Ordinal);
        return core + "|" + string.Join(",", buffs);
    }

    private static string Discover(Game game, object multiplayer)
    {
        var party = game.Player.PartyAndPets.Where(u => u.IsInGame && Local(multiplayer, u))
            .OrderBy(u => u.UniqueId, StringComparer.Ordinal).ToList();
        var enemies = game.State.Units.All.Where(u => u.IsInGame && u.IsVisibleForPlayer &&
                u.State.IsConscious && u.IsPlayersEnemy)
            .OrderBy(u => u.UniqueId, StringComparer.Ordinal).ToList();
        var best = (from actor in party
                    where actor.State.IsConscious && actor.Commands.Empty
                    from enemy in enemies
                    where Attackable(actor, enemy)
                    let distance = Vector3.Distance(actor.Position, enemy.Position)
                    orderby distance
                    select new { actor, enemy, distance }).FirstOrDefault();
        var names = party.Concat(enemies).Select(u => u.UniqueId + "|" + Label(u.CharacterName));
        return "ok=1\tparty=" + string.Join(",", party.Select(u => u.UniqueId))
            + "\tenemies=" + string.Join(",", enemies.Select(u => u.UniqueId))
            + "\tnames=" + string.Join(";", names)
            + "\tsource=" + best?.actor.UniqueId + "\ttarget=" + best?.enemy.UniqueId
            + "\tdistance=" + best?.distance.ToString("R", CultureInfo.InvariantCulture);
    }

    private static string Unpause(Type main, Game game)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        object Read(object owner, string property) =>
            owner.GetType().GetProperty(property, flags).GetValue(owner);
        var services = (IServiceProvider)main.GetProperty("ServiceProvider").GetValue(null);
        var access = services.GetService(main.Assembly.GetType("WOTRMultiplayer.Abstractions.IMultiplayerActorAccessor", true));
        var actor = Read(access, "Current");
        if (actor == null) return Fail("inactive session");
        var gate = Read(actor, "ActionLock");
        if (!System.Threading.Monitor.TryEnter(gate, 50)) return Fail("actor lock busy");
        try
        {
            var state = Read(actor, "Game");
            if (state == null || !ReferenceEquals(actor, Read(access, "Current")) ||
                Read(state, "Stage").ToString() != "Playing" || Read(state, "ForcedPause") != null)
                return Fail("session not ready or forced pause");
            if (!game.IsPaused || game.Player.IsInCombat || TurnBased.Controllers.CombatController.IsInTurnBasedCombat())
                return Fail("requires paused exploration");
            // Game.PauseBind reaches the mod's manual pause handler. Never write IsPaused.
            game.PauseBind();
            return Sent("unpause", "");
        }
        finally { System.Threading.Monitor.Exit(gate); }
    }

    public static string Execute(string command)
    {
        try
        {
            var game = Game.Instance;
            if (game?.Player == null || game.CurrentlyLoadedArea == null) return Fail("no loaded area");
            var main = Type.GetType("WOTRMultiplayer.Main, WOTRMultiplayer", true);
            var mp = main.GetProperty("Multiplayer").GetValue(null);
            if (mp == null || !(bool)mp.GetType().GetProperty("IsActive").GetValue(mp))
                return Fail("no multiplayer actor");
            var parts = command.Split('\t');
            var action = parts[0];
            if (command == "unpause") return Unpause(main, game);
            var controller = game.TurnBasedCombatController;
            var turn = controller?.CurrentTurn;
            var unit = turn?.SelectedUnit ?? turn?.Rider;
            bool combat = game.Player.IsInCombat;
            bool local = Local(mp, unit);
            // Acting is a turn phase. Native end eligibility accepts that phase
            // only when both rider and mount command queues are empty.
            bool busy = turn != null && (turn.IsEnding || turn.HasRunningCommands);
            bool ready = combat && !game.IsPaused && local && !busy && turn?.Rider != null && turn.CanEndTurnAndNoActing();
            var round = controller?.RoundNumber ?? 0;
            var token = $"{round}/{unit?.UniqueId}/{controller?.TurnStartTime.Ticks}";
            if (parts.Length > 1 && parts.Last().StartsWith("token=", StringComparison.Ordinal))
            {
                if (parts.Last() != "token=" + token) return Fail("stale turn");
                Array.Resize(ref parts, parts.Length - 1);
            }

            var entities = game.State.Units.All;
            UnitEntityData Find(string id) => entities.FirstOrDefault(u => u.UniqueId == id && u.IsInGame);
            UnitEntityData Nearest() => entities.Where(u => u.IsInCombat && Attackable(unit, u) && InReach(unit, u))
                .OrderBy(u => (u.Position - unit.Position).sqrMagnitude)
                .ThenBy(u => u.UniqueId, StringComparer.Ordinal).FirstOrDefault();

            switch (action)
            {
                case "discover":
                    return Discover(game, mp);
                case "status":
                    string endingDetails = "";
                    if (turn?.IsEnding == true && turn.Rider != null)
                    {
                        var rider = turn.Rider;
                        var mount = turn.Mount;
                        endingDetails = $"\tmoving={turn.IsMoving}\thands={rider.AreHandsBusyWithAnimation}" +
                            $"\tprojectile={game.ProjectileController.HasLaunchedProjectile(rider, mount)}" +
                            $"\triderAi={rider.Commands.HasAiCommand()}\tmountAi={mount?.Commands.HasAiCommand()}";
                    }
                    var nearest = ready && !turn.IsActing ? Nearest() : null;
                    var attack = nearest != null && !unit.CombatState.HasCooldownForCommand(UnitCommand.CommandType.Standard);
                    return $"ok=1{endingDetails}\tcombat={Bit(combat)}\tturn={unit?.UniqueId}\tlocal={Bit(local)}\tbusy={Bit(busy)}" +
                        $"\tround={round}\tnearest={nearest?.UniqueId}\tpaused={Bit(game.IsPaused)}\tready={Bit(ready)}" +
                        $"\tcanattack={Bit(attack)}\ttoken={token}\tmode={game.CurrentMode}\tphase={turn?.Status}\tframe={Time.frameCount}" +
                        $"\triderEmpty={turn?.Rider?.Commands.Empty}\tmountEmpty={turn?.Mount?.Commands.Empty}\tacting={turn?.IsActing}\tending={turn?.IsEnding}\trunning={turn?.HasRunningCommands}" +
                        $"\trider={turn?.Rider?.UniqueId}\tstandard={unit?.Commands.Standard?.GetType().Name}\tmove={unit?.Commands.Move?.GetType().Name}" +
                        $"\tdialog={game.DialogController?.Dialog?.AssetGuid}\tgameticks={game.TimeController.GameTime.Ticks}\ttbm={Bit(TurnBased.Controllers.CombatController.IsInTurnBasedCombat())}";
                case "units":
                case "snapshot":
                    var units = entities.Where(u => u.IsInGame && (u.IsInCombat || u.IsPlayerFaction || u.IsVisibleForPlayer))
                        .OrderBy(u => u.UniqueId, StringComparer.Ordinal).Select(u => Describe(u, action == "snapshot"));
                    var effects = game.State.AreaEffects.All.Where(e => e.IsInGame)
                        .Select(e => e.UniqueId + ":" + e.Blueprint.AssetGuid).OrderBy(s => s, StringComparer.Ordinal);
                    return "ok=1\tunits=" + string.Join(";", units) + "\teffects=" + string.Join(",", effects);
                case "abilities":
                    var caster = parts.Length == 2 ? Find(parts[1]) : unit;
                    if (!Local(mp, caster)) return Fail("not local");
                    var available = Abilities(caster).Where(a => a.IsAvailableForCast && a.SourceItem == null)
                        .GroupBy(a => a.Blueprint.AssetGuid.ToString()).OrderBy(g => g.Key, StringComparer.Ordinal)
                        .Select(g => g.First()).ToList();
                    return "ok=1\tabilities=" + string.Join(",", available.Select(a => a.Blueprint.AssetGuid.ToString()))
                        + "\tnames=" + string.Join(";", available.Select(a =>
                            a.Blueprint.AssetGuid + "|" + Label(a.Blueprint.name) + "|" + Label(a.Name)));
                case "accelerate":
                    if (!combat || turn == null || game.IsPaused || turn.Rider == null || turn.CanEndTurnAndNoActing())
                        return Fail("no active animation");
                    game.Player.UISettings.DoSpeedUp();
                    return Sent(action, unit?.UniqueId);
                case "engage" when parts.Length == 3:
                case "approach" when parts.Length == 5:
                    if (combat || game.IsPaused) return Fail("not exploring");
                    var source = Find(parts[1]);
                    if (!Local(mp, source) || !source.Commands.Empty || !source.State.IsConscious)
                        return Fail("source unavailable");
                    if (action == "approach") return Move(source, parts.Skip(2).ToArray());
                    var enemy = Find(parts[2]);
                    if (!Attackable(source, enemy)) return Fail("invalid enemy");
                    return Submit(source, UnitAttack.CreateAttackCommand(source, enemy), action);
            }

            if (!ready || (turn.IsActing && action != "end")) return Fail("turn unavailable");
            switch (action)
            {
                case "end" when parts.Length == 1:
                    turn.ForceToEnd();
                    return Sent(action, unit.UniqueId);
                case "move" when parts.Length == 4:
                    if (!turn.GetCanMove(unit)) return Fail("movement unavailable");
                    return Move(unit, parts.Skip(1).ToArray());
                case "attack" when parts.Length == 2:
                    var target = parts[1] == "nearest" ? Nearest() : Find(parts[1]);
                    if (!Attackable(unit, target) || !InReach(unit,target)) return Fail("invalid enemy or movement required");
                    return Submit(unit, UnitAttack.CreateAttackCommand(unit, target), action);
                case "cast" when parts.Length == 3:
                    var recipient = parts[2] == "self" ? unit : parts[2] == "nearest" ? Nearest() : Find(parts[2]);
                    if (recipient == null || !recipient.IsVisibleForPlayer) return Fail("invalid recipient");
                    var ability = Abilities(unit).FirstOrDefault(a =>
                        a.Blueprint.AssetGuid.ToString() == parts[1] && a.IsAvailableForCast);
                    if (ability == null || ability.SourceItem != null) return Fail("no available non-item ability");
                    var aim = ability.TargetAnchor == AbilityTargetAnchor.Point
                        ? new TargetWrapper(recipient.Position, null, recipient)
                        : new TargetWrapper(recipient);
                    if (!ability.CanTarget(aim)) return Fail("ability cannot target recipient");
                    return Submit(unit, UnitUseAbility.CreateCastCommand(ability, aim), action);
                default:
                    return Fail("unknown action or arguments");
            }
        }
        catch (Exception error)
        {
            var cause = error.GetBaseException();
            return Fail(cause.GetType().Name + " " + cause.Message);
        }
    }
}

