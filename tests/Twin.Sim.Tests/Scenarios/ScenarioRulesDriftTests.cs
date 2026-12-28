using System.Reflection;
using System.Text.RegularExpressions;
using Twin.Sim.Combat;
using Twin.Sim.Movement;
using Twin.Sim.Scenarios;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Scenarios;

/// <summary>
/// Ties the <c>rules</c> section of the newest scenario format to the C# rule records (pvarki/markdown-projectmatrix-pm#87):
/// every public property of a record that a section maps to has a camel case key in that section, unless it is a named
/// exception. A property added to a record without a key, or a key lost from the reader, fails here. The keys are read
/// from the loader's own "unknown key" error in a file of <see cref="ScenarioDefinition.CurrentSchemaVersion"/>, so a new
/// format version is checked without changing this test. A new root section of <c>rules</c> that maps to a new record
/// goes in <see cref="Sections"/>.
/// </summary>
public partial class ScenarioRulesDriftTests
{
    /// <summary>
    /// The records a <c>rules</c> section maps to, by section path ("" is the root of <c>rules</c>). Nested records, such as
    /// <c>combat.suppression</c> or <c>squad.advance</c>, are found from these.
    /// </summary>
    private static readonly (string Section, Type Record)[] Sections =
    [
        ("combat", typeof(CombatRules)),
        ("squad", typeof(SquadDoctrine)),
        ("movement.infantry", typeof(MovementProfile)),
        ("weapons.rifle", typeof(WeaponProfile)),
        ("weapons.machineGun", typeof(WeaponProfile)),
        ("weapons.heavyMachineGun", typeof(WeaponProfile)),
        ("", typeof(DiggingRules)),
    ];

    /// <summary>Properties whose key is not their own name in camel case.</summary>
    private static readonly SortedDictionary<string, string> Renamed = new(StringComparer.Ordinal)
    {
        [$"{nameof(DiggingRules)}.{nameof(DiggingRules.Enabled)}"] = "digging",
    };

    private const string DiggingOnOffOnly = "a scenario switches digging on or off (rules.digging); its values stay as backlog 0014 sets them";

    /// <summary>Properties that are not keys on purpose, each with its reason.</summary>
    private static readonly SortedDictionary<string, string> NotKeys = new(StringComparer.Ordinal)
    {
        [$"{nameof(WeaponProfile)}.{nameof(WeaponProfile.Class)}"] = "a weapon's class is what it is: a rifle cannot be relabelled a machine gun",
        [$"{nameof(MovementProfile)}.{nameof(MovementProfile.CanRappel)}"] = "rappelling stays per unit (canRappel on a unit)",
        [$"{nameof(MovementProfile)}.{nameof(MovementProfile.MaxBaseSpeed)}"] = "computed from the terrain speeds, not a value of its own",
        [$"{nameof(SquadDoctrine)}.{nameof(SquadDoctrine.CoverFire)}"] = "cover fire is off (null) unless a demo turns it on (backlog 0016)",
        [$"{nameof(ObservationRules)}.{nameof(ObservationRules.IsOff)}"] = "set by observation: \"off\", not a value of its own",
        [$"{nameof(DiggingRules)}.{nameof(DiggingRules.MaxProtection)}"] = DiggingOnOffOnly,
        [$"{nameof(DiggingRules)}.{nameof(DiggingRules.HalfGapSeconds)}"] = DiggingOnOffOnly,
        [$"{nameof(DiggingRules)}.{nameof(DiggingRules.PitRadiusMeters)}"] = DiggingOnOffOnly,
        [$"{nameof(DiggingRules)}.{nameof(DiggingRules.QuietAfterShotSeconds)}"] = DiggingOnOffOnly,
        [$"{nameof(DiggingRules)}.{nameof(DiggingRules.MarkerProtection)}"] = DiggingOnOffOnly,
        [$"{nameof(DiggingRules)}.{nameof(DiggingRules.ScoreWeight)}"] = DiggingOnOffOnly,
    };

    [Fact]
    public void Every_rule_record_property_is_a_rules_key_or_a_named_exception()
    {
        var problems = new List<string>();
        var used = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (section, record) in Sections)
        {
            Check(section, record, problems, used);
        }

        problems.AddRange(NotKeys.Keys.Except(used).Select(name => $"{name} is a named exception but was not met; remove it."));
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    private static void Check(string section, Type record, List<string> problems, SortedSet<string> used)
    {
        var keys = KeysOf(section, out var problem);
        if (keys is null)
        {
            problems.Add($"{record.Name}: section {Show(section)} is missing ({problem}).");
            return;
        }

        foreach (var property in record.GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            var name = $"{record.Name}.{property.Name}";
            if (NotKeys.ContainsKey(name))
            {
                used.Add(name);
                continue;
            }

            var key = Renamed.TryGetValue(name, out var renamed) ? renamed : char.ToLowerInvariant(property.Name[0]) + property.Name[1..];
            if (!keys.Contains(key))
            {
                problems.Add($"{name} has no key '{key}' in {Show(section)} (its keys: {string.Join(", ", keys)}).");
                continue;
            }

            if (IsRuleRecord(property.PropertyType))
            {
                Check(section.Length == 0 ? key : $"{section}.{key}", property.PropertyType, problems, used);
            }
        }
    }

    /// <summary>A nested rule record: a class of the simulation, not a string or a collection.</summary>
    private static bool IsRuleRecord(Type type) =>
        type.IsClass && type != typeof(string) && type.Assembly == typeof(CombatRules).Assembly;

    /// <summary>
    /// The keys of <paramref name="section"/>, as the loader lists them when the section holds an unknown key, or null
    /// (with the loader's error in <paramref name="problem"/>) if the loader does not know the section.
    /// </summary>
    private static SortedSet<string>? KeysOf(string section, out string problem)
    {
        var names = section.Length == 0 ? [] : section.Split('.');
        var rules = names.Reverse().Aggregate("""{ "noSuchRuleKey": 0 }""", (inner, name) => $$"""{ "{{name}}": {{inner}} }""");
        var file = $$"""{ "schemaVersion": {{ScenarioDefinition.CurrentSchemaVersion}}, "world": "world", "rules": {{rules}} }""";

        InvalidDataException error;
        try
        {
            TestScenarioFolder.Load(file);
            problem = "the loader accepts unknown keys there";
            return null;
        }
        catch (InvalidDataException e)
        {
            error = e;
        }

        var path = string.Join('.', ["$", "rules", .. names, "noSuchRuleKey"]);
        var match = ExpectedKeys().Match(error.Message);
        if (!error.Message.Contains(path + ": unknown key", StringComparison.Ordinal) || !match.Success)
        {
            problem = error.Message;
            return null;
        }

        problem = string.Empty;
        return new SortedSet<string>(match.Groups[1].Value.Split(", "), StringComparer.Ordinal);
    }

    private static string Show(string section) => section.Length == 0 ? "rules" : $"rules.{section}";

    [GeneratedRegex(@"unknown key; expected one of (.*)\.$")]
    private static partial Regex ExpectedKeys();
}
