using System.Reflection;
using System.Text.RegularExpressions;

namespace Twin.Architecture.Tests;

/// <summary>
/// Backlog 0015 R1.5 (docs/adr/0018-keyed-random-streams.md): the simulation draws only through
/// <c>Simulation.RandomFor</c>. These sit beside the RS0030 ban on <c>DeterministicRandom</c>'s constructor
/// (src/Twin.Sim/BannedSymbols.txt) and catch a target-typed <c>new(</c>, a fresh stream from <c>RandomStreams</c>
/// outside the simulation's own bookkeeping (and its state hash), and a generator held by any other type.
/// </summary>
public class RandomStreamBoundaryTests
{
    private static readonly Assembly SimAssembly = typeof(Twin.Sim.Simulation).Assembly;

    private static readonly (Regex Pattern, string Reason)[] Banned =
    [
        (new Regex(@"\bRandomStreams\.(Create|Seed)\b"),
            "a stream outside Simulation.RandomFor, so outside the state hash; draw from Simulation.RandomFor"),
        (new Regex(@"\bDeterministicRandom\b[^;]*=\s*new\s*\("),
            "an unkeyed generator (target-typed new); draw from Simulation.RandomFor"),
    ];

    [Fact]
    public void Simulation_code_makes_no_stream_of_its_own()
    {
        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src", "Twin.Sim"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                Path.GetFileName(file) == "RandomStreams.cs")
            {
                continue;
            }

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].TrimStart();
                if (line.StartsWith("//", StringComparison.Ordinal) || line.Contains("determinism-ok", StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (var (pattern, reason) in Banned)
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
            Assert.Fail("Random draws outside the keyed streams (docs/adr/0018):" + Environment.NewLine +
                        string.Join(Environment.NewLine, violations));
        }
    }

    [Fact]
    public void Only_the_simulations_stream_table_holds_generators()
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic |
                                 BindingFlags.DeclaredOnly;
        var holders = SimAssembly.GetTypes()
            .SelectMany(type => type.GetFields(all).Select(field => (type, field)))
            .Where(m => Mentions(m.field.FieldType, typeof(Twin.Sim.DeterministicRandom)))
            .Where(m => !(m.type == typeof(Twin.Sim.Simulation) && m.field.Name == "_streams"))
            .Select(m => $"{m.type.FullName}.{m.field.Name}")
            .Order(StringComparer.Ordinal)
            .ToList();

        if (holders.Count > 0)
        {
            Assert.Fail("Only Simulation's stream table may hold a DeterministicRandom (docs/adr/0018), but these do: " +
                        string.Join(", ", holders) + ". Draw from Simulation.RandomFor(entityId, purpose).");
        }
    }

    /// <summary>True if <paramref name="type"/> is <paramref name="target"/> or has it among its element or type arguments.</summary>
    private static bool Mentions(Type type, Type target) =>
        type == target ||
        (type.HasElementType && Mentions(type.GetElementType()!, target)) ||
        (type.IsGenericType && type.GetGenericArguments().Any(arg => Mentions(arg, target)));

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
