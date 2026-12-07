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
/// A built-in demo of a squad preparing the defence of a forested hilltop and then being attacked there
/// (<c>./dev replay st3-hilltop</c>, backlogs 0009 and 0011). On <c>scenarios/st1</c>:
/// <list type="number">
/// <item>A blue squad of nine starts at the foot of the wooded hill east of the K2 field. Its top (about 40 m) stands some
/// 18 m above the field. The squad's leader is ordered to defend the hilltop (<see cref="Hilltop"/>) against a threat
/// from the west, across the field (<see cref="DefendArea"/>). It chooses a place, the members choose their positions in
/// their slices, and the leader reconsiders the place (0009).</item>
/// <item>In peacetime the leader then prepares the defence (0011, stage E1). The squad remembers its primary positions,
/// takes and remembers exchange positions for a threat turned 60° to the left, returns to the primary positions, and
/// does the same for the right flank. No friendly troops are near, so neither flank is skipped.</item>
/// <item><see cref="RedAfterSeconds"/> after the squad is back in its primary positions, a red squad of nine appears in
/// the forest strip along the field's south side, west-south-west of the hill and inside the threat sector, and attacks
/// the hilltop (<see cref="Attack"/>, backlog 0006). The strip covers it to within about 100 m of the hill. Red halts and
/// fights where it first sees the defenders: from the far side of the open field (about 400 m) neither side hit
/// anybody.</item>
/// </list>
/// Both sides fire freely at what they see. Contact stops any preparation still under way. If the squad never finishes
/// preparing, red still comes after <see cref="MaxWaitSeconds"/>, so the demo always ends. Backup positions (0011 stage
/// E2) are not built yet.
/// </summary>
internal static class St3HilltopDemo
{
    /// <summary>Name of the demo for <c>./dev replay</c>. Its map is <c>scenarios/st1</c>.</summary>
    public const string Name = "st3-hilltop";

    private const string BlueSquad = "blue";
    private const string RedSquad = "red";
    private const string BlueLeader = "rj";
    private const string RedLeader = "r-rj";

    /// <summary>The wooded hilltop east of the K2 field: a circle of 60 m around its top, in local metres.</summary>
    private static readonly DefenceArea Hilltop = DefenceArea.Circle(new Vec2(690, 540), 60);

    /// <summary>The threat comes from the west, across the field.</summary>
    private static readonly Vec2 West = new(-1, 0);

    private const double ThreatWidthDegrees = 90;

    /// <summary>The blue squad starts in a row, north to south, in the forest at the hill's south-eastern foot.</summary>
    private static readonly Vec2 BlueStart = new(730, 480);

    /// <summary>The red squad appears in a row, north to south, in the forest strip south of the field, about 240 m west-south-west of the top.</summary>
    private static readonly Vec2 RedStart = new(470, 485);

    /// <summary>Distance between neighbours in the rows the squads start in.</summary>
    private const double StartSpacingMeters = 4;

    /// <summary>Red appears this long after the squad is back in its primary positions with its preparation done.</summary>
    private const double RedAfterSeconds = 60;

    /// <summary>The longest the script waits for the squad to finish preparing before red comes anyway.</summary>
    private const double MaxWaitSeconds = 2400;

    /// <summary>A member counts as back in its primary position within this distance of the spot it remembered.</summary>
    private const double BackWithinMeters = 1.5;

    /// <summary>The demo ends when nobody has fired for this long after the first shot (the fight comes in bursts, with lulls of two minutes).</summary>
    private const double QuietSeconds = 300;

    /// <summary>How <see cref="CommandIssued"/> writes the leader's command to go back to the primary positions (backlog 0011).</summary>
    private const string ReturnToPositionsCommand = "ReturnToPositions";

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

    /// <summary>Creates the simulation with the blue squad placed and its leader ordered to defend the hilltop.</summary>
    public static Simulation Create(string scenariosRoot)
    {
        var map = ScenarioDefinition.Load(MapDirectory(scenariosRoot));
        var config = new SimulationConfig(map.TickRateHz, map.Seed)
        {
            Leader = new ScriptedLeader(LeaderAnswer.Grant, DelaySeconds: 10, PermitRadiusMeters: 25),
            Permission = map.Permission,
            Combat = CombatRules.Default with { Doctrine = map.Doctrine },
            // The default doctrine prepares the defence (backlog 0011): this demo shows it.
            SquadDoctrine = SquadDoctrine.Default,
        };
        var simulation = new Simulation(map.World.World, config);
        AddSquad(simulation, BlueSquad, Side.Blue, prefix: string.Empty, BlueStart);
        simulation.Issue(BlueLeader, new DefendArea(Hilltop, new ObservationSector(West, ThreatWidthDegrees)));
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
    /// The script, run before every step: the red squad's attack <see cref="RedAfterSeconds"/> after the blue squad has
    /// finished preparing its defence, or <see cref="MaxWaitSeconds"/> after the start in any case.
    /// </summary>
    public static Action Script(Simulation simulation)
    {
        var preparedAt = double.NaN;
        var redAt = double.NaN;
        return () =>
        {
            if (!double.IsNaN(redAt))
            {
                return;
            }

            var now = simulation.TimeSeconds;
            if (double.IsNaN(preparedAt) && Prepared(simulation))
            {
                preparedAt = now;
            }

            if (now >= MaxWaitSeconds || (!double.IsNaN(preparedAt) && now >= preparedAt + RedAfterSeconds))
            {
                redAt = now;
                AddSquad(simulation, RedSquad, Side.Red, prefix: "r-", RedStart);
                simulation.Issue(RedLeader, new Attack(Hilltop.Centre));
            }
        };
    }

    /// <summary>
    /// True once the blue squad has dealt with both flanks (remembered or skipped the right one, the last of stage E1)
    /// and every member in action stands, idle, at the primary position it remembered. After a remembered flank the
    /// leader must also have ordered the squad back.
    /// </summary>
    private static bool Prepared(Simulation simulation)
    {
        var log = simulation.EventLog;
        double? rightDoneAt = null;
        var returnedAfter = false;
        for (var i = log.Count - 1; i >= 0; i--)
        {
            switch (log[i])
            {
                case CommandIssued { SquadId: BlueSquad, Command: ReturnToPositionsCommand }:
                    returnedAfter = true;
                    break;
                case SquadExchangeSkipped { SquadId: BlueSquad, Kind: PositionKind.RightExchange } skipped:
                    rightDoneAt = skipped.Time;
                    returnedAfter = true;
                    break;
                case SquadPositionsRemembered { SquadId: BlueSquad, Kind: PositionKind.RightExchange } remembered:
                    rightDoneAt = remembered.Time;
                    break;
            }

            if (rightDoneAt is not null)
            {
                break;
            }
        }

        return rightDoneAt is not null && returnedAfter &&
               Units(simulation, Side.Blue).Where(u => u.Health != Health.OutOfAction).All(u =>
                   u.IsIdle && u.RememberedPositions.TryGetValue(PositionKind.Primary, out var primary) &&
                   (u.Position.Xy - primary.Spot).Length <= BackWithinMeters);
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

    /// <summary>What happened, in words: each placement and what the squad remembered, then the fight.</summary>
    public static string Outcome(Simulation simulation)
    {
        var log = simulation.EventLog;
        var steps = new List<string>();
        foreach (var e in log)
        {
            switch (e)
            {
                case SquadDefenceAssigned { SquadId: BlueSquad } a:
                    steps.Add(string.Create(CultureInfo.InvariantCulture, $"t={a.Time:0.0} s placed for {Words(a.Kind)} (estimate {a.Estimate?.Total:0.00})"));
                    break;
                case SquadDefenceReady { SquadId: BlueSquad } r:
                    steps.Add(string.Create(CultureInfo.InvariantCulture,
                        $"t={r.Time:0.0} s {Words(r.Kind)} achieved {r.Score.Total:0.00} ({(r.GoodEnough ? "good enough" : "not good enough")})"));
                    break;
                case SquadPositionsRemembered { SquadId: BlueSquad } m:
                    steps.Add(string.Create(CultureInfo.InvariantCulture, $"t={m.Time:0.0} s remembered {Words(m.Kind)} ({m.Members.Count} members)"));
                    break;
                case SquadExchangeSkipped { SquadId: BlueSquad } s:
                    steps.Add(string.Create(CultureInfo.InvariantCulture, $"t={s.Time:0.0} s skipped {Words(s.Kind)}: held by {s.HeldBy}"));
                    break;
                case CommandIssued { SquadId: BlueSquad, Command: ReturnToPositionsCommand } c:
                    steps.Add(string.Create(CultureInfo.InvariantCulture, $"t={c.Time:0.0} s back to the primary positions"));
                    break;
            }
        }

        var redAppeared = log.OfType<AgentPlaced>().FirstOrDefault(e => e.Side == Side.Red);
        var firstShot = log.OfType<ShotFired>().FirstOrDefault();
        int Out(Side side) => Units(simulation, side).Count(u => u.Health == Health.OutOfAction);
        var fight = redAppeared is null
            ? "red never appeared"
            : string.Create(CultureInfo.InvariantCulture,
                $"red appeared at t={redAppeared.Time:0.0} s; first shot at t={firstShot?.Time:0.0} s by {firstShot?.AgentId ?? "nobody"}; " +
                $"{log.OfType<ShotFired>().Count()} shots; out of action blue {Out(Side.Blue)}/{Members.Length} red {Out(Side.Red)}/{Members.Length}");
        return (steps.Count == 0 ? "the squad was never placed" : string.Join("; ", steps)) + "; " + fight;
    }

    private static string Words(PositionKind kind) => kind switch
    {
        PositionKind.Primary => "the primary positions",
        PositionKind.LeftExchange => "the left exchange positions",
        PositionKind.RightExchange => "the right exchange positions",
        PositionKind.Backup => "the backup positions",
        _ => kind.ToString(),
    };
}
