using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Twin.Architecture.Tests;

/// <summary>
/// The boundary between truth, belief and decisions (docs/adr/0019-agents-decide-on-belief.md, Enforcement;
/// backlog 0015 B1). Decision code in <c>Twin.Sim.Decisions</c> may not name a truth type, and only perception
/// code in <c>Twin.Sim.Perception</c> may write an <c>AgentBelief</c>.
/// Types are looked up by name, so a missing type fails these tests and not the build of the other architecture tests.
/// Each checker also has a test that feeds it a deliberate violation, so a checker that silently finds nothing fails.
/// </summary>
public class BeliefBoundaryTests
{
    private static readonly Assembly SimAssembly = typeof(Twin.Sim.Simulation).Assembly;

    private const string DecisionsNamespace = "Twin.Sim.Decisions";
    private const string BeliefNamespace = "Twin.Sim.Belief";

    /// <summary>
    /// Types that hold or expose the true state of the world (ADR 0019, "Three sides": Truth). Decision code reads the
    /// agent's own state, its contacts, its own side and the issued map through <c>IAgentView</c> instead. The concrete
    /// world classes are listed so decisions read the map only as <c>IWorldQuery</c>, where it can later differ from
    /// the truth (ADR 0019 Q6).
    /// </summary>
    private static readonly string[] TruthTypeNames =
    [
        "Twin.Sim.Simulation",
        "Twin.Sim.Units.Unit",
        "Twin.Sim.Squads.Squad",
        "Twin.Sim.Events.EventLog",
        "Twin.Sim.World.RasterWorld",
        "Twin.Sim.Terrain.HeightmapTerrain",
    ];

    // ---- B1.1: the types exist, with the agreed shape ----------------------------------------------------------------

    [Fact]
    public void ContactSource_names_the_four_sources_of_a_contact()
    {
        var source = RequiredType(BeliefNamespace + ".ContactSource");

        Assert.True(source.IsEnum, "ContactSource must be an enum.");
        Assert.True(source.IsPublic, "ContactSource must be public.");
        Assert.Equal(["Observed", "LastSeen", "FiredUpon", "Reported"], Enum.GetNames(source));
    }

    [Fact]
    public void Contact_holds_enemy_position_time_source_and_radius()
    {
        var contact = RequiredType(BeliefNamespace + ".Contact");
        var source = RequiredType(BeliefNamespace + ".ContactSource");

        Assert.True(contact.IsPublic && contact.IsSealed, "Contact must be a public sealed record.");
        Assert.NotNull(contact.GetMethod("<Clone>$")); // compiler-generated for records only
        AssertProperty(contact, "EnemyId", typeof(string));
        AssertProperty(contact, "Position", typeof(Twin.Sim.Geometry.Vec2));
        AssertProperty(contact, "TimeSeconds", typeof(double));
        AssertProperty(contact, "Source", source);
        AssertProperty(contact, "Radius", typeof(double));
    }

    [Fact]
    public void AgentBelief_gives_its_contacts_read_only()
    {
        var belief = RequiredType(BeliefNamespace + ".AgentBelief");
        var contact = RequiredType(BeliefNamespace + ".Contact");

        Assert.True(belief.IsPublic && belief.IsSealed && belief.IsClass, "AgentBelief must be a public sealed class.");
        AssertProperty(belief, "Contacts", typeof(IReadOnlyList<>).MakeGenericType(contact));
        Assert.Contains(
            belief.GetFields(BindingFlags.Instance | BindingFlags.NonPublic),
            f => f.FieldType == typeof(SortedDictionary<,>).MakeGenericType(typeof(string), contact));
    }

    [Fact]
    public void AgentBelief_public_surface_only_reads()
    {
        // Writes are internal, so the write check below can find them; everything public only reads. Reads go through
        // properties: a public method could change the belief and still return a value, so none is allowed.
        var belief = RequiredType(BeliefNamespace + ".AgentBelief");
        const BindingFlags publicMembers = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        var writes = belief.GetProperties(publicMembers).Where(p => p.SetMethod is { IsPublic: true }).Select(p => "set " + p.Name)
            .Concat(belief.GetFields(publicMembers).Select(f => "field " + f.Name))
            .Concat(belief.GetMethods(publicMembers).Where(m => !m.IsSpecialName).Select(m => "method " + m.Name))
            .ToList();

        Assert.True(writes.Count == 0, "AgentBelief's public members must only read; make these internal: " + string.Join(", ", writes));
    }

    [Fact]
    public void IAgentView_gives_own_state_contacts_time_and_the_issued_map()
    {
        var view = RequiredType(DecisionsNamespace + ".IAgentView");
        var contact = RequiredType(BeliefNamespace + ".Contact");

        Assert.True(view.IsInterface && view.IsPublic, "IAgentView must be a public interface.");
        AssertProperty(view, "AgentId", typeof(string));
        AssertProperty(view, "OwnPosition", typeof(Twin.Sim.Geometry.Vec3));
        AssertProperty(view, "TimeSeconds", typeof(double));
        AssertProperty(view, "Contacts", typeof(IReadOnlyList<>).MakeGenericType(contact));
        AssertProperty(view, "Map", typeof(Twin.Sim.World.IWorldQuery));
    }

    // ---- B1.2: decisions read no truth; only perception writes belief -------------------------------------------------

    [Fact]
    public void Decision_types_expose_no_truth_type()
    {
        var decisionTypes = SimAssembly.GetTypes()
            .Where(t => t.Namespace is { } ns && (ns == DecisionsNamespace || ns.StartsWith(DecisionsNamespace + ".", StringComparison.Ordinal)))
            .ToList();
        Assert.True(decisionTypes.Count > 0, $"The {DecisionsNamespace} namespace has no types; the check would pass on nothing.");

        var leaks = TruthTypeLeaks(decisionTypes, TruthTypes());
        Assert.True(leaks.Count == 0,
            "Decision code may not hold or pass truth types; read the world through IAgentView (docs/adr/0019):" +
            Environment.NewLine + string.Join(Environment.NewLine, leaks));
    }

    [Fact]
    public void Decision_source_names_no_truth_type()
    {
        var folder = Path.Combine(RepoRoot(), "src", "Twin.Sim", "Decisions");
        var files = SourceFiles(folder).ToList();
        Assert.True(files.Count > 0, $"No source files under {folder}; the check would pass on nothing.");

        var violations = files
            .SelectMany(file => TruthNamesIn(File.ReadAllText(file)).Select(v => $"{Path.GetRelativePath(RepoRoot(), file)}:{v}"))
            .ToList();
        Assert.True(violations.Count == 0,
            "Decision code may not name truth types; read the world through IAgentView (docs/adr/0019):" +
            Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Only_perception_writes_agent_belief()
    {
        var writeMembers = BeliefWriteMembers(RequiredType(BeliefNamespace + ".AgentBelief"));
        Assert.NotEmpty(writeMembers); // perception writes contacts (backlog 0015 B2); with none the scan would pass on nothing
        var sim = Path.Combine(RepoRoot(), "src", "Twin.Sim");
        var allowed = new[] { Path.Combine(sim, "Perception"), Path.Combine(sim, "Belief") }
            .Select(d => d + Path.DirectorySeparatorChar).ToList();

        var violations = SourceFiles(sim)
            .Where(file => !allowed.Any(a => file.StartsWith(a, StringComparison.Ordinal)))
            .SelectMany(file => BeliefWritesIn(File.ReadAllText(file), writeMembers).Select(v => $"{Path.GetRelativePath(RepoRoot(), file)}:{v}"))
            .ToList();
        Assert.True(violations.Count == 0,
            "Only perception code (src/Twin.Sim/Perception) may write AgentBelief (docs/adr/0019):" +
            Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    // ---- The checkers catch a deliberate violation ---------------------------------------------------------------------

    [Fact]
    public void Truth_type_check_catches_fields_properties_parameters_and_return_types()
    {
        var leaks = TruthTypeLeaks([typeof(LeakyDecision)], [typeof(Twin.Sim.Simulation), typeof(Twin.Sim.Units.Unit), typeof(Twin.Sim.Squads.Squad)]);

        Assert.Contains(leaks, l => l.Contains("field _simulation", StringComparison.Ordinal));
        Assert.Contains(leaks, l => l.Contains("property Leader", StringComparison.Ordinal));
        Assert.Contains(leaks, l => l.Contains("parameter attackers", StringComparison.Ordinal));
        Assert.Contains(leaks, l => l.Contains("return of Pick", StringComparison.Ordinal));
        Assert.Empty(TruthTypeLeaks([typeof(CleanDecision)], [typeof(Twin.Sim.Simulation), typeof(Twin.Sim.Units.Unit)]));
    }

    [Fact]
    public void Truth_name_scan_matches_whole_identifiers_outside_comments()
    {
        const string source = """
            using Twin.Sim.Units;
            // a Unit in a comment is fine
            /// <summary>So is a Simulation in a doc comment.</summary>
            internal static class Pick
            {
                public static double Range(SquadDoctrine doctrine, Unit target) => 0;
            }
            """;

        var hits = TruthNamesIn(source);

        Assert.Equal(["6: Unit"], hits);
    }

    [Fact]
    public void Belief_write_scan_finds_calls_and_assignments_of_write_members()
    {
        const string source = """
            belief.Observe(enemy, position);
            var n = belief.Contacts.Count;
            belief.Radius = 3;
            // belief.Observe(x) in a comment is fine
            if (belief.Radius == 3) { }
            """;

        var hits = BeliefWritesIn(source, ["Observe", "Radius"]);

        Assert.Equal(["1: Observe", "3: Radius"], hits);
    }

    // ---- Checkers -----------------------------------------------------------------------------------------------------

    private static List<string> TruthTypeLeaks(IEnumerable<Type> types, IReadOnlyCollection<Type> truth)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var leaks = new List<string>();

        foreach (var type in types)
        {
            void Check(Type? used, string where)
            {
                if (used is not null && Mentions(used, truth) is { } hit)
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

    /// <summary>The truth type a type is or contains (array element, by-ref, pointer, generic argument), or null.</summary>
    private static Type? Mentions(Type type, IReadOnlyCollection<Type> truth)
    {
        if (truth.Contains(type))
        {
            return type;
        }

        if (type.HasElementType)
        {
            return Mentions(type.GetElementType()!, truth);
        }

        return type.IsGenericType ? type.GetGenericArguments().Select(a => Mentions(a, truth)).FirstOrDefault(t => t is not null) : null;
    }

    private static List<string> TruthNamesIn(string source)
    {
        var names = new Regex(@"\b(" + string.Join("|", TruthTypeNames.Select(n => Regex.Escape(n[(n.LastIndexOf('.') + 1)..]))) + @")\b");
        return Scan(source, line => names.Matches(line).Select(m => m.Value));
    }

    private static List<string> BeliefWritesIn(string source, List<string> writeMembers)
    {
        if (writeMembers.Count == 0)
        {
            return [];
        }

        var alternatives = string.Join("|", writeMembers.Select(Regex.Escape));
        var call = new Regex(@"\.(" + alternatives + @")\s*(\(|<)");
        var assignment = new Regex(@"\.(" + alternatives + @")\s*(=(?!=)|\+=|-=)");
        return Scan(source, line => call.Matches(line).Concat(assignment.Matches(line)).Select(m => m.Groups[1].Value).Distinct());
    }

    /// <summary>
    /// AgentBelief's write members: its internal methods and internal property setters. Its public members only read
    /// (<see cref="AgentBelief_public_surface_only_reads"/>), so these are all the ways to change it.
    /// </summary>
    private static List<string> BeliefWriteMembers(Type belief)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        static bool Internal(MethodBase m) => m.IsAssembly || m.IsFamilyOrAssembly;

        return belief.GetMethods(all)
            .Where(m => Internal(m) && !m.IsSpecialName && m.GetCustomAttribute<CompilerGeneratedAttribute>() is null)
            .Select(m => m.Name)
            .Concat(belief.GetProperties(all).Where(p => p.SetMethod is { } s && Internal(s)).Select(p => p.Name))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Runs <paramref name="find"/> on each line that is not a comment; returns "line: match" entries.</summary>
    private static List<string> Scan(string source, Func<string, IEnumerable<string>> find)
    {
        var hits = new List<string>();
        var lines = source.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            hits.AddRange(find(lines[i]).Select(m => $"{i + 1}: {m}"));
        }

        return hits;
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------------

    private static Type[] TruthTypes() => TruthTypeNames.Select(n => SimAssembly.GetType(n, throwOnError: true)!).ToArray();

    private static Type RequiredType(string fullName) =>
        SimAssembly.GetType(fullName) ?? throw new Xunit.Sdk.XunitException($"{fullName} does not exist in Twin.Sim (backlog 0015 B1).");

    private static void AssertProperty(Type type, string name, Type expected)
    {
        var property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        Assert.True(property is not null, $"{type.Name}.{name} is missing.");
        Assert.True(property.PropertyType == expected, $"{type.Name}.{name} is {property.PropertyType}, expected {expected}.");
    }

    private static IEnumerable<string> SourceFiles(string folder) =>
        !Directory.Exists(folder)
            ? []
            : Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Twin.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Could not find Twin.sln above " + AppContext.BaseDirectory);
    }

    // ---- Fixtures for the checker tests: a decision that leaks the truth, and one that does not ------------------------

#pragma warning disable CS0169, IDE0051, IDE0060, CA1822, CA1823 // fixtures are inspected by reflection only
    private sealed class LeakyDecision
    {
        private readonly Twin.Sim.Simulation? _simulation;

        public Twin.Sim.Units.Unit? Leader => null;

        public static double Range(IReadOnlyList<Twin.Sim.Units.Unit> attackers) => 0;

        public static Twin.Sim.Squads.Squad[] Pick() => [];
    }

    private sealed class CleanDecision
    {
        public static double Range(Twin.Sim.Geometry.Vec2 from, IReadOnlyList<Twin.Sim.Geometry.Vec2> contacts) => 0;
    }
#pragma warning restore CS0169, IDE0051, IDE0060, CA1822, CA1823
}
