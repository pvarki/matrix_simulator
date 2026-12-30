using System.Globalization;
using Twin.Sim;
using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Events;
using Twin.Sim.Scenarios;
using Twin.Sim.Units;

namespace Twin.Headless;

/// <summary>
/// Runs a scenario from <c>scenarios/</c>, writes its event log as JSON Lines, then rebuilds the state from the
/// log alone (<see cref="EventReplay"/>) and prints it at fixed steps of simulated time. Given a <c>.jsonl</c>
/// file instead of a scenario, it only replays that log.
/// </summary>
internal static class ScenarioReplay
{
    /// <summary>Command line help, printed on any usage error.</summary>
    public const string Usage =
        "Usage: ./dev replay <scenario | log.jsonl> [--answer Grant|Deny|NoAnswer] [--every 60] [--out file.jsonl] [--max-seconds 7200]\n" +
        "         [--summary] [--events <type|all>] [--agent <id>] [--enemy <id>]\n" +
        "  --summary prints a summary of the run from its log instead of the state at every step: shots, out of action, moves to\n" +
        "  cover and to a firing position, time in each drill stage, belief against the truth (backlog 0015, replay tools).\n" +
        "  --events, --agent and --enemy list the events of the log that match, in log order, instead of the state at every step.\n" +
        "  <scenario> is a directory or a name under scenarios/ (e.g. st1). The log goes to replays/<scenario>-<answer>.jsonl.\n" +
        "  Every log starts with a RunStarted line: scenario, variant (the answer), seed, tick rate, terrain checksum, engine version,\n" +
        "  git commit.\n" +
        "  --answer defaults to the scenario's leader.answer.\n" +
        "  st1-combat runs a built-in fire fight on st1 (two fire teams of three) to replays/st1-combat.jsonl.\n" +
        "  st1-patrol runs a built-in patrol on st1 (file, then wedge, then an ambush from the flank) to replays/st1-patrol.jsonl;\n" +
        "  st1-hill the same patrol ambushed from the south edge of a wooded rise about 125 m off the route.\n" +
        "  st1-openline a built-in squad in the forest: file, then the open line (backlog 0011), then contact from the front;\n" +
        "  st1-openline-narrow the open line compressed in a 24 m corridor, then opening out in a 100 m one.\n" +
        "  st3-defend a single fighter chooses a defensive position on st1 against a threat sector (backlog 0007).\n" +
        "  st3-squad a squad takes a defensive position on st1, then turns it a quarter turn on a new order (backlog 0009).\n" +
        "  st3-forest a squad defends a forest block on st1, moves to a second one, and a red squad attacks it there (backlog 0009).\n" +
        "  st3-hilltop a squad defends a wooded hilltop on st1, rehearses its exchange and backup positions, digs in, then a red squad attacks\n" +
        "  (backlogs 0013 and 0014). Its --max-seconds defaults to 10800.\n" +
        "  st3-dug-in a squad defends the same hilltop without rehearsals, digs in, and once it is dug in a red squad attacks by bounds\n" +
        "  (backlogs 0014 and 0006). Its --max-seconds defaults to 10800.\n" +
        "  st1-contacts a red walker crosses a blue squad's view into a wood and out again: observed, last-seen and reported contacts (backlog 0015 B2).\n" +
        "  st1-firedupon a hidden red rifle that never hits fires at two blue riflemen: fired-upon contacts with error, forgetting, the drill (B3).\n" +
        "  Both print each agent's contacts at every step.\n" +
        "  st1-cover a squad attacks a forest edge on st1 by bounds while its machine gunner covers each bound with direction fire (backlog 0016).\n" +
        "  A squad scenario (e.g. st1-ambush) runs until its leader arrives or is blocked, one side has nobody in action, or nobody\n" +
        "  has fired for 120 s after the first shot.\n" +
        "  Exit code 2: the run was not over (agent idle or blocked, fight decided) when --max-seconds ran out.";

    public static int Run(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("--", StringComparison.Ordinal))
        {
            Console.WriteLine(Usage);
            return 1;
        }

        var target = args[0];
        var summary = args.Skip(1).Contains("--summary", StringComparer.Ordinal);
        args = [.. args.Where(a => !string.Equals(a, "--summary", StringComparison.Ordinal))];
        var options = new SortedDictionary<string, string>(StringComparer.Ordinal);
        for (var i = 1; i < args.Length; i += 2)
        {
            if (Array.IndexOf(KnownOptions, args[i]) < 0 || i + 1 >= args.Length)
            {
                Console.WriteLine($"Unknown option or missing value: {args[i]}\n{Usage}");
                return 1;
            }

            options[args[i]] = args[i + 1];
        }

        var listing = options.ContainsKey("--events") || options.ContainsKey("--agent") || options.ContainsKey("--enemy");
        var type = options.GetValueOrDefault("--events");
        if (type is not null && !string.Equals(type, "all", StringComparison.OrdinalIgnoreCase) && !EventFilter.IsEventType(type))
        {
            Console.WriteLine($"--events: '{type}' is not an event type (use a type name such as FiredUpon, or all).\n{Usage}");
            return 1;
        }

        _report = new ReportOptions(
            summary, listing, string.Equals(type, "all", StringComparison.OrdinalIgnoreCase) ? null : type,
            options.GetValueOrDefault("--agent"), options.GetValueOrDefault("--enemy"));
        if (!TryNumber(options, "--every", 60.0, out var every) || every <= 0 ||
            !TryNumber(options, "--max-seconds", TimeSpan.FromHours(2).TotalSeconds, out var maxSeconds) || maxSeconds <= 0)
        {
            Console.WriteLine($"--every and --max-seconds must be positive numbers.\n{Usage}");
            return 1;
        }

        if (target.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase))
        {
            if (!File.Exists(target))
            {
                Console.WriteLine($"Log file not found: {target}");
                return 1;
            }

            var events = EventLog.FromJsonLines(File.ReadAllText(target));
            var end = events.Count > 0 ? events[^1].Time : 0.0;
            Print(events, end, every);
            return 0;
        }

        if (new[] { PatrolDemo.Copse, PatrolDemo.Hill, PatrolDemo.Contact }.FirstOrDefault(v => v.Name == target) is { } variant)
        {
            if (options.ContainsKey("--answer"))
            {
                Console.WriteLine("--answer does not apply to the patrol demo: its platoon leader always grants.");
                return 1;
            }

            var patrol = PatrolDemo.Create("scenarios", variant.Name);
            var end = RunEnd.ForSquad(patrol);
            return RunAndReplay(
                patrol, end.IsOver, variant.Name, options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{variant.Name}.jsonl"),
                () => SquadOutcome(patrol), every, maxSeconds, PatrolDemo.Script(patrol, variant));
        }

        if (target is OpenLineDemo.FrontName or OpenLineDemo.NarrowName)
        {
            if (options.ContainsKey("--answer"))
            {
                Console.WriteLine("--answer does not apply to the open-line demos: their platoon leader always grants.");
                return 1;
            }

            var front = target == OpenLineDemo.FrontName;
            var demo = front ? OpenLineDemo.CreateFront("scenarios") : OpenLineDemo.CreateNarrow("scenarios");
            var (script, isOver) = front ? (OpenLineDemo.FrontScript(demo), (Func<bool>)RunEnd.ForSquad(demo).IsOver) : OpenLineDemo.Narrow(demo);
            return RunAndReplay(
                demo, isOver, target, options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{target}.jsonl"),
                () => SquadOutcome(demo), every, maxSeconds, script);
        }

        if (target == St3DefendDemo.Name)
        {
            if (options.ContainsKey("--answer"))
            {
                Console.WriteLine("--answer does not apply to the defend demo: it has no leader.");
                return 1;
            }

            var defend = St3DefendDemo.Create("scenarios");
            return RunAndReplay(
                defend, () => St3DefendDemo.IsOver(defend), St3DefendDemo.Name,
                options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{St3DefendDemo.Name}.jsonl"),
                () => St3DefendDemo.Outcome(defend), every, maxSeconds);
        }

        if (target == St3AttackDemo.Name)
        {
            if (options.ContainsKey("--answer"))
            {
                Console.WriteLine("--answer does not apply to the attack demo: it has no leader.");
                return 1;
            }

            var attack = St3AttackDemo.Create("scenarios");
            return RunAndReplay(
                attack, () => St3AttackDemo.IsOver(attack), St3AttackDemo.Name,
                options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{St3AttackDemo.Name}.jsonl"),
                () => St3AttackDemo.Outcome(attack), every, maxSeconds, St3AttackDemo.Script(attack, "scenarios"));
        }

        if (target == St3SquadDemo.Name)
        {
            if (options.ContainsKey("--answer"))
            {
                Console.WriteLine("--answer does not apply to the squad defence demo: it asks the platoon leader nothing.");
                return 1;
            }

            var squad = St3SquadDemo.Create("scenarios");
            return RunAndReplay(
                squad, () => St3SquadDemo.IsOver(squad), St3SquadDemo.Name,
                options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{St3SquadDemo.Name}.jsonl"),
                () => St3SquadDemo.Outcome(squad), every, maxSeconds, St3SquadDemo.Script(squad, "scenarios"));
        }

        if (target == St3ForestDemo.Name)
        {
            if (options.ContainsKey("--answer"))
            {
                Console.WriteLine("--answer does not apply to the forest demo: its platoon leader always grants.");
                return 1;
            }

            var forest = St3ForestDemo.Create("scenarios");
            return RunAndReplay(
                forest, () => St3ForestDemo.IsOver(forest), St3ForestDemo.Name,
                options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{St3ForestDemo.Name}.jsonl"),
                () => St3ForestDemo.Outcome(forest), every, maxSeconds, St3ForestDemo.Script(forest));
        }

        if (target == St3HilltopDemo.Name)
        {
            if (options.ContainsKey("--answer"))
            {
                Console.WriteLine("--answer does not apply to the hilltop demo: its platoon leader always grants.");
                return 1;
            }

            var hilltop = St3HilltopDemo.Create("scenarios");
            return RunAndReplay(
                hilltop, () => St3HilltopDemo.IsOver(hilltop), St3HilltopDemo.Name,
                options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{St3HilltopDemo.Name}.jsonl"),
                () => St3HilltopDemo.Outcome(hilltop), every,
                options.ContainsKey("--max-seconds") ? maxSeconds : St3HilltopDemo.MaxRunSeconds, St3HilltopDemo.Script(hilltop));
        }

        if (target == St3DugInDemo.Name)
        {
            if (options.ContainsKey("--answer"))
            {
                Console.WriteLine("--answer does not apply to the dug-in demo: its platoon leader always grants.");
                return 1;
            }

            var dugIn = St3DugInDemo.Create("scenarios");
            var watch = new St3DugInDemo.DugInWatch();
            var until = options.ContainsKey("--max-seconds") ? maxSeconds : St3DugInDemo.MaxRunSeconds;
            var dugInFile = options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{St3DugInDemo.Name}.jsonl");
            return RunAndReplay(
                dugIn, () => St3DugInDemo.IsOver(dugIn, until), St3DugInDemo.Name, dugInFile,
                () => St3DugInDemo.Outcome(dugIn, watch), every, until + 1, St3DugInDemo.Script(dugIn, watch));
        }

        if (target == CoverFireDemo.Name)
        {
            if (options.ContainsKey("--answer"))
            {
                Console.WriteLine("--answer does not apply to the cover fire demo: its platoon leader always grants.");
                return 1;
            }

            var cover = CoverFireDemo.Create("scenarios");
            return RunAndReplay(
                cover, () => CoverFireDemo.IsOver(cover), CoverFireDemo.Name,
                options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{CoverFireDemo.Name}.jsonl"),
                () => CoverFireDemo.Outcome(cover), every, maxSeconds, CoverFireDemo.Script(cover, "scenarios"));
        }

        if (target == St3ContactDemo.Name)
        {
            if (options.ContainsKey("--answer"))
            {
                Console.WriteLine("--answer does not apply to the contact demo: it has no leader.");
                return 1;
            }

            var contact = St3ContactDemo.Create("scenarios");
            return RunAndReplay(
                contact, () => St3ContactDemo.IsOver(contact), St3ContactDemo.Name,
                options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{St3ContactDemo.Name}.jsonl"),
                () => St3ContactDemo.Outcome(contact), every, maxSeconds, St3ContactDemo.Script(contact, "scenarios"));
        }

        if (target == ContactsDemo.Name)
        {
            if (options.ContainsKey("--answer"))
            {
                Console.WriteLine("--answer does not apply to the contacts demo: it asks the platoon leader nothing.");
                return 1;
            }

            var seen = ContactsDemo.Create("scenarios");
            return RunAndReplay(
                seen, () => ContactsDemo.IsOver(seen), ContactsDemo.Name,
                options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{ContactsDemo.Name}.jsonl"),
                () => ContactsDemo.Outcome(seen), every, maxSeconds, ContactsDemo.Script(seen), contacts: true);
        }

        if (target == FiredUponDemo.Name)
        {
            if (options.ContainsKey("--answer"))
            {
                Console.WriteLine("--answer does not apply to the fired-upon demo: it has no leader.");
                return 1;
            }

            var fired = FiredUponDemo.Create("scenarios");
            return RunAndReplay(
                fired, () => FiredUponDemo.IsOver(fired), FiredUponDemo.Name,
                options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{FiredUponDemo.Name}.jsonl"),
                () => FiredUponDemo.Outcome(fired), every, maxSeconds, FiredUponDemo.Script(fired), contacts: true);
        }

        if (target == CombatDemo.Name)
        {
            if (options.ContainsKey("--answer"))
            {
                Console.WriteLine("--answer does not apply to the combat demo: it has no leader.");
                return 1;
            }

            var fight = CombatDemo.Create("scenarios");
            var end = RunEnd.ForFireFight(fight);
            return RunAndReplay(
                fight, end.IsOver, CombatDemo.Name, options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{CombatDemo.Name}.jsonl"),
                () => string.Create(CultureInfo.InvariantCulture,
                    $"{fight.EventLog.OfType<ShotFired>().Count()} shots, {fight.Units.Count(u => u.Health == Health.OutOfAction)} out of action"),
                every, maxSeconds);
        }

        var dir = Directory.Exists(target) ? target : Path.Combine("scenarios", target);
        if (!Directory.Exists(dir))
        {
            Console.WriteLine($"Scenario not found: {target} (looked in {Path.GetFullPath(dir)})\n{Usage}");
            return 1;
        }

        LeaderAnswer? given = null;
        if (options.TryGetValue("--answer", out var answerText))
        {
            // Names only: Enum.TryParse would also take "1", which is easy to mistype and names the log differently.
            if (!Enum.GetNames<LeaderAnswer>().Contains(answerText, StringComparer.OrdinalIgnoreCase) ||
                !Enum.TryParse<LeaderAnswer>(answerText, ignoreCase: true, out var parsed))
            {
                Console.WriteLine($"Unknown --answer '{answerText}'. Use Grant, Deny or NoAnswer.");
                return 1;
            }

            given = parsed;
        }

        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)));
        ScenarioDefinition scenario;
        try
        {
            scenario = ScenarioDefinition.Load(dir);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"Could not load scenario '{dir}': {e.Message}");
            return 1;
        }

        var answer = given ?? scenario.Leader.Answer;
        var simulation = scenario.CreateSimulation(answer, commit: BuildInfo.Commit, engineVersion: BuildInfo.EngineVersion);
        var outFile = options.GetValueOrDefault("--out") ?? Path.Combine("replays", $"{name}-{answer}.jsonl");
        if (scenario.Squad is not null)
        {
            var end = RunEnd.ForSquad(simulation);
            return RunAndReplay(simulation, end.IsOver, $"{name} ({answer})", outFile, () => SquadOutcome(simulation), every, maxSeconds);
        }

        var agent = simulation.GetUnit(scenario.AgentId);
        return RunAndReplay(
            simulation, () => agent.IsIdle || agent.Activity == UnitActivity.Blocked, $"{name} ({answer})",
            outFile, () => $"agent {agent.Id} {agent.Activity}", every, maxSeconds);
    }

    private static int RunAndReplay(
        Simulation simulation, Func<bool> isDone, string title, string outFile, Func<string> outcome, double every, double maxSeconds,
        Action? beforeStep = null, bool contacts = false)
    {
        do
        {
            beforeStep?.Invoke();
            simulation.Step();
        }
        while (!isDone() && simulation.TimeSeconds < maxSeconds);

        var file = Path.GetFullPath(outFile);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, EventLog.ToJsonLines(simulation.EventLog));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Ran {title} to t={simulation.TimeSeconds:0.0} s, {outcome()}; {simulation.EventLog.Count} events -> {file}"));

        // Replay from the file alone, not from the simulation in memory.
        Print(EventLog.FromJsonLines(File.ReadAllText(file)), simulation.TimeSeconds, every, contacts);
        if (!isDone())
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"TIMED OUT: the run was not over after --max-seconds {maxSeconds:0.#}."));
            return 2;
        }

        return 0;
    }

    /// <summary>A one-line summary of a squad scenario's run for the console.</summary>
    private static string SquadOutcome(Simulation simulation)
    {
        int OutOfAction(Side side) => simulation.Units.Count(u => u.Combatant?.Side == side && u.Health == Health.OutOfAction);
        int Total(Side side) => simulation.Units.Count(u => u.Combatant?.Side == side);
        var log = simulation.EventLog;
        var halted = log.OfType<SquadHalted>().Any() ? "squad halted" : "squad not halted";
        return $"{log.OfType<EnemySpotted>().Count()} spotted, {halted}, {log.OfType<ShotFired>().Count()} shots, " +
            $"out of action blue {OutOfAction(Side.Blue)}/{Total(Side.Blue)} red {OutOfAction(Side.Red)}/{Total(Side.Red)}";
    }

    private static void Print(IReadOnlyList<SimEvent> events, double endSeconds, double every, bool contacts = false)
    {
        // Logs recorded before backlog 0022 have no run line.
        if (events.OfType<RunStarted>().FirstOrDefault() is { } run)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Run: scenario '{run.Scenario}', variant '{run.Variant}', seed {run.Seed}, {run.TickRateHz} Hz, terrain {run.Terrain}, version {run.EngineVersion}, commit {run.Commit}"));
        }

        if (_report.Summary || _report.Listing)
        {
            if (_report.Summary)
            {
                Console.Write(RunReport.From(events).ToText());
            }

            if (_report.Listing)
            {
                foreach (var e in EventFilter.Select(events, _report.Type, _report.Agent, _report.Enemy))
                {
                    Console.WriteLine(EventFilter.Format(e));
                }
            }

            return;
        }

        var steps = (long)Math.Floor((endSeconds / every) + EventReplay.TimeTolerance);
        for (long i = 0; i <= steps; i++)
        {
            Show(EventReplay.SnapshotAt(events, i * every), contacts);
        }

        if (endSeconds - (steps * every) > EventReplay.TimeTolerance)
        {
            Show(EventReplay.SnapshotAt(events, endSeconds), contacts);
        }
    }

    private static void Show(WorldSnapshot snapshot, bool contacts)
    {
        foreach (var a in snapshot.Agents)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"t={snapshot.TimeSeconds,7:0.0} s  {a.Id,-8} {a.Activity,-21} {a.Health,-10} {a.Posture,-9} " +
                $"{(a.Suppressed ? "suppressed" : string.Empty),-10} x={a.Position.X,7:0.0} y={a.Position.Y,7:0.0} z={a.Position.Z,6:0.0}"));
        }

        if (!contacts)
        {
            return;
        }

        // What each agent believes (backlog 0015): where, from what, how old, and how far off the enemy's true position.
        var truth = snapshot.Agents.Where(a => a.Health != Health.OutOfAction).ToDictionary(a => a.Id, a => a.Position.Xy, StringComparer.Ordinal);
        foreach (var k in snapshot.KnownEnemies)
        {
            var off = truth.TryGetValue(k.EnemyId, out var at) ? string.Create(CultureInfo.InvariantCulture, $"{k.Position.DistanceTo(at),6:0.0} m off") : "enemy out of action";
            var age = k.TimeSeconds is { } t ? string.Create(CultureInfo.InvariantCulture, $"{snapshot.TimeSeconds - t,5:0} s old") : "age ?";
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"            {k.AgentId,-8} believes {k.EnemyId,-8} {k.Source?.ToString() ?? "?",-9} x={k.Position.X,7:0.0} y={k.Position.Y,7:0.0} radius at refresh {k.Radius ?? 0,4:0} m, {age}, {off}"));
        }
    }

    private static readonly string[] KnownOptions = ["--answer", "--every", "--out", "--max-seconds", "--events", "--agent", "--enemy"];

    /// <summary>What to print instead of the state at every step: a summary of the run, or a list of matching events.</summary>
    private sealed record ReportOptions(bool Summary, bool Listing, string? Type, string? Agent, string? Enemy);

    private static ReportOptions _report = new(false, false, null, null, null);

    private static bool TryNumber(SortedDictionary<string, string> options, string name, double fallback, out double value)
    {
        value = fallback;
        return !options.TryGetValue(name, out var text) ||
               double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
