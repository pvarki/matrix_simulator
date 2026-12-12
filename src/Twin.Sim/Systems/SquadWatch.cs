using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// The squad leader's watch by direction (backlog 0006 A2d): in a reconnaissance contact (RC3) each team gets a direction
/// to watch, without fire areas. Given as a squad command (<see cref="SquadWatchAssignment"/>), so it reaches the members
/// with the squad's delays.
/// </summary>
internal static class SquadWatch
{
    /// <summary>
    /// The watch in a reconnaissance contact (RC3), by the teams' places now: the team nearest the enemy watches the enemy;
    /// the team nearest the main direction (farthest along it) watches it, and if that is the team watching the enemy, the
    /// next nearest comes up alongside it, on the side away from the enemy, and watches the main direction from there; the
    /// remaining team covers the rest of the 360° and the air; the machine gunner watches the enemy. With two teams the
    /// one watching the main direction covers the rest too; with one, its members take the enemy and the main direction in
    /// turn. Nothing happens if the leader knows of no enemy in action.
    /// </summary>
    public static void Reconnaissance(Simulation simulation, Squad squad, Unit leader)
    {
        var known = leader.Belief.Contacts.Where(c => simulation.GetUnit(c.EnemyId).Health != Health.OutOfAction).Select(c => c.Position).ToList();
        if (known.Count == 0)
        {
            return;
        }

        var enemy = known.Aggregate(Vec2.Zero, (sum, p) => sum + p) * (1.0 / known.Count);
        var main = MainDirection(squad, leader);
        var width = simulation.Config.SquadDoctrine.SectorWidthDegrees;
        var interval = simulation.Config.SquadDoctrine.IntervalMeters;
        var members = new SortedDictionary<string, List<Unit>>(StringComparer.Ordinal);
        foreach (var team in squad.Teams)
        {
            var inAction = squad.Members.Where(m => m.Team == team).Select(m => simulation.GetUnit(m.UnitId))
                .Where(u => u.Health != Health.OutOfAction).ToList();
            if (inAction.Count > 0)
            {
                members[team] = inAction;
            }
        }

        if (members.Count == 0)
        {
            return;
        }

        var places = new SortedDictionary<string, Vec2>(StringComparer.Ordinal);
        foreach (var (team, units) in members)
        {
            places[team] = Mean(units);
        }

        var nearest = members.Keys.OrderBy(t => places[t].DistanceTo(enemy)).ThenBy(t => t, StringComparer.Ordinal).First();
        var byMain = members.Keys.OrderByDescending(t => places[t].Dot(main)).ThenBy(t => t, StringComparer.Ordinal).ToList();
        var mainTeam = byMain.FirstOrDefault(t => t != nearest);
        var remaining = members.Keys.Where(t => t != nearest && t != mainTeam).ToList();

        var watches = new SortedDictionary<string, AssignedWatch>(StringComparer.Ordinal);
        var moves = new SortedDictionary<string, Vec2>(StringComparer.Ordinal);
        ObservationSector Toward(Vec2 direction) => new(direction.Normalized(), width);
        AssignedWatch AtEnemy(Unit u) => new([Toward(enemy - u.Position.Xy)], Air: false);
        List<ObservationSector> Rest(int start) =>
            [.. Enumerable.Range(0, 3).Select(k => Toward(Rotated(main, 90.0 * (((start + k) % 3) + 1))))];

        foreach (var unit in members[nearest])
        {
            watches[unit.Id] = AtEnemy(unit);
        }

        if (mainTeam is null)
        {
            // One team: its members take the enemy and the main direction in turn.
            for (var i = 1; i < members[nearest].Count; i += 2)
            {
                watches[members[nearest][i].Id] = new([Toward(main)], Air: true);
            }
        }
        else
        {
            var coversRest = remaining.Count == 0;
            for (var i = 0; i < members[mainTeam].Count; i++)
            {
                watches[members[mainTeam][i].Id] = coversRest
                    ? new([Toward(main), .. Rest(i)], Air: true)
                    : new([Toward(main)], Air: false);
            }

            if (byMain[0] == nearest)
            {
                Alongside(simulation, squad, members[nearest], members[mainTeam], main, enemy, interval, moves);
            }

            var k = 0;
            foreach (var unit in remaining.SelectMany(t => members[t]))
            {
                watches[unit.Id] = new(Rest(k++), Air: true);
            }
        }

        foreach (var unit in members.Values.SelectMany(u => u))
        {
            if (squad.Member(unit.Id).Role == SquadRole.MachineGunner)
            {
                watches[unit.Id] = AtEnemy(unit); // the machine gunner watches the enemy, whichever team it is in
            }
        }

        SquadSystem.Command(simulation, squad, leader, new SquadWatchAssignment(watches, moves));
    }

    /// <summary>
    /// The spots of a team coming up alongside <paramref name="first"/> (RC3): level with it along the main direction, in a
    /// line on from its outermost member on the side away from the enemy, at the squad interval. A spot the member cannot
    /// stand on is not taken (it stays).
    /// </summary>
    private static void Alongside(
        Simulation simulation, Squad squad, IReadOnlyList<Unit> first, List<Unit> next, Vec2 main, Vec2 enemy, double interval,
        SortedDictionary<string, Vec2> moves)
    {
        var place = Mean(first);
        var across = new Vec2(-main.Y, main.X);
        var side = (enemy - place).Dot(across) > 0 ? across * -1 : across;
        var outermost = first.Max(u => (u.Position.Xy - place).Dot(side));
        for (var i = 0; i < next.Count; i++)
        {
            var spot = place + (side * (outermost + (interval * (i + 1))));
            if (simulation.Terrain.Contains(spot) && SquadSlots.CanStand(simulation, next[i], squad.Corridor, spot))
            {
                moves[next[i].Id] = spot;
            }
        }
    }

    /// <summary>
    /// The main direction (RC3): the squad's way before the contact, toward its movement order's destination; without
    /// one, the way its leader faces.
    /// </summary>
    private static Vec2 MainDirection(Squad squad, Unit leader)
    {
        var here = leader.Position.Xy;
        var to = (squad.SuspendedOrder ?? leader.CurrentOrder) switch
        {
            MoveTo move => move.Destination - here,
            MoveThroughCorridor corridor => corridor.Corridor.Centerline[^1] - here,
            _ => leader.Heading,
        };
        return to.Length > Tolerance.Epsilon ? to.Normalized() : new Vec2(0, 1);
    }

    private static Vec2 Mean(IReadOnlyList<Unit> units) =>
        units.Aggregate(Vec2.Zero, (sum, u) => sum + u.Position.Xy) * (1.0 / units.Count);

    /// <summary><paramref name="direction"/> turned counter-clockwise (left) by <paramref name="degrees"/>.</summary>
    private static Vec2 Rotated(Vec2 direction, double degrees)
    {
        var a = degrees * Math.PI / 180;
        return new Vec2((direction.X * Math.Cos(a)) - (direction.Y * Math.Sin(a)), (direction.X * Math.Sin(a)) + (direction.Y * Math.Cos(a)));
    }
}
