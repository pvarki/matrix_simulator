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
/// A built-in demo of a single fighter finding a defensive position (<c>./dev replay st3-defend</c>, backlog 0006, smoke
/// test III). It is a demo, not a scenario file: scenario files have no orders yet, so the fighter and the order are placed
/// here with the simulation's own API. One blue fighter stands on the K2 line of <c>scenarios/st1</c> and is ordered to
/// defend a circle 30 m toward a red fighter 175 m off, with a 60° threat sector centred on red. Both hold fire, so the
/// replay shows only the choice: the fighter's <c>PositionChosen</c> event, its walk and where it ends.
/// </summary>
internal static class St3DefendDemo
{
    /// <summary>Name of the demo for <c>./dev replay</c>. Its map is <c>scenarios/st1</c>.</summary>
    public const string Name = "st3-defend";

    // The two fire team leaders of CombatDemo on the K2 line across a field, in ETRS-TM35FIN meters.
    private const double BlueEasting = 403871, BlueNorthing = 6687191;
    private const double RedEasting = 404009, RedNorthing = 6687083;

    private const double AreaOffsetMeters = 30;
    private const double AreaRadiusMeters = 40;
    private const double ThreatWidthDegrees = 60;

    /// <summary>Directory of the map the demo runs on.</summary>
    public static string MapDirectory(string scenariosRoot) => Path.Combine(scenariosRoot, "st1");

    /// <summary>Creates the simulation with both fighters placed and the order given. No ticks have run yet.</summary>
    public static Simulation Create(string scenariosRoot)
    {
        var map = ScenarioDefinition.Load(MapDirectory(scenariosRoot));
        var config = new SimulationConfig(map.TickRateHz, map.Seed) { Combat = CombatRules.Default with { Doctrine = map.Doctrine } };
        var simulation = new Simulation(map.World.World, config);
        var blue = map.World.Origin.ToLocal(new EtrsPoint(BlueEasting, BlueNorthing));
        var red = map.World.Origin.ToLocal(new EtrsPoint(RedEasting, RedNorthing));
        simulation.AddUnit("blue", blue, MovementProfile.Infantry,
            new Combatant(Side.Blue, RulesOfEngagement.HoldFire, WeaponProfile.Rifle, UnitId: "blue"));
        simulation.AddUnit("red", red, MovementProfile.Infantry,
            new Combatant(Side.Red, RulesOfEngagement.HoldFire, WeaponProfile.Rifle, UnitId: "red"));
        simulation.Issue("red", new Watch(blue - red));

        var towardRed = (red - blue).Normalized();
        simulation.Issue("blue", new DefendPosition(
            DefenceArea.Circle(blue + (towardRed * AreaOffsetMeters), AreaRadiusMeters),
            new ObservationSector(towardRed, ThreatWidthDegrees)));
        return simulation;
    }

    /// <summary>True once the fighter has chosen a position and settled in it: idle and crouching.</summary>
    public static bool IsOver(Simulation simulation) =>
        simulation.EventLog.OfType<Twin.Sim.Events.PositionChosen>().Any() &&
        simulation.GetUnit("blue") is { IsIdle: true, Posture: Posture.Crouching };
}
