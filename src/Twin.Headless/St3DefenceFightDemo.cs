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
/// A built-in demo of a prepared squad fighting its defence (<c>./dev replay st3-fight</c>, backlog 0023), to watch in
/// Godot. On <c>scenarios/st1</c>:
/// <list type="number">
/// <item>A blue squad of nine defends the wooded hilltop east of the K2 field against a threat from the west, as in
/// <c>st3-hilltop</c>, and prepares its defence: primary, left and right exchange and backup positions (0009, 0013).</item>
/// <item>Once it is prepared, red comes in waves (<see cref="Waves"/>), every <see cref="WaveIntervalSeconds"/>, each
/// from its own direction within 60° of the threat's centre: a few from the front, more from the right flank, a few from
/// the left flank, and last many from the front, close in. Each red walks from about 330 m out to its halt
/// (<see cref="Wave.HaltMeters"/> from the top) and fights from there.</item>
/// <item>The blue leader puts its teams on the sectors the enemies come from and sends them to their exchange positions
/// in a hurry. It withdraws the squad to its backup positions once the enemies outnumber it too close; on the forested
/// hilltop that takes many, so if it has not withdrawn <see cref="WithdrawAfterSeconds"/> after the last wave, the
/// platoon leader orders it to (<see cref="Withdraw"/>) and the squad defends from its backup positions (0023).</item>
/// </list>
/// Both sides fire freely at what they see. The run ends as <see cref="IsOver"/> says, and at the latest after
/// <see cref="MaxRunSeconds"/> unless <c>--max-seconds</c> says otherwise.
/// </summary>
internal static class St3DefenceFightDemo
{
    /// <summary>Name of the demo for <c>./dev replay</c>. Its map is <c>scenarios/st1</c>.</summary>
    public const string Name = "st3-fight";

    private const string BlueSquad = "blue";
    private const string BlueLeader = "rj";

    /// <summary>The wooded hilltop east of the K2 field: a circle of 60 m around its top, in local metres.</summary>
    private static readonly DefenceArea Hilltop = DefenceArea.Circle(new Vec2(690, 540), 60);

    /// <summary>The threat comes from the west, across the field.</summary>
    private static readonly Vec2 West = new(-1, 0);

    private const double ThreatWidthDegrees = 90;

    /// <summary>The blue squad starts in a row, north to south, in the forest at the hill's south-eastern foot.</summary>
    private static readonly Vec2 BlueStart = new(730, 480);

    /// <summary>Distance between neighbours in the rows the soldiers start in.</summary>
    private const double StartSpacingMeters = 4;

    /// <summary>How far from the top each red starts.</summary>
    private const double StartMeters = 330;

    /// <summary>The time between one red wave and the next.</summary>
    private const double WaveIntervalSeconds = 300;

    /// <summary>How long after the last wave the platoon leader orders the squad to withdraw, if it has not on its own.</summary>
    private const double WithdrawAfterSeconds = 180;

    /// <summary>The longest the script waits for the squad to finish preparing before red comes anyway.</summary>
    private const double MaxWaitSeconds = 3000;

    /// <summary>How long the demo runs at most when <c>--max-seconds</c> is not given: two and a half hours.</summary>
    public const double MaxRunSeconds = 2.5 * 3600;

    /// <summary>The demo ends when nobody has fired for this long after the last wave came, and nobody is on the move.</summary>
    private const double QuietSeconds = 600;

    /// <summary>A wave of red: how many, from which direction (degrees from the threat's centre, positive to the left as
    /// seen facing the threat), and how far from the top they halt.</summary>
    private sealed record Wave(int Count, double TurnDegrees, double HaltMeters, string Words);

    /// <summary>The red waves, in the order they come.</summary>
    private static readonly Wave[] Waves =
    [
        new(2, 0, 170, "2 from the front"),
        new(4, -37, 105, "4 from the right flank"), // halts in the field pocket north-west of the hill, in the leader's sight
        new(3, 34, 105, "3 from the left flank"), // halts in the field pocket south-west of the hill
        new(10, 0, 120, "10 from the front, close in"),
    ];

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
            Run = BuildInfo.Run(Name),
            Leader = new ScriptedLeader(LeaderAnswer.Grant, DelaySeconds: 10, PermitRadiusMeters: 25),
            Permission = map.Permission,
            Combat = CombatRules.Default with { Doctrine = map.Doctrine },
            // The default doctrine prepares the defence (0013) and fights it (0023): this demo shows both.
            SquadDoctrine = SquadDoctrine.Default,
        };
        var simulation = new Simulation(map.World.World, config);
        for (var i = 0; i < Members.Length; i++)
        {
            var (id, _, _, experience, machineGun) = Members[i];
            var at = BlueStart + new Vec2(0, ((Members.Length - 1) / 2.0 - i) * StartSpacingMeters);
            simulation.AddUnit(id, at, MovementProfile.Infantry, new Combatant(
                Side.Blue, RulesOfEngagement.FreeFire, machineGun ? WeaponProfile.MachineGun : WeaponProfile.Rifle, BlueSquad, experience));
        }

        simulation.AddSquad(new SquadDefinition(
            BlueSquad, ["command", "point", "support"], [.. Members.Select(m => new SquadMember(m.Id, m.Role, m.Team))]));
        simulation.Issue(BlueLeader, new DefendArea(Hilltop, new ObservationSector(West, ThreatWidthDegrees)));
        return simulation;
    }

    /// <summary>The direction <paramref name="turnDegrees"/> from the threat's centre, positive to the left (counter-clockwise).</summary>
    private static Vec2 Toward(double turnDegrees)
    {
        var a = turnDegrees * Math.PI / 180;
        return new Vec2((West.X * Math.Cos(a)) - (West.Y * Math.Sin(a)), (West.X * Math.Sin(a)) + (West.Y * Math.Cos(a)));
    }

    /// <summary>
    /// The script, run before every step: the red waves, the first once the blue leader logged that the squad is prepared
    /// (or at <see cref="MaxWaitSeconds"/>), the next every <see cref="WaveIntervalSeconds"/>. Each red is a lone fighter
    /// walking in on a line across its wave's direction, 6 m apart, and halting <see cref="Wave.HaltMeters"/> from the top.
    /// </summary>
    public static Action Script(Simulation simulation)
    {
        var preparedAt = double.NaN;
        var next = 0;
        var seen = 0;
        var lastWaveAt = double.NaN;
        var ordered = false;
        return () =>
        {
            if (next >= Waves.Length)
            {
                if (!ordered && simulation.TimeSeconds >= lastWaveAt + WithdrawAfterSeconds)
                {
                    ordered = true;
                    if (!simulation.EventLog.OfType<SquadWithdrawalDecided>().Any())
                    {
                        try
                        {
                            simulation.Issue(simulation.SquadOf(BlueLeader)?.LeaderId ?? BlueLeader, new Withdraw()); // a successor leads, if rj fell
                        }
                        catch (OrderRejectedException)
                        {
                            // The squad cannot withdraw (its leader fell, or not every member remembers a backup spot).
                        }
                    }
                }

                return;
            }

            var log = simulation.EventLog;
            for (; seen < log.Count && double.IsNaN(preparedAt); seen++)
            {
                if (log[seen] is SquadDefencePrepared { SquadId: BlueSquad } prepared)
                {
                    preparedAt = prepared.Time;
                }
            }

            var first = double.IsNaN(preparedAt) ? MaxWaitSeconds : preparedAt;
            if (simulation.TimeSeconds < first + (next * WaveIntervalSeconds))
            {
                return;
            }

            var wave = Waves[next];
            var toward = Toward(wave.TurnDegrees);
            var across = new Vec2(-toward.Y, toward.X);
            for (var i = 0; i < wave.Count; i++)
            {
                var offset = across * ((i - ((wave.Count - 1) / 2.0)) * 6);
                var id = string.Create(CultureInfo.InvariantCulture, $"r{next + 1}-{i + 1}");
                simulation.AddUnit(id, Hilltop.Centre + (toward * StartMeters) + offset, MovementProfile.Infantry, new Combatant(
                    Side.Red, RulesOfEngagement.FreeFire, WeaponProfile.Rifle, $"red{next + 1}", Experience.Regular));
                simulation.Issue(id, new MoveTo(Hilltop.Centre + (toward * wave.HaltMeters) + offset));
            }

            next++;
            lastWaveAt = simulation.TimeSeconds;
        };
    }

    private static IEnumerable<Unit> Units(Simulation simulation, Side side) => simulation.Units.Where(u => u.Combatant?.Side == side);

    /// <summary>
    /// True once every wave has come and one side has nobody in action, or nobody has fired for <see cref="QuietSeconds"/>
    /// and nobody is on the move. <c>--max-seconds</c> bounds the run.
    /// </summary>
    public static bool IsOver(Simulation simulation)
    {
        var log = simulation.EventLog;
        var red = log.OfType<AgentPlaced>().Where(e => e.Side == Side.Red).ToList();
        if (red.Count < Waves.Sum(w => w.Count))
        {
            return false;
        }

        if (Units(simulation, Side.Blue).All(u => u.Health == Health.OutOfAction) ||
            Units(simulation, Side.Red).All(u => u.Health == Health.OutOfAction))
        {
            return true;
        }

        var lastWave = red[^1].Time;
        var lastShot = log.OfType<ShotFired>().LastOrDefault()?.Time ?? lastWave;
        return simulation.TimeSeconds - Math.Max(lastShot, lastWave) > QuietSeconds &&
               !simulation.Units.Any(u => u.Activity is UnitActivity.Moving or UnitActivity.MovingToFiringPosition);
    }

    /// <summary>What happened, in words: the preparation, each wave, the leader's sector assignments and withdrawal, and the losses.</summary>
    public static string Outcome(Simulation simulation)
    {
        var steps = new List<string>();
        var waves = 0;
        var lastWaveTime = double.NaN;
        foreach (var e in simulation.EventLog)
        {
            switch (e)
            {
                case SquadDefencePrepared { SquadId: BlueSquad } p:
                    steps.Add(string.Create(CultureInfo.InvariantCulture, $"t={p.Time:0} s prepared"));
                    break;
                case AgentPlaced { Side: Side.Red } placed when placed.Time != lastWaveTime && waves < Waves.Length:
                    lastWaveTime = placed.Time;
                    steps.Add(string.Create(CultureInfo.InvariantCulture, $"t={placed.Time:0} s red: {Waves[waves++].Words}"));
                    break;
                case SquadSectorsAssigned { SquadId: BlueSquad } s:
                    steps.Add(string.Create(CultureInfo.InvariantCulture,
                        $"t={s.Time:0} s sectors {string.Join(" ", s.Teams.Select(t => $"{t.Team}={t.Sector}"))}"));
                    break;
                case SquadWithdrawalDecided { SquadId: BlueSquad } w:
                    steps.Add(string.Create(CultureInfo.InvariantCulture,
                        $"t={w.Time:0} s withdraws ({w.Reason}: {w.AttackPoints:0.0} attack against {w.DefencePoints:0.0} defence within {w.DistanceMeters:0} m, limit {w.Limit:0.00}, ammunition {w.Ammunition:P0})"));
                    break;
            }
        }

        int Out(Side side) => Units(simulation, side).Count(u => u.Health == Health.OutOfAction);
        steps.Add(string.Create(CultureInfo.InvariantCulture,
            $"out of action blue {Out(Side.Blue)}/{Members.Length} red {Out(Side.Red)}/{Waves.Sum(w => w.Count)}"));
        return string.Join("; ", steps);
    }
}
