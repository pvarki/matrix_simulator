using Twin.Sim.Combat;

namespace Twin.Sim.Squads;

/// <summary>A squad member's role (backlog 0004).</summary>
public enum SquadRole
{
    /// <summary>Ryhmänjohtaja (RJ): takes the squad's orders and commands it; leads the command team.</summary>
    SquadLeader,

    /// <summary>Varajohtaja (VJ): leads its team and takes command when the squad leader is out of action.</summary>
    SecondInCommand,

    /// <summary>Partionjohtaja (PJ): leads its team and passes the leader's commands on to it.</summary>
    TeamLeader,

    /// <summary>Konekivääriampuja: a rifleman with the machine gun (S4).</summary>
    MachineGunner,

    /// <summary>Taistelija: follows its slot and the commands it gets.</summary>
    Rifleman,
}

/// <summary>
/// One agent's place in a squad. How a command reaches the member depends on the fighter's own
/// <see cref="Combatant.Experience"/> (see <see cref="SquadDoctrine.ActsDirectly"/>).
/// </summary>
/// <param name="UnitId">The agent, already on the map.</param>
/// <param name="Role">Its role.</param>
/// <param name="Team">The team (partio) it belongs to; one of the squad's <see cref="SquadDefinition.Teams"/>.</param>
public sealed record SquadMember(string UnitId, SquadRole Role, string Team);

/// <summary>
/// A squad to form from agents already on the map (<see cref="Simulation.AddSquad"/>). It needs exactly one
/// <see cref="SquadRole.SquadLeader"/>, at most one <see cref="SquadRole.SecondInCommand"/>, and in every team at least one
/// member and exactly one leader (the squad leader, the second-in-command or a team leader). Members are fighters on one
/// side, each in one squad only. The formation must be a defined <see cref="SquadFormation"/>.
/// </summary>
/// <param name="Id">The squad's id, unique in the simulation.</param>
/// <param name="Teams">The team names. (The formation order of teams follows the roles: see <see cref="FormationSlots"/>.)</param>
/// <param name="Members">The members, in squad order: a team's next member in this order takes it over when its leader is
/// out of action.</param>
/// <param name="Formation">The formation the squad starts in.</param>
public sealed record SquadDefinition(
    string Id, IReadOnlyList<string> Teams, IReadOnlyList<SquadMember> Members, SquadFormation Formation = SquadFormation.File);

/// <summary>How a squad moves: the shape its members' slots make around the leader (backlog 0004, S2a).</summary>
public enum SquadFormation
{
    /// <summary>Jono: everyone on the leader's path, one interval apart.</summary>
    File,

    /// <summary>
    /// Kiila: one squad wedge, the open line folded back at its middle member (the apex); the leader keeps its own place
    /// in the folded line (see <see cref="FormationSlots"/>).
    /// </summary>
    Wedge,

    /// <summary>
    /// Avorivi: everyone level with the leader in the line order, <see cref="SquadDoctrine.OpenLineIntervalMeters"/>
    /// apart; the leader walks its own place in the line (backlog 0011 O1).
    /// </summary>
    OpenLine,
}

/// <summary>
/// How commands travel in a squad: the doctrine's delays (backlog 0004). An experienced member acts on the leader's
/// command after <paramref name="ExperiencedReactionSeconds"/>; an inexperienced member after its team leader's reaction,
/// <paramref name="RelaySeconds"/> and its own <paramref name="InexperiencedReactionSeconds"/>. A successor takes over a
/// squad or team <paramref name="TakeoverSeconds"/> after its leader is out of action.
/// <para>
/// "Experienced" is the fighter's <see cref="Combatant.Experience"/> (backlog 0003): <see cref="Experience.Regular"/> and
/// <see cref="Experience.SpecialForces"/> are experienced, <see cref="Experience.Conscript"/> (conscript or reservist) is
/// not. This mapping is provisional: the squad design counts reservists as experienced, so it will change when experience
/// is reworked (see backlog 0004, "Experience unified with 0003").
/// </para>
/// </summary>
/// <param name="ExperiencedReactionSeconds">t_react of an experienced member.</param>
/// <param name="InexperiencedReactionSeconds">t_react of an inexperienced member.</param>
/// <param name="RelaySeconds">t_relay: a team leader passes a command on this long after acting on it.</param>
/// <param name="TakeoverSeconds">t_takeover.</param>
/// <param name="IntervalMeters">Distance between neighbours in file and wedge (S2a). Provisional: it should depend on the
/// terrain.</param>
/// <param name="MinimumGapMeters">A formation compressed to fit a corridor keeps at least this lateral gap between
/// neighbouring slots, or becomes a file.</param>
/// <param name="LeaderSpeedFactor">The squad leader moves at this fraction of its speed, so members can keep up.</param>
/// <param name="StragglerMeters">The leader halts while a member lags more than this behind its slot; between
/// <paramref name="RegroupMeters"/> and this it slows evenly (S2e).</param>
/// <param name="RegroupMeters">A member lagging at most this behind its slot is in place: the leader moves off once
/// <see cref="MoveOffShare"/> of the squad is, and walks at full pace while all are (S2e).</param>
/// <param name="LocalSearchMeters">Side of the square window around a member in which it searches a way to its slot.</param>
/// <param name="EdgeInsetMeters">At the forest edge (S2c) the open line stands this far inside the edge. Provisional.</param>
/// <param name="EdgeDeploymentSeconds">The squad leader asks to leave the forest at the latest this long after commanding
/// the deployment at the edge (S2c). Provisional.</param>
/// <param name="SecondLineDepthMeters">Members that do not fit the open line at the edge form a further line this much
/// deeper in the forest (S2c). Provisional: compressing the line may replace it.</param>
/// <param name="SectorWidthDegrees">Width of every observation sector (S2c). Provisional.</param>
/// <param name="SuppressedDelayFactor">A suppressed member reacts, relays and takes over this many times slower (S5a2).</param>
/// <param name="HeavilySuppressedDelayFactor">A heavily suppressed member reacts, relays and takes over this many times
/// slower (S5a2).</param>
/// <param name="FrontMarginDegrees">The squad's front reaches this far beyond the bearings to the outermost enemies the
/// leader knows of, on each side (S5b). Provisional.</param>
/// <param name="TeamShareWidening">Each team's share of the front is widened by this fraction of its width, so
/// neighbouring sectors overlap (S5b). A first version, to be reworked.</param>
public sealed record SquadDoctrine(
    double ExperiencedReactionSeconds = 1,
    double InexperiencedReactionSeconds = 3,
    double RelaySeconds = 2,
    double TakeoverSeconds = 5,
    double IntervalMeters = 10,
    double MinimumGapMeters = 1,
    double LeaderSpeedFactor = 0.8,
    double StragglerMeters = 20,
    double RegroupMeters = 5,
    double LocalSearchMeters = 64,
    double EdgeInsetMeters = 5,
    double EdgeDeploymentSeconds = 60,
    double SecondLineDepthMeters = 10,
    double SectorWidthDegrees = 90,
    double SuppressedDelayFactor = 1.5,
    double HeavilySuppressedDelayFactor = 3,
    double FrontMarginDegrees = 10,
    double TeamShareWidening = 0.5)
{
    /// <summary>
    /// The accepted starting values: reaction 1 s / 3 s, relay 2 s, takeover 5 s; 10 m interval, 1 m minimum gap, leader
    /// at 0.8 ×, halt beyond 20 m, move on within 5 m, 64 m search window; at the forest edge 5 m inside, 60 s limit,
    /// second line 10 m deeper; 90° observation sectors.
    /// </summary>
    public static SquadDoctrine Default { get; } = new();

    /// <summary>
    /// A spoken spot report reaches squad mates within this distance (backlog 0004 S5a1). ⚠ A placeholder: how far a
    /// voice carries must be modelled better later (terrain, background noise, wind, loudness).
    /// </summary>
    public double VoiceRangeMeters { get; init; } = 30;

    /// <summary>
    /// The squad leader moves off (on its order, and after any halt) once at least this share of the able following
    /// members is in place, lagging at most <see cref="RegroupMeters"/> behind its slot, and none lags more than
    /// <see cref="StragglerMeters"/>; the others take their places on the move (backlog 0004 S2e). ⚠ Provisional.
    /// </summary>
    public double MoveOffShare { get; init; } = 2.0 / 3;

    /// <summary>
    /// Distance between neighbours in the open line on the move (backlog 0011 O1, Q4). File and wedge keep
    /// <see cref="IntervalMeters"/>, and so does the forest-edge line. ⚠ Provisional: decided by the developer, not yet
    /// confirmed by the product owner.
    /// </summary>
    public double OpenLineIntervalMeters { get; init; } = 8;

    /// <summary>The interval a formation's slots are laid out with: <see cref="OpenLineIntervalMeters"/> for the open
    /// line, <see cref="IntervalMeters"/> otherwise.</summary>
    /// <param name="formation">The formation.</param>
    public double IntervalFor(SquadFormation formation) =>
        formation == SquadFormation.OpenLine ? OpenLineIntervalMeters : IntervalMeters;

    /// <summary>
    /// A member reports a known enemy it sees this many metres from where it last reported or learned it (backlog 0006
    /// A2c, ET2); a first-hand speaker also repeats its words while its belief stays this near where it drew them (backlog
    /// 0015 B4.11). **[PROPOSAL]**
    /// </summary>
    public double TrackReportMeters { get; init; } = 10;

    /// <summary>
    /// How long a platoon leader's order waits at the squad, from its arrival, for a drill under fire to be over and
    /// for someone to lead the squad; then it lapses (backlog 0025). It must be clearly longer than an ordinary move into
    /// cover. **[PROPOSAL]**
    /// </summary>
    public double PlatoonOrderWaitSeconds { get; init; } = 120;

    /// <summary>
    /// A move out of the forest more than this many degrees from the direction of movement (the corridor centerline's
    /// direction there) is sideways: no member's slot is put outside the forest sideways, permit or not, so the formation
    /// narrows to the forest (backlog 0004, decided 2026-11-19). The squad's forest-edge permit itself covers crossings in
    /// any direction. **[PROPOSAL]**
    /// </summary>
    public double ForwardCrossingDegrees { get; init; } = 45;

    /// <summary>How members in contact find firing positions, on their own and by team (backlog 0005).</summary>
    public FiringPositionRules FiringPositions { get; init; } = FiringPositionRules.Default;

    /// <summary>How the squad advances by bounds toward an objective (backlog 0006).</summary>
    public AdvanceRules Advance { get; init; } = AdvanceRules.Default;

    /// <summary>How a defending squad prepares exchange and backup positions (backlog 0013).</summary>
    public DefencePreparationRules DefencePreparation { get; init; } = DefencePreparationRules.Default;

    /// <summary>
    /// The machine gunner's cover fire during another team's bound and its two rates (backlog 0016, parts D0 and D1).
    /// Null, the default, turns both off: the gunner fires as before. Turning it on for the demos is part D5.
    /// </summary>
    public CoverFireRules? CoverFire { get; init; }

    /// <summary>
    /// True if a fighter with this experience acts on the squad leader's command directly; otherwise it waits for its
    /// team leader to pass the command on.
    /// </summary>
    public static bool ActsDirectly(Experience experience) => experience != Experience.Conscript;

    /// <summary>The reaction time to a command of a member with the given experience.</summary>
    public double ReactionSeconds(Experience experience) =>
        ActsDirectly(experience) ? ExperiencedReactionSeconds : InexperiencedReactionSeconds;

    /// <summary>How many times slower a member reacts, relays and takes over in its suppression state (S5a2).</summary>
    public double DelayFactor(bool suppressed, bool heavilySuppressed) =>
        heavilySuppressed ? HeavilySuppressedDelayFactor : suppressed ? SuppressedDelayFactor : 1;
}

/// <summary>How a spot report is passed on (backlog 0004 S5a1). Hand signals come in a later ticket.</summary>
public enum ReportMethod
{
    /// <summary>Spoken: heard by squad mates within the voice range.</summary>
    Voice,
}
