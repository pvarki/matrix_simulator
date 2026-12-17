using System.Reflection;
using System.Text.RegularExpressions;

namespace Twin.Architecture.Tests;

/// <summary>
/// Turns the most important architecture rules into failing tests, so they hold no matter
/// who (or what) writes the code. Rules: docs/adr/0002-simulation-presentation-separation.md,
/// docs/adr/0005-determinism.md and docs/adr/0018-keyed-random-streams.md.
/// </summary>
public class SimulationBoundaryTests
{
    private static readonly Assembly SimAssembly = typeof(Twin.Sim.Simulation).Assembly;

    [Fact]
    public void Simulation_references_only_the_dotnet_base_library()
    {
        var offending = SimAssembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .Where(name => !(name.StartsWith("System", StringComparison.Ordinal)
                             || name is "netstandard" or "mscorlib"))
            .ToList();

        if (offending.Count > 0)
        {
            Assert.Fail("Twin.Sim must stay engine-independent, but it references: " + string.Join(", ", offending) +
                        ". Move engine-specific code to Twin.Client (see docs/adr/0002).");
        }
    }

    [Fact]
    public void Simulation_source_uses_no_nondeterministic_apis()
    {
        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src", "Twin.Sim"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                continue;
            }

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].TrimStart().StartsWith("///", StringComparison.Ordinal) ||
                    lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal) ||
                    lines[i].Contains("determinism-ok", StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (var (pattern, reason) in BannedApis)
                {
                    if (pattern.IsMatch(lines[i]))
                    {
                        violations.Add($"{Path.GetRelativePath(RepoRoot(), file)}:{i + 1}: {reason}");
                    }
                }
            }
        }

        if (violations.Count > 0)
        {
            Assert.Fail("Non-deterministic API used in the simulation (docs/adr/0005):" + Environment.NewLine +
                        string.Join(Environment.NewLine, violations));
        }
    }

    [Fact]
    public void Simulation_systems_are_not_public()
    {
        // Systems are implementation details run by Simulation; callers use orders and state (S9).
        // The compiler allows a public class to implement the internal ISimSystem, so check it here.
        var systemInterface = SimAssembly.GetType("Twin.Sim.Systems.ISimSystem", throwOnError: true)!;
        var systems = SimAssembly.GetTypes().Where(t => systemInterface.IsAssignableFrom(t)).ToList();
        Assert.NotEmpty(systems);

        var visible = systems.Where(t => t.IsVisible).Select(t => t.FullName).Order(StringComparer.Ordinal).ToList();
        if (visible.Count > 0)
        {
            Assert.Fail("Simulation systems must be internal, but these are public: " + string.Join(", ", visible) + ".");
        }
    }

    [Fact]
    public void Simulation_holds_no_shared_random_generator()
    {
        // ADR 0018 (backlog 0015 R1): randomness comes from streams keyed by entity and purpose, Simulation.RandomFor.
        // A field or property holding one generator would let new code draw from a shared sequence again.
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var simulation = typeof(Twin.Sim.Simulation);
        var shared = simulation.GetFields(all).Select(f => (f.Name, Type: f.FieldType))
            .Concat(simulation.GetProperties(all).Select(p => (p.Name, Type: p.PropertyType)))
            .Where(m => m.Type == typeof(Twin.Sim.DeterministicRandom))
            .Select(m => m.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

        if (shared.Count > 0)
        {
            Assert.Fail("Simulation must not hold a shared DeterministicRandom (docs/adr/0018), but has: " +
                        string.Join(", ", shared) + ". Draw from Simulation.RandomFor(entityId, purpose).");
        }
    }

    private static readonly (Regex Pattern, string Reason)[] BannedApis =
    [
        (new Regex(@"\bDateTime(Offset)?\.(Now|UtcNow|Today)\b"), "wall-clock time; use Simulation.TimeSeconds"),
        (new Regex(@"\bStopwatch\b"), "wall-clock time; use Simulation.TimeSeconds"),
        (new Regex(@"\bEnvironment\.TickCount"), "wall-clock time; use Simulation.TimeSeconds"),
        (new Regex(@"\bnew\s+Random\s*\(|\bRandom\.Shared\b"), "System.Random; use Simulation.RandomFor (docs/adr/0018)"),
        (new Regex(@"\bnew\s+DeterministicRandom\s*\("),
            "an unkeyed generator; use Simulation.RandomFor (docs/adr/0018); only the stream factory creates one, marked determinism-ok"),
        (new Regex(@"\bGuid\.NewGuid\b"), "random ids; derive ids from inputs"),
        (new Regex(@"\b(Task\.Run|Parallel\.|ThreadPool\.|new\s+Thread\s*\()"), "threads make ordering non-deterministic"),
        (new Regex(@"\bHashSet<|\bDictionary<"), "unordered iteration; use SortedDictionary/List, or justify with // determinism-ok"),
        (new Regex(@"\busing\s+Godot\b"), "engine dependency"),
    ];

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Twin.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Could not find Twin.sln above " + AppContext.BaseDirectory);
    }
}
