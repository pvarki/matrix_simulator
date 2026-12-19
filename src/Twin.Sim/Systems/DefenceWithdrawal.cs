using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// A prepared squad withdraws to its backup positions (backlog 0023, criteria 12–17). The leader withdraws on its own when
/// the attack points of the enemies it knows of within some distance pass the squad's defence points times that
/// distance's retreat limit (<see cref="DefenceFightPoints.Withdraws"/>): never beyond the last limit's distance, and never
/// on a <see cref="DefendArea"/> with <see cref="DefendArea.NoRetreat"/>. A platoon leader's <see cref="Withdraw"/> is
/// always obeyed. Either way the leader logs <see cref="SquadWithdrawalDecided"/> and commands the squad back
/// (<see cref="SquadWithdrawToBackup"/>), in a hurry in contact; the squad then defends from its backup positions and
/// prepares no new ones. Runs as part of <see cref="SquadSystem"/>, after <see cref="SquadDefending"/> and before
/// <see cref="DefenceFighting"/>, so a squad that withdraws gets no sector move in the same tick.
/// </summary>
internal static class DefenceWithdrawal
{
    /// <summary>A defender within this of one of its remembered spots holds a remembered position (<b>[PROPOSAL]</b>).</summary>
    private const double InRememberedMeters = 1;

    /// <summary>
    /// True if the squad can withdraw: it defends an area and every member in action remembers a backup position
    /// (criterion 16).
    /// </summary>
    internal static bool CanWithdraw(Simulation simulation, Squad squad)
    {
        if (squad.Defence is null)
        {
            return false;
        }

        var inAction = DefenceFighting.InAction(simulation, squad);
        return inAction.Count > 0 && inAction.All(u => u.Remembered.ContainsKey(PositionKind.Backup));
    }

    /// <summary>Each tick: the leader of a prepared squad withdraws it when the enemies it knows of outnumber it too close.</summary>
    public static void Update(Simulation simulation, Squad squad)
    {
        var rules = simulation.Config.SquadDoctrine.DefenceFight;
        if (!rules.Enabled || squad.Defence is not { Fight.Withdrawn: false } defence || defence.Order.NoRetreat ||
            squad.LeaderId is not { } leaderId || simulation.GetUnit(leaderId) is not { Health: not Health.OutOfAction } leader ||
            !CanWithdraw(simulation, squad))
        {
            return;
        }

        var defenders = DefenceFighting.InAction(simulation, squad);
        var enemies = DefenceFighting.KnownEnemies(simulation, leader, defence.Order, defenders);
        if (enemies.Count == 0)
        {
            return;
        }

        var attack = enemies.Select(e => new EnemyPoints(e.DistanceMeters, e.AttackPoints)).ToList();
        if (DefenceFightPoints.Withdraws(rules, attack, DefencePoints(simulation, rules, defenders, enemies)) is { } check)
        {
            Withdraw(simulation, squad, leader, defence, WithdrawalReason.Outnumbered, check);
        }
    }

    /// <summary>
    /// The leader obeys a platoon leader's <see cref="Withdraw"/>, even with "no retreat" (criterion 15). It logs the points
    /// as they stand: the attack points of the enemies as near as the nearest it knows of, and the retreat limit there (0
    /// where there is none, as with no enemy). A squad that withdrew already, or can no longer withdraw, ignores it.
    /// </summary>
    public static void Ordered(Simulation simulation, Squad squad, Unit leader)
    {
        if (squad.Defence is not { Fight.Withdrawn: false } defence || !CanWithdraw(simulation, squad))
        {
            return;
        }

        var rules = simulation.Config.SquadDoctrine.DefenceFight;
        var defenders = DefenceFighting.InAction(simulation, squad);
        var enemies = DefenceFighting.KnownEnemies(simulation, leader, defence.Order, defenders);
        var defencePoints = DefencePoints(simulation, rules, defenders, enemies);
        WithdrawalCheck check;
        if (enemies.Count == 0)
        {
            check = new WithdrawalCheck(0, defencePoints, 0, 0);
        }
        else
        {
            var nearest = enemies.Min(e => e.DistanceMeters);
            var limit = DefenceFightPoints.RetreatLimit(rules, nearest);
            check = new WithdrawalCheck(
                enemies.Where(e => e.DistanceMeters <= nearest).Sum(e => e.AttackPoints), defencePoints, nearest,
                double.IsFinite(limit) ? limit : 0);
        }

        Withdraw(simulation, squad, leader, defence, WithdrawalReason.Ordered, check);
    }

    /// <summary>
    /// A member acts on the command to withdraw: it goes to the backup spot it remembers and holds it there. The command
    /// answers the fire, as a bound does (0006): it ends the member's contact drill, the leader's own included. A member a
    /// direct order has detached from the squad does not follow it.
    /// </summary>
    public static void TakeBackup(Simulation simulation, Squad squad, Unit unit, SquadWithdrawToBackup command)
    {
        // With no backup spot to go to, the member keeps its drill: ending it would leave the member with no order.
        if (!squad.IsFollowing(unit.Id) || !unit.Remembered.ContainsKey(PositionKind.Backup))
        {
            return;
        }

        ContactDrillSystem.End(simulation, unit);
        ContactDrillSystem.Answer(unit);
        RememberedPositionMoves.Take(simulation, unit, PositionKind.Backup, command.Hurry);
    }

    /// <summary>
    /// The squad withdraws: the preparation ends for good (no more positions remembered, no placement for exchange
    /// positions, no second report of the squad prepared), commands of the preparation and of sectors still on their way
    /// are called off, the leader logs its decision and commands the squad back to its backup positions.
    /// </summary>
    private static void Withdraw(
        Simulation simulation, Squad squad, Unit leader, SquadDefence defence, WithdrawalReason reason, WithdrawalCheck check)
    {
        defence.Fight.Withdrawn = true;
        if (defence.Stage != PreparationStage.Stopped)
        {
            defence.Stage = PreparationStage.Done;
        }

        defence.Reconsidered = true;
        defence.Acted.Clear();
        squad.Deliveries.RemoveAll(d => d.Command is SquadDefenceAssignment or SquadRememberPositions or SquadReturnToPositions or SquadTakeSectors);
        simulation.Log(new SquadWithdrawalDecided(
            simulation.TimeSeconds, leader.Id, squad.Id, reason, check.AttackPoints, check.DefencePoints, check.DistanceMeters, check.Limit));
        SquadSystem.Command(simulation, squad, leader, new SquadWithdrawToBackup(RememberedPositionMoves.InContact(simulation, squad)));
    }

    /// <summary>
    /// The squad's defence points: each defender in action by its ground, its height above the enemies the leader knows of
    /// (on average), and whether it holds one of its remembered positions.
    /// </summary>
    private static double DefencePoints(
        Simulation simulation, DefenceFightRules rules, List<Unit> defenders, List<DefenceFighting.KnownEnemy> enemies)
    {
        var heights = enemies.Select(e => DefenceFighting.Ground(simulation, e.At)).OfType<double>().ToList();
        double? enemiesHeight = heights.Count > 0 ? heights.Average() : null;
        return defenders.Sum(u =>
        {
            var at = u.Position.Xy;
            var above = DefenceFighting.Ground(simulation, at) is { } ground && enemiesHeight is { } mean ? ground - mean : 0;
            return DefenceFightPoints.DefencePoints(rules, DefenceFighting.InForest(simulation, at), above, HoldsRemembered(u));
        });
    }

    /// <summary>True if the defender holds one of its remembered positions: it stands in it, its position taken.</summary>
    private static bool HoldsRemembered(Unit unit) =>
        unit is { CurrentOrder: DefendPosition, Defence.Occupied: true } &&
        unit.Remembered.Values.Any(r => r.Spot.DistanceTo(unit.Position.Xy) <= InRememberedMeters);
}
