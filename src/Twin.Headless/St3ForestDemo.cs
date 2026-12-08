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

namespace Twin.Headless;

/// <summary>
/// A built-in demo of a squad defending from the forest, moving to a second area and being attacked there
/// (<c>./dev replay st3-forest</c>, backlog 0009, smoke test III). On <c>scenarios/st1</c>:
/// <list type="number">
/// <item>A blue squad of nine starts in the forest block east of the K2 field. Its leader is ordered to defend that block
/// (<see cref="FirstArea"/>) against a threat from the west, across the field (<see cref="DefendArea"/>): it chooses a
/// place, the members choose their positions in their slices, and the leader reconsiders the place.</item>
/// <item><see cref="SecondOrderAfterSeconds"/> after the leader has settled, it is ordered to defend the forest block
/// north-west of the first (<see cref="SecondArea"/>), again against a threat from the west, across the field north of
/// the K2 field. The forest joins the two blocks, so the squad moves through it.</item>
/// <item><see cref="RedAfterSeconds"/> after the leader has settled there, a red squad of nine appears in the forest
/// on the far side of that field and attacks the blue squad's area (<see cref="Attack"/>, backlog 0006).</item>
/// </list>
/// Both sides fire freely at what they see. If a squad never settles, each step still comes after
/// <see cref="MaxWaitSeconds"/>, so the demo always ends.
/// </summary>
internal static class St3ForestDemo
{
    /// <summary>Name of the demo for <c>./dev replay</c>. Its map is <c>scenarios/st1</c>.</summary>
    public const string Name = "st3-forest";

    private const string BlueSquad = "blue";
    private const string RedSquad = "red";
    private const string BlueLeader = "rj";
    private const string RedLeader = "r-rj";

    /// <summary>The forest block east of the K2 field, in local metres (x 640 to 760, y 500 to 600).</summary>
    private static readonly DefenceArea FirstArea = DefenceArea.Rectangle(new Vec2(640, 500), new Vec2(760, 600));

    /// <summary>The forest block north-west of the first, east of the field north of K2 (x 530 to 650, y 600 to 690).</summary>
    private static readonly DefenceArea SecondArea = DefenceArea.Rectangle(new Vec2(530, 600), new Vec2(650, 690));

    /// <summary>Both threats come from the west, across a field.</summary>
    private static readonly Vec2 West = new(-1, 0);

    private const double ThreatWidthDegrees = 90;

    /// <summary>The blue squad starts in a row, north to south, in the middle of the first area (clear of the buildings at its east side).</summary>
    private static readonly Vec2 BlueStart = new(700, 540);

    /// <summary>The red squad appears in a row, north to south, in the forest west of the field north of K2.</summary>
    private static readonly Vec2 RedStart = new(300, 650);

    /// <summary>Distance between neighbours in the rows the squads start in.</summary>
    private const double StartSpacingMeters = 4;

    /// <summary>The second order comes this long after the leader has settled on a place in the first area.</summary>
    private const double SecondOrderAfterSeconds = 60;

    /// <summary>Red appears this long after the leader has settled on a place in the second area.</summary>
    private const double RedAfterSeconds = 60;

    /// <summary>The longest the script waits for the leader to settle before it goes on anyway.</summary>
    private const double MaxWaitSeconds = 900;

    /// <summary>The demo ends when nobody has fired for this long after the first shot.</summary>
    private const double QuietSeconds = 120;

    /// <summary>The demo ends this long after red appeared if nobody has fired.</summary>
    private const double NoFightSeconds = 1200;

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

    private static DefendArea Order(DefenceArea area) => new(area, new ObservationSector(West, ThreatWidthDegrees));

    /// <summary>Creates the simulation with the blue squad placed and its leader ordered to defend the first area.</summary>
    public static Simulation Create(string scenariosRoot)
    {
        var map = ScenarioDefinition.Load(MapDirectory(scenariosRoot));
        var config = new SimulationConfig(map.TickRateHz, map.Seed)
        {
            Run = new RunInfo(Name, Commit: BuildInfo.Commit),
            Leader = new ScriptedLeader(LeaderAnswer.Grant, DelaySeconds: 10, PermitRadiusMeters: 25),
            Permission = map.Permission,
            Combat = CombatRules.Default with { Doctrine = map.Doctrine },
            // The demo waits for the squad to settle after placing it, not for it to prepare its exchange positions
            // (backlog 0013): preparing is off here until stage E3 makes the demo wait for it.
            SquadDoctrine = SquadDoctrine.Default with { DefencePreparation = DefencePreparationRules.Default with { Enabled = false } },
        };
        var simulation = new Simulation(map.World.World, config);
        AddSquad(simulation, BlueSquad, Side.Blue, prefix: string.Empty, BlueStart);
        simulation.Issue(BlueLeader, Order(FirstArea));
        return simulation;
    }

    private static void AddSquad(Simulation simulation, string squadId, Side side, string prefix, Vec2 start)
    {
        for (var i = 0; i < Members.Length; i++)
        {
            var (id, _, _, experience, machineGun) = Members[i];
            var at = start + new Vec2(0, ((Members.Length - 1) / 2.0 - i) * StartSpacingMeters);
            simulation.AddUnit(prefix + id, at, MovementProfile.Infantry, new Combatant(
                side, RulesOfEngagement.FreeFire, machineGun ? WeaponProfile.MachineGun : WeaponProfile.Rifle, squadId, experience));
        }

        simulation.AddSquad(new SquadDefinition(
            squadId, ["command", "point", "support"], [.. Members.Select(m => new SquadMember(prefix + m.Id, m.Role, m.Team))]));
    }

    /// <summary>
    /// The script, run before every step: the second order once the leader has settled in the first area, then the red
    /// squad's attack once it has settled in the second.
    /// </summary>
    public static Action Script(Simulation simulation)
    {
        var secondOrderAt = double.NaN;
        var redAt = double.NaN;
        return () =>
        {
            var now = simulation.TimeSeconds;
            if (double.IsNaN(secondOrderAt))
            {
                if (Due(simulation, after: 0, SecondOrderAfterSeconds))
                {
                    secondOrderAt = now;
                    simulation.Issue(LeaderOf(simulation, BlueSquad) ?? BlueLeader, Order(SecondArea));
                }

                return;
            }

            if (double.IsNaN(redAt) && Due(simulation, after: secondOrderAt, RedAfterSeconds))
            {
                redAt = now;
                AddSquad(simulation, RedSquad, Side.Red, prefix: "r-", RedStart);
                simulation.Issue(RedLeader, new Attack(SecondArea.Centre));
            }
        };
    }

    /// <summary>
    /// True once the blue leader has settled on a place for an order given at <paramref name="after"/> and
    /// <paramref name="delay"/> has passed, or <see cref="MaxWaitSeconds"/> after the order in any case.
    /// </summary>
    private static bool Due(Simulation simulation, double after, double delay) =>
        simulation.TimeSeconds >= after + MaxWaitSeconds ||
        (SettledSince(simulation, after) is { } since && simulation.TimeSeconds >= since + delay);

    private static string? LeaderOf(Simulation simulation, string squadId) => simulation.GetSquad(squadId).LeaderId;

    /// <summary>
    /// When the blue leader last reconsidered its place, if it did so at or after <paramref name="after"/> and has not
    /// placed the squad again since: it is content, or no other place promises more. Null otherwise.
    /// </summary>
    private static double? SettledSince(Simulation simulation, double after)
    {
        var log = simulation.EventLog;
        for (var i = log.Count - 1; i >= 0; i--)
        {
            switch (log[i])
            {
                case SquadDefenceAssigned { SquadId: BlueSquad }:
                    return null;
                case SquadDefenceReady { SquadId: BlueSquad } ready:
                    return ready.Time >= after && ready.Time < simulation.TimeSeconds ? ready.Time : null;
            }
        }

        return null;
    }

    private static IEnumerable<Unit> Units(Simulation simulation, Side side) => simulation.Units.Where(u => u.Combatant?.Side == side);

    /// <summary>
    /// True once red has appeared and one side has nobody in action, or nobody has fired for <see cref="QuietSeconds"/>
    /// after the first shot, or nobody has fired <see cref="NoFightSeconds"/> after red appeared.
    /// </summary>
    public static bool IsOver(Simulation simulation)
    {
        var log = simulation.EventLog;
        var redAppeared = log.OfType<AgentPlaced>().FirstOrDefault(e => e.Side == Side.Red);
        if (redAppeared is null)
        {
            return false;
        }

        if (Units(simulation, Side.Blue).All(u => u.Health == Health.OutOfAction) ||
            Units(simulation, Side.Red).All(u => u.Health == Health.OutOfAction))
        {
            return true;
        }

        var lastShot = log.OfType<ShotFired>().LastOrDefault();
        return lastShot is null
            ? simulation.TimeSeconds - redAppeared.Time > NoFightSeconds
            : simulation.TimeSeconds - lastShot.Time > QuietSeconds;
    }

    /// <summary>What happened, in words.</summary>
    public static string Outcome(Simulation simulation)
    {
        var log = simulation.EventLog;
        var assignments = log.OfType<SquadDefenceAssigned>().Where(a => a.SquadId == BlueSquad).ToList();
        var placements = assignments.Select((a, i) =>
        {
            var until = i + 1 < assignments.Count ? assignments[i + 1].Time : double.PositiveInfinity;
            var chosen = log.OfType<PositionChosen>().Count(e => e.Time >= a.Time && e.Time < until && !e.AgentId.StartsWith("r-", StringComparison.Ordinal));
            var none = log.OfType<PositionNotFound>().Count(e => e.Time >= a.Time && e.Time < until && !e.AgentId.StartsWith("r-", StringComparison.Ordinal));
            var ready = log.OfType<SquadDefenceReady>().FirstOrDefault(e => e.Time >= a.Time && e.Time <= until && e.Place == a.Place);
            var verdict = ready is null
                ? "not reconsidered"
                : string.Create(CultureInfo.InvariantCulture, $"achieved {ready.Score.Total:0.00} at t={ready.Time:0.0} s, {(ready.GoodEnough ? "good enough" : "not good enough")}");
            return string.Create(CultureInfo.InvariantCulture,
                $"placement {i + 1} at t={a.Time:0.0} s (estimate {a.Estimate?.Total:0.00}, best of {1 + (a.Alternatives?.Count ?? 0)}): " +
                $"{chosen} chose a position, {none} found none; {verdict}");
        });
        var redAppeared = log.OfType<AgentPlaced>().FirstOrDefault(e => e.Side == Side.Red);
        var firstShot = log.OfType<ShotFired>().FirstOrDefault();
        int Out(Side side) => Units(simulation, side).Count(u => u.Health == Health.OutOfAction);
        var fight = redAppeared is null
            ? "red never appeared"
            : string.Create(CultureInfo.InvariantCulture,
                $"red appeared at t={redAppeared.Time:0.0} s; first shot at t={firstShot?.Time:0.0} s by {firstShot?.AgentId ?? "nobody"}; " +
                $"{log.OfType<ShotFired>().Count()} shots; out of action blue {Out(Side.Blue)}/{Members.Length} red {Out(Side.Red)}/{Members.Length}");
        return (assignments.Count == 0 ? "the squad was never placed" : string.Join("; ", placements)) + "; " + fight;
    }
}
