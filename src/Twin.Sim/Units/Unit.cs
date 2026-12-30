using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;

namespace Twin.Sim.Units;

/// <summary>What a unit is doing right now.</summary>
public enum UnitActivity
{
    /// <summary>Not executing any order.</summary>
    Idle,

    /// <summary>Moving toward a destination.</summary>
    Moving,

    /// <summary>Standing still, waiting for the leader's answer to a permission request.</summary>
    WaitingForPermission,

    /// <summary>Stopped: the order cannot be carried out without crossing a boundary it may not cross.</summary>
    Blocked,

    /// <summary>Under fire: prone, not moving on, shooting less accurately (backlog 0002).</summary>
    Suppressed,

    /// <summary>Just hit: completely pinned, prone, for the pinned time.</summary>
    Pinned,

    /// <summary>Hit twice: does nothing more.</summary>
    OutOfAction,

    /// <summary>Changing posture: neither moving nor shooting.</summary>
    ChangingPosture,

    /// <summary>
    /// Reserved for casualty care: treating or carrying a wounded team-mate. Nothing sets it yet (backlog 0002).
    /// </summary>
    GivingAid,

    /// <summary>
    /// A squad leader holding its movement order until its squad is with it: a member is far from its slot, pinned or
    /// out of action (backlog 0004, S2a).
    /// </summary>
    WaitingForSquad,

    /// <summary>A squad member in contact on its way to a firing position, its own or its team's (backlog 0005).</summary>
    MovingToFiringPosition,
}

/// <summary>
/// A simulated agent on the map. State is changed only by the simulation's systems;
/// everything outside the simulation sees it read-only.
/// </summary>
public sealed class Unit
{
    internal Unit(string id, Vec3 position, MovementProfile profile)
        : this(id, position, profile.MaxBaseSpeed)
    {
        Profile = profile;
    }

    internal Unit(string id, Vec3 position, MovementProfile profile, Combatant combatant, CombatRules rules)
        : this(id, position, profile)
    {
        Combatant = combatant;
        CombatRules = rules;
        RoundsLeft = combatant.Weapon.Rounds;
    }

    internal Unit(string id, Vec3 position, double maxSpeedMps)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSpeedMps);
        Id = id;
        Position = position;
        MaxSpeedMps = maxSpeedMps;
    }

    /// <summary>Unique, stable identifier.</summary>
    public string Id { get; }

    /// <summary>Position in meters; Z is the ground height for ground units.</summary>
    public Vec3 Position { get; internal set; }

    /// <summary>
    /// Where the unit's eyes are: its position raised by the posture's eye height for a fighter, otherwise by the
    /// profile's eye height (0 without a profile).
    /// </summary>
    public Vec3 EyePosition => Position + new Vec3(0, 0,
        CombatRules is { } rules ? rules.For(Posture).EyeHeight : Profile?.EyeHeightMeters ?? 0);

    /// <summary>The point others aim at: the position raised by the posture's aim height.</summary>
    public Vec3 AimPoint => Position + new Vec3(0, 0, CombatRules?.For(Posture).AimHeight ?? 0);

    /// <summary>Side, rules of engagement and weapon, or null for a unit that does not fight.</summary>
    public Combatant? Combatant { get; }

    /// <summary>The fire team or squad this agent belongs to (not its own <see cref="Id"/>), or null.</summary>
    public string? UnitId => Combatant?.UnitId;

    /// <summary>Health; always <see cref="Health.Unhurt"/> for a unit that does not fight.</summary>
    public Health Health { get; internal set; } = Health.Unhurt;

    /// <summary>Current posture.</summary>
    public Posture Posture { get; internal set; } = Posture.Standing;

    /// <summary>
    /// True while the unit is suppressed (backlog 0003): from the moment its fire pressure reaches its threshold τ until
    /// the pressure falls below the release fraction of τ (<see cref="SuppressionRules"/>).
    /// </summary>
    public bool IsSuppressed { get; internal set; }

    /// <summary>
    /// True while the unit is heavily suppressed: pressure at the heavy factor times its threshold
    /// (<see cref="SuppressionRules"/>). It does not fire at all.
    /// </summary>
    public bool IsHeavilySuppressed { get; internal set; }

    /// <summary>
    /// The fire pressure on the unit (backlog 0003): rounds passing close add to it, and it halves every half-life of
    /// the unit's experience.
    /// </summary>
    public double SuppressionPressure { get; internal set; }

    /// <summary>Where the unit is in the immediate action drill under fire (backlog 0003).</summary>
    public ContactDrillStage DrillStage { get; internal set; }

    /// <summary>True from the unit's contact report until a new order ends its drill.</summary>
    public bool IsAwaitingOrders { get; internal set; }

    /// <summary>Rounds left for the weapon.</summary>
    public int RoundsLeft { get; internal set; }

    /// <summary>
    /// Where the unit watches (backlog 0004 S5a1), unit length: toward the nearest attacker in the drill under fire, the
    /// centre of the fire area its squad leader gave it (S5b), toward the last known position of an enemy it has just
    /// learned of while it stands still, the direction of its last
    /// <see cref="Watch"/> order, the centre of its first S2c observation sector while it follows a squad, otherwise its
    /// direction of movement. North at first.
    /// </summary>
    public Vec2 WatchDirection { get; internal set; } = InitialWatchDirection;

    /// <summary>Where every unit watches when it is placed: north.</summary>
    public static Vec2 InitialWatchDirection { get; } = new(0, 1);

    /// <summary>
    /// How the unit moves on terrain, or null for a unit that moves at <see cref="MaxSpeedMps"/> everywhere.
    /// A plain <see cref="MoveTo"/> ignores the profile and moves straight at <see cref="MaxSpeedMps"/>; use
    /// <see cref="MoveThroughCorridor"/> for terrain-aware movement.
    /// </summary>
    public MovementProfile? Profile { get; }

    /// <summary>Velocity in meters per second at the end of the last tick.</summary>
    public Vec3 Velocity { get; internal set; }

    /// <summary>Maximum ground speed in meters per second.</summary>
    public double MaxSpeedMps { get; }

    /// <summary>The order being executed, or null when idle.</summary>
    public Order? CurrentOrder { get; internal set; }

    /// <summary>What the unit is currently doing.</summary>
    public UnitActivity Activity { get; internal set; } = UnitActivity.Idle;

    /// <summary>
    /// The way the unit faces, a unit vector in map coordinates (backlog 0004, S2c). It starts facing north. A squad member
    /// following its squad faces the centre of its first observation sector; any other unit faces the way it last moved.
    /// </summary>
    public Vec2 Heading { get; internal set; } = new(0, 1);

    /// <summary>
    /// The directions the unit observes (backlog 0004, S2c): set for members of a moving or deployed squad, empty for
    /// anyone else. While the unit follows its squad, spotting watches their centres unless something else sets the
    /// watch first (<c>SpottingSystem</c>, backlog 0004 S5a1).
    /// </summary>
    public IReadOnlyList<ObservationSector> ObservationSectors { get; internal set; } = [];

    /// <summary>
    /// True if the unit also watches the air (backlog 0004, S2c; logged and shown in the replay; spotting does not use
    /// it).
    /// </summary>
    public bool WatchesAir { get; internal set; }

    /// <summary>True if one of <see cref="ObservationSectors"/> covers the map direction <paramref name="direction"/>.</summary>
    public bool Observes(Vec2 direction) => ObservationSectors.Any(s => s.Covers(direction));

    /// <summary>Progress through a corridor order, owned by the corridor movement system.</summary>
    internal Systems.CorridorProgress? CorridorProgress { get; set; }

    internal CombatRules? CombatRules { get; }

    /// <summary>The posture the unit wants; forced prone while pinned or suppressed, back to this afterwards.</summary>
    internal Posture DesiredPosture { get; set; } = Posture.Standing;

    /// <summary>When the posture change in progress completes; null when none is.</summary>
    internal double? PostureChangeUntil { get; set; }

    internal double PinnedUntil { get; set; }

    /// <summary>The earliest time of the next shot at the weapon's own rate; cover fire may put it later.</summary>
    internal double NextShotTime { get; set; }

    /// <summary>When the last shot was due: the wait for the next one counts from here (backlog 0029).</summary>
    internal double LastShotDue { get; set; }

    /// <summary>The seconds between shots at the weapon's own rate after the last shot (backlog 0029).</summary>
    internal double LastShotInterval { get; set; }

    internal double FlashUntil { get; set; } = double.NegativeInfinity;

    /// <summary>When the unit last fired; a soldier that fired recently does not dig (backlog 0014).</summary>
    internal double LastShotAt { get; set; } = double.NegativeInfinity;

    /// <summary>When the unit's current contact started: it first saw an enemy after seeing none for a while (backlog 0024).</summary>
    internal double ContactStartedAt { get; set; } = double.NegativeInfinity;

    /// <summary>When the unit last saw an enemy (backlog 0024).</summary>
    internal double LastSawEnemyAt { get; set; } = double.NegativeInfinity;

    /// <summary>Agents that have shot at this one, in the order they first did (the duty to return fire).</summary>
    internal List<string> Attackers { get; } = [];

    /// <summary>
    /// Attackers already answered, by a drill under fire or by an order the leader gave while they were firing: their
    /// fire does not start the drill again (backlog 0003, decision of 2026-11-17).
    /// </summary>
    internal List<string> KnownAttackers { get; } = [];

    /// <summary>When this agent was last under fire (shot at, or a shot passed near it); a squad breaking contact counts from it (backlog 0006, BC3).</summary>
    internal double UnderFireAt { get; set; } = double.NegativeInfinity;

    /// <summary>The drill under fire: when it started, its snap shots, its suspended order and where it is heading.</summary>
    internal ContactDrill? Drill { get; set; }

    /// <summary>Spotting progress toward each enemy in sight but not yet spotted, 0..1 (backlog 0004 S5a1).</summary>
    internal SortedDictionary<string, double> SpotProgress { get; } = new(StringComparer.Ordinal);

    /// <summary>Enemies the unit has spotted itself: only these does it fire at.</summary>
    internal SortedSet<string> Spotted { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// What the unit believes of the enemies it knows of: its contacts (docs/adr/0019). Only perception writes it
    /// (<c>Twin.Sim.Perception</c>).
    /// </summary>
    public AgentBelief Belief { get; } = new();

    /// <summary>
    /// The route to a firing position a squad member in contact is on its way to (backlog 0005), starting where it set
    /// out; null when it is on none.
    /// </summary>
    internal List<Vec2>? FiringRoute { get; set; }

    /// <summary>The next point of <see cref="FiringRoute"/>.</summary>
    internal int FiringRouteNext { get; set; }

    /// <summary>
    /// The member ahead of this one in its team's file on a concealed route (backlog 0006 A2g, EW2): on its
    /// <see cref="FiringRoute"/> it keeps a squad interval behind that member. Null when it follows no one.
    /// </summary>
    internal string? FileAhead { get; set; }

    /// <summary>
    /// Where the member is in a rush of a bound under fire (backlog 0006 A4, BF1–BF2): getting up, running or going down.
    /// <see cref="RushStage.None"/> when it is not rushing.
    /// </summary>
    internal RushStage RushStage { get; set; }

    /// <summary>When the member entered its <see cref="RushStage"/>.</summary>
    internal double RushSince { get; set; }

    /// <summary>The index in <see cref="FiringRoute"/> of its rush place: the rush ends once it gets there.</summary>
    internal int RushStop { get; set; }

    /// <summary>
    /// The unit's progress on a <see cref="Orders.DefendPosition"/> order (backlog 0007): the route to the position it
    /// chose and whether it has occupied it. Null when it has no such order.
    /// </summary>
    internal DefenceState? Defence { get; set; }

    /// <summary>
    /// The positions the unit's squad leader told it to remember while the squad prepared its defence (backlog 0013), by
    /// kind. Empty when the squad defends nothing.
    /// </summary>
    public IReadOnlyDictionary<Squads.PositionKind, RememberedPosition> RememberedPositions => Remembered;

    /// <summary>The store behind <see cref="RememberedPositions"/>.</summary>
    internal SortedDictionary<Squads.PositionKind, RememberedPosition> Remembered { get; } = [];

    /// <summary>
    /// How many units were placed before this one: the order units were added, which gives a member its number in its
    /// group for the defensive chain (backlog 0008). Set once when the unit is placed; units are never removed.
    /// </summary>
    internal int PlacedOrder { get; set; }

    /// <summary>True while a squad member holds a firing position it moved to in contact: the squad does not pull it back.</summary>
    internal bool HoldsFiringPosition { get; set; }

    /// <summary>Since when a squad member in contact has been unable to fire at an enemy it should fire at; null if able.</summary>
    internal double? CannotFireSince { get; set; }

    /// <summary>
    /// The picture (enemies known, fire area) in which the member last found no firing position and told its leader, or,
    /// in a team that cannot bound, did not need to (backlog 0006 A4, BF3); null if it has not. It does not look or report
    /// again until the picture changes (backlog 0005).
    /// </summary>
    internal (int Enemies, object? Area)? ReportedCannotFire { get; set; }

    /// <summary>
    /// For each enemy the unit knows of, where it last reported or learned it: a move farther than
    /// <see cref="Squads.SquadDoctrine.TrackReportMeters"/> from there is reported (backlog 0006 A2c, ET2).
    /// </summary>
    internal SortedDictionary<string, Vec2> ReportedAt { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// For each enemy the unit has heard a report of, when the newest news it heard was first said: the time of the first
    /// speaker's belief, not when this unit heard it (backlog 0015 B4). A later report is news to the unit only if its
    /// news is newer than this, so a report heard late, through relays, does not make newer news look old; between a
    /// sighting and a guess from fire the kind decides instead (B4.13, B4.15). It is kept
    /// whatever the unit's contact comes from now (a report, its own sighting, fire): a unit that already believes the
    /// enemy at the reported position has heard the report too. Cleared when the unit forgets the enemy.
    /// </summary>
    internal SortedDictionary<string, double> HeardNewsAt { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// For each enemy the unit took a report of, the kind of the report its contact came from: a sighting or a guess from
    /// fire (backlog 0015 B4.13). It counts while the contact is a reported one. Written by perception; cleared when the
    /// unit forgets the enemy.
    /// </summary>
    internal SortedDictionary<string, Belief.ReportKind> HeardKind { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Enemies the unit knows of only from fire it received, which its squad alert has not taken in yet (backlog 0015
    /// B3): spotting or hearing of one of them, or reporting contact with it, is still news. Written by perception.
    /// </summary>
    internal SortedSet<string> KnownOnlyFromFire { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// For each enemy the unit has put into words first-hand, where it believed the enemy then (<c>Around</c>) and the
    /// position it said, with the report error drawn once (backlog 0015 B4.11). It says the same again, in the drill's
    /// report or the briefing, while its belief stays within <see cref="Squads.SquadDoctrine.TrackReportMeters"/> of
    /// <c>Around</c>, however that belief changed (its own tracking, a report, fire). Cleared when it queues a move report,
    /// forgets the enemy, or its squad drops contact. Nothing is stored when the report error sizes are 0.
    /// </summary>
    internal SortedDictionary<string, (Vec2 Around, Vec2 Said)> SaidAt { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Enemies the unit has reported or relayed: a member reports an enemy it spots once. Its own sighting of an enemy it
    /// knew only second-hand is reported besides (backlog 0015 B4.12).
    /// </summary>
    internal SortedSet<string> Reported { get; } = new(StringComparer.Ordinal);

    /// <summary>The last known position of the enemy the unit learned of last; it watches there until it moves on.</summary>
    internal Vec2? WatchTarget { get; set; }

    /// <summary>
    /// True while the unit watches its S2c observation sectors (a squad member following its squad): it spots by the best
    /// of their centres, not by <see cref="WatchDirection"/> alone.
    /// </summary>
    internal bool WatchesSectors { get; set; }

    /// <summary>True from a <see cref="Watch"/> order until the next order: the unit keeps that direction.</summary>
    internal bool HoldsWatch { get; set; }

    /// <summary>
    /// The watch its squad leader gave it by direction (backlog 0006 A2d, RC3): observation sectors (the first one's
    /// centre is where it looks) and whether it also watches the air. They stand over its fire area and its formation's
    /// sectors until taken back. Null when it has none.
    /// </summary>
    internal Squads.AssignedWatch? AssignedWatch { get; set; }

    /// <summary>True while a squad member that knows of an enemy stands still, crouching, until the squad moves on.</summary>
    internal bool IsAlerted { get; set; }

    /// <summary>The posture the unit wanted before it was alerted; taken back when its squad moves on.</summary>
    internal Posture? PostureBeforeAlert { get; set; }

    /// <summary>The activity to return to when a combat state (suppressed, pinned, changing posture) ends.</summary>
    internal UnitActivity ActivityBeforeCombat { get; set; }

    /// <summary>True while the unit cannot move: pinned, out of action, suppressed or changing posture.</summary>
    internal bool IsImmobilized =>
        Health is Health.Pinned or Health.OutOfAction || IsSuppressed || PostureChangeUntil is not null;

    /// <summary>
    /// True while the unit leads a squad that is not with it: its movement order is kept but it does not move
    /// (backlog 0004). Set by <see cref="Systems.SquadCohesionSystem"/>.
    /// </summary>
    internal bool HeldBySquad { get; set; }

    /// <summary>Multiplier on walking speed for a squad leader, so its members can keep up (1 for everyone else).</summary>
    internal double SquadSpeedFactor { get; set; } = 1;

    /// <summary>
    /// The direction of the last step a squad member took following its squad (a unit vector), or zero before its first.
    /// A member close to its slot does not turn back against it (backlog 0004, S2e). Set by
    /// <see cref="Systems.SquadFollowSystem"/>.
    /// </summary>
    internal Vec2 LastFollowStep { get; set; }

    /// <summary>Multiplier on walking speed from posture, wounds and leading a squad.</summary>
    internal double SpeedFactor => SquadSpeedFactor * (CombatRules is { } rules
        ? rules.For(Posture).SpeedFactor * (Health == Health.Wounded ? rules.WoundedSpeedFactor : 1)
        : 1);

    /// <summary>
    /// The fire area its squad leader gave it (backlog 0004 S5b): it watches it and fires only at enemies in it (and back at
    /// its own attacker). Null when it has none.
    /// </summary>
    public Squads.FireArea? FireArea { get; internal set; }

    /// <summary>True after a squad cease fire reached the unit, until a new fire distribution (S5b).</summary>
    internal bool CeasedFire { get; set; }

    /// <summary>
    /// A machine gunner's cover of another team's bound (backlog 0016): set when the bound is ordered, it lapses with the
    /// bound. Null when it covers none.
    /// </summary>
    internal Squads.CoverTask? Cover { get; set; }

    /// <summary>True once the unit has heard a heavy machine gun, or been told of one in a report (backlog 0004 S5a2).</summary>
    internal bool KnowsHeavyMachineGun { get; set; }

    /// <summary>
    /// A squad posture command that reached the unit while it was in the drill under fire: taken when the drill ends
    /// (backlog 0004 S5a2). Null if none.
    /// </summary>
    internal Posture? PostureAfterDrill { get; set; }

    /// <summary>Convenience: true when <see cref="Activity"/> is <see cref="UnitActivity.Idle"/>.</summary>
    public bool IsIdle => Activity == UnitActivity.Idle;

    /// <summary>
    /// Adds every mutable field to the state hash. Immutable configuration (<see cref="Combatant"/>, <see cref="Profile"/>,
    /// <see cref="MaxSpeedMps"/>, <see cref="CombatRules"/>) is left out. A new mutable field belongs here.
    /// </summary>
    internal void AddTo(StateHasher hash)
    {
        hash.Add(Id);
        hash.Add(Position);
        hash.Add(Velocity);
        hash.Add((long)Activity);
        hash.Add((long)Health);
        hash.Add((long)Posture);
        hash.Add(IsSuppressed);
        hash.Add(IsHeavilySuppressed);
        hash.Add(SuppressionPressure);
        hash.Add((long)DrillStage);
        hash.Add(IsAwaitingOrders);
        hash.Add(RoundsLeft);
        hash.Add(CurrentOrder);
        hash.Add(WatchDirection);
        hash.Add(IsAlerted);
        hash.Add(HoldsWatch);
        hash.Add(WatchTarget);
        hash.Add((long?)PostureBeforeAlert);
        hash.AddAll(Spotted, hash.Add);
        hash.AddAll(Reported, hash.Add);
        hash.AddAll(SpotProgress, entry =>
        {
            hash.Add(entry.Key);
            hash.Add(entry.Value);
        });
        hash.AddAll(Belief.Contacts, contact =>
        {
            hash.Add(contact.EnemyId);
            hash.Add(contact.Position);
            hash.Add(contact.TimeSeconds);
            hash.Add((long)contact.Source);
            hash.Add(contact.Radius);
            hash.Add(contact.Posture is { } posture ? (long)posture : -1);
        });
        hash.AddAll(ReportedAt, entry =>
        {
            hash.Add(entry.Key);
            hash.Add(entry.Value);
        });
        hash.AddAll(HeardNewsAt, entry =>
        {
            hash.Add(entry.Key);
            hash.Add(entry.Value);
        });
        hash.AddAll(HeardKind, entry =>
        {
            hash.Add(entry.Key);
            hash.Add((long)entry.Value);
        });
        hash.AddAll(SaidAt, entry =>
        {
            hash.Add(entry.Key);
            hash.Add(entry.Value.Around);
            hash.Add(entry.Value.Said);
        });
        hash.Add(Heading);
        hash.Add(KnowsHeavyMachineGun);
        hash.Add((long?)PostureAfterDrill);
        hash.Add(CorridorProgress is not null);
        CorridorProgress?.AddTo(hash);
        hash.Add((long)DesiredPosture);
        hash.Add(PostureChangeUntil);
        hash.Add(PinnedUntil);
        hash.Add(NextShotTime);
        hash.Add(LastShotDue);
        hash.Add(LastShotInterval);
        hash.Add(FlashUntil);
        hash.Add(LastShotAt);
        hash.Add(ContactStartedAt);
        hash.Add(LastSawEnemyAt);
        hash.AddAll(Attackers, hash.Add);
        hash.AddAll(KnownAttackers, hash.Add);
        hash.AddAll(KnownOnlyFromFire, hash.Add);
        hash.Add(UnderFireAt);
        hash.Add(Drill is not null);
        Drill?.AddTo(hash);
        hash.Add(WatchesSectors);
        hash.Add((long)ActivityBeforeCombat);
        hash.Add(HeldBySquad);
        hash.Add(SquadSpeedFactor);
        hash.Add(LastFollowStep);
        hash.AddAll(ObservationSectors, sector =>
        {
            hash.Add(sector.Centre);
            hash.Add(sector.WidthDegrees);
        });
        hash.Add(WatchesAir);
        hash.Add(AssignedWatch is not null);
        if (AssignedWatch is { } assigned)
        {
            hash.AddAll(assigned.Sectors, sector =>
            {
                hash.Add(sector.Centre);
                hash.Add(sector.WidthDegrees);
            });
            hash.Add(assigned.Air);
        }

        hash.Add(FireArea is not null);
        FireArea?.AddTo(hash);
        hash.Add(CeasedFire);
        hash.Add(FiringRoute is not null);
        if (FiringRoute is not null)
        {
            hash.AddAll(FiringRoute, hash.Add);
        }

        hash.Add(FiringRouteNext);
        hash.Add(FileAhead);
        hash.Add((long)RushStage);
        hash.Add(RushSince);
        hash.Add(RushStop);
        hash.Add(Defence is not null);
        Defence?.AddTo(hash);
        hash.AddAll(Remembered, remembered =>
        {
            hash.Add((long)remembered.Key);
            hash.Add(remembered.Value.Spot);
            hash.Add(remembered.Value.Sector.Centre);
            hash.Add(remembered.Value.Sector.WidthDegrees);
        });
        hash.Add(HoldsFiringPosition);
        hash.Add(CannotFireSince);
        hash.Add(ReportedCannotFire is not null);
        if (ReportedCannotFire is { } reported)
        {
            hash.Add(reported.Enemies);
            var area = reported.Area as Squads.FireArea;
            hash.Add(area is not null);
            area?.AddTo(hash);
        }

        hash.Add(Cover is not null);
        Cover?.AddTo(hash);
    }
}
