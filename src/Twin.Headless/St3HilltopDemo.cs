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
/// (<c>./dev replay st3-hilltop</c>, backlogs 0009, 0013 and 0014). On <c>scenarios/st1</c>:
/// <list type="number">
/// <item>A blue squad of nine starts at the foot of the wooded hill east of the K2 field. Its top (about 40 m) stands some
/// 18 m above the field. The squad's leader is ordered to defend the hilltop (<see cref="Hilltop"/>) against a threat
/// from the west, across the field (<see cref="DefendArea"/>). It chooses a place, the members choose their positions in
/// their slices, and the leader reconsiders the place (0009).</item>
/// <item>In peacetime the leader then prepares the defence (0013). The squad remembers its primary positions, takes and
/// remembers exchange positions for a threat turned 60° to the left, returns to the primary positions, and does the same
/// for the right flank. No friendly troops are near, so neither flank is skipped. Last come the backup positions 100 to
/// 200 m behind the primary line (stage E2): in the field east of the hill, so the squad leaves the forest for them (the
/// order covers the forest edge). Back in its primary positions, the squad is prepared.</item>
/// <item>Prepared, the squad digs in (0014): every soldier standing idle digs a pit where it stands, so back in its
/// primary position each deepens its pit there. A pit is dug in at half protection, about 35 minutes of digging, and
/// the replay marks it from then on.</item>
/// <item>Once every member's pit at its primary position is dug in, or <see cref="DigInSeconds"/> after the squad is
/// prepared, whichever comes first, a red squad of nine appears in the forest strip along the field's south side,
/// west-south-west of the hill and inside the threat sector, and attacks the hilltop (<see cref="Attack"/>, backlog
/// 0006). The strip covers it to within about 100 m of the hill. Red halts where it first sees the defenders, some 130
/// to 200 m from them, fights, and bounds on toward the hilltop.</item>
/// </list>
/// Both sides fire freely at what they see. Contact stops any preparation still under way. If the squad never finishes
/// preparing, red still comes after <see cref="MaxWaitSeconds"/>. The run ends as <see cref="IsOver"/> says, and at the
/// latest after <see cref="MaxRunSeconds"/> unless <c>--max-seconds</c> says otherwise.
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
    internal static readonly DefenceArea Hilltop = DefenceArea.Circle(new Vec2(690, 540), 60);

    /// <summary>The threat comes from the west, across the field.</summary>
    internal static readonly Vec2 West = new(-1, 0);

    internal const double ThreatWidthDegrees = 90;

    /// <summary>The blue squad starts in a row, north to south, in the forest at the hill's south-eastern foot.</summary>
    internal static readonly Vec2 BlueStart = new(730, 480);

    /// <summary>The red squad appears in a row, north to south, in the forest strip south of the field, about 240 m west-south-west of the top.</summary>
    internal static readonly Vec2 RedStart = new(470, 485);

    /// <summary>Distance between neighbours in the rows the squads start in.</summary>
    private const double StartSpacingMeters = 4;

    /// <summary>The longest red waits for the squad to dig in after the blue leader logged that it is prepared: 40 minutes.</summary>
    private const double DigInSeconds = 40 * 60;

    /// <summary>The longest the script waits for the squad to finish preparing before red comes anyway.</summary>
    private const double MaxWaitSeconds = 3000;

    /// <summary>
    /// How long the demo runs at most when <c>--max-seconds</c> is not given: three hours, not the replay's usual two. Red
    /// may come 40 minutes after the squad is prepared, and the run waits for everyone to stop after the last shot (about
    /// 7040 s in the shipped run).
    /// </summary>
    public const double MaxRunSeconds = 3 * 3600;

    /// <summary>
    /// The demo ends when nobody has fired for this long after the first shot and nobody is on the move. Red bounds on in
    /// the lulls of the fight, the longest almost ten minutes, and after its last burst.
    /// </summary>
    private const double QuietSeconds = 600;

    /// <summary>How <see cref="CommandIssued"/> writes the leader's command to go back to the primary positions (backlog 0013).</summary>
    private const string ReturnToPositionsCommand = "ReturnToPositions";

    /// <summary>The demo ends this long after red appeared if nobody has fired.</summary>
    private const double NoFightSeconds = 1200;

    // The FDF's traditional squad: a command, a point and a support team of three, experience mixed (backlog 0004).
    internal static readonly (string Id, SquadRole Role, string Team, Experience Experience, bool MachineGun)[] Members =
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
            Run = BuildInfo.Run(Name),
            Leader = new ScriptedLeader(LeaderAnswer.Grant, DelaySeconds: 10, PermitRadiusMeters: 25),
            Permission = map.Permission,
            Combat = CombatRules.Default with { Doctrine = map.Doctrine },
            // The default doctrine prepares the defence (backlog 0013): this demo shows it.
            SquadDoctrine = SquadDoctrine.Default,
        };
        var simulation = new Simulation(map.World.World, config);
        AddSquad(simulation, BlueSquad, Side.Blue, prefix: string.Empty, BlueStart);
        simulation.Issue(BlueLeader, new DefendArea(Hilltop, new ObservationSector(West, ThreatWidthDegrees)));
        return simulation;
    }

    internal static void AddSquad(Simulation simulation, string squadId, Side side, string prefix, Vec2 start)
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
    /// The script, run before every step: the red squad's attack once every blue member's pit at its primary position is
    /// dug in (<see cref="PrimaryPits"/>), or <see cref="DigInSeconds"/> after the blue leader logged that the squad is
    /// prepared (<see cref="SquadDefencePrepared"/>), whichever comes first; at <see cref="MaxWaitSeconds"/> if the squad
    /// is not prepared by then. It reads only the events logged since the last step.
    /// </summary>
    public static Action Script(Simulation simulation)
    {
        var pits = new PrimaryPits(simulation.Config.Digging.PitRadiusMeters);
        var preparedAt = double.NaN;
        var redAt = double.NaN;
        var seen = 0;
        return () =>
        {
            if (!double.IsNaN(redAt))
            {
                return;
            }

            var log = simulation.EventLog;
            for (; seen < log.Count; seen++)
            {
                if (double.IsNaN(preparedAt) && log[seen] is SquadDefencePrepared { SquadId: BlueSquad } prepared)
                {
                    preparedAt = prepared.Time;
                }

                pits.Observe(log[seen]);
            }

            var now = simulation.TimeSeconds;
            var latest = double.IsNaN(preparedAt) ? MaxWaitSeconds : preparedAt + DigInSeconds;
            if (pits.AllDugIn || now >= latest)
            {
                redAt = now;
                AddSquad(simulation, RedSquad, Side.Red, prefix: "r-", RedStart);
                simulation.Issue(RedLeader, new Attack(Hilltop.Centre));
            }
        };
    }

    private static IEnumerable<Unit> Units(Simulation simulation, Side side) => simulation.Units.Where(u => u.Combatant?.Side == side);

    /// <summary>
    /// True once red has appeared and one side has nobody in action; or, after the first shot, nobody has fired for
    /// <see cref="QuietSeconds"/> and nobody is on the move (<see cref="OnTheMove"/>), so red's last bounds are shown to
    /// their end; or nobody has fired <see cref="NoFightSeconds"/> after red appeared. <c>--max-seconds</c> bounds the run.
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
            : simulation.TimeSeconds - lastShot.Time > QuietSeconds && !simulation.Units.Any(OnTheMove);
    }

    /// <summary>True while a soldier walks or crawls somewhere: on a move, or on the way to a firing position.</summary>
    internal static bool OnTheMove(Unit unit) => unit.Activity is UnitActivity.Moving or UnitActivity.MovingToFiringPosition;

    /// <summary>
    /// What happened, in words: each placement and what the squad remembered, when the last of its primary pits was dug
    /// in (or how many were by the end), then the fight.
    /// </summary>
    public static string Outcome(Simulation simulation)
    {
        var log = simulation.EventLog;
        var steps = new List<string>();
        var pits = new PrimaryPits(simulation.Config.Digging.PitRadiusMeters);
        foreach (var e in log)
        {
            var complete = pits.Observe(e);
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
                case SquadDefencePrepared { SquadId: BlueSquad } p:
                    steps.Add(string.Create(CultureInfo.InvariantCulture, $"t={p.Time:0.0} s prepared ({p.Kinds.Count} kinds of positions)"));
                    break;
            }

            if (complete)
            {
                steps.Add(string.Create(CultureInfo.InvariantCulture, $"t={pits.LastDugInAt:0.0} s the last of {pits.Spots} primary pits dug in"));
            }
        }

        if (pits.Spots > 0 && !pits.AllDugIn)
        {
            steps.Add($"by the end {pits.DugIn}/{pits.Spots} primary pits dug in");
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

    /// <summary>
    /// Follows the log for the blue members' pits at their primary positions: the spots of the latest
    /// <see cref="SquadPositionsRemembered"/> of the primary positions, each with a pit dug in once a <see cref="PitDug"/>
    /// lies within the pit radius of it, whenever it was logged. Once every spot has one, it reads no more.
    /// </summary>
    private sealed class PrimaryPits(double radius)
    {
        private readonly List<PitDug> _dugIn = [];
        private IReadOnlyList<RememberedSpot> _spots = [];

        /// <summary>How many primary positions the squad remembered.</summary>
        public int Spots => _spots.Count;

        /// <summary>How many of them have a pit dug in.</summary>
        public int DugIn => _spots.Count(s => _dugIn.Exists(d => Holds(d, s)));

        /// <summary>True once the squad remembered its primary positions and each has a pit dug in.</summary>
        public bool AllDugIn { get; private set; }

        /// <summary>
        /// When the last of the primary pits was dug in, once <see cref="AllDugIn"/>: of each spot's pits, the first dug in.
        /// That can lie before the squad remembered the spots.
        /// </summary>
        public double LastDugInAt => _spots.Max(s => _dugIn.Where(d => Holds(d, s)).Min(d => d.Time));

        private bool Holds(PitDug dug, RememberedSpot spot) => dug.Position.DistanceTo(spot.Spot) <= radius;

        /// <summary>
        /// Reads the next event of the log. True only for the event with which every primary position has a pit dug in;
        /// false before it and after it.
        /// </summary>
        public bool Observe(SimEvent e)
        {
            if (AllDugIn)
            {
                return false;
            }

            switch (e)
            {
                case SquadPositionsRemembered { SquadId: BlueSquad, Kind: PositionKind.Primary } remembered:
                    _spots = remembered.Members;
                    break;
                case PitDug dug:
                    _dugIn.Add(dug);
                    break;
                default:
                    return false;
            }

            AllDugIn = Spots > 0 && DugIn == Spots;
            return AllDugIn;
        }
    }

    internal static string Words(PositionKind kind) => kind switch
    {
        PositionKind.Primary => "the primary positions",
        PositionKind.LeftExchange => "the left exchange positions",
        PositionKind.RightExchange => "the right exchange positions",
        PositionKind.Backup => "the backup positions",
        _ => kind.ToString(),
    };
}
