using System.Globalization;
using Twin.Sim;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;
using Twin.Sim.Scenarios;
using Twin.Sim.Squads;

namespace Twin.Headless;

/// <summary>
/// A built-in demo of contacts with time and source (<c>./dev replay st1-contacts</c>, backlog 0015 B2), for watching belief
/// on the map rather than testing it. A blue squad of three stands on the big field of <c>scenarios/st1</c>, holding fire:
/// <c>b-north</c> watches north toward the wooded rise, <c>rj</c> (the leader) and <c>b-south</c> watch south, away from it.
/// A red walker, holding fire too, crosses the field toward the rise, walks 70 m into the wood, goes east inside it and
/// comes out again down the strip of field that runs south from the wood, toward blue.
/// <para>
/// What to look for: <c>b-north</c> spots red and follows it (an <c>Observed</c> contact); its spot report gives the others a
/// <c>Reported</c> contact where red was then. When red goes into the wood, <c>b-north</c>'s contact stays at the edge as
/// <c>LastSeen</c> while red walks on; when red comes out, it is observed again. Nobody fires, so nothing else happens.
/// </para>
/// </summary>
internal static class ContactsDemo
{
    /// <summary>Name of the demo for <c>./dev replay</c>. The part before the last '-' names its map in <c>scenarios/</c>.</summary>
    public const string Name = "st1-contacts";

    private const string SquadId = "blue";
    private const string Red = "red-1";

    private static readonly (string Id, SquadRole Role, Vec2 At, Vec2 Watch)[] Blue =
    [
        ("rj", SquadRole.SquadLeader, new Vec2(500, 574), new Vec2(0, -1)),
        ("b-north", SquadRole.Rifleman, new Vec2(485, 574), new Vec2(0, 1)),
        ("b-south", SquadRole.Rifleman, new Vec2(515, 574), new Vec2(0, -1)),
    ];

    /// <summary>Red's walk: across the field to the rise, into the wood, east inside it, and out again toward blue.</summary>
    private static readonly Vec2[] RedRoute =
    [
        new(440, 640), // start, on the field north-west of blue
        new(440, 770), // north into the wood on the rise (forest from y = 700 here)
        new(495, 770), // east inside the wood
        new(495, 720), // out onto the strip of field that runs south from the wood (all field at x = 485–500)
        new(495, 640), // south along it, toward blue
    ];

    /// <summary>Directory of the map the demo runs on.</summary>
    public static string MapDirectory(string scenariosRoot) => Path.Combine(scenariosRoot, "st1");

    /// <summary>Creates the simulation with both sides placed. Red's walk is driven by <see cref="Script"/>.</summary>
    public static Simulation Create(string scenariosRoot)
    {
        var map = ScenarioDefinition.Load(MapDirectory(scenariosRoot));
        var config = new SimulationConfig(map.TickRateHz, map.Seed) { Run = BuildInfo.Run(Name), Combat = CombatRules.Default with { Doctrine = map.Doctrine } };
        var simulation = new Simulation(map.World.World, config);
        foreach (var (id, _, at, _) in Blue)
        {
            simulation.AddUnit(id, at, MovementProfile.Infantry, new Combatant(Side.Blue, RulesOfEngagement.HoldFire, WeaponProfile.Rifle, SquadId));
        }

        simulation.AddSquad(new SquadDefinition(SquadId, ["command"], [.. Blue.Select(b => new SquadMember(b.Id, b.Role, "command"))]));
        foreach (var (id, _, _, watch) in Blue)
        {
            simulation.Issue(id, new Watch(watch));
        }

        simulation.AddUnit(Red, RedRoute[0], MovementProfile.Infantry, new Combatant(Side.Red, RulesOfEngagement.HoldFire, WeaponProfile.Rifle, "red"));
        return simulation;
    }

    /// <summary>The script, run before every step: sends red to the next point of its route each time it has arrived.</summary>
    public static Action Script(Simulation simulation)
    {
        var next = 1;
        return () =>
        {
            if (next < RedRoute.Length && simulation.GetUnit(Red).IsIdle)
            {
                simulation.Issue(Red, new MoveTo(RedRoute[next++]));
            }
        };
    }

    /// <summary>True once red has walked its whole route.</summary>
    public static bool IsOver(Simulation simulation) =>
        simulation.EventLog.OfType<Arrived>().Count(e => e.AgentId == Red) >= RedRoute.Length - 1;

    /// <summary>What happened, in words.</summary>
    public static string Outcome(Simulation simulation)
    {
        var log = simulation.EventLog;
        string Times<T>()
            where T : SimEvent =>
            string.Join(", ", log.OfType<T>().Select(e => string.Create(CultureInfo.InvariantCulture, $"{e.AgentId} {e.Time:0.0} s")));
        var heard = string.Join(", ", log.OfType<SpotReceived>().GroupBy(e => e.AgentId, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}"));
        return $"spotted: {Times<EnemySpotted>()}; lost: {Times<ContactLost>()}; reports received: {heard}";
    }
}
