#:property PublishAot=false
// Claude Code SessionStart hook: everything printed here is added to the agent's context.
// On a new session (source startup or clear) it records HEAD in .claude/state/base, the baseline verify.cs diffs
// against at stop. On resume, compact and fork the baseline is kept, so work from before the break is still checked.
// It also records the paths that were already uncommitted, with a hash of their content, in .claude/state/base-dirty,
// so verify.cs leaves out the human's own uncommitted work while the agent does not touch it.
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

var root = Environment.GetEnvironmentVariable("CLAUDE_PROJECT_DIR") ?? Directory.GetCurrentDirectory();
using var input = JsonDocument.Parse(Console.In.ReadToEnd());
var source = input.RootElement.TryGetProperty("source", out var s) ? s.GetString() : null;
var phaseFile = Path.Combine(root, ".claude", "state", "phase");
// Same rule in guard.cs, verify.cs, session-start.cs and tools/dev.cs (file-based apps cannot share code):
// a missing, empty or unknown phase file means spec, the safe default.
var phase = File.Exists(phaseFile) && File.ReadAllText(phaseFile).Trim() == "implement" ? "implement" : "spec";

var dirtyNote = string.Empty;
if (source is "startup" or "clear")
{
    var head = Git("rev-parse", "HEAD")?.Trim();
    var changed = Git("diff", "--name-only", "-z", "HEAD");
    var untracked = Git("ls-files", "-z", "--others", "--exclude-standard");
    if (head is not null && changed is not null && untracked is not null)
    {
        // Same format in tools/dev.cs (phase): one "<sha256 of the content, or - if deleted>\t<path>" line per path.
        var dirty = (changed + untracked).Split('\0', StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
        var stateDir = Path.GetDirectoryName(phaseFile)!;
        Directory.CreateDirectory(stateDir);
        File.WriteAllLines(Path.Combine(stateDir, "base-dirty"), dirty.Select(d => $"{Hash(Path.Combine(root, d))}\t{d}"));
        File.WriteAllText(Path.Combine(stateDir, "base"), head);
        if (dirty.Count > 0)
        {
            dirtyNote = $"{dirty.Count} path(s) were already uncommitted at session start; the stop check ignores them " +
                        "while you leave them alone. Do not undo changes you did not make.";
        }
    }
}

Console.WriteLine($"Current TDD phase: {phase}. " + (phase == "spec"
    ? "Only tests may be written now; src/ is locked."
    : "Implement against the existing tests; do not modify existing test files."));
Console.WriteLine("Follow AGENTS.md. Use the tdd-feature skill for any behaviour change. Run tests with ./dev test.");
if (dirtyNote.Length > 0)
{
    Console.WriteLine(dirtyNote);
}

return 0;

string? Git(params string[] arguments)
{
    var info = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var argument in arguments)
    {
        info.ArgumentList.Add(argument);
    }

    using var git = Process.Start(info)!;
    var stdout = git.StandardOutput.ReadToEndAsync();
    git.StandardError.ReadToEnd();
    git.WaitForExit();
    return git.ExitCode == 0 ? stdout.Result : null;
}

static string Hash(string file) => File.Exists(file) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))) : "-";
