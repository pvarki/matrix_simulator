using System.Globalization;
using Twin.Sim;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;
using Twin.Sim.Scenarios;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Headless;

/// <summary>
/// A built-in demo of a defence meeting an attack (<c>./dev replay st3-contact</c>, backlog 0007, smoke test III). Four blue
/// fighters take defensive positions on the K2 field of <c>scenarios/st1</c>: the group is given one shared circle of
/// 50 m radius on the field (as a squad leader's order would; they start 60 m apart behind it and hold together as a chain,
/// backlog 0008), and a 90° threat sector toward the forest to the south-east. When all of
/// them have occupied their positions, six red fighters (one machine gun) appear about 300 m off inside that forest, where
/// blue cannot see them (measured: from the line nothing 250 m or more into the forest is visible), and advance on blue.
/// Both sides fire freely at what they see, so the fire fight starts when red reaches the forest edge, about 150 m from
/// blue, and the two sides spot each other. From then on the simulation decides: spotting, fire, each fighter's drill.
/// Red appearing only when it sets off is the demo's way of keeping it out of the replay until then; the simulation has no
/// "unseen" layer in the viewer.
/// </summary>
internal static class St3ContactDemo
{
    /// <summary>Name of the demo for <c>./dev replay</c>. Its map is <c>scenarios/st1</c>.</summary>
    public const string Name = "st3-contact";

    // The K2 points of EngagementOnSt1Tests, in ETRS-TM35FIN meters: blue's field and the forest edge toward red.
    private const double K2Easting = 403871, K2Northing = 6687191;
    private const double EdgeEasting = 404009, EdgeNorthing = 6687083;

    /// <summary>Blue's line lies this far from K2 toward the forest; the areas sit on it.</summary>
    private const double LineOffsetMeters = 30;

    /// <summary>Blue starts this far behind its line and walks to its positions.</summary>
    private const double StartBackMeters = 60;

    /// <summary>The group's one shared area is a circle of this radius around the middle of its line.</summary>
    private const double AreaRadiusMeters = 50;
    private const double ThreatWidthDegrees = 90;

    /// <summary>Red appears this far from blue's line, inside the forest.</summary>
    private const double RedStartMeters = 300;

    /// <summary>Red appears this many seconds after the last blue fighter has occupied its position.</summary>
    private const double RedDelaySeconds = 10;

    private static readonly double[] BlueOffsets = [-90, -30, 30, 90];
    private static readonly (string Id, double Offset, bool MachineGun)[] Red =
    [
        ("red-1", -75, false), ("red-2", -45, false), ("red-3", -15, false),
        ("red-mg", 15, true), ("red-4", 45, false), ("red-5", 75, false),
    ];

    /// <summary>Directory of the map the demo runs on.</summary>
    public static string MapDirectory(string scenariosRoot) => Path.Combine(scenariosRoot, "st1");

    /// <summary>The geometry of the demo on the map, in local metres.</summary>
    private sealed record Layout(Vec2 Line, Vec2 Toward, Vec2 Side);

    private static Layout LayoutOf(ScenarioDefinition map)
    {
        var k2 = map.World.Origin.ToLocal(new EtrsPoint(K2Easting, K2Northing));
        var edge = map.World.Origin.ToLocal(new EtrsPoint(EdgeEasting, EdgeNorthing));
        var toward = (edge - k2).Normalized();
        return new Layout(k2 + (toward * LineOffsetMeters), toward, new Vec2(-toward.Y, toward.X));
    }

    /// <summary>Creates the simulation with blue placed and ordered to its positions. Red is placed by <see cref="Script"/>.</summary>
    public static Simulation Create(string scenariosRoot)
    {
        var map = ScenarioDefinition.Load(MapDirectory(scenariosRoot));
        var config = new SimulationConfig(map.TickRateHz, map.Seed) { Run = new RunInfo(Name, Commit: BuildInfo.Commit), Combat = CombatRules.Default with { Doctrine = map.Doctrine } };
        var simulation = new Simulation(map.World.World, config);
        var layout = LayoutOf(map);
        for (var i = 0; i < BlueOffsets.Length; i++)
        {
            var id = $"blue-{i + 1}";
            var centre = layout.Line + (layout.Side * BlueOffsets[i]);
            simulation.AddUnit(id, centre - (layout.Toward * StartBackMeters), MovementProfile.Infantry,
                new Combatant(Side.Blue, RulesOfEngagement.FreeFire, WeaponProfile.Rifle, UnitId: "blue"));
            simulation.Issue(id, new DefendPosition(
                DefenceArea.Circle(layout.Line, AreaRadiusMeters), new ObservationSector(layout.Toward, ThreatWidthDegrees)));
        }

        return simulation;
    }

    /// <summary>
    /// The script, run before every step: once every blue fighter has occupied its position (idle and crouching after its
    /// <see cref="PositionChosen"/>), and <see cref="RedDelaySeconds"/> more, red appears in the forest and advances on blue.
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

            if (double.IsPositiveInfinity(occupiedAt) && Blue(simulation).All(Occupied(simulation)))
            {
                occupiedAt = simulation.TimeSeconds;
            }

            if (simulation.TimeSeconds < occupiedAt + RedDelaySeconds)
            {
                return;
            }

            placed = true;
            foreach (var (id, offset, machineGun) in Red)
            {
                var start = layout.Line + (layout.Toward * RedStartMeters) + (layout.Side * offset);
                simulation.AddUnit(id, start, MovementProfile.Infantry,
                    new Combatant(Side.Red, RulesOfEngagement.FreeFire, machineGun ? WeaponProfile.MachineGun : WeaponProfile.Rifle, "red"));
                simulation.Issue(id, new MoveTo(layout.Line + (layout.Side * offset)));
            }
        };
    }

    private static IEnumerable<Unit> Blue(Simulation simulation) => simulation.Units.Where(u => u.Combatant?.Side == Side.Blue);

    private static Func<Unit, bool> Occupied(Simulation simulation) => unit =>
        unit.Health == Health.OutOfAction ||
        (unit.IsIdle && unit.Posture == Posture.Crouching && simulation.EventLog.OfType<PositionChosen>().Any(e => e.AgentId == unit.Id));

    /// <summary>True once red has appeared and one side is out of action, or the shooting has been over for a minute.</summary>
    public static bool IsOver(Simulation simulation)
    {
        var red = simulation.Units.Where(u => u.Combatant?.Side == Side.Red).ToList();
        if (red.Count == 0)
        {
            return false;
        }

        if (red.All(u => u.Health == Health.OutOfAction) || Blue(simulation).All(u => u.Health == Health.OutOfAction))
        {
            return true;
        }

        var lastShot = simulation.EventLog.OfType<ShotFired>().LastOrDefault();
        return lastShot is not null && simulation.TimeSeconds - lastShot.Time > 60;
    }

    /// <summary>What happened, in words.</summary>
    public static string Outcome(Simulation simulation)
    {
        var log = simulation.EventLog;
        var firstShot = log.OfType<ShotFired>().FirstOrDefault();
        var redAppeared = log.OfType<AgentPlaced>().FirstOrDefault(e => e.Side == Side.Red);
        int Out(Side side) => simulation.Units.Count(u => u.Combatant?.Side == side && u.Health == Health.OutOfAction);
        return string.Create(CultureInfo.InvariantCulture,
            $"red appeared at t={redAppeared?.Time:0.0} s; first shot at t={firstShot?.Time:0.0} s by {firstShot?.AgentId ?? "nobody"}; " +
            $"{log.OfType<ShotFired>().Count()} shots; out of action blue {Out(Side.Blue)}/{BlueOffsets.Length} red {Out(Side.Red)}/{Red.Length}");
    }
}
