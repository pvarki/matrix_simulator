using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Events;

/// <summary>
/// Something that happened in the simulation, in the event log (spec v0.1, "Tapahtumaloki"). The log is enough to
/// rebuild every agent's state at any step (<see cref="EventReplay"/>), so viewers and metrics never need the core's
/// internal data structures.
/// </summary>
/// <param name="Time">Simulated time in seconds at the end of the step that produced the event.</param>
/// <param name="AgentId">The agent the event is about.</param>
public abstract record SimEvent(double Time, string AgentId);

/// <summary>
/// The first line of every event log (backlog 0022): which run and which code produced it, so a log can be rerun
/// exactly. Logged once when the simulation is created, at time 0. It belongs to no agent (empty
/// <see cref="SimEvent.AgentId"/>), is not part of the state hash, and replay skips it.
/// </summary>
/// <param name="Time">Simulated time: always 0.</param>
/// <param name="Seed">The run's seed (<see cref="SimulationConfig.Seed"/>).</param>
/// <param name="TickRateHz">The run's tick rate (<see cref="SimulationConfig.TickRateHz"/>).</param>
/// <param name="Terrain">The terrain's checksum (<see cref="Sim.Terrain.TerrainChecksum"/>): 16 lowercase hex digits.</param>
/// <param name="Scenario">The scenario id, for example <c>st1-ambush</c>; empty for a simulation built in code.</param>
/// <param name="Variant">The run variant, for example the leader's answer <c>Grant</c>; empty if none.</param>
/// <param name="EngineVersion">The build's version number, for example <c>1.0.0</c>; <c>unknown</c> if not known.</param>
/// <param name="Commit">The git commit of the code, with <c>-dirty</c> for uncommitted changes; <c>unknown</c> if not known.</param>
public sealed record RunStarted(
    double Time, ulong Seed, int TickRateHz, string Terrain, string Scenario, string Variant, string EngineVersion, string Commit)
    : SimEvent(Time, "");

/// <summary>An agent was placed on the map, idle.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="Position">Where it stands, on the ground.</param>
/// <param name="Side">A fighter's side; null for an agent that is not a fighter.</param>
public sealed record AgentPlaced(double Time, string AgentId, Vec3 Position, Side? Side = null) : SimEvent(Time, AgentId);

/// <summary>
/// An agent's watch changed during a step (backlog 0004): the direction it watches (<see cref="Units.Unit.WatchDirection"/>),
/// its observation sectors and whether it also watches the air. Logged for replay viewers.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="Direction">Its watch direction, a unit vector.</param>
/// <param name="Sectors">Its observation sectors, empty if it has none.</param>
/// <param name="WatchesAir">True if it also watches the air.</param>
/// <remarks>Record equality compares <paramref name="Sectors"/> by reference; compare them with <c>SequenceEqual</c>.</remarks>
public sealed record WatchChanged(
    double Time, string AgentId, Vec2 Direction, IReadOnlyList<Units.ObservationSector> Sectors, bool WatchesAir) : SimEvent(Time, AgentId);

/// <summary>An agent's position changed during a step.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="Position">Its position at the end of the step.</param>
public sealed record AgentMoved(double Time, string AgentId, Vec3 Position) : SimEvent(Time, AgentId);

/// <summary>An agent's activity changed during a step.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="Activity">Its activity at the end of the step.</param>
public sealed record ActivityChanged(double Time, string AgentId, UnitActivity Activity) : SimEvent(Time, AgentId);

/// <summary>An agent planned the route it is going to follow.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="Waypoints">Cell centers of the route.</param>
/// <param name="CostSeconds">Planned travel time including corridor penalties.</param>
public sealed record PathPlanned(double Time, string AgentId, IReadOnlyList<Vec2> Waypoints, double CostSeconds) : SimEvent(Time, AgentId);

/// <summary>
/// An agent asked its leader for permission to cross a hard boundary, and waits in place. A squad leader asks its platoon
/// leader (the scripted leader); a squad member asks its squad leader, who passes the request on (backlog 0004, S2b).
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="BoundaryId">The boundary.</param>
/// <param name="At">The crossing point: on the agent's reference route, or for a squad member on its way to its slot.</param>
public sealed record PermissionRequested(double Time, string AgentId, string BoundaryId, Vec2 At) : SimEvent(Time, AgentId);

/// <summary>The leader answered a permission request.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent who asked.</param>
/// <param name="BoundaryId">The boundary.</param>
/// <param name="Answer">Grant or deny.</param>
public sealed record PermissionAnswered(double Time, string AgentId, string BoundaryId, LeaderAnswer Answer) : SimEvent(Time, AgentId);

/// <summary>The agent stopped waiting for an answer.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="BoundaryId">The boundary it asked about.</param>
public sealed record PermissionTimedOut(double Time, string AgentId, string BoundaryId) : SimEvent(Time, AgentId);

/// <summary>
/// A squad leader advancing by bounds has no concealed bound for any team and asks its platoon leader for leave to bound
/// into the enemy's sight (backlog 0006 A2g, EW5). The squad holds and fires while it waits. For a planner, this is the
/// squad's refusal to cross open ground on its own.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad leader.</param>
public sealed record ExposedBoundRequested(double Time, string AgentId) : SimEvent(Time, AgentId);

/// <summary>
/// The platoon leader's answer to <see cref="ExposedBoundRequested"/> (EW5): a grant lets a concealed route reach farther
/// and leave the corridor's limits, and failing that the bounds go into the enemy's sight; a denial keeps the squad where
/// it is. <see cref="LeaderAnswer.NoAnswer"/> when the permission timeout ran out first, which counts as a denial.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad leader.</param>
/// <param name="Answer">The answer.</param>
public sealed record ExposedBoundAnswered(double Time, string AgentId, LeaderAnswer Answer) : SimEvent(Time, AgentId);

/// <summary>
/// A team leader tells its squad leader that its team cannot go on with its bound: no member of it can rush (backlog
/// 0006 A4, BF3). The team stops where it is and gets no bound until one of its members can rush again.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The team leader.</param>
/// <param name="Team">The team.</param>
public sealed record BoundImpossible(double Time, string AgentId, string Team) : SimEvent(Time, AgentId);

/// <summary>
/// The squad leader tells its platoon leader that the squad cannot move: every team has reported that it cannot bound,
/// and none could rush when the squad leader looked again (backlog 0006 A4, BF4). Told once, until a team can rush again.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad leader.</param>
public sealed record SquadCannotMoveReported(double Time, string AgentId) : SimEvent(Time, AgentId);

/// <summary>The agent reached its destination.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="Position">Where it stopped.</param>
public sealed record Arrived(double Time, string AgentId, Vec2 Position) : SimEvent(Time, AgentId);

/// <summary>The agent cannot go on and stays where it is.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="Reason">Why, in words.</param>
public sealed record Blocked(double Time, string AgentId, string Reason) : SimEvent(Time, AgentId);

/// <summary>An agent fired a shot.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The shooter.</param>
/// <param name="TargetId">The agent it shot at.</param>
/// <param name="Hit">True if the shot hit.</param>
/// <param name="Mode">Aimed or snap (backlog 0003).</param>
/// <param name="Rounds">Rounds in the shot: 1 for a rifle, the burst for a machine gun.</param>
public sealed record ShotFired(
    double Time, string AgentId, string TargetId, bool Hit, FireMode Mode = FireMode.Aimed, int Rounds = 1) : SimEvent(Time, AgentId);

/// <summary>
/// An agent fired a direction burst: at a point, not at a unit (backlog 0016, CF9), as a machine gunner's cover fire.
/// Hits are logged as for any fire (<see cref="HealthChanged"/>, <see cref="CasualtyOccurred"/>).
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The shooter.</param>
/// <param name="AimPoint">The point the burst was aimed at.</param>
/// <param name="Rounds">Rounds in the burst.</param>
public sealed record DirectionFired(double Time, string AgentId, Vec2 AimPoint, int Rounds) : SimEvent(Time, AgentId);

/// <summary>
/// An order was rejected (ADR 0020): when given with <see cref="Simulation.TryIssue"/>, which then queues nothing and
/// changes no state (<see cref="Simulation.Issue"/> throws instead and logs nothing), or when its unit went out of action
/// after the order was accepted and before it took effect, given either way.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The unit the order was for: the id as given, even if no such unit exists.</param>
/// <param name="Order">
/// The order's type, such as <c>MoveTo</c>, not the record's culture-dependent text. Renaming an order record changes the
/// log format (ADR 0014).
/// </param>
/// <param name="Reason">Why it was rejected.</param>
/// <param name="Text">The rejection's message.</param>
public sealed record OrderRejected(double Time, string AgentId, string Order, OrderRejectionReason Reason, string Text)
    : SimEvent(Time, AgentId);

/// <summary>
/// An agent heard a shot. The event records where the shooter was; v0.1 agents do not yet act on it (only on what
/// they see).
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The listener.</param>
/// <param name="ShooterId">The shooter.</param>
/// <param name="ShooterPosition">Where the shooter was.</param>
/// <param name="WeaponClass">The class of the weapon, recognised by the sound (backlog 0004 S5a2, WS3).</param>
public sealed record ShotHeard(
    double Time, string AgentId, string ShooterId, Vec2 ShooterPosition, WeaponClass WeaponClass = WeaponClass.Rifle) : SimEvent(Time, AgentId);

/// <summary>An agent's health changed.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="Health">The new health.</param>
public sealed record HealthChanged(double Time, string AgentId, Health Health) : SimEvent(Time, AgentId);

/// <summary>
/// A hit wounded an agent or put it out of action: the hook for casualty care, which is not implemented yet.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The casualty.</param>
/// <param name="Position">Where it lies.</param>
/// <param name="Health">Its health after the hit.</param>
public sealed record CasualtyOccurred(double Time, string AgentId, Vec2 Position, Health Health) : SimEvent(Time, AgentId);

/// <summary>
/// An agent's fire pressure reached its suppression threshold, or its suppression changed between plain and heavy
/// (backlog 0003). It lasts until <see cref="SuppressionEnded"/>; when is not known in advance.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="Heavy">True if it is heavily suppressed: it does not fire at all.</param>
public sealed record SuppressionStarted(double Time, string AgentId, bool Heavy) : SimEvent(Time, AgentId);

/// <summary>An agent is no longer suppressed.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
public sealed record SuppressionEnded(double Time, string AgentId) : SimEvent(Time, AgentId);

/// <summary>An agent's posture changed.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="Posture">The new posture.</param>
public sealed record PostureChanged(double Time, string AgentId, Posture Posture) : SimEvent(Time, AgentId);

/// <summary>
/// An agent entered a stage of the immediate action drill under fire (backlog 0003); <see cref="ContactDrillStage.None"/>
/// when the drill ends.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="Stage">The new stage.</param>
public sealed record ContactDrillStageChanged(double Time, string AgentId, ContactDrillStage Stage) : SimEvent(Time, AgentId);

/// <summary>
/// An agent under fire reported contact to its leader (backlog 0003). From now on it waits for orders, until a new order
/// ends its drill.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="AttackerId">The enemy it reports.</param>
/// <param name="AttackerPosition">Where that enemy is.</param>
public sealed record ContactReported(double Time, string AgentId, string AttackerId, Vec2 AttackerPosition) : SimEvent(Time, AgentId)
{
    /// <summary>
    /// Where the agent believes that enemy is, which it reports (backlog 0015 B3.6); null in logs written before.
    /// </summary>
    public Vec2? Believed { get; init; }
}

/// <summary>A squad was formed (backlog 0004).</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad's leader.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Teams">Its team names, in formation order.</param>
/// <param name="TeamLeaderIds">Each team's leader, in team order.</param>
/// <param name="Formation">The formation it starts in (S2a).</param>
public sealed record SquadFormed(
    double Time, string AgentId, string SquadId, IReadOnlyList<string> Teams, IReadOnlyList<string> TeamLeaderIds,
    SquadFormation Formation = SquadFormation.File)
    : SimEvent(Time, AgentId);

/// <summary>
/// A squad's leader commanded a formation other than the one the squad was in (backlog 0004, S2a); members take it as the
/// command reaches them. A command for the formation the squad is already in logs no change.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The leader.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Formation">The new formation.</param>
public sealed record FormationChanged(double Time, string AgentId, string SquadId, SquadFormation Formation) : SimEvent(Time, AgentId);

/// <summary>
/// A squad's leader commanded its squad (backlog 0004), or a platoon leader its platoon (backlog 0025). Those it reaches
/// act on it later, each logging <see cref="CommandReceived"/>.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The leader.</param>
/// <param name="SquadId">The squad; null for a platoon's command.</param>
/// <param name="CommandId">Identifies the command in <see cref="CommandReceived"/>; unique in the run.</param>
/// <param name="Command">The command, in words.</param>
/// <param name="PlatoonId">The platoon, for a platoon leader's command; otherwise null. Older logs lack it.</param>
public sealed record CommandIssued(double Time, string AgentId, string? SquadId, int CommandId, string Command, string? PlatoonId = null)
    : SimEvent(Time, AgentId);

/// <summary>A squad member acted on a command: it reached the member and the member's reaction time passed.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The member.</param>
/// <param name="CommandId">The command (<see cref="CommandIssued.CommandId"/>).</param>
public sealed record CommandReceived(double Time, string AgentId, int CommandId) : SimEvent(Time, AgentId);

/// <summary>
/// A successor took command of a squad whose leader was out of action. (The leader's place is empty from the moment the
/// leader is out of action, which <see cref="HealthChanged"/> logs.)
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The new leader.</param>
/// <param name="SquadId">The squad.</param>
public sealed record LeaderChanged(double Time, string AgentId, string SquadId) : SimEvent(Time, AgentId);

/// <summary>A successor took over a team whose leader was out of action.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The new team leader.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Team">The team.</param>
public sealed record TeamLeaderChanged(double Time, string AgentId, string SquadId, string Team) : SimEvent(Time, AgentId);

/// <summary>An agent spotted an enemy (backlog 0004 S5a1): from now on it knows of it and may fire at it.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The observer.</param>
/// <param name="EnemyId">The enemy.</param>
/// <param name="EnemyPosition">Where the enemy is.</param>
public sealed record EnemySpotted(double Time, string AgentId, string EnemyId, Vec2 EnemyPosition) : SimEvent(Time, AgentId);

/// <summary>
/// An agent sees an enemy it has spotted somewhere else than it knew it (backlog 0006 A2c, ET1): it knows it there now.
/// Not a new contact.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The observer.</param>
/// <param name="EnemyId">The enemy.</param>
/// <param name="EnemyPosition">Where the enemy is.</param>
public sealed record EnemyTracked(double Time, string AgentId, string EnemyId, Vec2 EnemyPosition) : SimEvent(Time, AgentId);

/// <summary>
/// An agent has lost sight of an enemy it observed (backlog 0015 B2): its contact is last seen from now on, where it last
/// knew it, until it sees it again (<see cref="EnemyTracked"/>). Not logged with observation off.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The observer.</param>
/// <param name="EnemyId">The enemy.</param>
public sealed record ContactLost(double Time, string AgentId, string EnemyId) : SimEvent(Time, AgentId);

/// <summary>
/// An agent was fired upon by an enemy it does not observe (backlog 0015 B3): its contact of that enemy is set where it
/// believes the shooter. Not logged when the fire leaves a sighting in place (B4.14): the event means the contact was
/// set. The first shot gives the shooter's true position plus an error drawn for that shot, with the
/// starting radius; each later shot's guess is fused with the fired-upon contact already held, so
/// <paramref name="Believed"/> and the radius are the fused values (backlog 0015, sprint task 2a).
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent fired upon.</param>
/// <param name="EnemyId">The shooter.</param>
/// <param name="Believed">Where the agent believes the shooter is.</param>
/// <param name="Radius">How uncertain that is, in meters.</param>
public sealed record FiredUpon(double Time, string AgentId, string EnemyId, Vec2 Believed, double Radius) : SimEvent(Time, AgentId);

/// <summary>
/// An agent forgot its contact of an enemy (backlog 0015 B3): the contact aged past the forget radius, or the agent's
/// squad broke contact, or, with observation off, the enemy or the agent itself went out of action.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The agent.</param>
/// <param name="EnemyId">The enemy.</param>
public sealed record ContactForgotten(double Time, string AgentId, string EnemyId) : SimEvent(Time, AgentId);

/// <summary>
/// A squad member spoke a spot report (backlog 0004 S5a1): its own spotting, or a relay toward its leader. Squad mates in
/// range who did not know of the enemy log <see cref="SpotReceived"/>.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The member speaking.</param>
/// <param name="EnemyId">The enemy.</param>
/// <param name="EnemyPosition">Where the enemy was spotted.</param>
/// <param name="Method">How the report is passed on.</param>
public sealed record SpotReported(double Time, string AgentId, string EnemyId, Vec2 EnemyPosition, ReportMethod Method)
    : SimEvent(Time, AgentId);

/// <summary>
/// A squad member learned of an enemy from a squad mate's report, or from its leader when the squad moved on. Its contact
/// is set at the reported position, with the report's radius (backlog 0015 B4).
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The member who learned of it.</param>
/// <param name="ReporterId">Who told it.</param>
/// <param name="EnemyId">The enemy.</param>
/// <param name="EnemyPosition">Where the enemy was reported.</param>
public sealed record SpotReceived(double Time, string AgentId, string ReporterId, string EnemyId, Vec2 EnemyPosition)
    : SimEvent(Time, AgentId)
{
    /// <summary>How uncertain the reported position is, in meters (backlog 0015 B4); null in logs written before (0).</summary>
    public double? Radius { get; init; }

    /// <summary>Where the enemy truly was, for analysis (backlog 0015 B4); null in logs written before.</summary>
    public Vec2? Actual { get; init; }
}

/// <summary>A squad halted because its leader learned of an enemy (backlog 0004 S5a1).</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The leader.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="EnemyId">The enemy that halted it.</param>
public sealed record SquadHalted(double Time, string AgentId, string SquadId, string EnemyId) : SimEvent(Time, AgentId);

/// <summary>A halted squad moved on on its leader's <see cref="Orders.ResumeMovement"/> order (backlog 0004 S5a1).</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The leader.</param>
/// <param name="SquadId">The squad.</param>
public sealed record SquadResumed(double Time, string AgentId, string SquadId) : SimEvent(Time, AgentId);

/// <summary>
/// A squad member in contact tells its leader it cannot fire and found no firing position (backlog 0005): a member its
/// team leader, a team leader the squad leader. The leader hears it after the relay time.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The one who cannot fire.</param>
/// <param name="LeaderId">The leader it tells.</param>
public sealed record CannotFireReported(double Time, string AgentId, string LeaderId) : SimEvent(Time, AgentId);

/// <summary>A team leader asks the squad leader's permission to move its team to a firing position (backlog 0005).</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The team leader.</param>
/// <param name="Team">Its team.</param>
public sealed record TeamMoveRequested(double Time, string AgentId, string Team) : SimEvent(Time, AgentId);

/// <summary>A squad's advance by bounds ended (backlog 0006): the squad holds where it is and keeps firing.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad leader.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Reason">Why it ended.</param>
public sealed record AdvanceEnded(double Time, string AgentId, string SquadId, Squads.AdvanceEndReason Reason) : SimEvent(Time, AgentId);

/// <summary>
/// The squad leader answers a team leader's <see cref="TeamMoveRequested"/> (backlog 0005): granted when no other team of
/// the squad is moving and the squad has fire superiority.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad leader.</param>
/// <param name="Team">The team.</param>
/// <param name="Granted">True if the team may move.</param>
public sealed record TeamMoveAnswered(double Time, string AgentId, string Team, bool Granted) : SimEvent(Time, AgentId);

/// <summary>
/// A new squad leader that did not hear its predecessor's movement order asked the platoon leader for it (backlog 0004,
/// S2b).
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The new leader.</param>
/// <param name="SquadId">The squad.</param>
public sealed record OrderRequested(double Time, string AgentId, string SquadId) : SimEvent(Time, AgentId);

/// <summary>The platoon leader repeated the squad's movement order to its new leader (backlog 0004, S2b).</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The new leader.</param>
/// <param name="SquadId">The squad.</param>
public sealed record OrderRepeated(double Time, string AgentId, string SquadId) : SimEvent(Time, AgentId);

/// <summary>
/// The squad has deployed in its open line at the forest edge (backlog 0004, S2c): every able member stands in its spot.
/// Its leader asks to leave the forest on the same step.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad leader.</param>
/// <param name="SquadId">The squad.</param>
public sealed record EdgeDeployed(double Time, string AgentId, string SquadId) : SimEvent(Time, AgentId);

/// <summary>The squad leader's enemy estimate changed (backlog 0004 S5a2; see <see cref="Squads.EnemyEstimate"/>).</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad leader.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Fighters">The number of distinct enemies the leader knows of.</param>
/// <param name="HeavyMachineGun">True if the leader knows of a heavy machine gun.</param>
public sealed record EnemyEstimateChanged(double Time, string AgentId, string SquadId, int Fighters, bool HeavyMachineGun)
    : SimEvent(Time, AgentId);

/// <summary>One squad in a <see cref="WorldSnapshot"/>.</summary>
/// <param name="Id">The squad.</param>
/// <param name="LeaderId">Its leader, or null while the place is empty.</param>
/// <param name="TeamLeaderIds">Each team's leader in team order, null while the place is empty.</param>
/// <param name="Formation">The formation its leader commanded last.</param>
/// <param name="Halted">True while it is halted on a spotted enemy (backlog 0004 S5a1).</param>
public sealed record SquadSnapshot(
    string Id, string? LeaderId, IReadOnlyList<string?> TeamLeaderIds, SquadFormation Formation = SquadFormation.File,
    bool Halted = false);

/// <summary>An enemy an agent knows of, in a <see cref="WorldSnapshot"/> (backlog 0004 S5a1): its contact (backlog 0015 B2).</summary>
/// <param name="AgentId">The agent.</param>
/// <param name="EnemyId">The enemy.</param>
/// <param name="Position">Its last known position: where it was spotted or reported.</param>
public sealed record KnownEnemySnapshot(string AgentId, string EnemyId, Vec2 Position)
{
    /// <summary>Where the contact came from; null if not known.</summary>
    public Belief.ContactSource? Source { get; init; }

    /// <summary>When the contact was last refreshed, in simulated seconds; an observed contact's is now. Null if not known.</summary>
    public double? TimeSeconds { get; init; }

    /// <summary>How uncertain the position is, in meters; null if not known.</summary>
    public double? Radius { get; init; }

    /// <summary>The posture the agent believes the enemy in; null if unknown (backlog 0015 B3).</summary>
    public Combat.Posture? Posture { get; init; }
}

/// <summary>One agent in a <see cref="WorldSnapshot"/>.</summary>
/// <param name="Id">The agent.</param>
/// <param name="Position">Its position.</param>
/// <param name="Activity">What it is doing.</param>
/// <param name="Health">Its health.</param>
/// <param name="Posture">Its posture.</param>
/// <param name="Suppressed">True while it is suppressed.</param>
/// <param name="HeavilySuppressed">True while it is heavily suppressed.</param>
/// <param name="DrillStage">Its stage of the drill under fire.</param>
/// <param name="AwaitingOrders">True from its contact report until a new order.</param>
/// <param name="Side">A fighter's side; null for an agent that is not a fighter.</param>
public readonly record struct AgentSnapshot(
    string Id, Vec3 Position, UnitActivity Activity, Health Health = Health.Unhurt, Posture Posture = Posture.Standing,
    bool Suppressed = false, bool HeavilySuppressed = false, ContactDrillStage DrillStage = ContactDrillStage.None,
    bool AwaitingOrders = false, Side? Side = null);

/// <summary>Where an agent watches, in a <see cref="WorldSnapshot"/> (see <see cref="WatchChanged"/>).</summary>
/// <param name="AgentId">The agent.</param>
/// <param name="Direction">Its watch direction, a unit vector.</param>
/// <param name="Sectors">Its observation sectors, empty if it has none.</param>
/// <param name="WatchesAir">True if it also watches the air.</param>
/// <remarks>Record equality compares <paramref name="Sectors"/> by reference; compare them with <c>SequenceEqual</c>.</remarks>
public sealed record WatchSnapshot(string AgentId, Vec2 Direction, IReadOnlyList<Units.ObservationSector> Sectors, bool WatchesAir);

/// <summary>The state viewers show: every agent at one moment, ordered by id.</summary>
/// <param name="TimeSeconds">Simulated time.</param>
/// <param name="Agents">The agents, ordered by id.</param>
public sealed record WorldSnapshot(double TimeSeconds, IReadOnlyList<AgentSnapshot> Agents)
{
    /// <summary>Every squad and who leads it and its teams, ordered by id (backlog 0004).</summary>
    public IReadOnlyList<SquadSnapshot> Squads { get; init; } = [];

    /// <summary>Every enemy each agent knows of, ordered by agent and then enemy (backlog 0004 S5a1).</summary>
    public IReadOnlyList<KnownEnemySnapshot> KnownEnemies { get; init; } = [];

    /// <summary>Where every agent watches, ordered by agent.</summary>
    public IReadOnlyList<WatchSnapshot> Watches { get; init; } = [];
}
