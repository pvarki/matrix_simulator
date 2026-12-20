using System.Globalization;
using Twin.Sim;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;
using Twin.Sim.Scenarios;

namespace Twin.Headless;

/// <summary>
/// A built-in demo of fired-upon contacts (<c>./dev replay st1-firedupon</c>, backlog 0015 B3), for watching belief on the
/// map rather than testing it. Two blue riflemen stand on the big field of <c>scenarios/st1</c>, watching south, away from
/// the wooded rise about 125 m to their north. A red rifleman lies at the rise's south edge, behind them and outside their
/// field of view, so they never see it or its muzzle flash. Red's rifle never hits: the demo is about what blue believes,
/// not about casualties.
/// <list type="number">
/// <item>Red fires at <c>b-hold</c> (holds fire, so it runs no drill and stays put) for <see cref="FirstBurstSeconds"/>.
/// Each shot is fused into the <c>FiredUpon</c> contact: the believed position settles toward red's true one and the
/// radius shrinks (backlog 0015, sprint task 2a).</item>
/// <item>Red ceases fire, gets up, walks <see cref="ShiftMeters"/> west along the rise and lies down again.
/// <c>b-hold</c>'s contact stays where the last shot put it; its radius grows in the simulation (the log keeps only the
/// radius at the last shot), and it is forgotten once that passes the forget radius, but not before the memory time.</item>
/// <item>Once <c>b-hold</c> has forgotten red, red fires at <c>b-drill</c> (returns fire) from its new place. <c>b-drill</c>'s
/// drill takes cover against where it believes red is; it may then turn, see the flash and observe red.</item>
/// </list>
/// Each phase starts on what the previous one left, not at fixed times, so changing the belief values keeps the demo whole.
/// </summary>
internal static class FiredUponDemo
{
    /// <summary>Name of the demo for <c>./dev replay</c>. The part before the last '-' names its map in <c>scenarios/</c>.</summary>
    public const string Name = "st1-firedupon";

    /// <summary>How long red fires at <c>b-hold</c>.</summary>
    private const double FirstBurstSeconds = 30;

    /// <summary>How far red moves west along the rise between its two bursts.</summary>
    private const double ShiftMeters = 60;

    /// <summary>Red is ordered to fire at <c>b-drill</c> this long; the demo ends <see cref="EndAfterSeconds"/> after that.</summary>
    private const double SecondBurstSeconds = 90;

    /// <summary>The demo ends this long after the second burst's time is up.</summary>
    private const double EndAfterSeconds = 10;

    private const string Red = "red-1";
    private const string Hold = "b-hold";
    private const string Drill = "b-drill";

    // The patrol demo's hill ambush: red at the south edge of the wooded rise, the route below on the field.
    private static readonly Vec2 RedStart = new(456, 698);
    private static readonly Vec2 HoldAt = new(490, 574);
    private static readonly Vec2 DrillAt = new(510, 574);
    private static readonly Vec2 South = new(0, -1);

    /// <summary>A rifle that never hits, so nobody is hurt and the belief is all there is to watch.</summary>
    private static WeaponProfile Blank => WeaponProfile.Rifle with { HitProbabilityAtZero = 0 };

    /// <summary>Directory of the map the demo runs on.</summary>
    public static string MapDirectory(string scenariosRoot) => Path.Combine(scenariosRoot, "st1");

    /// <summary>Creates the simulation with both sides placed. Red is told whom to fire at by <see cref="Script"/>.</summary>
    public static Simulation Create(string scenariosRoot)
    {
        var map = ScenarioDefinition.Load(MapDirectory(scenariosRoot));
        var config = new SimulationConfig(map.TickRateHz, map.Seed) { Run = BuildInfo.Run(Name), Combat = CombatRules.Default with { Doctrine = map.Doctrine } };
        var simulation = new Simulation(map.World.World, config);
        simulation.AddUnit(Hold, HoldAt, MovementProfile.Infantry, new Combatant(Side.Blue, RulesOfEngagement.HoldFire, WeaponProfile.Rifle, "blue"));
        simulation.AddUnit(Drill, DrillAt, MovementProfile.Infantry, new Combatant(Side.Blue, RulesOfEngagement.ReturnFire, WeaponProfile.Rifle, "blue"));
        simulation.Issue(Hold, new Watch(South));
        simulation.Issue(Drill, new Watch(South));

        simulation.AddUnit(Red, RedStart, MovementProfile.Infantry, new Combatant(Side.Red, RulesOfEngagement.HoldFire, Blank, "red"));
        simulation.Issue(Red, new SetPosture(Posture.Prone));
        simulation.Issue(Red, new Watch(HoldAt - RedStart));
        return simulation;
    }

    private enum Phase
    {
        Spotting,
        FirstBurst,
        GettingUp,
        Shifting,
        Waiting,
        SecondBurst,
        Over,
    }

    /// <summary>The script, run before every step: moves red through the phases in the class comment.</summary>
    public static Action Script(Simulation simulation)
    {
        var phase = Phase.Spotting;
        var since = 0.0;
        void Enter(Phase next)
        {
            phase = next;
            since = simulation.TimeSeconds;
        }

        return () =>
        {
            var now = simulation.TimeSeconds;
            switch (phase)
            {
                case Phase.Spotting when simulation.KnowsOf(Red, Hold):
                    simulation.Issue(Red, new FireAt(Hold));
                    Enter(Phase.FirstBurst);
                    break;
                case Phase.FirstBurst when now - since >= FirstBurstSeconds:
                    // Up first: a prone fighter crawls, and 60 m would take minutes.
                    simulation.Issue(Red, new CeaseFire());
                    simulation.Issue(Red, new SetPosture(Posture.Standing));
                    Enter(Phase.GettingUp);
                    break;
                case Phase.GettingUp when simulation.GetUnit(Red) is { IsIdle: true, Posture: Posture.Standing }:
                    simulation.Issue(Red, new MoveTo(RedStart + new Vec2(-ShiftMeters, 0)));
                    Enter(Phase.Shifting);
                    break;
                case Phase.Shifting when simulation.GetUnit(Red).IsIdle:
                    simulation.Issue(Red, new SetPosture(Posture.Prone));
                    simulation.Issue(Red, new Watch(DrillAt - simulation.GetUnit(Red).Position.Xy));
                    Enter(Phase.Waiting);
                    break;
                case Phase.Waiting when Forgotten(simulation) && simulation.KnowsOf(Red, Drill):
                    simulation.Issue(Red, new FireAt(Drill));
                    Enter(Phase.SecondBurst);
                    break;
                case Phase.SecondBurst when now - since >= SecondBurstSeconds:
                    simulation.Issue(Red, new CeaseFire());
                    Enter(Phase.Over);
                    break;
                default:
                    break;
            }
        };
    }

    private static bool Forgotten(Simulation simulation) =>
        simulation.EventLog.OfType<ContactForgotten>().Any(e => e.AgentId == Hold && e.EnemyId == Red);

    /// <summary>
    /// True <see cref="EndAfterSeconds"/> after the second burst's time is up, counted from red's first shot at <c>b-drill</c>
    /// (it fires as soon as it is ordered to).
    /// </summary>
    public static bool IsOver(Simulation simulation) =>
        simulation.EventLog.OfType<ShotFired>().FirstOrDefault(s => s.TargetId == Drill) is { } first &&
        simulation.TimeSeconds - first.Time >= SecondBurstSeconds + EndAfterSeconds;

    private static string At(SimEvent? e) => e is null ? "never" : string.Create(CultureInfo.InvariantCulture, $"at t={e.Time:0.0} s");

    /// <summary>What happened, in words.</summary>
    public static string Outcome(Simulation simulation)
    {
        var log = simulation.EventLog;
        int FiredUpon(string id) => log.OfType<FiredUpon>().Count(e => e.AgentId == id);
        var forgotten = log.OfType<ContactForgotten>().FirstOrDefault(e => e.AgentId == Hold);
        var observed = log.OfType<EnemySpotted>().FirstOrDefault(e => e.AgentId == Drill && e.EnemyId == Red);
        return string.Create(CultureInfo.InvariantCulture,
            $"{Hold} fired upon {FiredUpon(Hold)} times, forgot red {At(forgotten)}; {Drill} fired upon {FiredUpon(Drill)} times, spotted red {At(observed)}");
    }
}
