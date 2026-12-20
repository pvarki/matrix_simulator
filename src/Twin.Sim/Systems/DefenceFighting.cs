using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Systems;

/// <summary>
/// A prepared squad fights its defence (backlog 0023, criteria 5–10): its leader sorts the enemies it knows of into the
/// left flank, the front and the right flank, as seen from the area's centre facing the order's threat, and gives each team
/// a sector. Every sector with an enemy gets a team, and teams go only to sectors with an enemy. Among those assignments
/// the leader picks the one that matches the squad's strength in each sector best to the enemies' attack points there, plus
/// <see cref="DefenceFightRules.SwitchPenaltyPerMember"/> times the full strength of each team that would change position; level ones go to the
/// teams nearest each sector. It keeps its present assignment unless another beats it by more than its penalty. A team on a
/// flank goes to its exchange spots, a team on the front to its primary spots (<see cref="SquadTakeSectors"/>), in a hurry
/// in contact. A flank whose exchange positions the squad did not remember (friendly troops hold it) gets no team. Runs as
/// part of <see cref="SquadSystem"/>, after <see cref="SquadDefending"/>, once the preparation is done or stopped.
/// </summary>
internal static class DefenceFighting
{
    private const double Epsilon = 1e-9;

    /// <summary>The sectors, from left to right: the order of the enumeration and the nearest-team rule.</summary>
    private static readonly DefenceSector[] Sectors = [DefenceSector.Left, DefenceSector.Front, DefenceSector.Right];

    /// <summary>An enemy the squad leader knows of, as it judges it.</summary>
    /// <param name="Id">The enemy.</param>
    /// <param name="At">Where the leader believes it is (where it is, with observation not modelled).</param>
    /// <param name="Sector">The sector it lies in, seen from the area's centre facing the order's threat.</param>
    /// <param name="DistanceMeters">Its distance from the nearest defender in action.</param>
    /// <param name="AttackPoints">Its attack points (<see cref="DefenceFightPoints.AttackPoints"/>).</param>
    internal sealed record KnownEnemy(string Id, Vec2 At, DefenceSector Sector, double DistanceMeters, double AttackPoints);

    /// <summary>Each tick: the leader of a prepared squad gives its teams the sectors the enemies come from.</summary>
    public static void Update(Simulation simulation, Squad squad)
    {
        var rules = simulation.Config.SquadDoctrine.DefenceFight;
        if (!rules.Enabled || squad.Defence is not { Fight.Withdrawn: false } defence ||
            squad.LeaderId is not { } leaderId || simulation.GetUnit(leaderId) is not { Health: not Health.OutOfAction } leader ||
            defence.Stage is not (PreparationStage.Done or PreparationStage.Stopped) ||
            defence.Primary is not { } primary || !defence.Remembered.Contains(PositionKind.Primary))
        {
            return;
        }

        var defenders = InAction(simulation, squad);
        var enemies = KnownEnemies(simulation, leader, defence.Order, defenders).Where(e => Available(defence, e.Sector)).ToList();
        if (enemies.Count == 0 || defenders.Count == 0)
        {
            return; // no enemy the squad can face: the present assignment stands
        }

        // The teams from left to right as they stand in their primary positions, each with its members in action.
        var teams = primary.Slices
            .Select(slice => (slice.Team, Members: defenders.Count(u => squad.Member(u.Id).Team == slice.Team),
                Strength: squad.Members.Count(m => m.Team == slice.Team)))
            .Where(t => t.Members > 0).ToList();
        if (teams.Count == 0)
        {
            return;
        }

        var current = teams.Select(t => defence.Fight.Sectors?.FirstOrDefault(s => s.Team == t.Team)?.Sector ?? SectorOf(defence.Kind)).ToArray();
        var chosen = Choose(rules, enemies, [.. teams.Select(t => t.Members)], [.. teams.Select(t => t.Strength)], current);
        List<TeamSector> assigned = [.. squad.Teams
            .Select(team => (Team: team, Index: teams.FindIndex(t => t.Team == team)))
            .Where(t => t.Index >= 0)
            .Select(t => new TeamSector(t.Team, chosen[t.Index]))];
        if (defence.Fight.Sectors is { } before && before.SequenceEqual(assigned))
        {
            return;
        }

        defence.Fight.Sectors = assigned;
        simulation.Log(new SquadSectorsAssigned(simulation.TimeSeconds, leader.Id, squad.Id, [.. assigned]));
        if (!chosen.SequenceEqual(current))
        {
            // A team changes position: the members go to the spots of their team's sector (the first assignment, all on
            // the front where the squad stands, moves nobody and needs no command).
            squad.Deliveries.RemoveAll(d => d.Command is SquadTakeSectors);
            SquadSystem.Command(simulation, squad, leader, new SquadTakeSectors(assigned, RememberedPositionMoves.InContact(simulation, squad)));
        }
    }

    /// <summary>
    /// A member acts on the command to take the sectors: it goes to the spot it remembers for its team's sector, unless it
    /// stands there or is on its way there already. The command answers the fire, as a bound does (0006): it ends the
    /// member's contact drill. A member a direct order has detached from the squad does not follow it.
    /// </summary>
    public static void TakeSector(Simulation simulation, Squad squad, Unit unit, SquadTakeSectors command)
    {
        if (squad.Defence is not { Fight.Withdrawn: false } || !squad.IsFollowing(unit.Id) ||
            command.Teams.FirstOrDefault(t => t.Team == squad.Member(unit.Id).Team) is not { } sector)
        {
            return;
        }

        // A member in the contact drill has lost its DefendPosition (the drill drops it), so it never counts as on its way.
        var kind = KindOf(sector.Sector);
        if (!unit.Remembered.TryGetValue(kind, out var remembered) ||
            (unit is { CurrentOrder: DefendPosition, Defence: { } defence } && defence.Route[^1].DistanceTo(remembered.Spot) <= Tolerance.Epsilon))
        {
            return;
        }

        ContactDrillSystem.End(simulation, unit);
        ContactDrillSystem.Answer(unit);
        RememberedPositionMoves.Take(simulation, unit, kind, command.Hurry);
    }

    /// <summary>The members of the squad in action, in squad order.</summary>
    internal static List<Unit> InAction(Simulation simulation, Squad squad) =>
        [.. squad.Members.Select(m => simulation.GetUnit(m.UnitId)).Where(u => u.Health != Health.OutOfAction)];

    /// <summary>True if <paramref name="point"/> lies in forest on the map.</summary>
    internal static bool InForest(Simulation simulation, Vec2 point) =>
        simulation.Terrain is IWorldQuery world && world.IsInside(point.X, point.Y) && world.ClassAt(point.X, point.Y) == TerrainClass.Forest;

    /// <summary>
    /// The enemies in action the leader knows of, in the order of the simulation's units: where it believes each is, its
    /// sector seen from the area's centre facing the order's threat, its distance from the nearest of
    /// <paramref name="defenders"/>, and its attack points against them.
    /// </summary>
    internal static List<KnownEnemy> KnownEnemies(Simulation simulation, Unit leader, DefendArea order, List<Unit> defenders)
    {
        var rules = simulation.Config.SquadDoctrine.DefenceFight;
        if (leader.Combatant is not { } own)
        {
            return [];
        }

        var heights = defenders.Select(u => Ground(simulation, u.Position.Xy)).OfType<double>().ToList();
        double? defendersHeight = heights.Count > 0 ? heights.Average() : null;
        var observed = !simulation.Config.Combat.Observation.IsOff;
        var known = new List<KnownEnemy>();
        foreach (var unit in simulation.Units)
        {
            if (unit.Combatant is not { } theirs || theirs.Side == own.Side || unit.Health == Health.OutOfAction ||
                !CombatQueries.Knows(simulation, leader, unit))
            {
                continue;
            }

            var at = observed && leader.Belief.ByEnemy.GetValueOrDefault(unit.Id) is { } contact ? contact.Position : unit.Position.Xy;
            var distance = defenders.Count > 0 ? defenders.Min(d => d.Position.Xy.DistanceTo(at)) : 0;
            var above = Ground(simulation, at) is { } ground && defendersHeight is { } mean ? ground - mean : 0;
            var points = DefenceFightPoints.AttackPoints(rules, distance, InForest(simulation, at), above);
            known.Add(new KnownEnemy(unit.Id, at, SectorOf(rules, order, at), distance, points));
        }

        return known;
    }

    /// <summary>
    /// The sector <paramref name="point"/> lies in, seen from the area's centre facing the order's threat: the front within
    /// <see cref="DefenceFightRules.FrontHalfWidthDegrees"/> of the threat's centre, the flanks beyond it. A point behind
    /// counts in the nearer flank.
    /// </summary>
    internal static DefenceSector SectorOf(DefenceFightRules rules, DefendArea order, Vec2 point)
    {
        var offset = point - order.Area.Centre;
        if (offset.Length <= Tolerance.Epsilon)
        {
            return DefenceSector.Front;
        }

        var forward = order.Threat.Centre.Normalized();
        var to = offset.Normalized();
        var turn = Math.Atan2((forward.X * to.Y) - (forward.Y * to.X), forward.Dot(to)) * 180 / Math.PI; // positive to the left
        if (Math.Abs(turn) <= rules.FrontHalfWidthDegrees)
        {
            return DefenceSector.Front;
        }

        return turn > 0 ? DefenceSector.Left : DefenceSector.Right;
    }

    /// <summary>
    /// The leader's choice of a sector for each team (left to right): of the assignments that put a team on every sector
    /// with an enemy (as many of them as there are teams) and teams only on such sectors, the one whose cost plus switch
    /// penalty is least; level ones by the nearest-team rule, then in order. The present assignment stands unless the
    /// best beats it by more than its penalty.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="enemies">The enemies, each in a sector the squad can face.</param>
    /// <param name="members">Each team's members in action, left to right: how strong it is in its sector.</param>
    /// <param name="strength">Each team's full strength, left to right: its switch penalty is
    /// <see cref="DefenceFightRules.SwitchPenaltyPerMember"/> times this, so a team that lost a member is no cheaper to
    /// move than the others (decided 2026-12-17: the penalty is per team).</param>
    /// <param name="current">Each team's present sector, left to right.</param>
    /// <returns>Each team's sector, left to right.</returns>
    internal static DefenceSector[] Choose(
        DefenceFightRules rules, List<KnownEnemy> enemies, int[] members, int[] strength, DefenceSector[] current)
    {
        var occupied = Sectors.Where(s => enemies.Any(e => e.Sector == s)).ToArray();
        var n = members.Length;
        var cover = Math.Min(n, occupied.Length);
        var attack = occupied.Select(s => enemies.Where(e => e.Sector == s).Sum(e => e.AttackPoints)).ToArray();
        var total = attack.Sum();
        var defenders = members.Sum();

        // Half the sum over the sectors of the attack points that the defenders on it do not match: 0 when every sector's
        // share of the squad equals its share of the attack.
        double Cost(DefenceSector[] assignment)
        {
            var cost = 0.0;
            for (var s = 0; s < occupied.Length; s++)
            {
                var on = 0;
                for (var i = 0; i < n; i++)
                {
                    on += assignment[i] == occupied[s] ? members[i] : 0;
                }

                cost += Math.Abs(attack[s] - (total * on / defenders));
            }

            return cost / 2;
        }

        bool Valid(DefenceSector[] assignment) =>
            assignment.All(occupied.Contains) && assignment.Distinct().Count() >= cover;

        DefenceSector[]? best = null;
        var bestTotal = double.PositiveInfinity;
        var bestTie = double.PositiveInfinity;
        var count = 1;
        for (var i = 0; i < n; i++)
        {
            count *= occupied.Length;
        }

        for (var k = 0; k < count; k++)
        {
            var assignment = new DefenceSector[n];
            var rest = k;
            for (var i = n - 1; i >= 0; i--)
            {
                assignment[i] = occupied[rest % occupied.Length]; // team 0 is the most significant digit
                rest /= occupied.Length;
            }

            if (!Valid(assignment))
            {
                continue;
            }

            var penalty = 0.0;
            var tie = 0.0;
            for (var i = 0; i < n; i++)
            {
                penalty += assignment[i] != current[i] ? rules.SwitchPenaltyPerMember * strength[i] : 0;
                var place = n == 1 ? 1 : 2.0 * i / (n - 1); // the team's place from left (0) to right (2)
                tie += (place - (int)assignment[i]) * (place - (int)assignment[i]);
            }

            var sum = Cost(assignment) + penalty;
            if (sum < bestTotal - Epsilon || (sum <= bestTotal + Epsilon && tie < bestTie - Epsilon))
            {
                best = assignment;
                bestTotal = sum;
                bestTie = tie;
            }
        }

        if (best is null || (Valid(current) && Cost(current) <= bestTotal + Epsilon))
        {
            return current; // a change must beat the present assignment by more than its penalty
        }

        return best;
    }

    /// <summary>True if the squad can face <paramref name="sector"/>: the front always, a flank if it remembered its exchange positions.</summary>
    private static bool Available(SquadDefence defence, DefenceSector sector) => sector switch
    {
        DefenceSector.Left => defence.Remembered.Contains(PositionKind.LeftExchange),
        DefenceSector.Right => defence.Remembered.Contains(PositionKind.RightExchange),
        DefenceSector.Front => true,
        _ => true,
    };

    /// <summary>The sector of the positions of <paramref name="kind"/>: the flank of exchange positions, otherwise the front.</summary>
    private static DefenceSector SectorOf(PositionKind kind) => kind switch
    {
        PositionKind.LeftExchange => DefenceSector.Left,
        PositionKind.RightExchange => DefenceSector.Right,
        PositionKind.Primary or PositionKind.Backup => DefenceSector.Front,
        _ => DefenceSector.Front,
    };

    /// <summary>The remembered positions a team on <paramref name="sector"/> takes.</summary>
    private static PositionKind KindOf(DefenceSector sector) => sector switch
    {
        DefenceSector.Left => PositionKind.LeftExchange,
        DefenceSector.Right => PositionKind.RightExchange,
        DefenceSector.Front => PositionKind.Primary,
        _ => PositionKind.Primary,
    };

    /// <summary>The ground height at <paramref name="point"/>; null off the map.</summary>
    internal static double? Ground(Simulation simulation, Vec2 point) =>
        simulation.Terrain.Contains(point) ? simulation.Terrain.HeightAt(point) : null;
}
