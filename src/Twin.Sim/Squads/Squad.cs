using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;

namespace Twin.Sim.Squads;

/// <summary>
/// A squad in the simulation (backlog 0004): its members, who leads it and each of its teams now, and how it moves.
/// Formed with <see cref="Simulation.AddSquad"/>; <see cref="Systems.SquadSystem"/> carries commands through it and fills a
/// leader's place when the leader is out of action; <see cref="Systems.SquadCohesionSystem"/> and
/// <see cref="Systems.SquadFollowSystem"/> move it behind its leader.
/// </summary>
public sealed class Squad
{
    private readonly SortedDictionary<string, SquadMember> _members = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, SquadFormation> _memberFormations = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _detached = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _knowsOrder = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _refused = new(StringComparer.Ordinal);
    private readonly List<Corridors.CrossingPermit> _permits = [];
    private readonly string?[] _teamLeaders;

    internal Squad(SquadDefinition definition, string leaderId, IReadOnlyList<string> teamLeaderIds)
    {
        Definition = definition with { Teams = [.. definition.Teams], Members = [.. definition.Members] };
        Id = definition.Id;
        Teams = Definition.Teams;
        Members = Definition.Members;
        Formation = definition.Formation;
        foreach (var member in Members)
        {
            _members.Add(member.UnitId, member);
            _memberFormations.Add(member.UnitId, definition.Formation);
        }

        LeaderId = leaderId;
        _teamLeaders = [.. teamLeaderIds];
        TeamTakeovers = new Takeover?[Teams.Count];
    }

    /// <summary>
    /// The squad leader's picture of the enemy (backlog 0004 S5a2): what the current leader knows, updated every step;
    /// <see cref="EnemyEstimate.None"/> while the leader's place is empty, and not kept with
    /// <see cref="ObservationRules.Off"/>.
    /// </summary>
    public EnemyEstimate EnemyEstimate { get; internal set; } = EnemyEstimate.None;

    /// <summary>
    /// What the leader knew of the enemy of the last contact the squad broke (backlog 0006 A2e2, BC4b): that enemy's last
    /// known positions, its fighters and whether it had a heavy machine gun. The leader cannot tell one enemy fighter from
    /// another: it takes a new enemy for that one by the direction it comes from (<see cref="AdvanceRules.SameEnemyDegrees"/>),
    /// and then judges it by what it knew. Null until the squad breaks contact.
    /// </summary>
    internal BrokenContact? LastBrokenContact { get; set; }

    /// <summary>What the leader knew of the enemy of a contact the squad broke (see <see cref="LastBrokenContact"/>).</summary>
    /// <param name="Positions">That enemy's last known positions, as the squad knew them.</param>
    /// <param name="Fighters">Its fighters, by the leader's estimate.</param>
    /// <param name="HeavyMachineGun">True if the squad knew of a heavy machine gun among them.</param>
    internal sealed record BrokenContact(IReadOnlyList<Vec2> Positions, int Fighters, bool HeavyMachineGun)
    {
        /// <summary>The middle of <see cref="Positions"/>.</summary>
        public Vec2 Middle => new(Positions.Average(p => p.X), Positions.Average(p => p.Y));
    }

    /// <summary>The squad's front as its leader last distributed fire over it (backlog 0004 S5b); null when there is none.</summary>
    public FireArea? Front { get; internal set; }

    /// <summary>When the leader distributes fire on its own, having learned of a new enemy (S5b); null if not due.</summary>
    internal double? FireCommandDue { get; set; }

    /// <summary>
    /// The squad's defence of an area (backlog 0009): the platoon leader's <see cref="Orders.DefendArea"/> and, once the
    /// leader has placed the squad, the teams' slices. Null when the squad has no such order.
    /// </summary>
    internal SquadDefence? Defence { get; set; }

    /// <summary>The formation the squad's leader has commanded last (members change to it as the command reaches them).</summary>
    public SquadFormation Formation { get; internal set; }

    /// <summary>
    /// True from the moment the leader learns of an enemy it did not know of until it is ordered
    /// <see cref="ResumeMovement"/> (backlog 0004 S5a1): the squad stands still, crouching, its movement order suspended.
    /// </summary>
    public bool IsHalted { get; internal set; }

    /// <summary>The leader's movement order suspended by the halt; taken up again on <see cref="ResumeMovement"/>.</summary>
    internal Order? SuspendedOrder { get; set; }

    /// <summary>Enemies the squad has halted for, or moved on knowing of: they do not halt it again.</summary>
    internal SortedSet<string> HaltedFor { get; } = new(StringComparer.Ordinal);

    /// <summary>Spot reports and relays about to be spoken, in the order they were scheduled.</summary>
    internal List<SpotReport> PendingReports { get; } = [];

    /// <summary>The definition the squad was formed from.</summary>
    internal SquadDefinition Definition { get; }

    /// <summary>True once the leader has had a movement order: from then on the members follow it in their slots.</summary>
    internal bool MovementStarted { get; set; }

    /// <summary>True while the leader waits for its squad (S2e: too few in place to move off, or a member too far behind).</summary>
    internal bool LeaderHeld { get; set; }

    /// <summary>
    /// True from when the leader stands without a movement order until it has moved off on the next one: its first move
    /// waits for <see cref="SquadDoctrine.MoveOffShare"/> of the squad to be in place (S2e).
    /// </summary>
    internal bool MovingOff { get; set; } = true;

    /// <summary>
    /// S2a's halt-and-regroup state for a leader without its own movement order (moved by another rule): true from the
    /// tick a member was beyond the straggler distance, or a casualty held it, until every member is back in place.
    /// Starts false when the leader loses its own order, so a hold under S2e's rules does not carry over.
    /// </summary>
    internal bool RegroupHeld { get; set; }

    /// <summary>The path the leader has walked since the squad started moving, oldest first.</summary>
    internal List<Vec2> LeaderTrail { get; } = [];

    /// <summary>
    /// The squad's formation tables as SquadSlots last made them, by formation, with the corridor and doctrine each was made
    /// for: a table depends on nothing else but the squad's fixed definition. Looked up, never iterated.
    /// </summary>
    internal SortedDictionary<SquadFormation, Systems.FormationTable> FormationTables { get; } = [];

    /// <summary>
    /// The layout <see cref="Systems.SquadFollowSystem"/> made for the squad this step, with the squad's corridor and number
    /// of permits it was made with, for <see cref="Systems.SquadCohesionSystem"/> to use again in the same step while those
    /// still hold. The follow system sets or clears it for every squad on every step, before cohesion runs.
    /// </summary>
    internal (Corridors.Corridor? Corridor, int Permits, Systems.SquadLayout Layout)? FollowLayout { get; set; }

    /// <summary>The leader the trail belongs to; a new leader starts a new trail.</summary>
    internal string? TrailLeaderId { get; set; }

    /// <summary>The corridor of the leader's current or last corridor order; null after a plain move order.</summary>
    internal Corridors.Corridor? Corridor { get; set; }

    /// <summary>
    /// The squad's permits to cross hard boundaries (backlog 0004, S2b): each granted to the leader, for itself or for a
    /// member, with its radius widened by the formation's half-width when it was asked for, so the squad crosses in
    /// formation. A permit to leave the forest has an infinite radius: it covers every forest edge for the rest of the
    /// order (decided 2026-11-19). Even so, no slot is put outside the forest sideways (see SquadSlots.TuckIn).
    /// </summary>
    public IReadOnlyList<Corridors.CrossingPermit> Permits => _permits.AsReadOnly();

    /// <summary>The squad's movement order, as its leader last got it; null when there is none or it is done.</summary>
    internal Order? MovementOrder { get; private set; }

    /// <summary>When a new leader asked the platoon leader to repeat the movement order; null if it has not.</summary>
    internal double? OrderRequestedAt { get; set; }

    /// <summary>A member's request to cross a boundary, on its way through the leader to the platoon leader.</summary>
    internal MemberRequest? PendingRequest { get; set; }

    /// <summary>
    /// The squad's last open line at the forest edge (S2c). Members stand to it only while its leader's corridor order is
    /// deployed there (see <see cref="Systems.CorridorProgress.Deployment"/>).
    /// </summary>
    internal EdgeLine? EdgeDeployment { get; set; }

    /// <summary>
    /// True once <paramref name="unitId"/> has heard the squad's current movement order: the leader that got it, and every
    /// member that has acted on its brief (backlog 0004, S2b).
    /// </summary>
    public bool KnowsOrder(string unitId) => _knowsOrder.Contains(unitId);

    /// <summary>The leader got a movement order: it alone knows it until its brief reaches the members.</summary>
    internal void NewMovementOrder(Order order, string leaderId)
    {
        MovementOrder = order;
        OrderRequestedAt = null;
        _knowsOrder.Clear();
        _knowsOrder.Add(leaderId);
    }

    /// <summary>
    /// A genuinely new order from the platoon leader: the permits, refusals and any request of the old one lapse (a
    /// successor carrying the old order on keeps them).
    /// </summary>
    internal void StartAfresh()
    {
        _permits.Clear();
        _refused.Clear();
        PendingRequest = null;
        EdgeDeployment = null;
    }

    internal void ClearMovementOrder()
    {
        MovementOrder = null;
        OrderRequestedAt = null;
        _knowsOrder.Clear();
    }

    internal void Heard(string unitId, Order order)
    {
        if (ReferenceEquals(order, MovementOrder))
        {
            _knowsOrder.Add(unitId);
        }
    }

    /// <summary>
    /// Adds a permit. A permit to leave the forest covers every member's every forest-edge crossing for the rest of the order,
    /// anywhere in the corridor (decided 2026-11-19); a drawn boundary's keeps its radius.
    /// </summary>
    /// <returns>The permit as stored.</returns>
    internal Corridors.CrossingPermit AddPermit(Corridors.CrossingPermit permit)
    {
        var stored = permit.BoundaryId == Corridors.HardBoundary.ForestEdgeId ? permit with { Radius = double.PositiveInfinity } : permit;
        _permits.Add(stored);
        return stored;
    }

    /// <summary>True if the squad was refused a member's crossing of the boundary under this order: no one asks again.</summary>
    internal bool WasRefused(string boundaryId) => _refused.Contains(boundaryId);

    internal void Refuse(string boundaryId) => _refused.Add(boundaryId);

    /// <summary>The boundaries refused under this order, in order (for the state hash).</summary>
    internal IEnumerable<string> Refusals => _refused;

    /// <summary>The members that know the squad's movement order, in order (for the state hash).</summary>
    internal IEnumerable<string> Knowing => _knowsOrder;

    /// <summary>The formation <paramref name="unitId"/> moves in: the last formation command it has acted on.</summary>
    /// <exception cref="KeyNotFoundException">The agent is not in this squad.</exception>
    public SquadFormation FormationOf(string unitId) =>
        _memberFormations.TryGetValue(unitId, out var formation) ? formation : throw new KeyNotFoundException($"'{unitId}' is not in squad '{Id}'.");

    /// <summary>
    /// True if <paramref name="unitId"/> is a member that follows the squad's movement; false for a member detached by any
    /// order given straight to it (until it is ordered to rejoin) and for an agent outside the squad.
    /// </summary>
    public bool IsFollowing(string unitId) => _members.ContainsKey(unitId) && !_detached.Contains(unitId);

    internal void SetMemberFormation(string unitId, SquadFormation formation) => _memberFormations[unitId] = formation;

    internal void Detach(string unitId) => _detached.Add(unitId);

    internal void Rejoin(string unitId) => _detached.Remove(unitId);

    /// <summary>The squad's id.</summary>
    public string Id { get; }

    /// <summary>The agent leading the squad now, or null while its place is empty (until a successor takes over).</summary>
    public string? LeaderId { get; internal set; }

    /// <summary>The team names.</summary>
    public IReadOnlyList<string> Teams { get; }

    /// <summary>The members, in squad order.</summary>
    public IReadOnlyList<SquadMember> Members { get; }

    /// <summary>Who leads each team now, in team order; null for a team whose leader's place is empty.</summary>
    public IReadOnlyList<string?> TeamLeaderIds => _teamLeaders;

    /// <summary>The successor waiting to take command, if the leader's place is empty.</summary>
    internal Takeover? LeaderTakeover { get; set; }

    /// <summary>The successor waiting to take over each team, in team order.</summary>
    internal Takeover?[] TeamTakeovers { get; }

    /// <summary>Commands on their way to members, in the order they were scheduled.</summary>
    internal List<Delivery> Deliveries { get; } = [];

    /// <summary>Each team's firing-position decisions in contact, by team name (backlog 0005).</summary>
    internal SortedDictionary<string, TeamFiringState> TeamFiring { get; } = new(StringComparer.Ordinal);

    /// <summary>The squad's advance by bounds toward an objective (backlog 0006); null when it is not advancing.</summary>
    internal SquadAdvance? Advance { get; set; }

    /// <summary>
    /// When the leader decides whether to strike a weak enemy on its own (backlog 0006 A2): its reaction time after it last
    /// learned of a new enemy; null when no decision is due.
    /// </summary>
    internal double? StrikeDecisionAt { get; set; }

    /// <summary>
    /// True while the squad holds or defends (backlog 0006 A2, AW8–AW10): a platoon leader's `Stop`, `Watch` or `Defend`
    /// stands, or the squad holds after an advance (a held objective is defended). The leader does not strike on its own
    /// until a mission on the move (`MoveTo`, `MoveThroughCorridor`, `ResumeMovement`, `TakeObjective`, `Attack`).
    /// </summary>
    internal bool HoldsOnOrder { get; set; }

    /// <summary>
    /// True while the platoon leader's <see cref="Orders.Reconnoitre"/> stands (backlog 0006 A2d, RC1): an enemy the squad
    /// meets starts a reconnaissance contact (RC2). Ended by the platoon leader's next order other than a posture,
    /// formation or fire command or <see cref="Orders.ResumeMovement"/>.
    /// </summary>
    internal bool Quiet { get; set; }

    /// <summary>
    /// True once the squad, reconnoitring, has been fired on (backlog 0006 A2d, RC2b): the reconnaissance contact became a
    /// contact, and its members fight returning fire whatever their rules of engagement (Q12), until the platoon leader's
    /// next order other than a posture, formation or fire command or <see cref="Orders.ResumeMovement"/>.
    /// </summary>
    internal bool FiredOn { get; set; }

    /// <summary>
    /// True from a movement order given in contact whose way to its destination lies 90° or more off the bearing to the
    /// middle of the enemies the leader knows of (a move back, backlog 0006 A2e, BC7) until the leader's decision on it: the
    /// leader does not strike, and the squad goes back by bounds, never toward the enemy.
    /// </summary>
    internal bool MovingBack { get; set; }

    /// <summary>
    /// When the leader in a reconnaissance contact gives its teams their watch by direction (RC3): its reaction time after
    /// it learned of a new enemy; null when none is due.
    /// </summary>
    internal double? WatchAssignmentDue { get; set; }

    /// <summary>A member's role and team. (Its experience is its own as a fighter: <see cref="Combat.Combatant.Experience"/>.)</summary>
    /// <exception cref="KeyNotFoundException">The agent is not in this squad.</exception>
    public SquadMember Member(string unitId) =>
        _members.TryGetValue(unitId, out var member) ? member : throw new KeyNotFoundException($"'{unitId}' is not in squad '{Id}'.");

    /// <summary>True if the agent is in this squad.</summary>
    public bool Contains(string unitId) => _members.ContainsKey(unitId);

    /// <summary>The agent leading <paramref name="team"/> now, or null while its place is empty.</summary>
    /// <exception cref="KeyNotFoundException">The squad has no such team.</exception>
    public string? TeamLeaderId(string team) => _teamLeaders[TeamIndex(team)];

    internal int TeamIndex(string team)
    {
        for (var i = 0; i < Teams.Count; i++)
        {
            if (string.Equals(Teams[i], team, StringComparison.Ordinal))
            {
                return i;
            }
        }

        throw new KeyNotFoundException($"Squad '{Id}' has no team '{team}'.");
    }

    internal void SetTeamLeader(int team, string? unitId) => _teamLeaders[team] = unitId;

    /// <summary>
    /// Adds every mutable field to the state hash. The definition, teams and members are configuration and left out;
    /// <c>_detached</c> goes in through <see cref="IsFollowing"/>. A new mutable field belongs here.
    /// </summary>
    internal void AddTo(StateHasher hash)
    {
        hash.Add(Id);
        hash.Add(LeaderId);
        hash.AddAll(_teamLeaders, hash.Add);
        hash.Add((long)Formation);
        hash.Add(LeaderHeld);
        hash.Add(MovingOff);
        hash.Add(RegroupHeld);
        hash.Add(MovementStarted);
        hash.AddAll(LeaderTrail, hash.Add);
        hash.Add(TrailLeaderId);
        hash.Add(Corridor is not null);
        Corridor?.AddTo(hash);
        hash.Add(IsHalted);
        hash.Add(SuspendedOrder);
        hash.AddAll(PendingReports, report =>
        {
            hash.Add(report.ReporterId);
            hash.Add(report.EnemyId);
            hash.Add(report.EnemyPosition);
            hash.Add(report.Due);
            hash.Add(report.IsRelay);
            hash.Add((long?)report.Class);
            hash.Add(report.Radius);
            hash.Add(report.NewsAt);
            hash.Add((long)report.Kind);
        });
        hash.Add(EnemyEstimate.Fighters);
        hash.Add(EnemyEstimate.HeavyMachineGun);
        hash.Add(LastBrokenContact is not null);
        if (LastBrokenContact is { } broken)
        {
            hash.AddAll(broken.Positions, hash.Add);
            hash.Add(broken.Fighters);
            hash.Add(broken.HeavyMachineGun);
        }
        hash.Add(Front is not null);
        Front?.AddTo(hash);
        hash.Add(FireCommandDue);
        hash.AddAll(HaltedFor, hash.Add);
        hash.AddAll(Members, member =>
        {
            hash.Add((long)FormationOf(member.UnitId));
            hash.Add(IsFollowing(member.UnitId));
        });
        hash.AddAll(_permits, permit =>
        {
            hash.Add(permit.BoundaryId);
            hash.Add(permit.At);
            hash.Add(permit.Radius);
        });
        hash.AddAll(_knowsOrder, hash.Add);
        hash.AddAll(_refused, hash.Add);
        hash.Add(MovementOrder);
        hash.Add(OrderRequestedAt);
        hash.Add(PendingRequest is not null);
        if (PendingRequest is { } request)
        {
            hash.Add(request.UnitId);
            hash.Add(request.BoundaryId);
            hash.Add(request.At);
            hash.Add(request.AskedAt);
            hash.Add(request.LeaderAskedAt);
            hash.Add(request.HalfWidth);
        }

        hash.Add(EdgeDeployment is not null);
        EdgeDeployment?.AddTo(hash);
        hash.AddAll(Deliveries, delivery =>
        {
            hash.Add(delivery.UnitId);
            hash.Add(delivery.CommandId);
            hash.Add(delivery.Command);
            hash.Add(delivery.Due);
            hash.AddAll(delivery.RelayTo, hash.Add);
        });
        hash.AddAll(TeamFiring, entry =>
        {
            hash.Add(entry.Key);
            hash.Add(entry.Value.DecideAt);
            hash.Add(entry.Value.AnswerAt);
            hash.Add(entry.Value.MoveAt);
            hash.Add(entry.Value.SquadLeaderSearchAt);
            hash.Add(entry.Value.Move);
            hash.Add(entry.Value.Exhausted);
        });
        hash.Add(StrikeDecisionAt);
        hash.Add(HoldsOnOrder);
        hash.Add(Quiet);
        hash.Add(FiredOn);
        hash.Add(MovingBack);
        hash.Add(WatchAssignmentDue);
        hash.Add(Defence is not null);
        Defence?.AddTo(hash);
        hash.Add(Advance is not null);
        Advance?.AddTo(hash);
        hash.AddAll(TeamTakeovers, takeover => AddTakeover(hash, takeover));
        AddTakeover(hash, LeaderTakeover);
    }

    private static void AddTakeover(StateHasher hash, Takeover? takeover)
    {
        hash.Add(takeover is not null);
        if (takeover is not null)
        {
            hash.Add(takeover.UnitId);
            hash.Add(takeover.Due);
        }
    }

    /// <summary>
    /// A member asked to cross <paramref name="BoundaryId"/> at <paramref name="At"/>; the leader passes it on after the
    /// relay time (<paramref name="LeaderAskedAt"/> once it has).
    /// </summary>
    internal sealed record MemberRequest(
        string UnitId, string BoundaryId, Vec2 At, double AskedAt, double? LeaderAskedAt = null, double HalfWidth = 0);

    /// <summary>A successor and when it takes over.</summary>
    internal sealed record Takeover(string UnitId, double Due);

    /// <summary>
    /// A command that reaches <paramref name="UnitId"/> at <paramref name="Due"/>. A team leader's delivery carries the
    /// members it passes the command on to (<paramref name="RelayTo"/>).
    /// </summary>
    internal sealed record Delivery(string UnitId, int CommandId, Order Command, double Due, IReadOnlyList<string> RelayTo);

    /// <summary>
    /// <paramref name="ReporterId"/> speaks a report of <paramref name="EnemyId"/> at <paramref name="Due"/>: its own
    /// spotting or contact, said from where it believes the enemy when it speaks (backlog 0015 B4), or a relay toward the
    /// leader (<paramref name="IsRelay"/>). A relay that has only heard repeats word for word what was said:
    /// <paramref name="EnemyPosition"/>, <paramref name="Radius"/> uncertain, with news from <paramref name="NewsAt"/>
    /// (when the speaker's belief was set), and keeps <paramref name="Kind"/>; a relay that sees or has seen the enemy
    /// says its own sighting instead (B4.3). <paramref name="Kind"/> says what the report rests on, a sighting or a guess
    /// from fire (B4.13).
    /// </summary>
    internal sealed record SpotReport(
        string ReporterId, string EnemyId, Vec2 EnemyPosition, double Due, bool IsRelay, WeaponClass? Class = null,
        double Radius = 0, double NewsAt = 0, Belief.ReportKind Kind = Belief.ReportKind.Sighting);
}

/// <summary>
/// The squad leader's picture of the enemy (backlog 0004 S5a2), built only from what it knows: <paramref name="Fighters"/>,
/// the number of distinct enemies it knows of (spotted itself, or from spot and contact reports), and
/// <paramref name="HeavyMachineGun"/>, true once it has heard a heavy machine gun or been told of one. Enemies out of
/// action are not taken off yet, and a strong fortification (the other reinforcing factor) has no model yet.
/// </summary>
/// <param name="Fighters">Distinct enemies the leader knows of.</param>
/// <param name="HeavyMachineGun">True if the leader knows of a heavy machine gun.</param>
public sealed record EnemyEstimate(int Fighters, bool HeavyMachineGun)
{
    /// <summary>Nothing known of the enemy.</summary>
    public static EnemyEstimate None { get; } = new(0, false);
}
