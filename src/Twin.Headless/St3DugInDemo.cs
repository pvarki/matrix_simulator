using System.Globalization;
using Twin.Sim;
using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Scenarios;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Headless;

/// <summary>
/// A built-in demo of a squad digging in on a wooded hilltop and then being attacked there (<c>./dev replay st3-dug-in</c>,
/// backlogs 0009, 0014 and 0006). The hilltop, the threat, the squads and their starts are <see cref="St3HilltopDemo"/>'s;
/// unlike it, the squad does not prepare its defence (backlog 0013 is off), so it digs in at once. On <c>scenarios/st1</c>:
/// <list type="number">
/// <item>A blue squad of nine starts at the foot of the wooded hill east of the K2 field. Its leader is ordered to defend the
/// hilltop against a threat from the west, across the field (<see cref="DefendArea"/>). It chooses a place, the members
/// choose their positions in their slices, and the leader reconsiders the place (0009).</item>
/// <item>Every soldier standing idle digs a pit where it stands (0014). A pit is dug in at half protection, about 35
/// minutes of digging, and the replay marks it from then on (<see cref="PitDug"/>).</item>
/// <item>Once the squad is dug in (<see cref="DugInWatch"/>), or <see cref="DigInSeconds"/> after it is ready, a red squad
/// of nine appears in the forest strip west-south-west of the hill and attacks the hilltop (<see cref="Attack"/>, 0006): it
/// halts where it first sees the defenders, fights, and bounds on toward the hilltop.</item>
/// </list>
/// Both sides fire freely at what they see. Two things in the simulation shape the fight, not this script: fired upon, a
/// soldier's contact drill may take it out of its pit to a firing position a few metres off; and a soldier scores the
/// enemies it sees (backlog 0024): it takes fewer long shots as its rounds run low, but keeps no fixed reserve, and nobody
/// is resupplied. The fight can therefore end in a quiet standoff with empty weapons; the outcome says how many had no
/// rounds left, how many rounds each side still had, and how close red came. The run ends as <see cref="IsOver"/> says, and at the latest after
/// <see cref="MaxRunSeconds"/> unless <c>--max-seconds</c> says otherwise.
/// </summary>
internal static class St3DugInDemo
{
    /// <summary>Name of the demo for <c>./dev replay</c>. Its map is <c>scenarios/st1</c>.</summary>
    public const string Name = "st3-dug-in";

    private const string BlueSquad = "blue";
    private const string RedSquad = "red";
    private const string BlueLeader = "rj";
    private const string RedLeader = "r-rj";

    /// <summary>
    /// The longest red waits for the squad to dig in after it is ready: 45 minutes, ten more than a pit takes to be dug in.
    /// </summary>
    private const double DigInSeconds = 45 * 60;

    /// <summary>The longest the script waits for the squad to be ready before red comes anyway.</summary>
    private const double MaxWaitSeconds = 3000;

    /// <summary>
    /// How long the demo runs at most when <c>--max-seconds</c> is not given: three hours, as <see cref="St3HilltopDemo"/>.
    /// Red comes some 40 minutes in, and the fight with its lulls and red's bounds lasts well over an hour.
    /// </summary>
    public const double MaxRunSeconds = 3 * 3600;

    /// <summary>
    /// How long without a shot the outcome calls the fight quiet. The run no longer ends on it.
    /// </summary>
    private const double QuietSeconds = 600;

    /// <summary>Directory of the map the demo runs on.</summary>
    public static string MapDirectory(string scenariosRoot) => St3HilltopDemo.MapDirectory(scenariosRoot);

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
            // No exchange or backup position rehearsals (backlog 0013): the squad digs in where it takes its positions.
            SquadDoctrine = SquadDoctrine.Default with { DefencePreparation = DefencePreparationRules.Default with { Enabled = false } },
        };
        var simulation = new Simulation(map.World.World, config);
        St3HilltopDemo.AddSquad(simulation, BlueSquad, Side.Blue, prefix: string.Empty, St3HilltopDemo.BlueStart);
        simulation.Issue(BlueLeader, new DefendArea(
            St3HilltopDemo.Hilltop, new ObservationSector(St3HilltopDemo.West, St3HilltopDemo.ThreatWidthDegrees)));
        return simulation;
    }

    /// <summary>
    /// The script, run before every step: the red squad's attack once <paramref name="watch"/> finds the squad dug in, or
    /// <see cref="DigInSeconds"/> after it last settled (<see cref="DugInWatch.ReadyAt"/>), or at
    /// <see cref="MaxWaitSeconds"/> if it is not ready by then.
    /// </summary>
    public static Action Script(Simulation simulation, DugInWatch watch) => () =>
    {
        if (!double.IsNaN(watch.RedAt))
        {
            return;
        }

        watch.Update(simulation);
        var now = simulation.TimeSeconds;
        var latest = double.IsNaN(watch.ReadyAt) ? MaxWaitSeconds : watch.ReadyAt + DigInSeconds;
        if (!double.IsNaN(watch.DugInAt) || now >= latest)
        {
            watch.RedArrives(simulation);
            St3HilltopDemo.AddSquad(simulation, RedSquad, Side.Red, prefix: "r-", St3HilltopDemo.RedStart);
            simulation.Issue(RedLeader, new Attack(St3HilltopDemo.Hilltop.Centre));
        }
    };

    private static IEnumerable<Unit> Units(Simulation simulation, Side side) => simulation.Units.Where(u => u.Combatant?.Side == side);

    /// <summary>
    /// True once red has appeared and one side has nobody in action, or at <paramref name="untilSeconds"/>.
    /// </summary>
    public static bool IsOver(Simulation simulation, double untilSeconds)
    {
        // Runs on through quiet spells to see what happens later: ends only when one side has nobody in action, or at
        // untilSeconds.
        if (simulation.TimeSeconds >= untilSeconds)
        {
            return true;
        }

        if (!simulation.EventLog.OfType<AgentPlaced>().Any(e => e.Side == Side.Red))
        {
            return false;
        }

        return Units(simulation, Side.Blue).All(u => u.Health == Health.OutOfAction) ||
            Units(simulation, Side.Red).All(u => u.Health == Health.OutOfAction);
    }

    /// <summary>
    /// What happened, in words: when the squad was ready and dug in (or how many were in a dug-in pit when red came), red's
    /// arrival, the fight, red's bounds (its leader's bound, close-up and coming-level commands and how its advance ended),
    /// and how things stood at the end (<see cref="AtTheEnd"/>).
    /// </summary>
    public static string Outcome(Simulation simulation, DugInWatch watch)
    {
        var log = simulation.EventLog;
        var parts = new List<string>();
        var ready = log.OfType<SquadDefenceReady>().FirstOrDefault(r => r.SquadId == BlueSquad);
        parts.Add(ready is null
            ? "blue was never ready"
            : string.Create(CultureInfo.InvariantCulture,
                $"blue ready at t={ready.Time:0.0} s ({St3HilltopDemo.Words(ready.Kind)} achieved {ready.Score.Total:0.00})"));
        if (!double.IsNaN(watch.ReadyAt) && watch.ReadyAt != ready?.Time)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"placed again and settled at t={watch.ReadyAt:0.0} s"));
        }

        parts.Add(!double.IsNaN(watch.DugInAt)
            ? string.Create(CultureInfo.InvariantCulture, $"dug in at t={watch.DugInAt:0.0} s ({watch.InPits}/{watch.Able} in pits)")
            : double.IsNaN(watch.RedAt)
                ? "not dug in"
                : $"not dug in when red came: {watch.InPits}/{watch.Able} in dug-in pits");
        parts.Add(string.Create(CultureInfo.InvariantCulture, $"{log.OfType<PitDug>().Count()} pits dug in by the end"));

        var redAppeared = log.OfType<AgentPlaced>().FirstOrDefault(e => e.Side == Side.Red);
        if (redAppeared is null)
        {
            parts.Add("red never appeared");
            return string.Join("; ", parts);
        }

        var firstShot = log.OfType<ShotFired>().FirstOrDefault();
        int Out(Side side) => Units(simulation, side).Count(u => u.Health == Health.OutOfAction);
        var members = St3HilltopDemo.Members.Length;
        parts.Add(string.Create(CultureInfo.InvariantCulture,
            $"red appeared at t={redAppeared.Time:0.0} s; first shot at t={firstShot?.Time:0.0} s by {firstShot?.AgentId ?? "nobody"}; " +
            $"{log.OfType<ShotFired>().Count()} shots; out of action blue {Out(Side.Blue)}/{members} red {Out(Side.Red)}/{members}"));

        var redCommands = log.OfType<CommandIssued>().Where(c => c.SquadId == RedSquad).ToList();
        int Commands(string prefix) => redCommands.Count(c => c.Command.StartsWith(prefix, StringComparison.Ordinal));
        var firstBound = redCommands.FirstOrDefault(c => c.Command.StartsWith("Bound ", StringComparison.Ordinal));
        var ended = log.OfType<AdvanceEnded>().LastOrDefault(e => e.SquadId == RedSquad);
        parts.Add(string.Create(CultureInfo.InvariantCulture,
            $"red bounds {Commands("Bound ")} (first at t={firstBound?.Time:0.0} s), close-ups {Commands("CloseUp ")}, " +
            $"coming level {Commands("Level ")}, impossible bounds {log.OfType<BoundImpossible>().Count()}; " +
            $"advance {(ended is null ? "not ended" : string.Create(CultureInfo.InvariantCulture, $"ended {ended.Reason} at t={ended.Time:0.0} s"))}"));
        parts.Add(AtTheEnd(simulation));
        return string.Join("; ", parts);
    }

    /// <summary>
    /// How the fight stood when the run ended, so a standoff explains itself: why the run ended, how many of those in action
    /// were still in a dug-in pit (the contact drill takes a soldier that cannot fire from its pit to a firing position) or
    /// out of rounds (besides its own, a soldier has its pit's stock and what its squad mates share), the rounds each side had left of what it carried, and how close red came to the hilltop and
    /// to blue.
    /// </summary>
    private static string AtTheEnd(Simulation simulation)
    {
        var log = simulation.EventLog;
        var now = simulation.TimeSeconds;
        var radius = simulation.Config.Digging.PitRadiusMeters;
        var pits = log.OfType<PitDug>().Select(p => p.Position).ToList();
        var blue = Units(simulation, Side.Blue).Where(u => u.Health != Health.OutOfAction).ToList();
        var red = Units(simulation, Side.Red).Where(u => u.Health != Health.OutOfAction).ToList();
        var lastShot = log.OfType<ShotFired>().LastOrDefault();
        var why = blue.Count == 0 ? "blue had nobody in action"
            : red.Count == 0 ? "red had nobody in action"
            : lastShot is null ? "nobody fired"
            : now - lastShot.Time > QuietSeconds ? string.Create(CultureInfo.InvariantCulture, $"quiet since the last shot at t={lastShot.Time:0.0} s")
            : "the time limit";
        var inPits = blue.Count(u => pits.Exists(p => p.DistanceTo(u.Position.Xy) <= radius));
        var text = string.Create(CultureInfo.InvariantCulture,
            $"at the end ({why}): blue in a dug-in pit {inPits}/{blue.Count}; " +
            $"out of rounds blue {blue.Count(u => u.RoundsLeft == 0)}/{blue.Count} red {red.Count(u => u.RoundsLeft == 0)}/{red.Count}; " +
            $"rounds left blue {Rounds(blue)} red {Rounds(red)}");
        if (red.Count == 0)
        {
            return text;
        }

        var toHilltop = red.Min(u => u.Position.Xy.DistanceTo(St3HilltopDemo.Hilltop.Centre));
        var toBlue = blue.Count == 0 ? double.NaN : red.Min(r => blue.Min(b => r.Position.Xy.DistanceTo(b.Position.Xy)));
        return text + string.Create(CultureInfo.InvariantCulture,
            $"; nearest red {toHilltop:0} m from the hilltop centre{(double.IsNaN(toBlue) ? string.Empty : string.Create(CultureInfo.InvariantCulture, $", {toBlue:0} m from blue"))}");
    }

    /// <summary>The rounds the soldiers have left, of the rounds they carried at the start: "left/carried".</summary>
    private static string Rounds(List<Unit> soldiers) =>
        string.Create(CultureInfo.InvariantCulture, $"{soldiers.Sum(u => u.RoundsLeft)}/{soldiers.Sum(u => u.Combatant!.Weapon.Rounds)}");

    /// <summary>
    /// Judges when the blue squad is dug in. Without defence preparation no positions are remembered, so it reads the squad
    /// as it stands:
    /// <list type="bullet">
    /// <item>The squad is settled once the leader's latest <see cref="SquadDefenceAssigned"/> or <see cref="SquadDefenceReady"/>
    /// is a ready for the primary positions: the leader reconsidered the place and did not place the squad again.</item>
    /// <item>Settled, the squad is dug in once every blue member in action stands still and idle within the pit radius
    /// (<see cref="Twin.Sim.Combat.DiggingRules.PitRadiusMeters"/>) of a logged <see cref="PitDug"/>: each is in a pit at
    /// marker protection. Idle soldiers dig where they stand, so each pit grows under the member that holds it; a member that
    /// moved on to a better spot (backlog 0008) starts a new pit there and counts again once that one is dug in.</item>
    /// </list>
    /// It reads only the events logged since its last update.
    /// </summary>
    internal sealed class DugInWatch
    {
        private readonly List<Vec2> _pits = [];
        private int _seen;
        private bool _settled;

        /// <summary>
        /// When the squad last settled: its latest ready for the primary positions; NaN until the first. A placement made
        /// again keeps the previous value until the squad is ready again, so red's fallback still counts from a settling.
        /// </summary>
        public double ReadyAt { get; private set; } = double.NaN;

        /// <summary>When the squad was dug in; NaN until then.</summary>
        public double DugInAt { get; private set; } = double.NaN;

        /// <summary>When red appeared; NaN until then.</summary>
        public double RedAt { get; private set; } = double.NaN;

        /// <summary>How many blue members in action stood in a dug-in pit at the latest update.</summary>
        public int InPits { get; private set; }

        /// <summary>How many blue members were in action at the latest update.</summary>
        public int Able { get; private set; }

        /// <summary>Reads the new events and judges the squad as it stands now.</summary>
        public void Update(Simulation simulation)
        {
            var log = simulation.EventLog;
            for (; _seen < log.Count; _seen++)
            {
                switch (log[_seen])
                {
                    case SquadDefenceAssigned { SquadId: BlueSquad }:
                        _settled = false;
                        break;
                    case SquadDefenceReady { SquadId: BlueSquad, Kind: PositionKind.Primary } ready:
                        _settled = true;
                        ReadyAt = ready.Time;
                        break;
                    case PitDug dug:
                        _pits.Add(dug.Position);
                        break;
                }
            }

            var radius = simulation.Config.Digging.PitRadiusMeters;
            var able = Units(simulation, Side.Blue).Where(u => u.Health != Health.OutOfAction).ToList();
            Able = able.Count;
            InPits = able.Count(u => u.IsIdle && _pits.Exists(p => p.DistanceTo(u.Position.Xy) <= radius));
            if (_settled && double.IsNaN(DugInAt) && Able > 0 && InPits == Able)
            {
                DugInAt = simulation.TimeSeconds;
            }
        }

        /// <summary>Notes that red appears now.</summary>
        public void RedArrives(Simulation simulation) => RedAt = simulation.TimeSeconds;
    }
}
