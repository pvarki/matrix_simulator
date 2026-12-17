using System.Globalization;
using Twin.Sim;
using Twin.Sim.Combat;
using Twin.Sim.Command;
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
/// A built-in demo of the machine gunner's cover fire (<c>./dev replay st1-cover</c>, backlog 0016) on
/// <c>scenarios/st1</c>:
/// <list type="number">
/// <item>Four red riflemen take defensive positions in the forest about 20 m behind its edge, south-east of the K2 field
/// (the edge of <see cref="St3AttackDemo"/>), where they are hard to see.</item>
/// <item>When they have settled, a blue squad of nine appears on the rise in the field, about
/// <see cref="BlueStartMeters"/> off, and its leader is ordered to take the red position (<see cref="TakeObjective"/>,
/// backlog 0006). From farther back a fold of the field hides the forest edge from the machine gunner, and it gives no
/// cover fire at a zone the terrain hides (CF5).</item>
/// <item>Once the squad knows of the enemy, its teams bound one at a time. The support team's machine gunner covers each
/// bound with direction fire at the known enemies nearest the bounding team: a burst every 2 s while a team bounds, every
/// 5 s otherwise. The replay draws these bursts as amber lines.</item>
/// </list>
/// Both sides fire freely at what they see.
/// </summary>
internal static class CoverFireDemo
{
    /// <summary>Name of the demo for <c>./dev replay</c>. Its map is <c>scenarios/st1</c>.</summary>
    public const string Name = "st1-cover";

    private const string BlueSquad = "blue";
    private const string BlueLeader = "rj";

    // The K2 points of EngagementOnSt1Tests, in ETRS-TM35FIN meters: the field and the forest edge beyond it.
    private const double K2Easting = 403871, K2Northing = 6687191;
    private const double EdgeEasting = 404009, EdgeNorthing = 6687083;

    /// <summary>Red's line lies this far from K2 toward the forest: about 20 m inside it.</summary>
    private const double RedLineMeters = 202;

    /// <summary>Red's riflemen along its line, in metres across the field from its middle.</summary>
    private static readonly double[] RedOffsets = [-30, -10, 10, 30];

    /// <summary>Each red rifleman defends a circle of this radius around its place on the line.</summary>
    private const double RedAreaMeters = 10;

    private const double ThreatWidthDegrees = 90;

    /// <summary>Blue appears this far from red's line, across the field.</summary>
    private const double BlueStartMeters = 180;

    /// <summary>Distance between neighbours in the row the squad starts in, across the field.</summary>
    private const double StartSpacingMeters = 5;

    /// <summary>Blue appears this many seconds after the last red rifleman has first occupied its position.</summary>
    private const double BlueDelaySeconds = 30;

    /// <summary>The longest the script waits for red to settle before blue comes anyway.</summary>
    private const double MaxWaitSeconds = 300;

    /// <summary>The demo ends this long after blue's advance has ended, or after the last shot.</summary>
    private const double AfterSeconds = 60;

    // The FDF's traditional squad: a command, a point and a support team of three, experience mixed (backlog 0004).
    private static readonly (string Id, SquadRole Role, string Team, Experience Experience, bool MachineGun)[] Members =
    [
        ("rj", SquadRole.SquadLeader, "command", Experience.Regular, false),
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

    /// <summary>The geometry of the demo on the map, in local metres: red's line, the way toward blue, and across.</summary>
    private sealed record Layout(Vec2 RedLine, Vec2 TowardBlue, Vec2 Side);

    private static Layout LayoutOf(ScenarioDefinition map)
    {
        var k2 = map.World.Origin.ToLocal(new EtrsPoint(K2Easting, K2Northing));
        var edge = map.World.Origin.ToLocal(new EtrsPoint(EdgeEasting, EdgeNorthing));
        var towardForest = (edge - k2).Normalized();
        return new Layout(k2 + (towardForest * RedLineMeters), towardForest * -1, new Vec2(-towardForest.Y, towardForest.X));
    }

    /// <summary>Creates the simulation with red placed and ordered to its positions. Blue is placed by <see cref="Script"/>.</summary>
    public static Simulation Create(string scenariosRoot)
    {
        var map = ScenarioDefinition.Load(MapDirectory(scenariosRoot));
        var config = new SimulationConfig(map.TickRateHz, map.Seed)
        {
            Run = BuildInfo.Run(Name),
            Leader = new ScriptedLeader(LeaderAnswer.Grant, DelaySeconds: 10, PermitRadiusMeters: 25),
            Permission = map.Permission,
            Combat = CombatRules.Default with { Doctrine = map.Doctrine },
            // This demo shows cover fire, which is off by default (backlog 0016, D5).
            SquadDoctrine = SquadDoctrine.Default with { CoverFire = CoverFireRules.Default },
        };
        var simulation = new Simulation(map.World.World, config);
        var layout = LayoutOf(map);
        for (var i = 0; i < RedOffsets.Length; i++)
        {
            var id = $"red-{i + 1}";
            var place = layout.RedLine + (layout.Side * RedOffsets[i]);
            simulation.AddUnit(id, place, MovementProfile.Infantry,
                new Combatant(Side.Red, RulesOfEngagement.FreeFire, WeaponProfile.Rifle, "red"));
            simulation.Issue(id, new DefendPosition(
                DefenceArea.Circle(place, RedAreaMeters), new ObservationSector(layout.TowardBlue, ThreatWidthDegrees)));
        }

        return simulation;
    }

    /// <summary>
    /// The script, run before every step: <see cref="BlueDelaySeconds"/> after every red rifleman has first occupied its
    /// position (or <see cref="MaxWaitSeconds"/> after the start), the blue squad appears across the field and its leader
    /// is ordered to take red's line.
    /// </summary>
    public static Action Script(Simulation simulation, string scenariosRoot)
    {
        var layout = LayoutOf(ScenarioDefinition.Load(MapDirectory(scenariosRoot)));
        var occupiedAt = double.PositiveInfinity;
        var placed = false;
        return () =>
        {
            if (placed)
            {
                return;
            }

            if (double.IsPositiveInfinity(occupiedAt) && Units(simulation, Side.Red).All(Occupied(simulation)))
            {
                occupiedAt = simulation.TimeSeconds;
            }

            if (simulation.TimeSeconds < Math.Min(occupiedAt + BlueDelaySeconds, MaxWaitSeconds))
            {
                return;
            }

            placed = true;
            var start = layout.RedLine + (layout.TowardBlue * BlueStartMeters);
            for (var i = 0; i < Members.Length; i++)
            {
                var (id, _, _, experience, machineGun) = Members[i];
                var at = start + (layout.Side * (((Members.Length - 1) / 2.0 - i) * StartSpacingMeters));
                simulation.AddUnit(id, at, MovementProfile.Infantry, new Combatant(
                    Side.Blue, RulesOfEngagement.FreeFire, machineGun ? WeaponProfile.MachineGun : WeaponProfile.Rifle, BlueSquad, experience));
            }

            simulation.AddSquad(new SquadDefinition(
                BlueSquad, ["command", "point", "support"], [.. Members.Select(m => new SquadMember(m.Id, m.Role, m.Team))]));
            simulation.Issue(BlueLeader, new TakeObjective(layout.RedLine));
        };
    }

    private static IEnumerable<Unit> Units(Simulation simulation, Side side) => simulation.Units.Where(u => u.Combatant?.Side == side);

    private static Func<Unit, bool> Occupied(Simulation simulation) => unit =>
        unit.Health == Health.OutOfAction ||
        (unit.IsIdle && unit.Posture == Posture.Crouching && simulation.EventLog.OfType<PositionChosen>().Any(e => e.AgentId == unit.Id));

    /// <summary>
    /// True once blue has appeared and one side has nobody in action, or <see cref="AfterSeconds"/> after blue's advance
    /// ended or after the last shot.
    /// </summary>
    public static bool IsOver(Simulation simulation)
    {
        var blue = Units(simulation, Side.Blue).ToList();
        if (blue.Count == 0)
        {
            return false;
        }

        if (blue.All(u => u.Health == Health.OutOfAction) || Units(simulation, Side.Red).All(u => u.Health == Health.OutOfAction))
        {
            return true;
        }

        var log = simulation.EventLog;
        if (log.OfType<AdvanceEnded>().LastOrDefault(e => e.SquadId == BlueSquad) is { } ended &&
            simulation.TimeSeconds - ended.Time > AfterSeconds)
        {
            return true;
        }

        var lastShot = log.LastOrDefault(e => e is ShotFired or DirectionFired);
        return lastShot is not null && simulation.TimeSeconds - lastShot.Time > AfterSeconds;
    }

    /// <summary>What happened, in words.</summary>
    public static string Outcome(Simulation simulation)
    {
        var log = simulation.EventLog;
        var blueAppeared = log.OfType<AgentPlaced>().FirstOrDefault(e => e.Side == Side.Blue);
        var bounds = log.OfType<CommandIssued>().Count(c => c.SquadId == BlueSquad && c.Command.StartsWith("Bound ", StringComparison.Ordinal));
        var covers = log.OfType<CommandIssued>().Count(c => c.SquadId == BlueSquad && c.Command.StartsWith("CoverBound", StringComparison.Ordinal));
        var ended = log.OfType<AdvanceEnded>().LastOrDefault(e => e.SquadId == BlueSquad);
        int Out(Side side) => Units(simulation, side).Count(u => u.Health == Health.OutOfAction);
        return string.Create(CultureInfo.InvariantCulture,
            $"blue appeared at t={blueAppeared?.Time:0.0} s; {bounds} bounds, {covers} cover commands; " +
            $"{log.OfType<DirectionFired>().Count()} direction bursts, {log.OfType<ShotFired>().Count(s => s.AgentId == "kk")} aimed by kk; " +
            $"{log.OfType<ShotFired>().Count()} shots in all; advance {(ended is null ? "not ended" : $"ended at t={ended.Time:0.0} s ({ended.Reason})")}; " +
            $"out of action blue {Out(Side.Blue)}/{Members.Length} red {Out(Side.Red)}/{RedOffsets.Length}");
    }
}
