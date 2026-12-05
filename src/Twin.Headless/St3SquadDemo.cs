using System.Globalization;
using Twin.Sim;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;
using Twin.Sim.Scenarios;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Headless;

/// <summary>
/// A built-in demo of a squad taking a defensive position, then turning it (<c>./dev replay st3-squad</c>, backlog 0009,
/// smoke test III). A blue squad of nine (three teams of three) starts in a row behind the K2 field of
/// <c>scenarios/st1</c>. Its leader is ordered to defend a circle of 50 m radius on the field against a threat from the
/// forest to the south-east (<see cref="DefendArea"/>): the squad goes there, the leader divides the area into one slice
/// per team across the threat direction, and every member chooses its own position in its team's slice. When the squad
/// has stood in its positions for a while, the leader is ordered to defend the same area against a threat from the
/// left of the first one, a quarter turn: it divides the area again and the squad takes up a new line. No enemy appears:
/// the demo shows the placement only.
/// </summary>
internal static class St3SquadDemo
{
    /// <summary>Name of the demo for <c>./dev replay</c>. Its map is <c>scenarios/st1</c>.</summary>
    public const string Name = "st3-squad";

    /// <summary>The squad's id.</summary>
    private const string SquadId = "blue";

    /// <summary>The squad leader.</summary>
    private const string Leader = "rj";

    // The K2 points of EngagementOnSt1Tests, in ETRS-TM35FIN meters: blue's field and the forest edge toward the threat.
    private const double K2Easting = 403871, K2Northing = 6687191;
    private const double EdgeEasting = 404009, EdgeNorthing = 6687083;

    /// <summary>The area's centre lies this far from K2 toward the forest.</summary>
    private const double LineOffsetMeters = 30;

    /// <summary>The squad starts this far behind the area's centre and walks there.</summary>
    private const double StartBackMeters = 80;

    /// <summary>Distance between neighbours in the row the squad starts in.</summary>
    private const double StartSpacingMeters = 3;

    private const double AreaRadiusMeters = 50;
    private const double ThreatWidthDegrees = 90;

    /// <summary>The second order comes this long after every member has taken up its first position.</summary>
    private const double TurnAfterSeconds = 90;

    /// <summary>The demo ends this long after every member has taken up its position on the second order.</summary>
    private const double EndAfterSeconds = 90;

    // The FDF's traditional squad: a command, a point and a support team of three, experience mixed so that the command
    // reaches the members at different times (backlog 0004).
    private static readonly (string Id, SquadRole Role, string Team, Experience Experience, bool MachineGun)[] Members =
    [
        (Leader, SquadRole.SquadLeader, "command", Experience.Regular, false),
        ("j1", SquadRole.Rifleman, "command", Experience.Conscript, false),
        ("j2", SquadRole.Rifleman, "command", Experience.Regular, false),
        ("pj", SquadRole.TeamLeader, "point", Experience.Conscript, false),
        ("k1", SquadRole.Rifleman, "point", Experience.Conscript, false),
        ("k2", SquadRole.Rifleman, "point", Experience.Regular, false),
        ("vj", SquadRole.SecondInCommand, "support", Experience.Regular, false),
        ("kk", SquadRole.MachineGunner, "support", Experience.Conscript, true),
        ("t1", SquadRole.Rifleman, "support", Experience.Conscript, false),
    ];

    /// <summary>Directory of the map the demo runs on.</summary>
    public static string MapDirectory(string scenariosRoot) => Path.Combine(scenariosRoot, "st1");

    /// <summary>The geometry of the demo on the map, in local metres: the area's centre, the first threat direction and its left.</summary>
    private sealed record Layout(Vec2 Centre, Vec2 Toward, Vec2 Left);

    private static Layout LayoutOf(ScenarioDefinition map)
    {
        var k2 = map.World.Origin.ToLocal(new EtrsPoint(K2Easting, K2Northing));
        var edge = map.World.Origin.ToLocal(new EtrsPoint(EdgeEasting, EdgeNorthing));
        var toward = (edge - k2).Normalized();
        return new Layout(k2 + (toward * LineOffsetMeters), toward, new Vec2(-toward.Y, toward.X));
    }

    private static DefendArea Order(Layout layout, Vec2 threat) =>
        new(DefenceArea.Circle(layout.Centre, AreaRadiusMeters), new ObservationSector(threat, ThreatWidthDegrees));

    /// <summary>Creates the simulation with the squad placed and its leader ordered to defend the area against the first threat.</summary>
    public static Simulation Create(string scenariosRoot)
    {
        var map = ScenarioDefinition.Load(MapDirectory(scenariosRoot));
        var config = new SimulationConfig(map.TickRateHz, map.Seed) { Combat = CombatRules.Default with { Doctrine = map.Doctrine } };
        var simulation = new Simulation(map.World.World, config);
        var layout = LayoutOf(map);
        var start = layout.Centre - (layout.Toward * StartBackMeters);
        for (var i = 0; i < Members.Length; i++)
        {
            var (id, _, _, experience, machineGun) = Members[i];
            var at = start + (layout.Left * ((i - ((Members.Length - 1) / 2.0)) * StartSpacingMeters));
            simulation.AddUnit(id, at, MovementProfile.Infantry, new Combatant(
                Side.Blue, RulesOfEngagement.FreeFire, machineGun ? WeaponProfile.MachineGun : WeaponProfile.Rifle, Experience: experience));
        }

        simulation.AddSquad(new SquadDefinition(
            SquadId, ["command", "point", "support"], [.. Members.Select(m => new SquadMember(m.Id, m.Role, m.Team))]));
        simulation.Issue(Leader, Order(layout, layout.Toward));
        return simulation;
    }

    /// <summary>
    /// The script, run before every step: once the squad has stood in its first positions for
    /// <see cref="TurnAfterSeconds"/>, the leader is ordered to defend the same area against a threat from the left.
    /// </summary>
    public static Action Script(Simulation simulation, string scenariosRoot)
    {
        var layout = LayoutOf(ScenarioDefinition.Load(MapDirectory(scenariosRoot)));
        var turned = false;
        return () =>
        {
            if (turned || InPositionsSince(simulation, order: 1) is not { } since || simulation.TimeSeconds < since + TurnAfterSeconds)
            {
                return;
            }

            turned = true;
            simulation.Issue(simulation.GetSquad(SquadId).LeaderId ?? Leader, Order(layout, layout.Left));
        };
    }

    /// <summary>True once the squad has stood in its positions on the second order for <see cref="EndAfterSeconds"/>.</summary>
    public static bool IsOver(Simulation simulation) =>
        InPositionsSince(simulation, order: 2) is { } since && simulation.TimeSeconds >= since + EndAfterSeconds;

    /// <summary>
    /// When the last member searched for its position on the leader's <paramref name="order"/>th assignment, if every
    /// member has searched (chosen a position or found none) and, unless a later assignment has replaced it, every member
    /// now stands still, crouching. Null otherwise.
    /// </summary>
    private static double? InPositionsSince(Simulation simulation, int order)
    {
        var log = simulation.EventLog;
        var assignments = log.OfType<SquadDefenceAssigned>().ToList();
        if (assignments.Count < order)
        {
            return null;
        }

        var from = assignments[order - 1].Time;
        var replaced = assignments.Count > order;
        var until = replaced ? assignments[order].Time : double.PositiveInfinity;
        var latest = from;
        foreach (var member in Members)
        {
            var searched = log.FirstOrDefault(e => e is PositionChosen or PositionNotFound && e.AgentId == member.Id && e.Time >= from && e.Time < until);
            if (searched is null)
            {
                return null;
            }

            latest = Math.Max(latest, searched.Time);
        }

        var still = Members.Select(m => simulation.GetUnit(m.Id)).All(u => u.IsIdle && u.Posture == Posture.Crouching);
        return replaced || still ? latest : null;
    }

    /// <summary>What happened, in words.</summary>
    public static string Outcome(Simulation simulation)
    {
        var log = simulation.EventLog;
        var assignments = log.OfType<SquadDefenceAssigned>().ToList();
        var parts = assignments.Select((a, i) =>
        {
            var until = i + 1 < assignments.Count ? assignments[i + 1].Time : double.PositiveInfinity;
            var chosen = log.OfType<PositionChosen>().Count(e => e.Time >= a.Time && e.Time < until);
            var none = log.OfType<PositionNotFound>().Count(e => e.Time >= a.Time && e.Time < until);
            var improved = log.OfType<PositionImproved>().Count(e => e.Time >= a.Time && e.Time < until);
            return string.Create(CultureInfo.InvariantCulture,
                $"order {i + 1} at t={a.Time:0.0} s: slices left to right {string.Join(", ", a.Slices.Select(s => s.Team))}; " +
                $"{chosen} chose a position, {none} found none, {improved} moves to a better one");
        });
        return assignments.Count == 0 ? "the squad was never placed" : string.Join("; ", parts);
    }
}
