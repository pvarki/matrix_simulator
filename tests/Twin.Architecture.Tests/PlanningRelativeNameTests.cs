using System.Reflection;
using System.Text.RegularExpressions;

namespace Twin.Architecture.Tests;

/// <summary>
/// Two more checks that the HTN engine stands alone (backlog 0023, criterion 13), for what
/// <c>PlanningBoundaryTests</c> does not see inside method bodies: a name written relative to an enclosing namespace
/// (<c>Geometry.Vec2</c>, <c>Sim.Simulation</c>, <c>Decisions.IAgentView</c>), and a local variable of another
/// <c>Twin.Sim</c> type. Each checker has a test that feeds it a deliberate violation.
/// </summary>
public class PlanningRelativeNameTests
{
    private static readonly Assembly SimAssembly = typeof(Twin.Sim.Simulation).Assembly;

    private const string PlanningNamespace = "Twin.Sim.Decisions.Planning";

    [Fact]
    public void The_planning_engine_source_names_no_simulation_namespace_relative_to_its_own()
    {
        var folder = Path.Combine(RepoRoot(), "src", "Twin.Sim", "Decisions", "Planning");
        var files = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList()
            : [];
        Assert.True(files.Count > 0, $"No source files under {folder}; the check would pass on nothing.");
        var namespaces = NamespaceNamesUnderTwinSim();
        Assert.Contains("Geometry", namespaces);

        var violations = files
            .SelectMany(file => RelativeNamesIn(File.ReadAllText(file), namespaces).Select(v => $"{Path.GetRelativePath(RepoRoot(), file)}:{v}"))
            .ToList();

        Assert.True(violations.Count == 0,
            "The planning engine may not name other Twin.Sim namespaces (backlog 0023):" + Environment.NewLine +
            string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void The_planning_engine_has_no_local_variable_of_another_simulation_type()
    {
        var planningTypes = SimAssembly.GetTypes().Where(t => InPlanning(t.Namespace)).ToList();
        Assert.True(planningTypes.Count > 0, $"The {PlanningNamespace} namespace has no types; the check would pass on nothing.");

        var leaks = OutsideLocals(planningTypes);

        Assert.True(leaks.Count == 0,
            "The planning engine may not use other Twin.Sim types (backlog 0023):" + Environment.NewLine + string.Join(Environment.NewLine, leaks));
    }

    // ---- The checkers catch a deliberate violation ---------------------------------------------------------------------

    [Fact]
    public void Relative_name_scan_catches_namespaces_written_from_an_enclosing_namespace()
    {
        const string source = """
            namespace Twin.Sim.Decisions.Planning;
            // Geometry.Vec2 in a comment is fine
            internal static class Leaky
            {
                public static double X() => Geometry.Vec2.Zero.X;
                public static object? A() => (Orders.Order?)null;
                public static object? B() => (Sim.Simulation?)null;
                public static object? C() => (Decisions.IAgentView?)null;
                public static object? D(Decisions.Planning.PlanTask task) => task.Arguments.Count;
            }
            """;

        var hits = RelativeNamesIn(source, ["Decisions", "Geometry", "Orders"]);

        Assert.Equal(["5: Geometry", "6: Orders", "7: Sim", "8: Decisions"], hits);
    }

    [Fact]
    public void Local_check_catches_a_local_variable_of_a_simulation_type()
    {
        var leaks = OutsideLocals([typeof(LeakyLocals)]);

        Assert.Contains(leaks, l => l.Contains("Twin.Sim.Geometry.Vec2", StringComparison.Ordinal));
        Assert.Empty(OutsideLocals([typeof(CleanLocals)]));
    }

    // ---- Checkers -----------------------------------------------------------------------------------------------------

    private static bool InPlanning(string? ns) =>
        ns is not null && (ns == PlanningNamespace || ns.StartsWith(PlanningNamespace + ".", StringComparison.Ordinal));

    /// <summary>The first name after <c>Twin.Sim.</c> of every namespace in the simulation: Geometry, Orders, Decisions, ...</summary>
    private static List<string> NamespaceNamesUnderTwinSim() =>
        SimAssembly.GetTypes()
            .Select(t => t.Namespace)
            .Where(ns => ns is not null && ns.StartsWith("Twin.Sim.", StringComparison.Ordinal))
            .Select(ns => ns!["Twin.Sim.".Length..].Split('.')[0])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// "line: name" for every use of <c>Sim.</c> or one of <paramref name="namespaces"/> as the start of a dotted name,
    /// outside comment lines. <c>Decisions.Planning</c> is the engine's own namespace and is allowed.
    /// </summary>
    private static List<string> RelativeNamesIn(string source, List<string> namespaces)
    {
        var names = new Regex(@"(?<![\w.])(Sim|" + string.Join("|", namespaces.Select(Regex.Escape)) + @")\.(?!Planning\b)");
        var hits = new List<string>();
        var lines = source.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            hits.AddRange(names.Matches(lines[i]).Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal).Select(name => $"{i + 1}: {name}"));
        }

        return hits;
    }

    /// <summary>Local variables of a Twin.Sim type from outside the planning namespace, in the methods of the types.</summary>
    private static List<string> OutsideLocals(IEnumerable<Type> types)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var leaks = new List<string>();

        foreach (var type in types)
        {
            foreach (var method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
            {
                foreach (var local in method.GetMethodBody()?.LocalVariables ?? [])
                {
                    if (Outside(local.LocalType) is { } hit)
                    {
                        leaks.Add($"{type.FullName}: a local of {method.Name} is {hit.FullName}");
                    }
                }
            }
        }

        return leaks;
    }

    /// <summary>The Twin.Sim type outside the planning namespace that a type is or contains, or null.</summary>
    private static Type? Outside(Type type)
    {
        if (type.HasElementType)
        {
            return Outside(type.GetElementType()!);
        }

        if (type.IsGenericType && type.GetGenericArguments().Select(Outside).FirstOrDefault(t => t is not null) is { } argument)
        {
            return argument;
        }

        return type.Assembly == SimAssembly && !InPlanning(type.Namespace) ? type : null;
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Twin.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Could not find Twin.sln above " + AppContext.BaseDirectory);
    }

    // ---- Fixtures for the checker tests -------------------------------------------------------------------------------

    private static class LeakyLocals
    {
        public static double Length(double x, double y)
        {
            var point = new Twin.Sim.Geometry.Vec2(x, y);
            var twice = new Twin.Sim.Geometry.Vec2(point.X * 2, point.Y * 2);
            return twice.X + twice.Y;
        }
    }

    private static class CleanLocals
    {
        public static double Length(double x, double y)
        {
            var sum = x + y;
            var twice = sum * 2;
            return twice;
        }
    }
}
