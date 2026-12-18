using System.Reflection;
using System.Text.RegularExpressions;

namespace Twin.Architecture.Tests;

/// <summary>
/// The HTN engine stands alone (backlog 0023, criterion 13; ADR 0020 section 6, step 2): code in
/// <c>Twin.Sim.Decisions.Planning</c> uses no other type or namespace of <c>Twin.Sim</c>. That is stricter than
/// <c>BeliefBoundaryTests</c>, which lets decision code read <c>IAgentView</c>, contacts and orders: the engine knows
/// facts, tasks and methods only, and the leader that uses it brings the rest.
/// Each checker also has a test that feeds it a deliberate violation, so a checker that silently finds nothing fails.
/// </summary>
public class PlanningBoundaryTests
{
    private static readonly Assembly SimAssembly = typeof(Twin.Sim.Simulation).Assembly;

    private const string PlanningNamespace = "Twin.Sim.Decisions.Planning";

    [Fact]
    public void The_planning_engine_holds_and_passes_no_other_simulation_type()
    {
        var planningTypes = SimAssembly.GetTypes().Where(t => InPlanning(t.Namespace)).ToList();
        Assert.True(planningTypes.Count > 0, $"The {PlanningNamespace} namespace has no types (backlog 0023); the check would pass on nothing.");

        var leaks = OutsideTypeUses(planningTypes);

        Assert.True(leaks.Count == 0,
            "The planning engine may not use other Twin.Sim types (backlog 0023):" + Environment.NewLine + string.Join(Environment.NewLine, leaks));
    }

    [Fact]
    public void The_planning_engine_source_names_no_other_simulation_namespace_or_type()
    {
        var folder = Path.Combine(RepoRoot(), "src", "Twin.Sim", "Decisions", "Planning");
        var files = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList()
            : [];
        Assert.True(files.Count > 0, $"No source files under {folder} (backlog 0023); the check would pass on nothing.");
        var visible = TypeNamesVisibleWithoutUsing();

        var violations = files
            .SelectMany(file => OutsideNamesIn(File.ReadAllText(file), visible).Select(v => $"{Path.GetRelativePath(RepoRoot(), file)}:{v}"))
            .ToList();

        Assert.True(violations.Count == 0,
            "The planning engine may not name other Twin.Sim namespaces or types (backlog 0023):" + Environment.NewLine +
            string.Join(Environment.NewLine, violations));
    }

    // ---- The checkers catch a deliberate violation ---------------------------------------------------------------------

    [Fact]
    public void Type_check_catches_fields_properties_parameters_and_return_types()
    {
        var leaks = OutsideTypeUses([typeof(LeakyPlanner)]);

        Assert.Contains(leaks, l => l.Contains("field _simulation", StringComparison.Ordinal));
        Assert.Contains(leaks, l => l.Contains("property View", StringComparison.Ordinal));
        Assert.Contains(leaks, l => l.Contains("parameter orders", StringComparison.Ordinal));
        Assert.Contains(leaks, l => l.Contains("return of Where", StringComparison.Ordinal));
        Assert.Empty(OutsideTypeUses([typeof(CleanPlanner)]));
    }

    [Fact]
    public void Source_scan_catches_usings_qualified_names_and_types_visible_without_a_using()
    {
        const string source = """
            using System.Linq;
            using Twin.Sim.Orders;
            namespace Twin.Sim.Decisions.Planning;
            // an IAgentView in a comment is fine
            /// <summary>So is Twin.Sim.Simulation in a doc comment.</summary>
            internal static class Leaky
            {
                public static int Count(IAgentView view) => Twin.Sim.Geometry.Vec2.Zero.X > 0 ? 1 : 0;
                public static PlanTask Root(Twin.Sim.Decisions.Planning.PlanTask task) => task;
            }
            """;

        var hits = OutsideNamesIn(source, ["IAgentView", "Simulation"]);

        Assert.Equal(["2: Twin.Sim.Orders", "8: IAgentView", "8: Twin.Sim.Geometry"], hits);
    }

    // ---- Checkers -----------------------------------------------------------------------------------------------------

    private static bool InPlanning(string? ns) =>
        ns is not null && (ns == PlanningNamespace || ns.StartsWith(PlanningNamespace + ".", StringComparison.Ordinal));

    /// <summary>Uses of a Twin.Sim type from outside the planning namespace in the types' members and base types.</summary>
    private static List<string> OutsideTypeUses(IEnumerable<Type> types)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var leaks = new List<string>();

        foreach (var type in types)
        {
            void Check(Type? used, string where)
            {
                if (used is not null && Outside(used) is { } hit)
                {
                    leaks.Add($"{type.FullName}: {where} uses {hit.FullName}");
                }
            }

            Check(type.BaseType, "base type");
            foreach (var i in type.GetInterfaces())
            {
                Check(i, "interface");
            }

            foreach (var f in type.GetFields(all))
            {
                Check(f.FieldType, "field " + f.Name);
            }

            foreach (var p in type.GetProperties(all))
            {
                Check(p.PropertyType, "property " + p.Name);
            }

            foreach (var m in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
            {
                if (m is MethodInfo mi)
                {
                    Check(mi.ReturnType, "return of " + m.Name);
                }

                foreach (var p in m.GetParameters())
                {
                    Check(p.ParameterType, $"parameter {p.Name} of {m.Name}");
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

    /// <summary>
    /// The simple names of the types that planning code sees without a using directive: those of its parent namespaces,
    /// <c>Twin.Sim.Decisions</c> and <c>Twin.Sim</c>.
    /// </summary>
    private static List<string> TypeNamesVisibleWithoutUsing() =>
        SimAssembly.GetTypes()
            .Where(t => !t.IsNested && t.Namespace is "Twin.Sim" or "Twin.Sim.Decisions" && !t.Name.Contains('<', StringComparison.Ordinal))
            .Select(t => t.Name.Split('`')[0])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// "line: name" for every other Twin.Sim namespace a source names (in a using or a qualified name) and every one
    /// of <paramref name="visibleTypeNames"/> it names as a whole identifier, outside comment lines.
    /// </summary>
    private static List<string> OutsideNamesIn(string source, List<string> visibleTypeNames)
    {
        var namespaces = new Regex(@"\bTwin\.Sim\.(?!Decisions\.Planning\b)[A-Z][A-Za-z]*");
        var types = visibleTypeNames.Count == 0
            ? null
            : new Regex(@"(?<![\w.])(" + string.Join("|", visibleTypeNames.Select(Regex.Escape)) + @")\b");
        var hits = new List<string>();
        var lines = source.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            var found = namespaces.Matches(lines[i]).Select(m => m.Value);
            if (types is not null)
            {
                found = found.Concat(types.Matches(lines[i]).Select(m => m.Value));
            }

            hits.AddRange(found.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(name => $"{i + 1}: {name}"));
        }

        return hits;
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

    // ---- Fixtures for the checker tests: a planner that reaches into the simulation, and one that does not --------------

#pragma warning disable CS0169, IDE0051, IDE0060, CA1822, CA1823 // fixtures are inspected by reflection only
    private sealed class LeakyPlanner
    {
        private readonly Twin.Sim.Simulation? _simulation;

        public Twin.Sim.Decisions.IAgentView? View => null;

        public static int Count(IReadOnlyList<Twin.Sim.Orders.Order> orders) => 0;

        public static Twin.Sim.Geometry.Vec2[] Where() => [];
    }

    private sealed class CleanPlanner
    {
        public static int Count(IReadOnlyList<string> facts, Func<string, bool> holds) => 0;
    }
#pragma warning restore CS0169, IDE0051, IDE0060, CA1822, CA1823
}
