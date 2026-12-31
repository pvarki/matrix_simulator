#:property PublishAot=false
// Claude Code Stop hook: checks the work since the baseline in .claude/state/base before the agent may finish.
// The baseline is HEAD at session start (session-start.cs) or at the last ./dev phase spec|implement. Checks:
//   1. no path from .claude/human-only changed, and no .csproj gained NoWarn or a warnings-as-errors switch,
//   2. spec phase: nothing under src/ changed; implement phase: no existing test changed (new test files are fine),
//   3. paths changed since the last green stop: the changed .cs files are formatted (dotnet format
//      --verify-no-changes) and the test projects they affect run, chosen by ./dev affected (the rule of ./dev test,
//      ADR 0021). Implement: red tests block, and projects that were red keep running until green. Spec: red tests
//      are expected; a reminder lists them.
// Paths that were already uncommitted at the baseline (.claude/state/base-dirty) and have the same content now are
// left out: they are the human's work, not the agent's. The diff cannot tell who changed any other file, so messages
// ask the agent to undo only its own changes.
// "Changed since the last green stop" compares content, not commits: .claude/state/verified holds every path of the
// work at that stop with a hash of its content, so committing verified work or answering a question runs nothing
// (except, in the implement phase, the test projects still red at the last run, which rerun until they are green).
// Output: one JSON object on stdout (decision, reason, systemMessage), written once. A block also writes the reason
// to stderr and exits 2, so stray output from dotnet run cannot turn a block into a pass.
// Gives up after 3 blocks in a session so a stuck agent hands the problem to the human instead of looping.
// Reminders block once per stop chain (not when stop_hook_active). A green or reminded state is remembered in
// .claude/state/verified, so a later stop with nothing changed and nothing red costs one git diff, not a test run.
// The full suite runs in CI; this hook gives the agent fast feedback on what it just changed.
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

const int MaxConsecutiveBlocks = 3;
const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
var root = Environment.GetEnvironmentVariable("CLAUDE_PROJECT_DIR") ?? Directory.GetCurrentDirectory();
var sessionId = string.Empty;
var stopHookActive = false;
try
{
    using var input = JsonDocument.Parse(Console.In.ReadToEnd());
    sessionId = input.RootElement.TryGetProperty("session_id", out var s) ? s.GetString() ?? string.Empty : string.Empty;
    stopHookActive = input.RootElement.TryGetProperty("stop_hook_active", out var a) && a.ValueKind == JsonValueKind.True;
}
catch (JsonException)
{
    // No or bad input: treat as a fresh stop in an unnamed session.
}

var stateDir = Path.Combine(root, ".claude", "state");
var counterFile = Path.Combine(stateDir, "stop-blocks");
var verifiedFile = Path.Combine(stateDir, "verified");
var redFile = Path.Combine(stateDir, "red");
var baseFile = Path.Combine(stateDir, "base");
var phaseFile = Path.Combine(stateDir, "phase");
// Same rule in guard.cs, verify.cs, session-start.cs and tools/dev.cs (file-based apps cannot share code):
// a missing, empty or unknown phase file means spec, the safe default.
var phase = File.Exists(phaseFile) && File.ReadAllText(phaseFile).Trim() == "implement" ? "implement" : "spec";
var notes = new List<string>();

var head = Run("git", "rev-parse", "HEAD").Out.Trim();
var baseSha = File.Exists(baseFile) ? File.ReadAllText(baseFile).Trim() : string.Empty;
var dirtyAtBase = new Dictionary<string, string>();
if (baseSha.Length == 0)
{
    baseSha = head;
    notes.Add($"Stop hook: no baseline in .claude/state/base, so it checked uncommitted work only. Ask the human to " +
              $"run ./dev phase {phase} to record one.");
}
else if (File.Exists(Path.Combine(stateDir, "base-dirty")))
{
    // "<hash>\t<path>" lines, written with the baseline by session-start.cs and tools/dev.cs (phase).
    foreach (var line in File.ReadAllLines(Path.Combine(stateDir, "base-dirty")))
    {
        var tab = line.IndexOf('\t');
        if (tab > 0)
        {
            dirtyAtBase[line[(tab + 1)..]] = line[..tab];
        }
    }
}

// Same list in guard.cs. It is read as it was at the baseline, so emptying the file during the session does not
// unlock the paths it lists. Without the file, .claude/ itself stays protected.
var listFile = Path.Combine(root, ".claude", "human-only");
var listAtBase = Run("git", "show", $"{baseSha}:.claude/human-only");
var humanOnly = (listAtBase.Code == 0 ? listAtBase.Out.Split('\n')
                 : File.Exists(listFile) ? File.ReadAllLines(listFile) : [])
    .Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();
if (humanOnly.Count == 0)
{
    humanOnly = [".claude/"];
}

var shortBase = baseSha[..Math.Min(7, baseSha.Length)];
var untracked = Run("git", "ls-files", "-z", "--others", "--exclude-standard").Out
    .Split('\0', StringSplitOptions.RemoveEmptyEntries);

// The work: every path that differs from the baseline, with a hash of its content.
var changes = new List<(string Status, string Path, string Hash)>();
var parts = Run("git", "diff", "--name-status", "-z", "--no-renames", baseSha).Out.Split('\0');
for (var i = 0; i + 1 < parts.Length; i += 2)
{
    changes.Add((parts[i], parts[i + 1], Hash(Path.Combine(root, parts[i + 1]))));
}

changes.AddRange(untracked.Select(u => ("A", u, Hash(Path.Combine(root, u)))));
changes.RemoveAll(c => dirtyAtBase.TryGetValue(c.Path, out var hash) && hash == c.Hash);

// Pull, merge and rebase must not show up as the agent's work: path checks need a linear history since the baseline.
var rewritten = Run("git", "merge-base", "--is-ancestor", baseSha, head).Code != 0 ||
                Run("git", "rev-list", "--merges", $"{baseSha}..{head}").Out.Trim().Length > 0;

// What changed since the last green or reminded stop of this session (header: session, phase, baseline, and HEAD
// once history was rewritten). A path counts when its content differs from then, including a path that was changed
// then and is back at the baseline now.
var header = $"{sessionId} {phase} {baseSha}" + (rewritten ? $" {head}" : string.Empty);
var verifiedLines = File.Exists(verifiedFile) ? File.ReadAllLines(verifiedFile) : [];
var green = new Dictionary<string, string>();
if (verifiedLines.Length > 0 && verifiedLines[0] == header)
{
    foreach (var line in verifiedLines.Skip(1))
    {
        var tab = line.IndexOf('\t');
        if (tab > 0)
        {
            green[line[(tab + 1)..]] = line[..tab];
        }
    }
}

var work = changes.ToDictionary(c => c.Path, c => c.Hash);
var changedSinceGreen = work.Keys.Union(green.Keys)
    .Where(p => !(work.TryGetValue(p, out var now) && green.TryGetValue(p, out var then) && now == then))
    .Order(StringComparer.Ordinal).ToList();

// Implement phase: the test projects that were red at the last test run of this phase. They run at every
// stop until they are green, so red spec tests keep blocking when the agent works elsewhere. No record yet (the first
// test run after ./dev phase implement or at session start) runs every project.
var redLines = phase == "implement" && File.Exists(redFile) ? File.ReadAllLines(redFile) : [];
var haveRedRecord = redLines.Length > 0 && redLines[0] == header;
var red = haveRedRecord ? redLines.Skip(1).Where(l => l.Length > 0).ToList() : [];
if (verifiedLines.Length > 0 && verifiedLines[0] == header && changedSinceGreen.Count == 0 && red.Count == 0)
{
    return 0;
}

Directory.CreateDirectory(stateDir);

if (!rewritten)
{
    var problems = new List<string>();
    foreach (var (status, path, _) in changes)
    {
        if (humanOnly.Any(h => path.StartsWith(h, IgnoreCase)))
        {
            problems.Add($"`{path}` is human-only (.claude/human-only) and changed since {shortBase}.");
        }
        else if (phase == "spec" && path.StartsWith("src/", IgnoreCase))
        {
            problems.Add($"`{path}` is under src/, which is locked in the spec phase, and changed since {shortBase}.");
        }
        else if (phase == "implement" && path.StartsWith("tests/", IgnoreCase) && status is ("M" or "D" or "T"))
        {
            problems.Add($"`{path}` is an existing test and changed since {shortBase} (implement phase).");
        }
    }

    var projects = changes.Where(c => c.Path.EndsWith(".csproj", IgnoreCase)).Select(c => c.Path).ToHashSet();
    var tracked = projects.Where(p => !untracked.Contains(p)).ToList();
    var addedProjectLines = (tracked.Count > 0 ? Run("git", ["diff", baseSha, "--", .. tracked]).Out : string.Empty).Split('\n')
        .Where(l => l.StartsWith('+') && !l.StartsWith("+++", StringComparison.Ordinal))
        .Concat(untracked.Where(u => projects.Contains(u) && File.Exists(Path.Combine(root, u)))
            .SelectMany(u => File.ReadAllLines(Path.Combine(root, u))));
    if (addedProjectLines.Any(l => Regex.IsMatch(l, "<NoWarn|TreatWarningsAsErrors|WarningsNotAsErrors")))
    {
        problems.Add($"A .csproj gained NoWarn, TreatWarningsAsErrors or WarningsNotAsErrors since {shortBase}. " +
                     "Warnings are errors in this repository (AGENTS.md); fix the warning instead.");
    }

    if (problems.Count > 0)
    {
        return Block(string.Join('\n', problems) +
                     "\nIf you changed it, undo your change; if not, stop and tell the human.");
    }
}

// The test projects listed in Twin.Core.slnf (tests\<name>.Tests\...); a missing, unreadable or empty filter leaves
// the list empty, which blocks below.
List<string> testProjects = [];
try
{
    testProjects = [.. (JsonNode.Parse(File.ReadAllText(Path.Combine(root, "Twin.Core.slnf")))?["solution"]?["projects"]?
            .AsArray() ?? [])
        .Select(p => p?.GetValue<string>().Replace('\\', '/').Split('/') ?? [])
        .Where(p => p.Length == 3 && p[0] == "tests" && p[1].EndsWith(".Tests", IgnoreCase))
        .Select(p => p[1]).Order(StringComparer.Ordinal)];
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException)
{
    // Left empty: blocks below.
}

if (changedSinceGreen.Count == 0 && red.Count == 0 && !rewritten)
{
    return Pass();
}

// dotnet test on a filter without projects passes, so a broken filter must block instead of running nothing.
if (testProjects.Count == 0)
{
    return Block("Twin.Core.slnf is missing, is not valid JSON or lists no test projects under tests/, so no tests " +
                 "can run. It is human-only: if you changed it, undo your change; if not, stop and tell the human.");
}

// Which projects the paths changed since the last green stop affect: the rule of ./dev test (ADR 0021), through
// ./dev affected. It fails closed: when it cannot answer, names a project this hook does not know, or tools/ (where
// dev.cs and its build settings live) is part of the work, every project runs.
string? runAllBecause = rewritten ? "history was merged or rewritten since the baseline"
    : phase == "implement" && !haveRedRecord ? "first test run in the implement phase"
    : changes.Any(c => c.Path.StartsWith("tools/", IgnoreCase)) ? "tools/ changed, so ./dev affected is not used"
    : null;
var affected = new List<string>();
if (runAllBecause is null && changedSinceGreen.Count > 0)
{
    var answer = RunWithInput("dotnet", ["run", "tools/dev.cs", "--", "affected"], string.Join('\0', changedSinceGreen));
    var lines = answer.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    if (answer.Code != 0 || lines.Any(l => !l.StartsWith("all: ", StringComparison.Ordinal) && !l.EndsWith(".csproj", IgnoreCase)))
    {
        runAllBecause = "./dev affected failed";
    }
    else if (lines.FirstOrDefault(l => l.StartsWith("all: ", StringComparison.Ordinal)) is { } all)
    {
        runAllBecause = all["all: ".Length..];
    }
    else
    {
        affected = [.. lines.Select(Path.GetFileNameWithoutExtension).OfType<string>()];
        if (affected.Any(a => !testProjects.Contains(a, StringComparer.OrdinalIgnoreCase)))
        {
            runAllBecause = "./dev affected named a project this hook does not know";
        }
    }
}

var selected = runAllBecause is not null
    ? testProjects
    : testProjects.Where(t => affected.Contains(t, StringComparer.OrdinalIgnoreCase) || red.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList();
if (selected.Count == 0)
{
    return Pass();
}

var everything = selected.Count == testProjects.Count;
var formatFiles = changedSinceGreen.Where(p => p.EndsWith(".cs", IgnoreCase) && File.Exists(Path.Combine(root, p))).ToList();
if (rewritten || formatFiles.Count > 0)
{
    var format = Run("dotnet", ["format", "Twin.Core.slnf", "--verify-no-changes", .. rewritten ? [] : (string[])["--include", .. formatFiles]]);
    if (format.Code != 0)
    {
        return Block($"Formatting is not clean: run ./dev format, then stop again.\n{Filter(format.Out + format.Err)}");
    }
}

List<(string Project, (int Code, string Out, string Err) Result)> runs = everything
    ? [("*", Run("dotnet", "test", "Twin.Core.slnf", "--nologo"))]
    : [.. selected.Select(p => (p, Run("dotnet", "test", $"tests/{p}", "--nologo")))];
var test = (Code: runs.Max(r => r.Result.Code), Out: string.Concat(runs.Select(r => r.Result.Out)),
    Err: string.Concat(runs.Select(r => r.Result.Err)));
// A whole-suite run names each project that passed ("Passed!  - ... - Twin.Sim.Tests.dll"); any other is red, so a
// project that failed to build or run counts as red.
var passed = Regex.Matches(test.Out, @"Passed!\s+-.* - (\S+)\.dll").Select(m => m.Groups[1].Value).ToList();
var redNow = everything
    ? (test.Code == 0 ? [] : testProjects.Where(t => !passed.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList())
    : runs.Where(r => r.Result.Code != 0).Select(r => r.Project).ToList();
if (phase == "implement")
{
    File.WriteAllLines(redFile, [header, .. redNow]);
}

// The commands this stop ran: the agent reruns these, not ./dev test, whose selection can differ.
var commands = string.Join(" and ", runs.Select(r => everything ? "`dotnet test Twin.Core.slnf`" : $"`dotnet test tests/{r.Project}`"));
var rerun = red.Where(r => selected.Contains(r, StringComparer.OrdinalIgnoreCase)).ToList();
var why = (runAllBecause is null ? string.Empty : $" Every project ran: {runAllBecause}.") +
          (rerun.Count > 0 ? $" Red at the last run, so rerun: {string.Join(", ", rerun)}." : string.Empty) +
          (everything ? string.Empty : " CI runs the rest.");
var failures = Filter(test.Out + test.Err) + $"\n(Ran {commands}.{why})";
var fixUntil = $"Tests or build are red. Fix src/ (not the tests) until {commands} pass{(runs.Count == 1 ? "es" : string.Empty)}.";

if (rewritten)
{
    var result = test.Code == 0 ? "tests green" : "tests red";
    var note = $"History was merged or rewritten since baseline {shortBase}; path checks skipped, format and tests " +
               $"ran ({result}); ask the human to re-run ./dev phase {phase}.";
    return phase == "implement" && test.Code != 0
        ? Block($"{note}\n{fixUntil}\n{failures}")
        : Remind(test.Code == 0 ? note : $"{note}\n{failures}");
}

if (phase == "spec")
{
    var testsChanged = changes.Any(c => c.Path.StartsWith("tests/", IgnoreCase));
    var handOver = "Whether each test fails for the expected reason is the human's call (docs/workflow.md step 3): " +
                   "list the new or changed tests and ask the human to review them and run ./dev phase implement.";
    return Remind(test.Code != 0
        ? $"Spec phase: these tests fail or do not compile:\n{failures}\n{handOver}"
        : testsChanged
            ? $"Spec phase: no test fails yet: spec tests must fail. {handOver}"
            : $"Spec phase: tests are green. {handOver}");
}

return test.Code == 0
    ? Pass()
    : Block($"{fixUntil}\n{failures}");

// A green stop: reset the block counter and remember the state so an unchanged later stop is skipped.
int Pass()
{
    File.Delete(counterFile);
    Remember();
    return Emit(null);
}

// Shown once per stop chain; does not count as a failed attempt. Remembered only once delivered, so a reminder
// held back under stop_hook_active (after a block) is shown at the next fresh stop.
int Remind(string reason)
{
    File.Delete(counterFile);
    if (stopHookActive)
    {
        return Emit(null);
    }

    Remember();
    return Emit(reason);
}

int Block(string reason)
{
    var parts = File.Exists(counterFile) ? File.ReadAllText(counterFile).Split(' ') : [];
    var blocks = (parts.Length == 2 && parts[0] == sessionId && int.TryParse(parts[1], CultureInfo.InvariantCulture, out var b) ? b : 0) + 1;
    if (blocks > MaxConsecutiveBlocks)
    {
        File.Delete(counterFile);
        notes.Add($"Stop hook gave up after {MaxConsecutiveBlocks} blocked attempts; the agent was told to explain " +
                  $"the problem. Last check:\n{reason}");
        return Emit(null);
    }

    Directory.CreateDirectory(stateDir);
    File.WriteAllText(counterFile, $"{sessionId} {blocks.ToString(CultureInfo.InvariantCulture)}");
    var last = blocks == MaxConsecutiveBlocks
        ? "\nThis is the last attempt: if you cannot fix it, stop and explain to the human what fails and why."
        : string.Empty;
    return Emit($"Do not finish yet (attempt {blocks}/{MaxConsecutiveBlocks}). {reason}{last}");
}

// The header and every path of the work with the hash of its content, read back above at the next stop.
void Remember() => File.WriteAllLines(verifiedFile, [header, .. changes.Select(c => $"{c.Hash}\t{c.Path}")]);

int Emit(string? blockReason)
{
    var output = new JsonObject();
    if (blockReason is not null)
    {
        output["decision"] = "block";
        output["reason"] = blockReason;
    }

    if (notes.Count > 0)
    {
        output["systemMessage"] = string.Join('\n', notes);
    }

    if (output.Count > 0)
    {
        Console.Out.WriteLine(output.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    if (blockReason is null)
    {
        return 0;
    }

    Console.Error.WriteLine(blockReason);
    return 2;
}

static string Hash(string file) => File.Exists(file) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))) : "-";

// Keeps what names the problem (compiler errors, failing tests) and the end of the output.
static string Filter(string output)
{
    var lines = output.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();
    var key = lines.Where(l => Regex.IsMatch(l, @"error [A-Z]+\d+|^\s*Failed |\[FAIL\]")).Distinct().Take(50).ToList();
    var tail = lines.TakeLast(20).ToList();
    return key.Count == 0 ? string.Join('\n', tail) : string.Join('\n', key) + "\n...\n" + string.Join('\n', tail);
}

(int Code, string Out, string Err) Run(string file, params string[] arguments) => RunWithInput(file, arguments, null);

(int Code, string Out, string Err) RunWithInput(string file, string[] arguments, string? input)
{
    var info = new ProcessStartInfo(file)
    {
        WorkingDirectory = root,
        RedirectStandardInput = input is not null,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    foreach (var argument in arguments)
    {
        info.ArgumentList.Add(argument);
    }

    using var process = Process.Start(info)!;
    // Read before writing: a child that fills its output pipe, or exits without reading, must not block or crash the
    // write. Its exit code then reports the failure.
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();
    if (input is not null)
    {
        try
        {
            process.StandardInput.Write(input);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The child stopped reading; it fails, and the caller falls back.
        }
    }

    process.WaitForExit();
    return (process.ExitCode, stdout.Result, stderr.Result);
}
