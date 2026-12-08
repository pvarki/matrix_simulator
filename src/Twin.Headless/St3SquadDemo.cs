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
/// <c>scenarios/st1</c>. Its leader is ordered to defend a square of 300 m around the field against a threat from the
/// forest to the south-east (<see cref="DefendArea"/>). The area is larger than the squad needs, so the leader chooses
/// a place in it (stage D3): it estimates nine candidate places from the map and takes the best, divides the place into
/// one slice per team across the threat direction, and every member chooses its own position in its team's slice. When
/// all hold their positions the leader reconsiders the place (<see cref="SquadDefenceReady"/>); if it is not good
/// enough it places the squad again in the next best. When the squad has stood for a while, the leader is ordered to
/// defend the same area against a threat from the left of the first one, a quarter turn: it chooses a place again and
/// the squad takes up a new line. No enemy appears: the demo shows the placement only.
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

    private const double AreaHalfSideMeters = 150;
    private const double ThreatWidthDegrees = 90;

    /// <summary>The second order comes this long after the leader has settled on a place for the first.</summary>
    private const double TurnAfterSeconds = 90;

    /// <summary>The demo ends this long after the leader has settled on a place for the second order.</summary>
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
        new(DefenceArea.Rectangle(layout.Centre - new Vec2(AreaHalfSideMeters, AreaHalfSideMeters), layout.Centre + new Vec2(AreaHalfSideMeters, AreaHalfSideMeters)),
            new ObservationSector(threat, ThreatWidthDegrees));

    /// <summary>Creates the simulation with the squad placed and its leader ordered to defend the area against the first threat.</summary>
    public static Simulation Create(string scenariosRoot)
    {
        var map = ScenarioDefinition.Load(MapDirectory(scenariosRoot));
        var config = new SimulationConfig(map.TickRateHz, map.Seed)
        {
            Run = new RunInfo(Name, Commit: BuildInfo.Commit),
            Combat = CombatRules.Default with { Doctrine = map.Doctrine },
            // The demo shows the leader choosing and reconsidering a place (backlog 0009), not the preparation of 0013.
            SquadDoctrine = SquadDoctrine.Default with { DefencePreparation = DefencePreparationRules.Default with { Enabled = false } },
        };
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
    /// The script, run before every step: once the leader has settled on a place for the first order and
    /// <see cref="TurnAfterSeconds"/> have passed, it is ordered to defend the same area against a threat from the left.
    /// </summary>
    public static Action Script(Simulation simulation, string scenariosRoot)
    {
        var layout = LayoutOf(ScenarioDefinition.Load(MapDirectory(scenariosRoot)));
        var turned = false; // the leader takes a few ticks to look at the area: the order is given once
        return () =>
        {
            if (turned || SettledSince(simulation, after: 0) is not { } since || simulation.TimeSeconds < since + TurnAfterSeconds)
            {
                return;
            }

            turned = true;
            simulation.Issue(simulation.GetSquad(SquadId).LeaderId ?? Leader, Order(layout, layout.Left));
        };
    }

    /// <summary>True once the leader has settled on a place for the second order and <see cref="EndAfterSeconds"/> have passed.</summary>
    public static bool IsOver(Simulation simulation) =>
        TurnedAt(simulation) is { } turned && SettledSince(simulation, turned) is { } since && simulation.TimeSeconds >= since + EndAfterSeconds;

    /// <summary>When the leader first placed the squad against the second threat; null before that.</summary>
    private static double? TurnedAt(Simulation simulation)
    {
        var assignments = simulation.EventLog.OfType<SquadDefenceAssigned>().ToList();
        return assignments.FirstOrDefault(a => a.Threat != assignments[0].Threat)?.Time;
    }

    /// <summary>
    /// When the leader last reconsidered its place, if it has done so at or after <paramref name="after"/> and has not
    /// placed the squad again since: it is content, or no other place promises more. Null otherwise.
    /// </summary>
    private static double? SettledSince(Simulation simulation, double after)
    {
        var log = simulation.EventLog;
        for (var i = log.Count - 1; i >= 0; i--)
        {
            switch (log[i])
            {
                case SquadDefenceAssigned:
                    return null;
                case SquadDefenceReady ready:
                    return ready.Time >= after && ready.Time < simulation.TimeSeconds ? ready.Time : null;
            }
        }

        return null;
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
            var ready = log.OfType<SquadDefenceReady>().FirstOrDefault(e => e.Time >= a.Time && e.Time <= until && e.Place == a.Place);
            var verdict = ready is null
                ? "not reconsidered"
                : string.Create(CultureInfo.InvariantCulture, $"achieved {ready.Score.Total:0.00} at t={ready.Time:0.0} s, {(ready.GoodEnough ? "good enough" : "not good enough")}");
            return string.Create(CultureInfo.InvariantCulture,
                $"placement {i + 1} at t={a.Time:0.0} s: place across {a.Place?.FromMeters:0}..{a.Place?.ToMeters:0} m, " +
                $"depth {a.Place?.BackMeters:0}..{a.Place?.FrontMeters:0} m, estimate {a.Estimate?.Total:0.00} " +
                $"(best of {1 + (a.Alternatives?.Count ?? 0)}); slices left to right {string.Join(", ", a.Slices.Select(s => s.Team))}; " +
                $"{chosen} chose a position, {none} found none; {verdict}");
        });
        return assignments.Count == 0 ? "the squad was never placed" : string.Join("; ", parts);
    }
}
