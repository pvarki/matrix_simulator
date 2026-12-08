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
/// A built-in demo of an attack across open ground on a defended forest edge (<c>./dev replay st3-attack</c>, backlogs
/// 0007 and 0008, smoke test III). The reverse of <see cref="St3ContactDemo"/>: eight red fighters (one machine gun) take
/// defensive positions along the forest edge south-east of the K2 field of <c>scenarios/st1</c>, in one shared circle of
/// 60 m radius (as a squad leader's order would; they hold together as a chain), facing back across the field, and improve
/// them while calm (0008). When they have had
/// <see cref="BlueDelaySeconds"/> to settle, eight blue fighters (one machine gun) appear on the far side of the field,
/// about 250 m off, and walk straight at the forest edge. Both sides fire freely at what they see, so the fire fight
/// starts when the defenders spot the attackers on the open field. Blue appearing only when it sets off is the demo's way
/// of keeping it out of the replay until then.
/// </summary>
internal static class St3AttackDemo
{
    /// <summary>Name of the demo for <c>./dev replay</c>. Its map is <c>scenarios/st1</c>.</summary>
    public const string Name = "st3-attack";

    // The K2 points of EngagementOnSt1Tests, in ETRS-TM35FIN meters: the field and the forest edge beyond it.
    private const double K2Easting = 403871, K2Northing = 6687191;
    private const double EdgeEasting = 404009, EdgeNorthing = 6687083;

    /// <summary>Red's line lies this far from K2 toward the forest: about the forest edge.</summary>
    private const double RedLineMeters = 180;

    /// <summary>Red starts this far inside the forest behind its line and walks to its positions.</summary>
    private const double RedStartBackMeters = 30;

    /// <summary>Blue appears this far from red's line, across the field.</summary>
    private const double BlueStartMeters = 250;

    /// <summary>The group's one shared area is a circle of this radius around the middle of red's line.</summary>
    private const double AreaRadiusMeters = 60;
    private const double ThreatWidthDegrees = 90;

    /// <summary>Blue appears this many seconds after the last red fighter has first occupied its position.</summary>
    private const double BlueDelaySeconds = 90;

    private static readonly double[] Offsets = [-105, -75, -45, -15, 15, 45, 75, 105];

    /// <summary>Which of the eight carries the machine gun (on each side).</summary>
    private const int MachineGunIndex = 3;

    /// <summary>Directory of the map the demo runs on.</summary>
    public static string MapDirectory(string scenariosRoot) => Path.Combine(scenariosRoot, "st1");

    /// <summary>The geometry of the demo on the map, in local metres: red's line and the way toward blue.</summary>
    private sealed record Layout(Vec2 RedLine, Vec2 TowardBlue, Vec2 Side);

    private static Layout LayoutOf(ScenarioDefinition map)
    {
        var k2 = map.World.Origin.ToLocal(new EtrsPoint(K2Easting, K2Northing));
        var edge = map.World.Origin.ToLocal(new EtrsPoint(EdgeEasting, EdgeNorthing));
        var towardForest = (edge - k2).Normalized();
        return new Layout(k2 + (towardForest * RedLineMeters), towardForest * -1, new Vec2(-towardForest.Y, towardForest.X));
    }

    private static string Id(string side, int i) => i == MachineGunIndex ? $"{side}-mg" : $"{side}-{i + 1}";

    /// <summary>Creates the simulation with red placed and ordered to its positions. Blue is placed by <see cref="Script"/>.</summary>
    public static Simulation Create(string scenariosRoot)
    {
        var map = ScenarioDefinition.Load(MapDirectory(scenariosRoot));
        var config = new SimulationConfig(map.TickRateHz, map.Seed) { Run = new RunInfo(Name, Commit: BuildInfo.Commit), Combat = CombatRules.Default with { Doctrine = map.Doctrine } };
        var simulation = new Simulation(map.World.World, config);
        var layout = LayoutOf(map);
        for (var i = 0; i < Offsets.Length; i++)
        {
            var id = Id("red", i);
            var centre = layout.RedLine + (layout.Side * Offsets[i]);
            simulation.AddUnit(id, centre - (layout.TowardBlue * RedStartBackMeters), MovementProfile.Infantry,
                new Combatant(Side.Red, RulesOfEngagement.FreeFire, i == MachineGunIndex ? WeaponProfile.MachineGun : WeaponProfile.Rifle, "red"));
            simulation.Issue(id, new DefendPosition(
                DefenceArea.Circle(layout.RedLine, AreaRadiusMeters), new ObservationSector(layout.TowardBlue, ThreatWidthDegrees)));
        }

        return simulation;
    }

    /// <summary>
    /// The script, run before every step: <see cref="BlueDelaySeconds"/> after every red fighter has first occupied its
    /// position, blue appears across the field and attacks: each blue fighter walks at the red position opposite it.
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

            if (simulation.TimeSeconds < occupiedAt + BlueDelaySeconds)
            {
                return;
            }

            placed = true;
            for (var i = 0; i < Offsets.Length; i++)
            {
                var id = Id("blue", i);
                var lane = layout.Side * Offsets[i];
                simulation.AddUnit(id, layout.RedLine + (layout.TowardBlue * BlueStartMeters) + lane, MovementProfile.Infantry,
                    new Combatant(Side.Blue, RulesOfEngagement.FreeFire, i == MachineGunIndex ? WeaponProfile.MachineGun : WeaponProfile.Rifle, "blue"));
                simulation.Issue(id, new MoveTo(layout.RedLine + lane));
            }
        };
    }

    private static IEnumerable<Unit> Units(Simulation simulation, Side side) => simulation.Units.Where(u => u.Combatant?.Side == side);

    private static Func<Unit, bool> Occupied(Simulation simulation) => unit =>
        unit.Health == Health.OutOfAction ||
        (unit.IsIdle && unit.Posture == Posture.Crouching && simulation.EventLog.OfType<PositionChosen>().Any(e => e.AgentId == unit.Id));

    /// <summary>True once blue has appeared and one side is out of action, or the shooting has been over for a minute.</summary>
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

        var lastShot = simulation.EventLog.OfType<ShotFired>().LastOrDefault();
        return lastShot is not null && simulation.TimeSeconds - lastShot.Time > 60;
    }

    /// <summary>What happened, in words.</summary>
    public static string Outcome(Simulation simulation)
    {
        var log = simulation.EventLog;
        var firstShot = log.OfType<ShotFired>().FirstOrDefault();
        var blueAppeared = log.OfType<AgentPlaced>().FirstOrDefault(e => e.Side == Side.Blue);
        int Out(Side side) => Units(simulation, side).Count(u => u.Health == Health.OutOfAction);
        return string.Create(CultureInfo.InvariantCulture,
            $"blue appeared at t={blueAppeared?.Time:0.0} s; first shot at t={firstShot?.Time:0.0} s by {firstShot?.AgentId ?? "nobody"}; " +
            $"{log.OfType<ShotFired>().Count()} shots; {log.OfType<PositionImproved>().Count()} red position improvements; " +
            $"out of action blue {Out(Side.Blue)}/{Offsets.Length} red {Out(Side.Red)}/{Offsets.Length}");
    }
}
