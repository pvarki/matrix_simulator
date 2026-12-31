using System.Reflection;
using System.Text.Json;
using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Systems;
using Twin.Sim.World;

namespace Twin.Sim.Scenarios;

/// <summary>
/// A scenario read from <c>scenarios/&lt;name&gt;/</c>: <c>scenario.json</c> plus the preprocessed world in
/// <c>world/</c>, or the directory its <c>world</c> key names (format: scenarios/README.md). Points in the file are
/// ETRS-TM35FIN; here they are local meters. A scenario holds units and squads (<see cref="Units"/>, <see cref="Squads"/>),
/// each optionally with a corridor order, and the rules of the run (<see cref="Config"/>).
/// </summary>
public sealed class ScenarioDefinition
{
    /// <summary>How far <c>dtSeconds</c> may be from 1 / its whole tick rate, in seconds; strict, as it checks a written value.</summary>
    private const double DtMatchTolerance = 1e-12;

    private ScenarioDefinition(
        string id, LoadedWorld world, IReadOnlyList<ScenarioUnit> units, IReadOnlyList<ScenarioSquad> squads, SimulationConfig config)
    {
        Id = id;
        World = world;
        Units = units;
        Squads = squads;
        Config = config;
    }

    /// <summary>The scenario's id: the name of the folder it was read from, for example <c>st1-ambush</c> (backlog 0022).</summary>
    public string Id { get; }

    /// <summary>The world and its ETRS origin.</summary>
    public LoadedWorld World { get; }

    /// <summary>The units, in file order (v1: the agent first, then the enemies).</summary>
    public IReadOnlyList<ScenarioUnit> Units { get; }

    /// <summary>The squads, in file order.</summary>
    public IReadOnlyList<ScenarioSquad> Squads { get; }

    /// <summary>
    /// The rules of the run: tick rate, seed, the scripted leader (null if the scenario has none), permission, combat,
    /// squad doctrine and digging.
    /// </summary>
    public SimulationConfig Config { get; }

    /// <summary>
    /// The agent the first corridor order goes to: the first squad's leader, or else the first unit with a corridor.
    /// </summary>
    /// <exception cref="InvalidOperationException">The scenario has no corridor order.</exception>
    public string AgentId => FirstOrder.AgentId;

    /// <summary>Where the agent of the first corridor order starts (A), local meters.</summary>
    /// <exception cref="InvalidOperationException">The scenario has no corridor order.</exception>
    public Vec2 Start => FirstOrder.Start;

    /// <summary>The first squad (<c>squad</c> in a v1 scenario.json, backlog 0004 S2d); null if there is none.</summary>
    public SquadDefinition? Squad => Squads.Count > 0 ? Squads[0].Definition : null;

    /// <summary>Where the first squad's leader starts, local meters (the same as <see cref="Start"/>).</summary>
    public Vec2 SquadStart => Start;

    /// <summary>Each member's fighter of the first squad, by member id; empty if there is no squad.</summary>
    public IReadOnlyDictionary<string, Combatant> SquadCombatants =>
        Squads.Count > 0 ? Squads[0].Combatants : new SortedDictionary<string, Combatant>(StringComparer.Ordinal);

    /// <summary>The fighters with no corridor order (<c>enemies</c> in a v1 scenario.json), in file order.</summary>
    public IReadOnlyList<ScenarioEnemy> Enemies =>
        Units.Where(u => u.Combatant is not null && u.Corridor is null)
            .Select(u => new ScenarioEnemy(u.Id, u.Position, u.Combatant!, u.Posture, u.WatchToward))
            .ToList();

    /// <summary>The corridor of the first order; its last centerline point is B.</summary>
    /// <exception cref="InvalidOperationException">The scenario has no corridor order.</exception>
    public Corridor Corridor => FirstOrder.Corridor;

    /// <summary>The scripted leader as the file describes it.</summary>
    /// <exception cref="InvalidOperationException">The scenario has no leader (<see cref="Config"/>.Leader is null).</exception>
    public ScriptedLeader Leader => Config.Leader ?? throw new InvalidOperationException("The scenario has no leader.");

    /// <summary>When the agent asks for permission and how long it waits.</summary>
    public PermissionRules Permission => Config.Permission;

    /// <summary>
    /// How the agent of the first corridor order moves: <see cref="MovementProfile.Infantry"/>, able to rappel if
    /// <c>agent.canRappel</c> is true.
    /// </summary>
    /// <exception cref="InvalidOperationException">The scenario has no corridor order.</exception>
    public MovementProfile Profile => FirstOrder.Profile;

    /// <summary>The scenario's doctrine (<c>doctrine</c> in scenario.json), or the default doctrine.</summary>
    public Doctrine Doctrine => Config.Combat.Doctrine;

    /// <summary>
    /// The squad doctrine the scenario runs with (voice range, formation intervals): <c>rules.squad</c> in a v2 file, or
    /// <see cref="Squads.SquadDoctrine.Default"/>.
    /// </summary>
    public SquadDoctrine SquadDoctrine => Config.SquadDoctrine;

    /// <summary>Random seed.</summary>
    public ulong Seed => Config.Seed;

    /// <summary>Ticks per simulated second (1 / dtSeconds).</summary>
    public int TickRateHz => Config.TickRateHz;

    /// <summary>The first corridor order: the first squad's, or else the first unit's with a corridor.</summary>
    private (string AgentId, Vec2 Start, Corridor Corridor, MovementProfile Profile) FirstOrder =>
        Squads.Count > 0
            ? (Squads[0].LeaderId, Squads[0].Start, Squads[0].Corridor, Squads[0].Profile)
            : Units.FirstOrDefault(u => u.Corridor is not null) is { Corridor: { } corridor } unit
                ? (unit.Id, unit.Position, corridor, unit.Profile)
                : throw new InvalidOperationException("The scenario has no corridor order.");

    /// <summary>
    /// The newest scenario.json format (<c>schemaVersion</c>; scenarios/README.md). Files from version 1 up to this one load.
    /// </summary>
    public const int CurrentSchemaVersion = 2;

    /// <summary>Reads the scenario in <paramref name="directory"/>.</summary>
    /// <exception cref="InvalidDataException">The file is not a valid scenario.</exception>
    public static ScenarioDefinition Load(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        try
        {
            return Read(directory);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException($"Invalid scenario in '{directory}': {e.Message}", e);
        }
    }

    private static ScenarioDefinition Read(string directory)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "scenario.json")));
        var root = json.RootElement.ValueKind == JsonValueKind.Object ? json.RootElement : throw Error("$", "must be an object.");
        var schema = Get(root, "$", "schemaVersion", Number);
        if (schema < 1 || schema > CurrentSchemaVersion || schema != Math.Floor(schema))
        {
            throw Error("$.schemaVersion", $"unsupported version {schema}; expected 1 to {CurrentSchemaVersion}.");
        }

        if (schema == 1)
        {
            Section(
                root, "$", "schemaVersion", "seed", "dtSeconds", "world", "agent", "squad", "enemies", "corridor", "leader",
                "permission", "expect", "doctrine");
        }
        else
        {
            Section(root, "$", "schemaVersion", "seed", "dtSeconds", "world", "rules", "units", "squads", "leader", "permission", "expect");
        }

        var world = WorldFiles.Load(Path.Combine(directory, Get(root, "$", "world", Text, "world")));
        var id = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)));
        Vec2 Local(JsonElement point, string path)
        {
            var (easting, northing) = Point(point, path);
            return world.Origin.ToLocal(new EtrsPoint(easting, northing));
        }

        if (root.TryGetProperty("expect", out var expect))
        {
            Section(expect, "$.expect", "detourWithoutCrossing"); // read by tests only (ScenarioOnDisk)
        }

        return schema == 1 ? ReadV1(id, root, world, Local) : ReadV2(id, root, world, Local);
    }

    /// <summary>Format v2: <c>units</c> and <c>squads</c>, each with a side, a profile and an optional corridor order.</summary>
    private static ScenarioDefinition ReadV2(string id, JsonElement root, LoadedWorld world, Func<JsonElement, string, Vec2> local)
    {
        var leader = Get<ScriptedLeader?>(root, "$", "leader", ReadLeader, null);
        var rules = ReadRules(root);
        var config = ReadConfig(root, leader, rules.Combat, rules.Squad) with { Digging = rules.Digging };
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        var units = Get(
            root, "$", "units", (e, path) => Items(e, path).Select(x => ReadUnit(x.Item, x.Path, world, local, rules)).ToList(), []);
        CheckUnique(ids, units.Select((u, i) => (u.Id, $"$.units[{i}].id")));
        var squads = new List<ScenarioSquad>();
        foreach (var (e, path) in Get(root, "$", "squads", Items, []))
        {
            Section(e, path, "id", "side", "start", "formation", "rules", "teams", "members", "corridor");
            var (squad, combatants) = ReadSquad(e, path, Get(e, path, "side", Name<Side>, Side.Blue), rules);
            var start = Get(e, path, "start", local);
            var corridor = Get(e, path, "corridor", (c, p) => ReadCorridor(c, p, world, local, rules.Infantry));
            CheckSquad(world, squad, combatants, start, corridor, path, $"{path}.corridor", rules.Squad, rules.Infantry);
            CheckUnique(ids, squad.Members.Select((m, i) => (m.UnitId, $"{path}.members[{i}].id")).Prepend((squad.Id, $"{path}.id")));
            squads.Add(new ScenarioSquad(squad, start, combatants, corridor, rules.Infantry));
        }

        if (leader is null && (squads.Count > 0 || units.Any(u => u.Corridor is not null)))
        {
            throw Error("$.leader", "is missing; a scenario with a corridor order needs a leader to answer permission requests.");
        }

        return new ScenarioDefinition(id, world, units, squads, config);
    }

    /// <summary>One entry of <c>units</c> (format v2): a fighter, so its <c>side</c> is required.</summary>
    private static ScenarioUnit ReadUnit(
        JsonElement e, string path, LoadedWorld world, Func<JsonElement, string, Vec2> local, Calibration rules)
    {
        Section(
            e, path, "id", "position", "side", "profile", "canRappel", "rules", "weapon", "experience", "unit", "posture",
            "watchToward", "corridor");
        var id = Get(e, path, "id", Text);
        var position = Get(e, path, "position", local);
        CheckPosition(world, position, $"{path}.position", $"unit '{id}'", rules.Infantry);
        var profile = Get(
            e, path, "profile",
            (p, pp) => Text(p, pp) is var name && name == "infantry" ? rules.Infantry : throw Error(pp, $"unknown profile '{name}'; use infantry."),
            rules.Infantry);
        var combatant = new Combatant(
            Get(e, path, "side", Name<Side>),
            Get(e, path, "rules", Name<RulesOfEngagement>, RulesOfEngagement.ReturnFire),
            Get(e, path, "weapon", rules.Weapon, rules.Rifle),
            Get<string?>(e, path, "unit", Text, null),
            Get(e, path, "experience", Name<Experience>, Experience.Regular));
        var corridor = Get<Corridor?>(e, path, "corridor", (c, p) => ReadCorridor(c, p, world, local, rules.Infantry), null);
        if (corridor is not null)
        {
            CheckInside(corridor, position, $"{path}.position", $"unit '{id}'");
        }

        return new ScenarioUnit(
            id,
            position,
            profile with { CanRappel = Get(e, path, "canRappel", Flag, false) },
            combatant,
            Get(e, path, "posture", Name<Posture>, Posture.Standing),
            Get<Vec2?>(e, path, "watchToward", (w, p) => local(w, p), null),
            corridor);
    }

    /// <summary>Format v1: one <c>agent</c> or one <c>squad</c>, one <c>corridor</c>, and <c>enemies</c>.</summary>
    private static ScenarioDefinition ReadV1(string id, JsonElement root, LoadedWorld world, Func<JsonElement, string, Vec2> Local)
    {
        var hasAgent = root.TryGetProperty("agent", out var agent);
        var hasSquad = root.TryGetProperty("squad", out var squadJson);
        if (hasAgent == hasSquad)
        {
            throw Error("$", "a scenario needs exactly one of 'agent' and 'squad'.");
        }

        var corridor = Get(root, "$", "corridor", (e, path) => ReadCorridor(e, path, world, Local, MovementProfile.Infantry));
        var config = ReadConfig(
            root, Get(root, "$", "leader", ReadLeader), CombatRules.Default with { Doctrine = ReadDoctrine(root) }, SquadDoctrine.Default);

        var enemies = Get(
            root, "$", "enemies", (e, path) => Items(e, path).Select(x => (Enemy: ReadEnemy(x.Item, x.Path, Local), x.Path)).ToList(), []);
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (enemy, path) in enemies)
        {
            CheckPosition(world, enemy.Position, $"{path}.position", $"enemy '{enemy.Id}'", MovementProfile.Infantry);
        }

        var enemyIds = enemies.Select(e => (e.Enemy.Id, Path: $"{e.Path}.id"));
        var units = new List<ScenarioUnit>();
        var squads = new List<ScenarioSquad>();
        if (hasSquad)
        {
            var (squad, combatants) = ReadSquad(
                Section(squadJson, "$.squad", "id", "start", "formation", "rules", "teams", "members"), "$.squad", Side.Blue, Calibration.Default);
            var start = Get(squadJson, "$.squad", "start", Local);
            CheckSquad(world, squad, combatants, start, corridor, "$.squad", "$.corridor", SquadDoctrine.Default, MovementProfile.Infantry);
            CheckUnique(ids, squad.Members.Select((m, i) => (m.UnitId, $"$.squad.members[{i}].id")).Concat(enemyIds));
            squads.Add(new ScenarioSquad(squad, start, combatants, corridor, MovementProfile.Infantry));
        }
        else
        {
            Section(agent, "$.agent", "id", "start", "canRappel");
            var agentId = Get(agent, "$.agent", "id", Text);
            var agentStart = Get(agent, "$.agent", "start", Local);
            CheckPosition(world, agentStart, "$.agent.start", $"agent '{agentId}'", MovementProfile.Infantry);
            CheckInside(corridor, agentStart, "$.agent.start", $"agent '{agentId}'");
            CheckUnique(ids, enemyIds.Prepend((agentId, "$.agent.id")));
            var profile = MovementProfile.Infantry with { CanRappel = Get(agent, "$.agent", "canRappel", Flag, false) };
            units.Add(new ScenarioUnit(agentId, agentStart, profile, null, Posture.Standing, null, corridor));
        }

        units.AddRange(enemies.Select(e => new ScenarioUnit(
            e.Enemy.Id, e.Enemy.Position, MovementProfile.Infantry, e.Enemy.Combatant, e.Enemy.Posture, e.Enemy.WatchToward, null)));
        return new ScenarioDefinition(id, world, units, squads, config);
    }

    /// <summary>The run's rules: tick rate and seed, the leader, permission, combat rules and squad doctrine.</summary>
    private static SimulationConfig ReadConfig(JsonElement root, ScriptedLeader? leader, CombatRules combat, SquadDoctrine squad)
    {
        var permission = Get(
            root, "$", "permission",
            (p, path) =>
            {
                Section(p, path, "threshold", "timeoutSeconds");
                return new PermissionRules(
                    Threshold: Get(p, path, "threshold", NonNegative), TimeoutSeconds: Get(p, path, "timeoutSeconds", NonNegative));
            },
            PermissionRules.Default);
        var seed = Get(
            root, "$", "seed",
            (e, path) => e.ValueKind == JsonValueKind.Number && e.TryGetUInt64(out var s) ? s : throw Error(path, "must be a whole number from 0 up."),
            1UL);
        var dt = Get(root, "$", "dtSeconds", Number, 0.5);
        if (dt <= 0)
        {
            throw Error("$.dtSeconds", $"{dt} must be greater than 0.");
        }

        var tickRate = (int)Math.Round(1 / dt);
        if (Math.Abs((1.0 / tickRate) - dt) > DtMatchTolerance)
        {
            throw Error("$.dtSeconds", $"{dt} must be 1 / a whole number of ticks per second.");
        }

        return new SimulationConfig(tickRate, seed)
        {
            Leader = leader,
            Permission = permission,
            Combat = combat,
            SquadDoctrine = squad,
        };
    }

    /// <summary>The <c>leader</c> section.</summary>
    private static ScriptedLeader ReadLeader(JsonElement e, string path)
    {
        Section(e, path, "answer", "delaySeconds", "permitRadius");
        return new ScriptedLeader(
            Answer: Get(e, path, "answer", ParseAnswer),
            DelaySeconds: Get(e, path, "delaySeconds", NonNegative),
            PermitRadiusMeters: Get(e, path, "permitRadius", NonNegative));
    }

    /// <summary>A <c>corridor</c> section; its end B must be where infantry can stand.</summary>
    private static Corridor ReadCorridor(
        JsonElement e, string path, LoadedWorld world, Func<JsonElement, string, Vec2> local, MovementProfile profile)
    {
        Vec2[] Line(JsonElement points, string linePath) => Items(points, linePath).Select(p => local(p.Item, p.Path)).ToArray();

        Section(e, path, "centerline", "width", "softMargin", "softPenalty", "hardBoundaries");
        var boundaries = Get(
            e, path, "hardBoundaries",
            (b, p) => Items(b, p).Select(x => ReadBoundary(Section(x.Item, x.Path, "id", "line"), x.Path, Line)).ToArray(),
            []);
        var centerline = Get(e, path, "centerline", Line);
        if (centerline.Length < 2)
        {
            throw Error($"{path}.centerline", "needs at least two points.");
        }

        CheckPosition(world, centerline[^1], $"{path}.centerline[{centerline.Length - 1}]", "the corridor's end B", profile);
        return new Corridor(
            Centerline: centerline,
            Width: Get(e, path, "width", (w, p) => Number(w, p) is var width && width > 0 ? width : throw Error(p, "must be above 0.")),
            SoftMargin: Get(e, path, "softMargin", NonNegative),
            SoftPenalty: Get(e, path, "softPenalty", NonNegative),
            HardBoundaries: boundaries);
    }

    /// <summary>
    /// Checks that <paramref name="start"/> is within <paramref name="corridor"/>'s outer limit, as
    /// <see cref="Simulation.Issue"/> requires of a corridor order's start.
    /// </summary>
    private static void CheckInside(Corridor corridor, Vec2 start, string path, string what)
    {
        if (Segments.DistanceToPolyline(start, corridor.Centerline) > corridor.OuterLimit)
        {
            throw Error(path, $"{what} at {start} is outside its corridor's outer limit ({corridor.OuterLimit} m from the centerline).");
        }
    }

    /// <summary>One entry of <c>corridor.hardBoundaries</c>.</summary>
    private static HardBoundary ReadBoundary(JsonElement b, string path, Func<JsonElement, string, Vec2[]> line) =>
        new(Get(b, path, "id", Text), Get(b, path, "line", line), BoundarySource.Order);

    /// <summary>
    /// A squad (<c>squad</c> in v1, an entry of <c>squads</c> in v2): the definition and each member's fighter on
    /// <paramref name="side"/> (backlog 0004 S2d).
    /// </summary>
    private static (SquadDefinition Squad, SortedDictionary<string, Combatant> Combatants) ReadSquad(
        JsonElement json, string path, Side side, Calibration calibration)
    {
        var id = Get(json, path, "id", Text);
        var rules = Get(json, path, "rules", Name<RulesOfEngagement>, RulesOfEngagement.ReturnFire);
        var formation = Get(json, path, "formation", Name<SquadFormation>, SquadFormation.File);
        var teams = Get(json, path, "teams", (e, p) => Items(e, p).Select(t => Text(t.Item, t.Path)).ToList());
        var members = new List<SquadMember>();
        var combatants = new SortedDictionary<string, Combatant>(StringComparer.Ordinal);
        foreach (var (m, memberPath) in Get(json, path, "members", Items))
        {
            Section(m, memberPath, "id", "role", "team", "experience", "weapon", "rules");
            var memberId = Get(m, memberPath, "id", Text);
            members.Add(new SquadMember(memberId, Get(m, memberPath, "role", Name<SquadRole>), Get(m, memberPath, "team", Text)));
            var combatant = new Combatant(
                side,
                Get(m, memberPath, "rules", Name<RulesOfEngagement>, rules),
                Get(m, memberPath, "weapon", calibration.Weapon, calibration.Rifle),
                id,
                Get(m, memberPath, "experience", Name<Experience>, Experience.Regular));
            if (!combatants.TryAdd(memberId, combatant))
            {
                throw Error($"{memberPath}.id", $"'{memberId}' is listed twice in squad '{id}'.");
            }
        }

        return (new SquadDefinition(id, teams, members, formation), combatants);
    }

    /// <summary>Every id is used once across the agent, units, squads and their members, and the enemies.</summary>
    private static void CheckUnique(SortedSet<string> ids, IEnumerable<(string Id, string Path)> all)
    {
        foreach (var (id, path) in all)
        {
            if (!ids.Add(id))
            {
                throw Error(path, $"the id '{id}' is used twice.");
            }
        }
    }

    /// <summary>
    /// Checks that the squad can be placed (its start and every member's starting slot on passable ground on the map, a
    /// corridor to lay it out along) and is valid as <see cref="Simulation.AddSquad"/> checks it, so an unusable squad fails when it is loaded.
    /// </summary>
    private static void CheckSquad(
        LoadedWorld world, SquadDefinition squad, SortedDictionary<string, Combatant> combatants, Vec2 start, Corridor corridor,
        string path, string corridorPath, SquadDoctrine doctrine, MovementProfile profile)
    {
        CheckPosition(world, start, $"{path}.start", $"squad '{squad.Id}' start", profile);
        CheckInside(corridor, start, $"{path}.start", $"squad '{squad.Id}' start");

        if (corridor.Centerline.Count < 2 || corridor.Centerline[0].DistanceTo(corridor.Centerline[1]) < Tolerance.Epsilon)
        {
            throw Error($"{corridorPath}.centerline", $"the corridor's first segment must have a length, to lay squad '{squad.Id}' out along it.");
        }

        try
        {
            var check = new Simulation(world.World, new SimulationConfig());
            foreach (var (id, combatant) in combatants)
            {
                check.AddUnit(id, start, profile, combatant);
            }

            check.AddSquad(squad);
            foreach (var (id, at) in StartingPositions(squad, start, corridor, doctrine))
            {
                var index = squad.Members.Select(m => m.UnitId).ToList().IndexOf(id);
                CheckPosition(world, at, $"{path}.members[{index}]", $"the starting slot of '{id}'", profile);
            }
        }
        catch (ArgumentException e)
        {
            throw new InvalidDataException($"{path}: {e.Message}", e);
        }
    }

    /// <summary>
    /// Checks that a unit with <paramref name="profile"/> can stand at <paramref name="at"/>: on the map, on terrain it can
    /// move on (the rule <see cref="Simulation.Issue"/> applies to a corridor order's start and end, so water and buildings
    /// fail, and so does terrain whose speed the scenario's rules set to 0).
    /// </summary>
    private static void CheckPosition(LoadedWorld world, Vec2 at, string path, string what, MovementProfile profile)
    {
        if (!world.World.Contains(at))
        {
            throw Error(path, $"{what} at {at} is off the map.");
        }

        var terrain = world.World.ClassAt(at.X, at.Y);
        if (profile.BaseSpeed(terrain) <= 0 && MovementProfile.Infantry.BaseSpeed(terrain) > 0)
        {
            throw Error(
                path,
                $"{what} at {at} is in {terrain}, which $.rules.movement.infantry.{Camel(terrain.ToString())}Mps = 0 makes " +
                "impassable; it must be above 0 for a unit to stand there.");
        }

        if (profile.BaseSpeed(terrain) <= 0)
        {
            throw Error(path, $"{what} at {at} is in impassable terrain ({terrain}).");
        }
    }

    /// <summary>
    /// Where each member starts: its slot of the starting formation around <paramref name="start"/>, laid out along the
    /// corridor's first segment (the squad leader at the start) with <paramref name="doctrine"/>'s intervals, compressed to
    /// fit the corridor as on the move, or a file if the formation cannot be compressed that far (backlog 0011 O1, OL3).
    /// </summary>
    private static IEnumerable<(string Id, Vec2 At)> StartingPositions(
        SquadDefinition squad, Vec2 start, Corridor corridor, SquadDoctrine doctrine)
    {
        var forward = (corridor.Centerline[1] - corridor.Centerline[0]).Normalized();
        var left = new Vec2(-forward.Y, forward.X);
        var table = SquadSlots.Table(squad, squad.Formation, doctrine, corridor, out _);
        return FormationSlots.For(squad.Formation, squad, doctrine.IntervalFor(squad.Formation))
            .Select(slot =>
            {
                var (along, across) = table[slot.UnitId];
                return (slot.UnitId, start + (forward * along) + (left * across));
            });
    }

    /// <summary>One entry of <c>enemies</c> (backlog 0004 S2d).</summary>
    private static ScenarioEnemy ReadEnemy(JsonElement e, string path, Func<JsonElement, string, Vec2> local)
    {
        Section(e, path, "id", "position", "side", "posture", "rules", "weapon", "experience", "watchToward");
        return new(
            Get(e, path, "id", Text),
            Get(e, path, "position", local),
            new Combatant(
                Get(e, path, "side", Name<Side>, Side.Red),
                Get(e, path, "rules", Name<RulesOfEngagement>, RulesOfEngagement.FreeFire),
                Get(e, path, "weapon", Calibration.Default.Weapon, WeaponProfile.Rifle),
                Experience: Get(e, path, "experience", Name<Experience>, Experience.Regular)),
            Get(e, path, "posture", Name<Posture>, Posture.Standing),
            e.TryGetProperty("watchToward", out var watch) ? local(watch, $"{path}.watchToward") : null);
    }

    /// <summary>An enum value by its name in scenario.json, in camel case (<c>squadLeader</c>, <c>freeFire</c>).</summary>
    private static T Name<T>(JsonElement e, string path)
        where T : struct, Enum => (T)Name(typeof(T), e, path);

    /// <summary>A value of the enum <paramref name="type"/> by its name in camel case.</summary>
    private static object Name(Type type, JsonElement e, string path)
    {
        var text = Text(e, path);
        foreach (var name in Enum.GetNames(type))
        {
            if (string.Equals(Camel(name), text, StringComparison.Ordinal))
            {
                return Enum.Parse(type, name);
            }
        }

        throw Error(path, $"unknown value '{text}'; use {string.Join(", ", Enum.GetNames(type).Select(Camel))}.");
    }

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];

    /// <summary>
    /// The <c>rules</c> section of a v2 file (format: scenarios/README.md): calibration values for combat, squad doctrine,
    /// infantry movement, the weapons and digging (on or off). Values the file does not name keep the simulation's defaults.
    /// </summary>
    private static Calibration ReadRules(JsonElement root)
    {
        var d = Calibration.Default;
        if (!root.TryGetProperty("rules", out var rules))
        {
            return d;
        }

        const string path = "$.rules";
        Section(rules, path, "combat", "digging", "movement", "squad", "weapons");
        var infantry = Get(
            rules, path, "movement",
            (e, p) => Get(Section(e, p, "infantry"), p, "infantry", (x, xp) => Override(x, xp, d.Infantry), d.Infantry),
            d.Infantry);
        var weapons = Get(rules, path, "weapons", (e, p) => Section(e, p, "heavyMachineGun", "machineGun", "rifle"), default);
        WeaponProfile Weapon(string key, WeaponProfile fallback) =>
            weapons.ValueKind == JsonValueKind.Object
                ? Get(weapons, $"{path}.weapons", key, (x, xp) => Override(x, xp, fallback), fallback)
                : fallback;

        return new Calibration(
            Get(rules, path, "combat", (e, p) => Override(e, p, d.Combat), d.Combat),
            Get(rules, path, "squad", (e, p) => Override(e, p, d.Squad), d.Squad),
            infantry,
            Weapon("rifle", d.Rifle),
            Weapon("machineGun", d.MachineGun),
            Weapon("heavyMachineGun", d.HeavyMachineGun),
            d.Digging with { Enabled = Get(rules, path, "digging", Flag, d.Digging.Enabled) });
    }

    /// <summary>
    /// Record properties that are not keys of <c>rules</c>: a weapon's class (a rifle cannot be relabelled a machine gun),
    /// rappelling, which stays per unit (<c>canRappel</c>), and the squad's cover fire, which is off (null) unless a demo
    /// turns it on (backlog 0016).
    /// </summary>
    private static readonly string[] NotRuleKeys =
    [
        $"{nameof(WeaponProfile)}.{nameof(WeaponProfile.Class)}",
        $"{nameof(MovementProfile)}.{nameof(MovementProfile.CanRappel)}",
        $"{nameof(SquadDoctrine)}.{nameof(SquadDoctrine.CoverFire)}",
    ];

    /// <summary>
    /// <see cref="object.MemberwiseClone"/>: for these sealed record classes, none with its own copy constructor, the same
    /// copy as <c>with</c> makes, through a documented method rather than the compiler's <c>&lt;Clone&gt;$</c>.
    /// </summary>
    private static readonly MethodInfo MemberwiseCopy =
        typeof(object).GetMethod("MemberwiseClone", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static T Override<T>(JsonElement e, string path, T fallback)
        where T : class => (T)Override(e, path, (object)fallback);

    /// <summary>
    /// A copy of the record <paramref name="fallback"/> (a memberwise copy, as <c>with</c> makes) with the values the object at
    /// <paramref name="path"/> names. The keys are the record's public init properties in camel case, so computed
    /// properties and private setters (<c>ObservationRules.IsOff</c>) are not keys. A number is finite and 0 or more, an
    /// <c>int</c> a whole number; a nested record is read the same way, starting from its current value.
    /// </summary>
    private static object Override(JsonElement e, string path, object fallback)
    {
        var type = fallback.GetType();
        var keys = new SortedDictionary<string, PropertyInfo>(StringComparer.Ordinal);
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.SetMethod is { IsPublic: true } && !NotRuleKeys.Contains($"{type.Name}.{property.Name}"))
            {
                keys.Add(Camel(property.Name), property);
            }
        }

        Section(e, path, [.. keys.Keys]);
        var result = MemberwiseCopy.Invoke(fallback, null)!;
        foreach (var json in e.EnumerateObject())
        {
            var property = keys[json.Name];
            property.SetValue(
                result,
                RuleValue(json.Value, $"{path}.{json.Name}", $"{type.Name}.{property.Name}", property.PropertyType, property.GetValue(result)!));
        }

        return result;
    }

    /// <summary>
    /// Rule values that must be above 0, not just 0 or more: a weapon's falloff, range, rates and burst (as
    /// <see cref="Simulation.AddUnit(string, Vec2, MovementProfile, Combatant)"/> requires), the steps that divide a line of
    /// sight or size a search grid, and the divisors that would turn a sight line or suppression into NaN. With 0 a run
    /// would hang, crash, or leave nobody visible in the open.
    /// </summary>
    private static readonly string[] AboveZero =
    [
        $"{nameof(WeaponProfile)}.{nameof(WeaponProfile.HitFalloffMeters)}",
        $"{nameof(WeaponProfile)}.{nameof(WeaponProfile.MaxRangeMeters)}",
        $"{nameof(WeaponProfile)}.{nameof(WeaponProfile.SecondsPerShot)}",
        $"{nameof(WeaponProfile)}.{nameof(WeaponProfile.SnapSecondsPerShot)}",
        $"{nameof(WeaponProfile)}.{nameof(WeaponProfile.RoundsPerBurst)}",
        $"{nameof(CombatRules)}.{nameof(CombatRules.SightSampleMeters)}",
        $"{nameof(CombatRules)}.{nameof(CombatRules.ForestAttenuationMeters)}",
        $"{nameof(SuppressionRules)}.{nameof(SuppressionRules.CrackRadiusMeters)}",
        $"{nameof(ContactDrillRules)}.{nameof(ContactDrillRules.SearchGridMeters)}",
        $"{nameof(AdvanceRules)}.{nameof(AdvanceRules.SearchGridMeters)}",
    ];

    /// <summary>Rule values that are probabilities, from 0 to 1 (as the simulation requires of a weapon's).</summary>
    private static readonly string[] AtMostOne = [$"{nameof(WeaponProfile)}.{nameof(WeaponProfile.HitProbabilityAtZero)}"];

    /// <summary>
    /// The value at <paramref name="path"/> for the record property <paramref name="name"/> (<c>Record.Property</c>) of
    /// <paramref name="type"/>, in its range: a number 0 or more, above 0 (<see cref="AboveZero"/>) or from 0 to 1
    /// (<see cref="AtMostOne"/>); a nested record is read from <paramref name="current"/>.
    /// </summary>
    private static object RuleValue(JsonElement e, string path, string name, Type type, object current)
    {
        if (type == typeof(double))
        {
            if (AboveZero.Contains(name))
            {
                var above = Number(e, path);
                return double.IsFinite(above) && above > 0 ? above : throw Error(path, $"{above} must be above 0.");
            }

            if (AtMostOne.Contains(name))
            {
                var share = Number(e, path);
                return share is >= 0 and <= 1 ? share : throw Error(path, $"{share} must be from 0 to 1.");
            }

            return NonNegative(e, path);
        }

        if (type == typeof(int))
        {
            var lowest = AboveZero.Contains(name) ? 1 : 0;
            return e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var whole) && whole >= lowest
                ? whole
                : throw Error(path, lowest == 1 ? "must be a whole number above 0." : "must be a whole number from 0 up.");
        }

        if (type == typeof(bool))
        {
            return Flag(e, path);
        }

        if (type.IsEnum)
        {
            return Name(type, e, path);
        }

        if (type == typeof(ObservationRules) && e.ValueKind == JsonValueKind.String)
        {
            return Text(e, path) == "off" ? ObservationRules.Off : throw Error(path, "must be \"off\" or an object.");
        }

        return Override(e, path, current);
    }

    /// <summary>
    /// Creates the simulation with every squad and unit placed and their corridor orders issued, the leader (if the
    /// scenario has one) answering <paramref name="answer"/> after the scenario's delay; without a leader
    /// <paramref name="answer"/> is ignored. No ticks have run yet. The log's <see cref="Events.RunStarted"/> names this
    /// scenario (<see cref="Id"/>), the answer as the variant (empty without a leader), <paramref name="engineVersion"/>
    /// and <paramref name="commit"/>.
    /// </summary>
    /// <param name="answer">The scripted leader's answer: the run's variant.</param>
    /// <param name="commit">The git commit of the code, if the caller knows it (backlog 0022).</param>
    /// <param name="engineVersion">The build's version number, if the caller knows it (backlog 0022).</param>
    public Simulation CreateSimulation(
        LeaderAnswer answer, string commit = RunInfo.UnknownCommit, string engineVersion = RunInfo.UnknownEngineVersion)
    {
        var config = Config with
        {
            Run = new RunInfo(Id, Config.Leader is null ? string.Empty : answer.ToString(), commit, engineVersion),
            Leader = Config.Leader is { } leader ? leader with { Answer = answer } : null,
        };
        var simulation = new Simulation(World.World, config);
        foreach (var squad in Squads)
        {
            foreach (var (id, at) in StartingPositions(squad.Definition, squad.Start, squad.Corridor, Config.SquadDoctrine))
            {
                simulation.AddUnit(id, at, squad.Profile, squad.Combatants[id]);
            }

            simulation.AddSquad(squad.Definition);
        }

        foreach (var unit in Units)
        {
            if (unit.Combatant is { } combatant)
            {
                simulation.AddUnit(unit.Id, unit.Position, unit.Profile, combatant);
            }
            else
            {
                simulation.AddUnit(unit.Id, unit.Position, unit.Profile);
            }

            if (unit.Posture != Posture.Standing)
            {
                simulation.Issue(unit.Id, new SetPosture(unit.Posture));
            }

            if (unit.WatchToward is { } point && point.DistanceTo(unit.Position) > Tolerance.Epsilon)
            {
                simulation.Issue(unit.Id, new Watch(point - unit.Position));
            }
        }

        foreach (var squad in Squads)
        {
            simulation.Issue(squad.LeaderId, new MoveThroughCorridor(squad.Corridor));
        }

        foreach (var unit in Units)
        {
            if (unit.Corridor is { } corridor)
            {
                simulation.Issue(unit.Id, new MoveThroughCorridor(corridor));
            }
        }

        return simulation;
    }

    private static Doctrine ReadDoctrine(JsonElement root)
    {
        if (!root.TryGetProperty("doctrine", out var d))
        {
            return Doctrine.Default;
        }

        const string path = "$.doctrine";
        Section(d, path, "returnFireOverridesFireAt", "permissionAnswers");
        return Doctrine.Default with
        {
            ReturnFireOverridesFireAt = Get(d, path, "returnFireOverridesFireAt", Flag, Doctrine.Default.ReturnFireOverridesFireAt),
            PermissionAnswers = Get(
                d, path, "permissionAnswers",
                (e, p) => Text(e, p) switch
                {
                    "whenFree" => PermissionAnswerTiming.WhenFree,
                    "immediately" => PermissionAnswerTiming.Immediately,
                    var other => throw Error(p, $"unknown permissionAnswers '{other}'; use whenFree or immediately."),
                },
                Doctrine.Default.PermissionAnswers),
        };
    }

    private static LeaderAnswer ParseAnswer(JsonElement e, string path) => Text(e, path) switch
    {
        "grant" => LeaderAnswer.Grant,
        "deny" => LeaderAnswer.Deny,
        "noAnswer" => LeaderAnswer.NoAnswer,
        var text => throw Error(path, $"unknown leader answer '{text}'; use grant, deny or noAnswer."),
    };

    /// <summary>
    /// Checks that <paramref name="e"/> at <paramref name="path"/> is an object whose keys are all in
    /// <paramref name="known"/>, so a mistyped key fails instead of being ignored. Call it before reading the object.
    /// </summary>
    private static JsonElement Section(JsonElement e, string path, params string[] known)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            throw Error(path, "must be an object.");
        }

        foreach (var property in e.EnumerateObject())
        {
            if (Array.IndexOf(known, property.Name) < 0)
            {
                throw Error($"{path}.{property.Name}", $"unknown key; expected one of {string.Join(", ", known)}.");
            }
        }

        return e;
    }

    /// <summary>Reads the required key <paramref name="key"/> of the object at <paramref name="path"/>.</summary>
    private static T Get<T>(JsonElement obj, string path, string key, Func<JsonElement, string, T> read) =>
        obj.TryGetProperty(key, out var value) ? read(value, $"{path}.{key}") : throw Error($"{path}.{key}", "is missing.");

    /// <summary>Reads the optional key <paramref name="key"/>, or returns <paramref name="fallback"/> if it is absent.</summary>
    private static T Get<T>(JsonElement obj, string path, string key, Func<JsonElement, string, T> read, T fallback) =>
        obj.TryGetProperty(key, out var value) ? read(value, $"{path}.{key}") : fallback;

    private static double Number(JsonElement e, string path) =>
        e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out var value) ? value : throw Error(path, "must be a number.");

    /// <summary>A finite number of 0 or more.</summary>
    private static double NonNegative(JsonElement e, string path)
    {
        var value = Number(e, path);
        return double.IsFinite(value) && value >= 0 ? value : throw Error(path, $"{value} must be 0 or more.");
    }

    private static string Text(JsonElement e, string path) =>
        e.ValueKind == JsonValueKind.String ? e.GetString()! : throw Error(path, "must be a string.");

    private static bool Flag(JsonElement e, string path) =>
        e.ValueKind is JsonValueKind.True or JsonValueKind.False ? e.GetBoolean() : throw Error(path, "must be true or false.");

    /// <summary>The items of the array at <paramref name="path"/>, each with its own path (<c>path[i]</c>).</summary>
    private static List<(JsonElement Item, string Path)> Items(JsonElement e, string path) =>
        e.ValueKind == JsonValueKind.Array
            ? e.EnumerateArray().Select((item, i) => (item, $"{path}[{i}]")).ToList()
            : throw Error(path, "must be an array.");

    /// <summary>An ETRS-TM35FIN point: exactly two numbers.</summary>
    private static (double Easting, double Northing) Point(JsonElement e, string path) =>
        e.ValueKind == JsonValueKind.Array && e.GetArrayLength() == 2 &&
        e[0].ValueKind == JsonValueKind.Number && e[1].ValueKind == JsonValueKind.Number
            ? (e[0].GetDouble(), e[1].GetDouble())
            : throw Error(path, "must be [easting, northing].");

    private static InvalidDataException Error(string path, string problem) => new($"{path}: {problem}");

    /// <summary>The calibration values a scenario's <c>rules</c> section can change.</summary>
    private sealed record Calibration(
        CombatRules Combat, SquadDoctrine Squad, MovementProfile Infantry, WeaponProfile Rifle, WeaponProfile MachineGun,
        WeaponProfile HeavyMachineGun, DiggingRules Digging)
    {
        public static Calibration Default { get; } = new(
            CombatRules.Default, SquadDoctrine.Default, MovementProfile.Infantry, WeaponProfile.Rifle, WeaponProfile.MachineGun,
            WeaponProfile.HeavyMachineGun, DiggingRules.Default);

        /// <summary>A weapon by its name in scenario.json.</summary>
        public WeaponProfile Weapon(JsonElement e, string path) => Text(e, path) switch
        {
            "rifle" => Rifle,
            "machineGun" => MachineGun,
            "heavyMachineGun" => HeavyMachineGun,
            var name => throw Error(path, $"unknown weapon '{name}'; use rifle, machineGun or heavyMachineGun."),
        };
    }
}

/// <summary>A unit in a scenario: a single agent, a fighter or not, optionally with a corridor order.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Position">Where it starts, local meters.</param>
/// <param name="Profile">How it moves.</param>
/// <param name="Combatant">
/// Its side, rules of engagement, weapon, unit and experience; null only for a v1 <c>agent</c>, which is not a fighter
/// (every v2 unit is one).
/// </param>
/// <param name="Posture">The posture it takes at the start.</param>
/// <param name="WatchToward">The point it watches, local meters; null to keep the default watch.</param>
/// <param name="Corridor">The corridor of its order; null if it gets no movement order.</param>
public sealed record ScenarioUnit(
    string Id, Vec2 Position, MovementProfile Profile, Combatant? Combatant, Posture Posture, Vec2? WatchToward, Corridor? Corridor);

/// <summary>
/// A squad in a scenario (backlog 0004 S2d). Its members start in their slots of the starting formation around
/// <paramref name="Start"/>, laid out along the corridor's first segment, and its leader gets the corridor order.
/// </summary>
/// <param name="Definition">Its teams and members.</param>
/// <param name="Start">Where its leader starts, local meters.</param>
/// <param name="Combatants">Each member's fighter, by member id.</param>
/// <param name="Corridor">The corridor of its order.</param>
/// <param name="Profile">How its members move.</param>
public sealed record ScenarioSquad(
    SquadDefinition Definition, Vec2 Start, IReadOnlyDictionary<string, Combatant> Combatants, Corridor Corridor, MovementProfile Profile)
{
    /// <summary>The id of its squad leader, who gets the corridor order.</summary>
    public string LeaderId => Definition.Members.First(m => m.Role == SquadRole.SquadLeader).UnitId;
}

/// <summary>An enemy fighter in a scenario (<c>enemies</c> in scenario.json, backlog 0004 S2d). It gets no movement order.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Position">Where it is, local meters.</param>
/// <param name="Combatant">Its side, rules of engagement, weapon and experience.</param>
/// <param name="Posture">The posture it takes at the start.</param>
/// <param name="WatchToward">The point it watches, local meters; null to keep the default watch.</param>
public sealed record ScenarioEnemy(string Id, Vec2 Position, Combatant Combatant, Posture Posture, Vec2? WatchToward);
