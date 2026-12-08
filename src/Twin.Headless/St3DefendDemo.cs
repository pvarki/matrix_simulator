using System.Globalization;
using Twin.Sim;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;
using Twin.Sim.Scenarios;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Headless;

/// <summary>
/// A built-in demo of a single fighter finding a defensive position (<c>./dev replay st3-defend</c>, backlog 0007, smoke
/// test III). It is a demo, not a scenario file: scenario files have no orders yet, so the fighter and the order are placed
/// here with the simulation's own API. One blue fighter starts 60 m behind the K2 point of <c>scenarios/st1</c> and is
/// ordered to defend a circle of 40 m radius centred 30 m beyond that point toward a red fighter about 175 m off, with a
/// 60° threat sector centred on red. Both hold fire, so the replay shows only the choice: the fighter's
/// <c>PositionChosen</c> event, its walk (about 50 m, a minute) and where it ends. The area, the start and the radius
/// were picked by measurement: the fighter ends where red cannot see it lying prone (it sees it crouching, the posture it
/// fires from: the cover is judged prone, as in 0003).
/// </summary>
internal static class St3DefendDemo
{
    /// <summary>Name of the demo for <c>./dev replay</c>. Its map is <c>scenarios/st1</c>.</summary>
    public const string Name = "st3-defend";

    // The two fire team leaders of CombatDemo on the K2 line across a field, in ETRS-TM35FIN meters.
    private const double BlueEasting = 403871, BlueNorthing = 6687191;
    private const double RedEasting = 404009, RedNorthing = 6687083;

    /// <summary>Blue starts this far back from its K2 point (away from red), so the walk to the position is long enough to see.</summary>
    private const double StartBackMeters = 60;

    private const double AreaOffsetMeters = 30;
    private const double AreaRadiusMeters = 40;
    private const double ThreatWidthDegrees = 60;

    /// <summary>Directory of the map the demo runs on.</summary>
    public static string MapDirectory(string scenariosRoot) => Path.Combine(scenariosRoot, "st1");

    /// <summary>Creates the simulation with both fighters placed and the order given. No ticks have run yet.</summary>
    public static Simulation Create(string scenariosRoot)
    {
        var map = ScenarioDefinition.Load(MapDirectory(scenariosRoot));
        var config = new SimulationConfig(map.TickRateHz, map.Seed) { Run = new RunInfo(Name, Commit: BuildInfo.Commit), Combat = CombatRules.Default with { Doctrine = map.Doctrine } };
        var simulation = new Simulation(map.World.World, config);
        var blue = map.World.Origin.ToLocal(new EtrsPoint(BlueEasting, BlueNorthing));
        var red = map.World.Origin.ToLocal(new EtrsPoint(RedEasting, RedNorthing));
        var towardRed = (red - blue).Normalized();
        var start = blue - (towardRed * StartBackMeters);
        simulation.AddUnit("blue", start, MovementProfile.Infantry,
            new Combatant(Side.Blue, RulesOfEngagement.HoldFire, WeaponProfile.Rifle, UnitId: "blue"));
        simulation.AddUnit("red", red, MovementProfile.Infantry,
            new Combatant(Side.Red, RulesOfEngagement.HoldFire, WeaponProfile.Rifle, UnitId: "red"));
        simulation.Issue("red", new Watch(blue - red));

        simulation.Issue("blue", new DefendPosition(
            DefenceArea.Circle(blue + (towardRed * AreaOffsetMeters), AreaRadiusMeters),
            new ObservationSector(towardRed, ThreatWidthDegrees)));
        return simulation;
    }

    /// <summary>
    /// What the replay should show in words: where blue ended, and whether red, standing at its place, can see it lying prone
    /// (the cover the choice looks for) and crouching (the posture it fires from), and whether blue sees red.
    /// </summary>
    public static string Outcome(Simulation simulation)
    {
        var rules = simulation.Config.Combat;
        var world = (IWorldQuery)simulation.Terrain;
        var blue = simulation.GetUnit("blue");
        var red = simulation.GetUnit("red");
        Vec3 At(Vec2 p, double above) => p.WithZ(world.GroundHeight(p.X, p.Y) + above);
        bool RedSees(double aimHeight) =>
            LineOfSight.Between(world, At(red.Position.Xy, rules.Standing.EyeHeight), At(blue.Position.Xy, aimHeight), rules).IsVisible(rules);
        var blueSeesRed = LineOfSight.Between(world, At(blue.Position.Xy, rules.Crouching.EyeHeight),
            At(red.Position.Xy, rules.Standing.AimHeight), rules).IsVisible(rules);
        return string.Create(CultureInfo.InvariantCulture,
            $"blue ended at {blue.Position.Xy}, {blue.Position.Xy.DistanceTo(red.Position.Xy):0} m from red; " +
            $"red sees it lying prone: {(RedSees(rules.Prone.AimHeight) ? "yes" : "no")}, crouching: {(RedSees(rules.Crouching.AimHeight) ? "yes" : "no")}; " +
            $"blue sees red: {(blueSeesRed ? "yes" : "no")}");
    }

    /// <summary>True once the fighter has chosen a position and settled in it: idle and crouching.</summary>
    public static bool IsOver(Simulation simulation) =>
        simulation.EventLog.OfType<Twin.Sim.Events.PositionChosen>().Any() &&
        simulation.GetUnit("blue") is { IsIdle: true, Posture: Posture.Crouching };
}
