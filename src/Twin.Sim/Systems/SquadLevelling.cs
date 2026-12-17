using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// Coming level in contact (backlog 0006 A2g, CL1–CL5). At the start of the bounds the squad leader sends level every team
/// behind the front team that cannot affect the enemy (some member in action cannot fire from where it stands), all at
/// once, and tells the front team to hold. After every bound it looks again, but then a squad member in a fire sector does
/// not count (CL4). The teams take slices of the line in the open line's order (0004), and each member chooses its own
/// place in its slice, one from which it can fire (0007's search, as in 0009). A new contact drill does not end the move (CL3); two or more teams coming level at once each go by rushes
/// (CL5, <see cref="BoundRushes"/>). The turns of AD4 go on once every member is ready to fire. Called from
/// <see cref="SquadAdvancing"/>, from <see cref="SquadSystem"/> as the orders arrive, and from
/// <see cref="FiringPositionSystem"/> for the members on their way.
/// </summary>
internal static class SquadLevelling
{
    /// <summary>
    /// The squad leader looks whether any team must come level (CL1, CL4) and, if so, orders it: true if it did. The front
    /// team is the one whose place lies farthest along the axis. With <paramref name="sightOnly"/> (after a bound, CL4) a
    /// member of the squad in a fire sector does not count: only a team with a member that cannot see an enemy, or reach
    /// it, comes level.
    /// </summary>
    public static bool Start(
        Simulation simulation, Squad squad, Unit leader, SquadAdvance advance, SortedDictionary<string, Vec2> places, double front,
        IReadOnlyList<FiringPositionSearch.Target> enemies, bool sightOnly = false)
    {
        if (enemies.Count == 0)
        {
            return false;
        }

        var others = sightOnly ? new SortedSet<string>(squad.Members.Select(m => m.UnitId), StringComparer.Ordinal) : null;

        var rules = simulation.Config.SquadDoctrine.Advance;
        var frontTeam = places.First(p => advance.Progress(p.Value) >= front - Tolerance.Epsilon).Key;
        var frontPlace = places[frontTeam];
        var coming = places.Keys
            .Where(team => team != frontTeam && front - advance.Progress(places[team]) > rules.InLineDepthMeters + 1e-6 &&
                Members(simulation, squad, team).Any(m => !FiringPositionSearch.CanFireFrom(simulation, m, m.Position.Xy, enemies, others)))
            .ToList();
        if (coming.Count == 0)
        {
            return false;
        }

        // The squad faces the nearest enemy the leader knows of, seen from the front team's place (CL2).
        var nearest = enemies.OrderBy(e => e.Known.DistanceTo(frontPlace)).ThenBy(e => e.Enemy.Id, StringComparer.Ordinal).First();
        var facing = (nearest.Known - frontPlace).Length > Tolerance.Epsilon ? (nearest.Known - frontPlace).Normalized() : advance.AxisDirection;
        var left = new Vec2(-facing.Y, facing.X);
        var interval = simulation.Config.SquadDoctrine.IntervalMeters;

        // The slices lie side by side in the open line's order, from the left; the front team's is centred on its place.
        var line = FormationSlots.LineOrder(squad.Definition)
            .Select(id => squad.Member(id).Team)
            .Distinct(StringComparer.Ordinal)
            .Where(team => team == frontTeam || coming.Contains(team))
            .ToList();
        var widths = new SortedDictionary<string, double>(StringComparer.Ordinal);
        foreach (var team in line)
        {
            widths[team] = Members(simulation, squad, team).Count * interval;
        }

        var across = new SortedDictionary<string, double>(StringComparer.Ordinal) { [frontTeam] = 0 };
        var at = line.IndexOf(frontTeam);
        var edge = widths[frontTeam] / 2;
        for (var k = at - 1; k >= 0; k--)
        {
            across[line[k]] = edge + (widths[line[k]] / 2);
            edge += widths[line[k]];
        }

        edge = widths[frontTeam] / 2;
        for (var k = at + 1; k < line.Count; k++)
        {
            across[line[k]] = -(edge + (widths[line[k]] / 2));
            edge += widths[line[k]];
        }

        var orders = line.Select(team => new ComeLevel(
            team, frontPlace + (left * across[team]), facing, widths[team], rules.InLineDepthMeters,
            team == frontTeam ? Vec2.Zero : left * Math.Sign(across[team]), Front: team == frontTeam)).ToList();
        advance.Levels.AddRange(orders); // all at once: the leader acts on its own order as it gives it
        advance.LevelTaken.Clear();
        foreach (var order in orders)
        {
            SquadSystem.Command(simulation, squad, leader, order);
        }

        return true;
    }

    /// <summary>
    /// True once every member the coming-level orders move is ready to fire (AD2's rule): each order has reached it, and a
    /// member able to move has arrived, stopped, taken a firing posture and is not in a contact drill (it goes on once it
    /// has reported contact, CL3). A member the order never reached (it lapsed with no team leader to pass it on) does not
    /// hold the turns up, nor does one that cannot move now: pinned, or suppressed more than lightly (it would not crawl on),
    /// or by rushes (CL5) one that cannot rush (it would wait for a turn it never gets).
    /// </summary>
    public static bool Ready(Simulation simulation, Squad squad, SquadAdvance advance)
    {
        foreach (var order in advance.Levels)
        {
            foreach (var unit in Members(simulation, squad, order.Team))
            {
                if (!Delivered(squad, order, unit.Id))
                {
                    return false;
                }

                if (!advance.LevelTaken.Contains(unit.Id) || unit.Health == Health.Pinned ||
                    (unit.IsSuppressed && !CombatQueries.IsLightlySuppressed(simulation, unit)) ||
                    (ByRushes(squad, unit) && !BoundRushes.CanRush(unit)))
                {
                    continue; // the order lapsed for it, or it is unable to move: it does not hold the turns up
                }

                if (unit.FiringRoute is not null || unit.PostureChangeUntil is not null || unit.DesiredPosture != unit.Posture ||
                    unit.Posture == Posture.Standing || unit.Drill is not null)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// The coming-level order the member acts on (CL2): its team's, once it has taken it and while the stage lasts. Null
    /// otherwise.
    /// </summary>
    public static ComeLevel? OrderOf(Squad squad, Unit unit)
    {
        if (squad.Advance is not { } advance || !advance.LevelTaken.Contains(unit.Id))
        {
            return null;
        }

        var team = squad.Member(unit.Id).Team;
        return advance.Levels.FirstOrDefault(l => l.Team == team);
    }

    /// <summary>
    /// True if the member's team comes level by rushes (CL5): two or more teams come level at once and its team is one of
    /// them, not the front team. Also before the order has reached the member: it lies prone and waits, as on a bound.
    /// </summary>
    public static bool ByRushes(Squad squad, Unit unit) =>
        squad.Advance is { LevelByRushes: true } advance && squad.IsFollowing(unit.Id) &&
        advance.Levels.Any(l => !l.Front && l.Team == squad.Member(unit.Id).Team);

    /// <summary>
    /// True if <paramref name="order"/> has reached every member of its team (<paramref name="unitId"/> null), or that
    /// member: no delivery of it to them is pending, directly or by relay.
    /// </summary>
    public static bool Delivered(Squad squad, ComeLevel order, string? unitId = null) =>
        !squad.Deliveries.Any(d => ReferenceEquals(d.Command, order) && (unitId is null
            ? IsOf(squad, d.UnitId, order.Team) || d.RelayTo.Any(id => IsOf(squad, id, order.Team))
            : d.UnitId == unitId || d.RelayTo.Contains(unitId)));

    private static bool IsOf(Squad squad, string unitId, string team) => squad.IsFollowing(unitId) && squad.Member(unitId).Team == team;

    /// <summary>
    /// A member acts on its team's coming-level order (CL2): a member of the front team that can fire stays where it is;
    /// any other chooses the best place in the team's slice from which it can fire, then one slice farther out, and logs
    /// <see cref="PositionChosen"/>. With none, a member coming level takes the best place in its slice; one of the front
    /// team stays.
    /// </summary>
    public static void Take(Simulation simulation, Squad squad, SquadAdvance advance, Unit unit, ComeLevel order)
    {
        ContactDrillSystem.End(simulation, unit); // the leader's order answers the fire, as a bound does
        ContactDrillSystem.Answer(unit);
        unit.ReportedCannotFire = null;
        unit.WatchDirection = order.Facing;
        advance.LevelTaken.Add(unit.Id);

        // Where the others will be: a member of a team in these orders counts where it is going once it has chosen, a member
        // of the front team where it stands until then (it stays, or moves within its slice), and a member coming level not
        // at all until it has chosen. The others count where they stand.
        var fronts = new SortedSet<string>(advance.Levels.Where(l => l.Front).Select(l => l.Team), StringComparer.Ordinal);
        var levelTeams = new SortedSet<string>(advance.Levels.Select(l => l.Team), StringComparer.Ordinal);
        var moving = new SortedSet<string>(StringComparer.Ordinal); // their places are in friends instead
        var friends = new List<Vec2>();
        var teammates = new List<Vec2>();
        foreach (var member in squad.Members.Where(m => m.UnitId != unit.Id && squad.IsFollowing(m.UnitId)))
        {
            var other = simulation.GetUnit(member.UnitId);
            if (other.Health == Health.OutOfAction)
            {
                continue;
            }

            var goingTo = other.FiringRoute is { Count: > 0 } way ? way[^1] : other.Position.Xy;
            if (!levelTeams.Contains(member.Team))
            {
                teammates.Add(other.Position.Xy);
                continue;
            }

            moving.Add(other.Id);
            if (advance.LevelTaken.Contains(other.Id) || fronts.Contains(member.Team))
            {
                friends.Add(goingTo);
                teammates.Add(goingTo);
            }
        }

        var targets = Targets(simulation, squad, unit);
        bool CanFire(Vec2 point) => FiringPositionSearch.CanFireFrom(simulation, unit, point, targets, moving, friends);

        if (order.Front && CanFire(unit.Position.Xy))
        {
            Stay(simulation, unit); // it stays and fires
            return;
        }

        var threat = new ObservationSector(order.Facing, 2 * simulation.Config.Combat.Doctrine.Drill.FireSectorHalfAngleDegrees);
        DefendPositionSearch.Choice? Look(Orders.DefenceArea area, Func<Vec2, bool> accept) =>
            DefendPositionSearch.ChooseLevel(simulation, unit, area, threat, squad.Permits, accept, teammates) is { Route: not null } found ? found : null;

        var choice = Look(order.Slice, CanFire) ??
            (order.Farther is { } farther ? Look(farther, CanFire) : null) ??
            (order.Front ? null : Look(order.Slice, _ => true));
        if (choice is null)
        {
            Stay(simulation, unit); // holds where it is
            return;
        }

        var route = choice.Route!;
        var spot = route.Count > 0 ? route[^1] : unit.Position.Xy;
        simulation.Log(new PositionChosen(
            simulation.TimeSeconds, unit.Id, spot, choice.Score!, choice.Alternatives, choice.NoCoverAvailable, choice.SpotsLooked, choice.SightLines));
        FiringPositionSystem.Head(simulation, unit, [unit.Position.Xy, .. route]);
    }

    /// <summary>
    /// The member stays where it is, ready to fire: crouching, or prone while suppressed. Its drill has ended, so without
    /// this it would stand up again once the suppression wears off.
    /// </summary>
    private static void Stay(Simulation simulation, Unit unit)
    {
        FiringPositionSystem.Head(simulation, unit, [unit.Position.Xy]);
        CombatQueries.WantPosture(unit, unit.IsSuppressed ? Posture.Prone : Posture.Crouching);
    }

    /// <summary>The enemies a member fires at: those its squad leader knows of, and those it knows of itself, where it last knew them.</summary>
    private static List<FiringPositionSearch.Target> Targets(Simulation simulation, Squad squad, Unit unit)
    {
        var known = new SortedDictionary<string, Vec2>(StringComparer.Ordinal);
        if (squad.LeaderId is { } leaderId && simulation.TryGetUnit(leaderId, out var leader))
        {
            foreach (var contact in leader.Belief.Contacts)
            {
                known[contact.EnemyId] = contact.Position;
            }
        }

        foreach (var contact in unit.Belief.Contacts)
        {
            known[contact.EnemyId] = contact.Position;
        }

        return [.. known
            .Select(e => new FiringPositionSearch.Target(simulation.GetUnit(e.Key), e.Value))
            .Where(t => t.Enemy.Health != Health.OutOfAction)];
    }

    private static List<Unit> Members(Simulation simulation, Squad squad, string team) => SquadAdvancing.TeamMembers(simulation, squad, team);
}
