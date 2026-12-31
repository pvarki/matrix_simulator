#:property PublishAot=false
// Developer command line for the whole team. Run through ./dev (macOS/Linux) or dev.cmd (Windows).
// It is a .NET file-based app, so the .NET SDK is the only tool anyone needs to install.
//
//   ./dev setup       check prerequisites, build, run all tests
//   ./dev test        run the test projects the change on this branch affects (ADR 0021);
//                     ./dev test --all runs the whole core suite, as do extra args (they go to dotnet test, e.g. --filter MoveTo)
//   ./dev affected    read NUL-separated changed paths on stdin and print the core test projects they affect, one per
//                     line, or "all: <reason>" when every project must run (the same rule as ./dev test; the Stop
//                     hook, .claude/hooks/verify.cs, uses it with the paths changed since its last green stop)
//   ./dev check       everything CI runs: format check, build, tests, headless smoke run
//   ./dev format      apply code formatting
//   ./dev phase       show the TDD phase; ./dev phase spec | implement to switch it
//   ./dev run         run the headless simulation demo
//   ./dev replay <scenario> run a scenario (e.g. st1), write its event log to replays/ and replay the log;
//                     options --answer Grant|Deny|NoAnswer, --every <s>, --out <file>, --max-seconds <s>;
//                     a .jsonl path only replays that log; --godot opens the replay in the Godot client
//                     (with a .jsonl path, --scenario <name> names the map if the file name does not start with it);
//                     ./dev replay st1-combat runs a built-in fire fight on st1 instead of a scenario
//                     (./dev replay st1-ambush is a scenario file: a squad through the st1 corridor into an ambush;
//                     ./dev replay st1-patrol a built-in patrol: file, then wedge, then an ambush from the flank;
//                     ./dev replay st1-hill the same patrol ambushed from a rise 125 m north of the route;
//                     ./dev replay st1-openline a built-in squad in the forest: file, then the open line, then contact from the front;
//                     ./dev replay st1-openline-narrow the open line compressed in a 24 m corridor, then opening out (backlog 0011);
//                     ./dev replay st1-openline-ambush a scenario file: the open line through the forest, ambushed from the flank;
//                     ./dev replay st1-contact the same patrol meets a red squad of nine on that rise, which holds fire for 90 s:
//                     members that cannot see it take firing positions (backlog 0005);
//                     ./dev replay st1-contacts a red walker crosses a blue squad's view: observed, last-seen and reported contacts, backlog 0015;
//                     ./dev replay st1-firedupon a hidden red rifle fires at two blue riflemen: fired-upon contacts with error, backlog 0015;
//                     ./dev replay <demo> --summary   a summary of the run from its log: shots, moves to cover, belief against the truth;
//                     ./dev replay <demo> --events FiredUpon --agent blue-1   the matching events of the log (backlog 0015);
//                     ./dev replay st1-cover a squad attacks red riflemen hidden in the forest by bounds; its machine
//                     gunner covers each bound with direction fire at the enemies nearest the bounding team (backlog 0016);
//                     ./dev replay st3-defend a single fighter chooses a defensive position on st1, backlog 0007;
//                     ./dev replay st3-contact four blue fighters take defensive positions; six red appear unseen in the
//                     forest 300 m off and advance until the two sides see each other and the fire fight starts;
//                     ./dev replay st3-attack eight red defend the forest edge; eight blue attack across the field from 250 m;
//                     ./dev replay st3-squad a squad of nine takes a defensive position, then turns it on a new order, backlog 0009;
//                     ./dev replay st3-forest a squad defends a forest block, moves to a second, and a red squad attacks it there;
//                     ./dev replay st3-hilltop a squad defends a wooded hilltop, rehearses its exchange and backup positions,
//                     digs in, then red attacks)
//   ./dev smoke       run only the acceptance tests on real map data (Smoke test I), with test output
//   ./dev test-edits [base] [head]  fail if a commit that is not "test: ..." edits existing tests without a
//                     Test-change-approved-by: line (the CI check; tools/check-test-edits.cs). base defaults to
//                     origin/main; pass upstream/main if you work from a fork
//   ./dev docker-test run the core test suite in a clean Linux container and report the time (needs Docker)
//   ./dev prep <cmd>  run a command in the map preprocessing container (Python + GDAL, needs Docker)
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

var root = FindRepoRoot();
var command = args.Length > 0 ? args[0] : "help";
var rest = args.Skip(1).ToArray();

return command switch
{
    "setup" => Setup(),
    "test" => Test(rest),
    "affected" => Affected(),
    "check" => Check(),
    "format" => Run("dotnet", ["format", "Twin.Core.slnf"]),
    "phase" => Phase(rest),
    "run" => Run("dotnet", ["run", "--project", "src/Twin.Headless", "--", .. rest]),
    "replay" => Replay(rest),
    "smoke" => Run("dotnet", ["test", "tests/Twin.Acceptance.Tests", "--nologo", "--logger", "console;verbosity=detailed", .. rest]),
    "test-edits" => Run("dotnet", ["run", "tools/check-test-edits.cs", "--", .. rest]),
    "docker-test" => DockerTest(),
    "prep" => Prep(rest),
    _ => Help(),
};

int Setup()
{
    Console.WriteLine("== Checking prerequisites");
    var ok = Run("dotnet", ["--version"]) == 0;
    if (Run("git", ["lfs", "version"], quiet: true) != 0)
    {
        Console.WriteLine("!! Git LFS not found. Install it (https://git-lfs.com), then run: git lfs install");
        ok = false;
    }

    CheckGodot();

    Console.WriteLine("== Restoring, building and testing");
    ok &= Run("dotnet", ["restore", "Twin.sln"]) == 0;
    ok &= Run("dotnet", ["build", "Twin.sln", "--no-restore", "--nologo"]) == 0;
    ok &= Run("dotnet", ["test", "Twin.Core.slnf", "--no-build", "--nologo"]) == 0;

    Console.WriteLine(ok
        ? "\nSetup complete. Next: read docs/workflow.md, then open src/Twin.Client in Godot."
        : "\nSetup found problems (see above). Fix them and run ./dev setup again.");
    return ok ? 0 : 1;
}

void CheckGodot()
{
    var wanted = File.ReadAllText(Path.Combine(root, ".godot-version")).Trim();
    var godot = FindGodot();
    var output = Capture(godot, "--version");
    if (output is null)
    {
        Console.WriteLine($"{GodotNotFound(godot, wanted)} Only needed for the visual client.");
    }
    else if (!output.StartsWith(wanted.Replace("-stable", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal) ||
             !output.Contains("mono", StringComparison.OrdinalIgnoreCase))
    {
        Console.WriteLine($"!! Found Godot {output.Trim()}, but this project uses {wanted} (.NET edition).");
    }
    else
    {
        Console.WriteLine($"Godot {output.Trim()} OK");
    }
}

int Check()
{
    string[][] steps =
    [
        ["format", "Twin.Core.slnf", "--verify-no-changes"],
        ["build", "Twin.sln", "--nologo"],
        ["test", "Twin.Core.slnf", "--no-build", "--nologo"],
        ["run", "--project", "src/Twin.Headless", "--no-build", "--", "--seconds", "60"],
    ];
    foreach (var step in steps)
    {
        if (Run("dotnet", step) != 0)
        {
            Console.WriteLine($"\nFAILED: dotnet {string.Join(' ', step)}");
            return 1;
        }
    }

    Console.WriteLine("\nAll checks passed.");
    return 0;
}

// Without arguments, runs only the core test projects the change affects (ADR 0021). The change is everything since
// the merge base with origin/main: commits, uncommitted edits and untracked files; a moved file counts at both paths.
// A file in a project's folder selects every core test project that is that project or references it, directly or
// through others. The folders no test reads, and *.md outside src/, tests/ and scenarios/, select nothing. A .csproj
// or any other file (Directory.*.props, global.json, scenarios/ ...) runs every project, and so does a git failure.
// CI always runs every project.
int Test(string[] a)
{
    if (a.Length > 0)
    {
        return Run("dotnet", ["test", "Twin.Core.slnf", "--nologo", .. a.Where(x => x != "--all")]);
    }

    var core = CoreTestProjects();
    var mergeBase = Capture("git", $"-C \"{root}\" merge-base origin/main HEAD")?.Trim();
    // --no-renames: a moved file lists both its old and its new path, so the project it left is selected too.
    var changed = mergeBase is null ? null : Capture("git", $"-C \"{root}\" diff --name-only --no-renames -z {mergeBase}");
    var untracked = Capture("git", $"-C \"{root}\" ls-files -z --others --exclude-standard");
    var (selected, why) = changed is null || untracked is null
        ? (null, "git could not tell what changed since origin/main")
        : AffectedTestProjects(core, (changed + untracked).Split('\0', StringSplitOptions.RemoveEmptyEntries));
    if (selected is null || selected.Count == core.Count)
    {
        Console.WriteLine($"== Running every test project: {why ?? "the change reaches all of them"}");
        return Run("dotnet", ["test", "Twin.Core.slnf", "--nologo"]);
    }

    if (selected.Count == 0)
    {
        Console.WriteLine("== The change affects no core test project. ./dev test --all runs them all.");
        return 0;
    }

    Console.WriteLine($"== Affected test projects: {string.Join(", ", selected.Select(Path.GetFileNameWithoutExtension))} " +
                      "(./dev test --all runs every project)");
    if (selected.Count == 1)
    {
        return Run("dotnet", ["test", selected[0], "--nologo"]);
    }

    // dotnet test takes one project or solution, so several projects go through a temporary solution filter.
    var filter = Path.Combine(Path.GetTempPath(), $"twin-affected-{Environment.ProcessId}.slnf");
    File.WriteAllText(filter, JsonSerializer.Serialize(new
    {
        solution = new { path = Path.Combine(root, "Twin.sln"), projects = selected.Select(p => p.Replace('/', '\\')) },
    }));
    // Ctrl-C reaches dotnet test too; keep running until it exits, so the filter is deleted. A kill still leaves it.
    ConsoleCancelEventHandler waitForTests = (_, e) => e.Cancel = true;
    Console.CancelKeyPress += waitForTests;
    try
    {
        return Run("dotnet", ["test", filter, "--nologo"]);
    }
    finally
    {
        Console.CancelKeyPress -= waitForTests;
        File.Delete(filter);
    }
}

// The test projects in Twin.Core.slnf (paths from the root, '/' separators).
List<string> CoreTestProjects() =>
    JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Twin.Core.slnf"))).RootElement
        .GetProperty("solution").GetProperty("projects").EnumerateArray()
        .Select(p => (p.GetString() ?? string.Empty).Replace('\\', '/'))
        .Where(p => File.ReadAllText(Path.Combine(root, p)).Contains("<IsTestProject>true</IsTestProject>", StringComparison.Ordinal))
        .ToList();

// ./dev affected: the selection of ./dev test for the paths on stdin instead of the branch's change. Exits 1 when
// Twin.Core.slnf cannot be read, so a caller can fail closed.
int Affected()
{
    List<string> core;
    try
    {
        core = CoreTestProjects();
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or
                                   KeyNotFoundException or ArgumentException)
    {
        Console.Error.WriteLine($"Twin.Core.slnf cannot be read: {e.Message}");
        return 1;
    }

    var paths = Console.In.ReadToEnd().Split('\0', StringSplitOptions.RemoveEmptyEntries);
    var (selected, why) = AffectedTestProjects(core, paths);
    Console.WriteLine(selected is null ? $"all: {why}" : string.Join('\n', selected));
    return 0;
}

// The core test projects the changed paths reach, or null with the reason when every project must run.
(List<string>? Projects, string? Why) AffectedTestProjects(List<string> coreTests, IEnumerable<string> changedPaths)
{
    // Every project under src/ and tests/, with the projects it references (paths from the root, '/' separators).
    var references = new Dictionary<string, List<string>>();
    string[] projectRoots = ["src", "tests"];
    foreach (var file in projectRoots.SelectMany(d => Directory.GetDirectories(Path.Combine(root, d)))
                 .SelectMany(d => Directory.GetFiles(d, "*.csproj")))
    {
        references[Relative(file)] = Regex.Matches(File.ReadAllText(file), "ProjectReference Include=\"([^\"]+)\"")
            .Select(m => Relative(Path.GetFullPath(m.Groups[1].Value.Replace('\\', '/'), Path.GetDirectoryName(file)!)))
            .ToList();
    }

    string[] noTests = ["docs/", ".claude/", ".github/", "docker/", "prep/", "tools/"];
    string[] dataRoots = ["src/", "tests/", "scenarios/"];
    var touched = new HashSet<string>();
    foreach (var path in changedPaths)
    {
        // Tests read files under scenarios/ (README.md included) and may read any file in their project folders, so a
        // *.md there counts like any other file; elsewhere it is documentation.
        var readByTests = dataRoots.Any(p => path.StartsWith(p, StringComparison.Ordinal));
        if (noTests.Any(p => path.StartsWith(p, StringComparison.Ordinal)) ||
            (!readByTests && path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)))
        {
            continue;
        }

        // A project file can add a reference or a project, which the architecture tests check, so it runs everything.
        var owner = references.Keys.FirstOrDefault(p => path.StartsWith(p[..(p.LastIndexOf('/') + 1)], StringComparison.Ordinal));
        if (owner is null || path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            return (null, owner is null ? $"{path} is outside the project folders" : $"{path} is a project file");
        }

        touched.Add(owner);
    }

    bool Reaches(string project) =>
        touched.Contains(project) || (references.TryGetValue(project, out var refs) && refs.Any(Reaches));
    return (coreTests.Where(Reaches).ToList(), null);

    string Relative(string full) => Path.GetRelativePath(root, full).Replace('\\', '/');
}

int Replay(string[] a)
{
    var options = a.ToList();
    if (!options.Remove("--godot"))
    {
        return Run("dotnet", ["run", "--project", "src/Twin.Headless", "--", "replay", .. options]);
    }

    // --scenario only names the map for the viewer; the headless runner does not take it.
    var scenarioIndex = options.IndexOf("--scenario");
    string? scenario = null;
    if (scenarioIndex >= 0 && scenarioIndex + 1 < options.Count)
    {
        scenario = options[scenarioIndex + 1];
        options.RemoveRange(scenarioIndex, 2);
    }

    var target = options.FirstOrDefault() ?? string.Empty;
    string log;
    if (target.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase))
    {
        log = target;
        if (!File.Exists(Path.Combine(root, log)))
        {
            Console.WriteLine($"Log file not found: {log}");
            return 1;
        }

        var name = Path.GetFileNameWithoutExtension(target);
        scenario ??= MapOf(name);
    }
    else
    {
        scenario = target;
        log = OptionValue(options, "--out") ?? string.Empty;
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(target, root)));
        var isDemo = !Directory.Exists(Path.Combine(root, target)) && !Directory.Exists(Path.Combine(root, "scenarios", target));
        if (isDemo)
        {
            // A built-in demo such as st1-combat or st1-openline-narrow: a part of its name before a '-' names its map.
            scenario = MapOf(name);
        }

        if (log.Length == 0)
        {
            // Same names as the runner's own default (replays/<scenario>-<Answer>.jsonl, replays/<demo>.jsonl), passed
            // to it so both use the same file. The runner rejects any other answer.
            var answer = OptionValue(options, "--answer")?.ToLowerInvariant() switch
            {
                null or "grant" => "Grant",
                "deny" => "Deny",
                "noanswer" => "NoAnswer",
                var other => other,
            };
            log = Path.Combine("replays", isDemo ? $"{name}.jsonl" : $"{name}-{answer}.jsonl");
            options.AddRange(["--out", log]);
        }

        // Exit code 2 means the run timed out; its log is still worth looking at.
        var code = Run("dotnet", ["run", "--project", "src/Twin.Headless", "--", "replay", .. options]);
        if (code is not (0 or 2))
        {
            return code;
        }
    }

    // The smoke test III demos (st3-defend) run on the st1 map, which has no st3 folder of its own.
    if (scenario == "st3" && !Directory.Exists(Path.Combine(root, "scenarios", scenario)))
    {
        scenario = "st1";
    }

    var scenarioDir = Directory.Exists(Path.Combine(root, scenario)) ? scenario : Path.Combine("scenarios", scenario);
    if (!Directory.Exists(Path.Combine(root, scenarioDir)))
    {
        Console.WriteLine($"Scenario not found: {scenario}. Name the map with --scenario <name>.");
        return 1;
    }

    var godot = FindGodot();
    var wanted = File.ReadAllText(Path.Combine(root, ".godot-version")).Trim();
    if (Capture(godot, "--version") is null)
    {
        Console.WriteLine(GodotNotFound(godot, wanted));
        return 1;
    }

    Console.WriteLine("== Building the Godot client");
    if (Run("dotnet", ["build", "src/Twin.Client", "--nologo", "--verbosity", "quiet"]) != 0)
    {
        return 1;
    }

    Console.WriteLine($"== Opening {log} in Godot ({godot})");
    var exitCode = Run(godot, ["--path", Path.Combine(root, "src", "Twin.Client"), "res://Replay.tscn", "--",
        "--scenario", Path.GetFullPath(scenarioDir, root), "--log", Path.GetFullPath(log, root)]);
    if (exitCode != 0)
    {
        Console.WriteLine($"!! Godot exited with code {exitCode}.");
    }

    return exitCode;
}

// The map of a built-in demo or a log, named by the start of its name: the longest part before a '-' that is a folder
// under scenarios/ (st1-openline-narrow → st1, st1-openline-ambush-Grant → st1-openline-ambush). If none is, the part
// before the last '-' (st3-defend → st3, which the caller maps to st1).
string MapOf(string name)
{
    if (!name.Contains('-'))
    {
        return name;
    }

    var fallback = name[..name.LastIndexOf('-')];
    for (var prefix = fallback; ; prefix = prefix[..prefix.LastIndexOf('-')])
    {
        if (Directory.Exists(Path.Combine(root, "scenarios", prefix)))
        {
            return prefix;
        }

        if (!prefix.Contains('-'))
        {
            return fallback;
        }
    }
}

static string? OptionValue(List<string> options, string name)
{
    var index = options.IndexOf(name);
    return index >= 0 && index + 1 < options.Count ? options[index + 1] : null;
}

string FindGodot()
{
    if (Environment.GetEnvironmentVariable("GODOT") is { Length: > 0 } fromEnvironment)
    {
        return ResolveGodotPath(fromEnvironment);
    }

    // macOS installs the app bundle without putting it on PATH.
    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    string[] bundles = ["/Applications/Godot_mono.app", Path.Combine(home, "Applications", "Godot_mono.app")];
    var bundle = bundles.FirstOrDefault(b => File.Exists(Path.Combine(b, "Contents", "MacOS", "Godot")));
    return bundle is null || Capture("godot", "--version") is not null ? "godot" : Path.Combine(bundle, "Contents", "MacOS", "Godot");
}

// GODOT is read as a shell would read it: ~ is the home directory, and a relative path is relative to the directory
// ./dev was started from (the launcher passes it in DEV_CALLER_DIR before it changes to the repository root). A macOS
// app bundle means the executable inside it. A bare name such as "godot" is left for PATH lookup.
static string ResolveGodotPath(string path)
{
    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    if (path == "~")
    {
        path = home;
    }
    else if (path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal))
    {
        path = Path.Combine(home, path[2..]);
    }

    if (path.Contains('/') || path.Contains('\\'))
    {
        var caller = Environment.GetEnvironmentVariable("DEV_CALLER_DIR") is { Length: > 0 } dir ? dir : Directory.GetCurrentDirectory();
        path = Path.GetFullPath(path, caller);
    }

    var inBundle = Path.Combine(path, "Contents", "MacOS", "Godot");
    return Directory.Exists(path) && File.Exists(inBundle) ? inBundle : path;
}

// Says why Godot could not be started instead of failing silently.
static string GodotNotFound(string godot, string wanted) =>
    $"!! Could not start Godot as '{godot}'. Install Godot {wanted} (.NET edition) from " +
    $"https://godotengine.org/download/archive/{wanted}/ and put it on PATH as 'godot', or set the GODOT environment " +
    "variable to its executable (a full path, ~/..., a path relative to where you run ./dev, or on macOS the .app). See GODOT_README.md.";

int DockerTest()
{
    const double LimitSeconds = 120; // Smoke test I, acceptance criterion 4 (raised from 60 s on 2026-12-06)
    Console.WriteLine("== Building test image (restore is cached between runs)");
    if (Run("docker", ["build", "--file", "docker/test.Dockerfile", "--tag", "twin-test", "."]) != 0)
    {
        Console.WriteLine("\nFAILED: docker build. Is Docker running?");
        return 1;
    }

    Console.WriteLine("== Running tests in the container");
    var started = Stopwatch.GetTimestamp();
    var code = Run("docker", ["run", "--rm", "twin-test"]);
    var seconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
    var verdict = seconds < LimitSeconds ? "within" : "OVER";
    Console.WriteLine($"\nContainer test run: {(code == 0 ? "green" : "RED")}, {seconds:0.0} s ({verdict} the {LimitSeconds:0} s limit).");
    return code;
}

int Prep(string[] a)
{
    if (a.Length == 0)
    {
        Console.WriteLine("Usage: ./dev prep <command> [args]   e.g. ./dev prep gdalinfo --version (see prep/README.md)");
        return 1;
    }

    if (Run("docker", ["build", "--quiet", "--tag", "twin-prep", "prep"], quiet: true) != 0)
    {
        Console.WriteLine("FAILED: docker build prep. Is Docker running? Rebuild verbosely: docker build -t twin-prep prep");
        return 1;
    }

    return Run("docker", ["run", "--rm", "--volume", $"{root}:/work", "twin-prep", .. a]);
}

int Phase(string[] a)
{
    var file = Path.Combine(root, ".claude", "state", "phase");
    if (a.Length == 0)
    {
        // Same rule in guard.cs, verify.cs, session-start.cs and tools/dev.cs (file-based apps cannot share code):
        // a missing, empty or unknown phase file means spec, the safe default.
        var current = File.Exists(file) && File.ReadAllText(file).Trim() == "implement" ? "implement" : "spec";
        Console.WriteLine($"TDD phase: {current}" + (File.Exists(file) ? string.Empty : " (no phase set; default)"));
        return 0;
    }

    if (a[0] is not ("spec" or "implement"))
    {
        Console.WriteLine("Usage: ./dev phase [spec|implement]");
        return 1;
    }

    // The Stop hook (verify.cs) checks the work since the baseline written here, so a switch with uncommitted
    // changes under src/ or tests/ would count them against the new phase.
    var dirty = Capture("git", $"-C \"{root}\" status --porcelain -- src tests");
    var head = Capture("git", $"-C \"{root}\" rev-parse HEAD")?.Trim();
    var changed = Capture("git", $"-C \"{root}\" diff --name-only -z HEAD");
    var untracked = Capture("git", $"-C \"{root}\" ls-files -z --others --exclude-standard");
    if (dirty is null || head is null || changed is null || untracked is null)
    {
        Console.WriteLine("git failed; the phase was not changed.");
        return 1;
    }

    if (dirty.Length > 0)
    {
        Console.WriteLine($"Commit changes under src/ and tests/ first, not stash (docs/workflow.md step 3):\n{dirty.TrimEnd()}");
        return 1;
    }

    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    File.WriteAllText(file, a[0]);
    // Other uncommitted paths (docs, Godot editor files) are recorded with a hash of their content, so verify.cs
    // leaves them out while the agent does not touch them. Same format in .claude/hooks/session-start.cs.
    var dirtyAtBase = (changed + untracked).Split('\0', StringSplitOptions.RemoveEmptyEntries).Distinct()
        .Select(d => Path.Combine(root, d) is var full && File.Exists(full)
            ? $"{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(full)))}\t{d}"
            : $"-\t{d}");
    File.WriteAllLines(Path.Combine(Path.GetDirectoryName(file)!, "base-dirty"), dirtyAtBase);
    File.WriteAllText(Path.Combine(Path.GetDirectoryName(file)!, "base"), head);
    Console.WriteLine(a[0] == "spec"
        ? "TDD phase: spec. Tests may be written and changed; src/ is locked."
        : "TDD phase: implement. src/ is open; existing tests are locked (new test files are allowed).");
    Console.WriteLine($"Baseline for the stop hook: {head[..Math.Min(7, head.Length)]} (HEAD).");
    return 0;
}

int Help()
{
    Console.WriteLine("Usage: ./dev <setup|test|affected|check|format|phase|run|replay|smoke|test-edits|docker-test|prep>  (see tools/dev.cs for details)");
    return 1;
}

int Run(string file, string[] arguments, bool quiet = false)
{
    try
    {
        var info = new ProcessStartInfo(file) { WorkingDirectory = root, RedirectStandardOutput = quiet, RedirectStandardError = quiet };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        process.WaitForExit();
        return process.ExitCode;
    }
    catch (System.ComponentModel.Win32Exception)
    {
        return -1;
    }
}

string? Capture(string file, string argument)
{
    try
    {
        var info = new ProcessStartInfo(file, argument) { RedirectStandardOutput = true, RedirectStandardError = true };
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? output : null;
    }
    catch (System.ComponentModel.Win32Exception)
    {
        return null;
    }
}

static string FindRepoRoot()
{
    var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Twin.sln")))
    {
        dir = dir.Parent;
    }

    return dir?.FullName ?? throw new InvalidOperationException("Run this from inside the repository.");
}
