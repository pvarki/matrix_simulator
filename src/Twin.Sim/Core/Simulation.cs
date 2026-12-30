using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Sim.Squads;
using Twin.Sim.Systems;
using Twin.Sim.Terrain;
using Twin.Sim.Units;

namespace Twin.Sim;

/// <summary>
/// The digital twin's simulation: world state plus the fixed-order systems that advance it.
/// Time only moves when <see cref="Step"/> is called, so callers (tests, the Godot client,
/// the headless runner) control time explicitly.
/// </summary>
public sealed class Simulation
{
    private readonly SortedDictionary<string, Unit> _units = new(StringComparer.Ordinal);
    private readonly OrderSystem _orders = new();

    /// <summary>True if the unit has a defensive position order queued that has not taken effect yet (backlog 0008).</summary>
    internal bool IsAboutToDefend(string unitId) => _orders.IsAboutToDefend(unitId);
    private readonly IReadOnlyList<ISimSystem> _systems;
    private readonly List<SimEvent> _events = [];
    private readonly SortedDictionary<string, AgentSnapshot> _logged = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, WatchSnapshot> _loggedWatch = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, Squad> _squads = new(StringComparer.Ordinal);
    private readonly List<Pit> _pits = [];

    // The pits by the cell (PitCell) their centre lies in, as indices into _pits in the order they were made, so that
    // finding the pit at a point looks only at the pits near it (backlog 0014, review of PR #73).
    private readonly SortedDictionary<(int I, int J), List<int>> _pitCells = [];

    // The largest cell number of the pit index, either way (PitCell).
    private const double PitCellLimit = 1 << 30;
    private readonly SortedDictionary<string, Squad> _squadOfUnit = new(StringComparer.Ordinal);

    /// <summary>The random streams drawn from so far, by entity id (ordinal) and purpose (ADR 0018).</summary>
    private readonly SortedDictionary<(string Entity, RandomPurpose Purpose), DeterministicRandom> _streams =
        new(Comparer<(string Entity, RandomPurpose Purpose)>.Create((a, b) =>
        {
            var byEntity = string.CompareOrdinal(a.Entity, b.Entity);
            return byEntity != 0 ? byEntity : a.Purpose.CompareTo(b.Purpose);
        }));

    private int _lastCommandId;

    /// <summary>Creates a simulation over the given terrain.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The configuration has a tick rate that is not positive, a scripted leader or permission rules with a negative or
    /// non-finite value, an undefined leader answer, or a radio time on the air that is not finite and positive.
    /// </exception>
    /// <exception cref="ArgumentNullException">The configuration's run information or one of its fields is null.</exception>
    /// <exception cref="NotSupportedException">The terrain is of a kind <see cref="TerrainChecksum"/> does not know.</exception>
    public Simulation(ITerrain terrain, SimulationConfig? config = null)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        Terrain = terrain;
        Config = config ?? new SimulationConfig();
        SetupValidator.Validate(Config);

        // The first line of every log says which run and which code produced it (backlog 0022). Not in the state hash.
        var run = Config.Run;
        _events.Add(new RunStarted(0, Config.Seed, Config.TickRateHz, TerrainChecksum.Of(terrain), run.Scenario, run.Variant, run.EngineVersion, run.Commit));

        // System order is part of the simulation's behaviour (ADR 0013, pinned by SystemOrderTests). Change it
        // deliberately. Orders apply first: _orders is the instance Issue queues to.
        _systems =
        [
            _orders, new CombatStatusSystem(), new SquadFollowSystem(), new SquadCohesionSystem(), new MovementSystem(),
            new CorridorMovementSystem(), new ContactDrillSystem(), new SpottingSystem(), new SpotReportSystem(),
            new FireSystem(), new SquadSystem(), new SquadAdvanceSystem(), new FiringPositionSystem(), new ObservationSystem(),
            new DiggingSystem(), new RadioNetSystem(),
        ];
    }

    /// <summary>The ground surface.</summary>
    public ITerrain Terrain { get; }

    /// <summary>Run parameters.</summary>
    public SimulationConfig Config { get; }

    /// <summary>The leader above the units in play, who replies to their requests (ADR 0020); null if there is none.</summary>
    internal Command.ILeader? PlatoonLeader => Config.Leader;

    /// <summary>Sight lines reused while neither end moves; a memo, not state (not in the state hash).</summary>
    internal SightCache SightLines { get; } = new();

    /// <summary>Whether squares of ground are in sight of known enemies (backlog 0006 A2g); a memo, not state.</summary>
    internal GroundSightCache GroundSight { get; } = new();

    /// <summary>
    /// The random stream of a unit for one purpose: the only source of randomness systems may use, besides the world
    /// stream (ADR 0018). A group's decision draws from its leader's stream, with a purpose of its own. Created on first use from <see cref="SimulationConfig.Seed"/> and the
    /// key (<see cref="RandomStreams.Seed"/>), then held, so each draw continues the stream.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="purpose"/> is <see cref="RandomPurpose.World"/>.</exception>
    public DeterministicRandom RandomFor(string entityId, RandomPurpose purpose)
    {
        ArgumentNullException.ThrowIfNull(entityId);
        if (purpose == RandomPurpose.World)
        {
            throw new ArgumentException("The World purpose belongs to the world stream: use RandomFor(RandomPurpose.World).", nameof(purpose));
        }

        return Stream(entityId, purpose);
    }

    /// <summary>The world stream, for draws that belong to no entity (ADR 0018).</summary>
    /// <exception cref="ArgumentException"><paramref name="purpose"/> is not <see cref="RandomPurpose.World"/>.</exception>
    public DeterministicRandom RandomFor(RandomPurpose purpose)
    {
        if (purpose != RandomPurpose.World)
        {
            throw new ArgumentException("Only the world stream has no entity: use RandomFor(entityId, purpose).", nameof(purpose));
        }

        return Stream(RandomStreams.WorldEntity, purpose);
    }

    private DeterministicRandom Stream(string entityId, RandomPurpose purpose)
    {
        if (!_streams.TryGetValue((entityId, purpose), out var stream))
        {
            stream = RandomStreams.Create(Config.Seed, entityId, purpose); // determinism-ok: the stream table itself
            _streams.Add((entityId, purpose), stream);
        }

        return stream;
    }

    /// <summary>The radio nets (backlog 0027): radios, waiting messages, what is on the air and what was received.</summary>
    internal RadioNets Radio { get; } = new();

    /// <summary>The platoon leaders' orders on their way to their squads (backlog 0025).</summary>
    internal PlatoonOrderTraffic PlatoonOrders { get; } = new();

    /// <summary>What the squad leaders report about those orders (backlog 0024).</summary>
    internal SquadOrderReports OrderReports { get; } = new();

    /// <summary>Number of ticks completed.</summary>
    public long Tick { get; private set; }

    /// <summary>Simulated time in seconds.</summary>
    public double TimeSeconds => Tick * Config.TickSeconds;

    /// <summary>All units, ordered by id (stable iteration order is required for determinism).</summary>
    public IReadOnlyCollection<Unit> Units => _units.Values;

    /// <summary>Everything that has happened so far, in order (spec v0.1 event log; see <see cref="EventLog"/>).</summary>
    public IReadOnlyList<SimEvent> EventLog => _events;

    /// <summary>The systems in the order they run each tick (ADR 0013).</summary>
    internal IReadOnlyList<ISimSystem> Systems => _systems;

    /// <summary>All squads, ordered by id (backlog 0004).</summary>
    public IReadOnlyCollection<Squad> Squads => _squads.Values;

    /// <summary>Places a ground unit on the map. Its height is taken from the terrain.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="maxSpeedMps"/> is not finite and positive, or <paramref name="position"/> is off the map.
    /// </exception>
    public Unit AddUnit(string id, Vec2 position, double maxSpeedMps)
    {
        SetupValidator.ValidateSpeed(maxSpeedMps);
        CheckPlacement(id, position);
        return Place(new Unit(id, position.WithZ(Terrain.HeightAt(position)), maxSpeedMps));
    }

    /// <summary>
    /// Places an agent that moves by a movement profile: terrain-dependent speeds, slope limit and eye height.
    /// Only such agents can take <see cref="MoveThroughCorridor"/> orders.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A speed, the slope limit or the eye height in <paramref name="profile"/> is negative or not finite, or
    /// <paramref name="position"/> is off the map.
    /// </exception>
    public Unit AddUnit(string id, Vec2 position, MovementProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        SetupValidator.Validate(profile);
        CheckPlacement(id, position);
        return Place(new Unit(id, position.WithZ(Terrain.HeightAt(position)), profile));
    }

    /// <summary>
    /// Places a fighter (backlog 0002): an agent with a movement profile, a side, rules of engagement and a weapon,
    /// standing and unhurt. Line of sight and hits follow <see cref="SimulationConfig.Combat"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="profile"/> is invalid (as for the overload without a fighter), <paramref name="combatant"/> has an
    /// undefined side, rules, experience or weapon class, its weapon has a value outside its range (a hit probability
    /// outside 0–1, a falloff, range or time per shot that is not positive, negative rounds, fewer than one round per
    /// burst), or <paramref name="position"/> is off the map.
    /// </exception>
    public Unit AddUnit(string id, Vec2 position, MovementProfile profile, Combatant combatant)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(combatant);
        SetupValidator.Validate(profile);
        SetupValidator.Validate(combatant);
        CheckPlacement(id, position);
        return Place(new Unit(id, position.WithZ(Terrain.HeightAt(position)), profile, combatant, Config.Combat));
    }

    /// <summary>
    /// Forms a squad from fighters already on the map (backlog 0004). Moves no one. Logs <see cref="SquadFormed"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The squad is invalid (see <see cref="SquadDefinition"/>); nothing is changed.</exception>
    public Squad AddSquad(SquadDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var (leaderId, teamLeaderIds) = SquadValidator.Validate(this, definition);
        var squad = new Squad(definition, leaderId, teamLeaderIds);
        _squads.Add(squad.Id, squad);
        foreach (var member in squad.Members)
        {
            _squadOfUnit.Add(member.UnitId, squad);
        }

        Log(new SquadFormed(TimeSeconds, leaderId, squad.Id, squad.Teams, teamLeaderIds, squad.Formation));
        return squad;
    }

    /// <summary>Gets a squad by id.</summary>
    public Squad GetSquad(string id) =>
        _squads.TryGetValue(id, out var squad) ? squad : throw new KeyNotFoundException($"No squad with id '{id}'.");

    /// <summary>True if a squad with this id exists.</summary>
    internal bool HasSquad(string id) => _squads.ContainsKey(id);

    /// <summary>The squad <paramref name="unitId"/> belongs to, or null if it is in none.</summary>
    public Squad? SquadOf(string unitId) => _squadOfUnit.GetValueOrDefault(unitId);

    /// <summary>
    /// Where <paramref name="unitId"/>'s slot in its squad's formation is now (backlog 0004, S2a): for a squad leader its
    /// own position. Null for an agent outside a squad, a member detached by a direct order, and every member before its
    /// leader's first movement order.
    /// </summary>
    public Vec2? SlotOf(string unitId) =>
        SquadOf(unitId) is { } squad && SquadSlots.Compute(this, squad) is { } slots && slots.TryGetValue(unitId, out var slot)
            ? slot
            : null;

    /// <summary>
    /// The formation's direction at <paramref name="unitId"/>'s slot (backlog 0004, S2e): the direction of its leader's
    /// path there, smoothed over one and a half intervals either way, as a unit vector. A member ahead of its slot in this direction waits for
    /// it. Null whenever <see cref="SlotOf"/> is null.
    /// </summary>
    public Vec2? SlotForwardOf(string unitId) =>
        SquadOf(unitId) is { } squad && SquadSlots.Layout(this, squad) is { } layout &&
        layout.Forward.TryGetValue(unitId, out var forward)
            ? forward
            : null;

    /// <summary>
    /// True if <paramref name="observerId"/> sees <paramref name="targetId"/> now: the line from its eyes to the target's
    /// aim point is clear and the forest transmission is high enough, lower while the target's muzzle flash lasts.
    /// </summary>
    public bool CanSee(string observerId, string targetId) => CombatQueries.Sees(this, GetUnit(observerId), GetUnit(targetId));

    /// <summary>
    /// True if <paramref name="agentId"/> knows of <paramref name="enemyId"/> (backlog 0004 S5a1): it has spotted it, heard
    /// it reported, or learned of it from its leader. While spotting is off (<see cref="ObservationRules.Off"/>), if it sees it.
    /// </summary>
    public bool KnowsOf(string agentId, string enemyId) => CombatQueries.Knows(this, GetUnit(agentId), GetUnit(enemyId));

    /// <summary>
    /// The nearest cover for an agent against the given attackers (backlog 0003): a point within the drill's search
    /// distance, reachable without crossing a hard boundary of its corridor order, where no attacker can see it lying
    /// prone. Each attacker is taken to stand where it is, as the drill takes a believed enemy (backlog 0015 B3). Null if
    /// there is none.
    /// </summary>
    public Vec2? FindCover(string agentId, params string[] attackerIds) =>
        Destination(Decisions.CoverSearch.Cover(new Perception.UnitView(this, GetUnit(agentId)), StandingContactsOf(attackerIds)));

    /// <summary>
    /// The nearest firing position for an agent against the given attackers (backlog 0003), forward first: cover from
    /// which it sees an attacker when crouching, in range, with a clear fire sector. Each attacker is taken to stand where
    /// it is, as in <see cref="FindCover"/>. Null if there is none.
    /// </summary>
    public Vec2? FindFiringPosition(string agentId, params string[] attackerIds) =>
        Destination(Decisions.CoverSearch.FiringPosition(new Perception.UnitView(this, GetUnit(agentId)), StandingContactsOf(attackerIds)));

    /// <summary>
    /// The given fighters as contacts where they are, standing, in the order of their ids: the drill's searches with exact
    /// belief.
    /// </summary>
    private List<Contact> StandingContactsOf(string[] attackerIds) =>
        [.. Fighters(attackerIds).OrderBy(a => a.Id, StringComparer.Ordinal)
            .Select(a => new Contact(a.Id, a.Position.Xy, TimeSeconds, ContactSource.Observed, 0) { Posture = Posture.Standing })];

    /// <summary>
    /// The best firing position for an agent against an enemy within <paramref name="radiusMeters"/> (backlog 0005): the
    /// highest-scoring point from which it sees the enemy when crouching, in range, with a clear fire sector, reachable
    /// without an unpermitted crossing. Null if there is none.
    /// </summary>
    public Vec2? FindBestFiringPosition(string agentId, string enemyId, double radiusMeters)
    {
        var enemy = GetUnit(enemyId);
        return Destination(FiringPositionSearch.Best(this, GetUnit(agentId), [new FiringPositionSearch.Target(enemy, enemy.Position.Xy)], radiusMeters));
    }

    /// <summary>Every pit on the map, dug or placed by the scenario (backlog 0014), in the order they were made.</summary>
    public IReadOnlyList<Pit> Pits => _pits;

    /// <summary>
    /// Places a pit at <paramref name="centre"/>, already dug for <paramref name="dugSeconds"/> (backlog 0014): one a
    /// scenario starts with. It is not logged, even when it is dug in.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="centre"/> is off the map, or <paramref name="dugSeconds"/> is negative or not finite.
    /// </exception>
    public Pit AddPit(Vec2 centre, double dugSeconds)
    {
        if (!Terrain.Contains(centre))
        {
            throw new ArgumentOutOfRangeException(nameof(centre), centre, "A pit must be on the map.");
        }

        if (!double.IsFinite(dugSeconds) || dugSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dugSeconds), dugSeconds, "The time dug must be finite and not negative.");
        }

        return NewPit(centre, dugSeconds);
    }

    /// <summary>The pit <paramref name="unitId"/> stands in (backlog 0014), or null.</summary>
    /// <exception cref="KeyNotFoundException">There is no unit <paramref name="unitId"/>.</exception>
    public Pit? PitOf(string unitId) => PitAt(GetUnit(unitId).Position.Xy);

    /// <summary>
    /// The chance that an aimed shot <paramref name="shooterId"/> fires at <paramref name="targetId"/> now would hit
    /// (backlog 0002, with the pit of backlog 0014 the target stands still in); 0 for a unit without a weapon.
    /// </summary>
    /// <exception cref="KeyNotFoundException">There is no unit with one of the ids.</exception>
    public double HitChance(string shooterId, string targetId)
    {
        var shooter = GetUnit(shooterId);
        var target = GetUnit(targetId);
        return shooter.Combatant is { } combatant
            ? CombatQueries.HitProbability(this, shooter, combatant, target, CombatQueries.Sight(this, shooter, target), FireMode.Aimed)
            : 0;
    }

    /// <summary>The pit a soldier at <paramref name="point"/> is in: the nearest within the pit radius, the first made of equals.</summary>
    internal Pit? PitAt(Vec2 point)
    {
        var radius = Config.Digging.PitRadiusMeters;
        var (from, to) = PitCellsAround(point);
        Pit? nearest = null;
        var best = radius;
        var first = int.MaxValue;
        for (var i = from.I; i <= to.I; i++)
        {
            for (var j = from.J; j <= to.J; j++)
            {
                if (!_pitCells.TryGetValue((i, j), out var cell))
                {
                    continue;
                }

                foreach (var index in cell)
                {
                    var distance = _pits[index].Centre.DistanceTo(point);
                    if (distance < best || (distance == best && index < first))
                    {
                        nearest = _pits[index];
                        best = distance;
                        first = index;
                    }
                }
            }
        }

        return nearest;
    }

    /// <summary>
    /// Every pit a soldier at <paramref name="point"/> could be in: those whose centre lies within the pit radius of it, in
    /// the order they were made. <see cref="PitAt"/> is the nearest of them.
    /// </summary>
    internal List<Pit> PitsAt(Vec2 point)
    {
        var radius = Config.Digging.PitRadiusMeters;
        var (from, to) = PitCellsAround(point);
        var indices = new List<int>();
        for (var i = from.I; i <= to.I; i++)
        {
            for (var j = from.J; j <= to.J; j++)
            {
                if (_pitCells.TryGetValue((i, j), out var cell))
                {
                    indices.AddRange(cell.Where(index => _pits[index].Centre.DistanceTo(point) <= radius));
                }
            }
        }

        indices.Sort();
        return [.. indices.Select(index => _pits[index])];
    }

    /// <summary>Makes a pit at <paramref name="centre"/>, dug for <paramref name="dugSeconds"/>, with the next id.</summary>
    internal Pit NewPit(Vec2 centre, double dugSeconds)
    {
        var pit = new Pit(string.Create(CultureInfo.InvariantCulture, $"pit-{_pits.Count + 1}"), centre, dugSeconds, Config.Digging);
        var key = PitCell(centre);
        if (!_pitCells.TryGetValue(key, out var cell))
        {
            cell = [];
            _pitCells[key] = cell;
        }

        cell.Add(_pits.Count);
        _pits.Add(pit);
        return pit;
    }

    /// <summary>
    /// The first and the last cell of the pit index that a pit within the pit radius of <paramref name="point"/> can lie
    /// in: at most two cells each way, as a cell is twice the radius across.
    /// </summary>
    private ((int I, int J) From, (int I, int J) To) PitCellsAround(Vec2 point)
    {
        var radius = new Vec2(Config.Digging.PitRadiusMeters, Config.Digging.PitRadiusMeters);
        return (PitCell(point - radius), PitCell(point + radius));
    }

    /// <summary>
    /// The cell of the pit index that <paramref name="point"/> lies in. A cell is twice the pit radius across, at least
    /// 1 m. Its numbers stop at ±<see cref="PitCellLimit"/>, far beyond any map, so that the loops over the cells around a
    /// point off the map (even an infinite one, or one that is not a number) end at once.
    /// </summary>
    private (int I, int J) PitCell(Vec2 point)
    {
        var size = Math.Max(2 * Config.Digging.PitRadiusMeters, 1);
        return (Cell(point.X / size), Cell(point.Y / size));

        static int Cell(double x) => (int)Math.Clamp(Math.Floor(x), -PitCellLimit, PitCellLimit);
    }

    /// <summary>
    /// Every agent's position, activity, health, posture, suppression and drill stage now, ordered by id: what a live
    /// viewer shows.
    /// </summary>
    public WorldSnapshot Snapshot() =>
        new(TimeSeconds, _units.Values
            .Select(u => new AgentSnapshot(u.Id, u.Position, u.Activity, u.Health, u.Posture, u.IsSuppressed,
                u.IsHeavilySuppressed, u.DrillStage, u.IsAwaitingOrders, u.Combatant?.Side))
            .ToList())
        {
            Squads = _squads.Values
                .Select(s => new SquadSnapshot(s.Id, s.LeaderId, [.. s.TeamLeaderIds], s.Formation, s.IsHalted)).ToList(),
            KnownEnemies = _units.Values
                .SelectMany(u => u.Belief.Contacts.Select(c => new KnownEnemySnapshot(u.Id, c.EnemyId, c.Position)
                {
                    Source = c.Source,
                    TimeSeconds = c.TimeSeconds, // an observed contact is refreshed every tick (ADR 0019)
                    Radius = c.Radius,
                    // Its posture too: the enemy's now, which differs from the belief only for a tick after a change late in
                    // it (a hit forcing the enemy prone), as the replay has it from PostureChanged.
                    Posture = c.Source == ContactSource.Observed ? GetUnit(c.EnemyId).Posture : c.Posture,
                })).ToList(),
            Watches = _units.Values.Select(Watch).ToList(),
        };

    /// <summary>Gets a unit by id.</summary>
    public Unit GetUnit(string id) =>
        _units.TryGetValue(id, out var unit) ? unit : throw new KeyNotFoundException($"No unit with id '{id}'.");

    /// <summary>Gets a unit by id, or false if there is none.</summary>
    internal bool TryGetUnit(string id, [NotNullWhen(true)] out Unit? unit) => _units.TryGetValue(id, out unit);

    /// <summary>
    /// Issues an order. It is validated immediately and takes effect at the start of the next tick.
    /// A new order replaces the unit's current order, except <see cref="SetPosture"/>, <see cref="SetSquadPosture"/>,
    /// <see cref="DirectSquadFire"/>, <see cref="SquadCeaseFire"/> and
    /// <see cref="CeaseFire"/>, which keep it (<see cref="CeaseFire"/> ends only a <see cref="FireAt"/>). <see cref="Stop"/>
    /// ends the current order and leaves the unit idle where it is, with no current order. Squad orders go only to a
    /// squad's leader. Units out of action take no orders.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unitId"/> or <paramref name="order"/> is null.</exception>
    /// <exception cref="OrderRejectedException">
    /// The unit does not exist or the order is invalid; <see cref="OrderRejectedException.Reason"/> says why.
    /// </exception>
    public void Issue(string unitId, Order order)
    {
        ArgumentNullException.ThrowIfNull(unitId);
        ArgumentNullException.ThrowIfNull(order);
        if (OrderValidator.Check(this, unitId, order) is { } rejection)
        {
            throw new OrderRejectedException(rejection);
        }

        Accept(unitId, order);
    }

    /// <summary>
    /// Issues an order like <see cref="Issue"/>, but returns a rejection instead of throwing (ADR 0020). On null the order
    /// was accepted and queued exactly as by <see cref="Issue"/>. On a rejection nothing is queued, no state changes, and
    /// <see cref="OrderRejected"/> is logged.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unitId"/> or <paramref name="order"/> is null.</exception>
    public OrderRejection? TryIssue(string unitId, Order order)
    {
        ArgumentNullException.ThrowIfNull(unitId);
        ArgumentNullException.ThrowIfNull(order);
        if (OrderValidator.Check(this, unitId, order) is { } rejection)
        {
            Log(OrderValidator.Rejected(TimeSeconds, unitId, order, rejection));
            return rejection;
        }

        Accept(unitId, order);
        return null;
    }

    // An order from a person, a scenario file or a test: it can cancel the platoon leader's orders that wait at the squad.
    private void Accept(string unitId, Order order)
    {
        PlatoonOrders.CancelWaiting(this, unitId, order);
        _orders.Enqueue(unitId, order);
    }

    /// <summary>
    /// Queues a platoon leader's order <see cref="OrderValidator"/> has accepted, with how the squad received it; it takes
    /// effect on the next tick.
    /// </summary>
    internal void Queue(string unitId, Order order, ReceivedOrder received) => _orders.Enqueue(unitId, order, received);

    /// <summary>
    /// Sends a platoon leader's order to a squad over <paramref name="senderId"/>'s radio (backlog 0025). It arrives when a
    /// working radio of the squad receives it, and takes effect on the tick after that, as the same order given to the
    /// squad's leader with <see cref="Issue"/> would. It is validated only then: a squad that cannot take it answers with
    /// an <see cref="OrderRefusal"/> over the net. An order no radio of the squad hears is lost, and the sender is not
    /// told. Logs <see cref="PlatoonOrderSent"/>; if the order is not sent, nothing is queued and no id is used.
    /// <para>
    /// An order that arrives while a member of the squad is in the drill under fire, before
    /// <see cref="ContactDrillStage.ReturningFire"/>, waits at the squad until none is, and is then validated again. One
    /// that arrives while nobody leads the squad waits for the successor, who validates it on taking command.
    /// A newer mission order replaces a waiting one, and a newer <see cref="ResumeMovement"/> one that is not a movement. A
    /// mission order or <see cref="ResumeMovement"/> that arrives after the squad has taken a newer one is ignored, except a
    /// movement order after <see cref="ResumeMovement"/>. If the wait reaches <see cref="SquadDoctrine.PlatoonOrderWaitSeconds"/>, or a mission order or
    /// <see cref="ResumeMovement"/> is given to the squad's leader with <see cref="Issue"/>, the waiting order lapses and the
    /// squad answers with an <see cref="OrderLapse"/>.
    /// </para>
    /// <para>
    /// For now any carrier of a radio can send: that the squad is the sender's own is checked once platoons exist.
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument, or the order's squad id or order, is null.</exception>
    public SendOrderResult TrySendOrder(string senderId, PlatoonOrder order)
    {
        ArgumentNullException.ThrowIfNull(senderId);
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(order.SquadId, nameof(order));
        ArgumentNullException.ThrowIfNull(order.Order, nameof(order));
        return PlatoonOrders.Send(this, senderId, order);
    }

    /// <summary>
    /// Gives a unit on the map a radio on the net <paramref name="netId"/> (backlog 0027): the default set,
    /// <see cref="RadioSet.UhfHandheld"/>. A unit carries at most one radio; while it is out of action, its radio
    /// neither sends nor receives.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="carrierId"/> or <paramref name="netId"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// No unit has the id <paramref name="carrierId"/>, it already carries a radio, or <paramref name="netId"/> is empty.
    /// </exception>
    public void AddRadio(string carrierId, string netId) => AddRadio(carrierId, netId, RadioSet.UhfHandheld);

    /// <summary>
    /// Gives a unit on the map a radio of <paramref name="set"/> on the net <paramref name="netId"/> (backlog 0027 task
    /// 2). A unit carries at most one radio; while it is out of action, its radio neither sends nor receives.
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// No unit has the id <paramref name="carrierId"/>, it already carries a radio, <paramref name="netId"/> is empty, or
    /// a value of <paramref name="set"/> is not finite or its frequency is not positive.
    /// </exception>
    public void AddRadio(string carrierId, string netId, RadioSet set)
    {
        ArgumentNullException.ThrowIfNull(carrierId);
        ArgumentNullException.ThrowIfNull(netId);
        ArgumentNullException.ThrowIfNull(set);
        CheckCarrier(carrierId, "a radio");
        if (Radio.NetOf(carrierId) is { } net)
        {
            throw new ArgumentException($"'{carrierId}' already carries a radio on the net '{net}'.", nameof(carrierId));
        }

        CheckNet(netId);
        double[] values = [set.FrequencyMHz, set.TransmitPowerDbm, set.AntennaGainDbi, set.AntennaHeightMeters, set.SensitivityDbm];
        if (values.Any(v => !double.IsFinite(v)) || set.FrequencyMHz <= 0 || set.AntennaHeightMeters < 0)
        {
            throw new ArgumentException($"The radio set '{set.Name}' has a value out of range.", nameof(set));
        }

        Radio.Add(carrierId, netId, set);
    }

    /// <summary>
    /// Gives a unit on the map a jammer on the net <paramref name="netId"/> (backlog 0027 task 2). It jams every
    /// message on that net while its carrier is in action. A unit carries at most one jammer.
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// No unit has the id <paramref name="carrierId"/>, it already carries a jammer, <paramref name="netId"/> is empty, or
    /// a value of <paramref name="jammer"/> is not finite.
    /// </exception>
    public void AddJammer(string carrierId, string netId, Jammer jammer)
    {
        ArgumentNullException.ThrowIfNull(carrierId);
        ArgumentNullException.ThrowIfNull(netId);
        ArgumentNullException.ThrowIfNull(jammer);
        CheckCarrier(carrierId, "a jammer");
        if (Radio.HasJammer(carrierId))
        {
            throw new ArgumentException($"'{carrierId}' already carries a jammer.", nameof(carrierId));
        }

        CheckNet(netId);
        if (!double.IsFinite(jammer.PowerDbm) || !double.IsFinite(jammer.AntennaGainDbi) ||
            !double.IsFinite(jammer.AntennaHeightMeters) || jammer.AntennaHeightMeters < 0)
        {
            throw new ArgumentException("The jammer has a value out of range.", nameof(jammer));
        }

        Radio.AddJammer(carrierId, netId, jammer);
    }

    private void CheckCarrier(string carrierId, string what)
    {
        if (!_units.ContainsKey(carrierId))
        {
            throw new ArgumentException($"No unit has the id '{carrierId}' to carry {what}.", nameof(carrierId));
        }
    }

    private static void CheckNet(string netId)
    {
        if (netId.Length == 0)
        {
            throw new ArgumentException("A radio's net needs an id.", nameof(netId));
        }
    }

    /// <summary>
    /// Sends a message over <paramref name="senderId"/>'s radio (backlog 0027). An accepted message waits for its net,
    /// one speaker at a time per net: first queued first, then by the sender's id. On a free net a message queued
    /// between ticks goes on the air in the next tick, and one a system queues inside a tick in that same tick (a squad's
    /// refusal or lapse of an order, queued by the net's own system, in the next); when
    /// two or more senders queue at the same time, the first waits (<see cref="RadioRules.CollisionWaitSeconds"/>). It
    /// reaches every other working radio on the net when its time on the air (<see cref="SimulationConfig.Radio"/>) ends, and is lost
    /// if its sender goes out of action before then. The net does not look inside <paramref name="payload"/>, and
    /// arriving does not act on it. Logs <see cref="TransmissionQueued"/>, or <see cref="TransmissionRefused"/> and
    /// queues nothing.
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined kind.</exception>
    public TransmitResult TryTransmit(string senderId, MessageKind kind, object payload)
    {
        ArgumentNullException.ThrowIfNull(senderId);
        ArgumentNullException.ThrowIfNull(payload);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown message kind.");
        }

        TransmitRefusal? refusal = null;
        if (!_units.TryGetValue(senderId, out var sender))
        {
            refusal = new(TransmitRefusalReason.UnknownSender, $"No unit has the id {senderId}.");
        }
        else if (Radio.NetOf(senderId) is null)
        {
            refusal = new(TransmitRefusalReason.NoRadio, $"{senderId} carries no radio.");
        }
        else if (sender.Health == Health.OutOfAction)
        {
            refusal = new(TransmitRefusalReason.CarrierOutOfAction, $"{senderId} is out of action; its radio is out of use.");
        }

        if (refusal is not null)
        {
            Log(new TransmissionRefused(TimeSeconds, senderId, kind, refusal.Reason, refusal.Text));
            return new TransmitResult(null, refusal);
        }

        var message = Radio.Queue(senderId, kind, payload, TimeSeconds);
        Log(new TransmissionQueued(TimeSeconds, senderId, message.Id, message.NetId, kind));
        return new TransmitResult(message, null);
    }

    /// <summary>The messages <paramref name="unitId"/>'s radio has received, oldest first; empty if none.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="unitId"/> is null.</exception>
    public IReadOnlyList<RadioMessage> MessagesReceivedBy(string unitId)
    {
        ArgumentNullException.ThrowIfNull(unitId);
        return Radio.ReceivedBy(unitId);
    }

    /// <summary>Advances the simulation by exactly one tick.</summary>
    public void Step()
    {
        Tick++;
        foreach (var system in _systems)
        {
            system.Update(this, Config.TickSeconds);
        }

        LogStateChanges();
    }

    /// <summary>Adds an event to the log. Systems call this; the time is the current simulated time.</summary>
    internal void Log(SimEvent e) => _events.Add(e);

    /// <summary>A new squad command id, unique in the run.</summary>
    internal int NextCommandId() => ++_lastCommandId;

    private static Vec2? Destination(List<Vec2>? route) => route is null ? null : route[^1];

    private List<Unit> Fighters(string[] ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return ids.Select(GetUnit).Where(u => u.Health != Health.OutOfAction).ToList();
    }

    private void CheckPlacement(string id, Vec2 position)
    {
        if (_units.ContainsKey(id))
        {
            throw new ArgumentException($"A unit with id '{id}' already exists.", nameof(id));
        }

        if (!Terrain.Contains(position))
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, "Unit must be placed on the map.");
        }
    }

    private Unit Place(Unit unit)
    {
        unit.PlacedOrder = _units.Count; // the order units were added: a member's number in its group (backlog 0008)
        _units.Add(unit.Id, unit);
        _logged[unit.Id] = new AgentSnapshot(unit.Id, unit.Position, unit.Activity);
        _loggedWatch[unit.Id] = new WatchSnapshot(unit.Id, Unit.InitialWatchDirection, [], false); // as replay starts it
        Log(new AgentPlaced(TimeSeconds, unit.Id, unit.Position, unit.Combatant?.Side));
        return unit;
    }

    /// <summary>Logs every agent whose position or activity changed this step, so the log alone can rebuild the state.</summary>
    private void LogStateChanges()
    {
        foreach (var unit in _units.Values)
        {
            var last = _logged[unit.Id];
            if (unit.Position != last.Position)
            {
                Log(new AgentMoved(TimeSeconds, unit.Id, unit.Position));
            }

            if (unit.Activity != last.Activity)
            {
                Log(new ActivityChanged(TimeSeconds, unit.Id, unit.Activity));
            }

            _logged[unit.Id] = new AgentSnapshot(unit.Id, unit.Position, unit.Activity);
            var watch = Watch(unit);
            var lastWatch = _loggedWatch[unit.Id];
            if (watch.Direction != lastWatch.Direction || watch.WatchesAir != lastWatch.WatchesAir ||
                !watch.Sectors.SequenceEqual(lastWatch.Sectors))
            {
                Log(new WatchChanged(TimeSeconds, unit.Id, watch.Direction, watch.Sectors, watch.WatchesAir));
                _loggedWatch[unit.Id] = watch;
            }
        }
    }

    private static WatchSnapshot Watch(Unit unit) => new(unit.Id, unit.WatchDirection, unit.ObservationSectors, unit.WatchesAir);

    /// <summary>
    /// A fingerprint of the complete simulation state. Two runs with the same inputs must
    /// produce the same hash at every tick (checked by the determinism tests).
    /// </summary>
    public ulong ComputeStateHash()
    {
        // Meant to be taken between steps: orders issued but not yet applied (_pendingOrders) are not hashed. A platoon
        // order given to its squad's leader waits there too, but its message and its arrival are hashed (backlog 0025). Each
        // unit and squad adds its own fields; configuration and the event log are not state.
        var hash = new StateHasher();
        hash.Add(Tick);
        hash.AddAll(_streams, stream =>
        {
            hash.Add(stream.Key.Entity);
            hash.Add((long)stream.Key.Purpose);
            hash.Add((long)stream.Value.State);
        });
        hash.Add(_lastCommandId);
        hash.AddAll(_units.Values, unit => unit.AddTo(hash));
        hash.AddAll(_squads.Values, squad => squad.AddTo(hash));
        hash.AddAll(_pits, pit => pit.AddTo(hash));
        Radio.AddTo(hash);
        PlatoonOrders.AddTo(hash);
        OrderReports.AddTo(hash);
        return hash.Value;
    }
}
