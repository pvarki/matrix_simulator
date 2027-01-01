using Twin.Sim.Geometry;
using Twin.Sim.Orders;

namespace Twin.Sim.Decisions;

/// <summary>
/// The latest state of one squad as its leader reported it to the platoon leader (backlog 0024). Each part has the
/// simulation time at which the squad leader said it, which tells how old it is; <see cref="ReportedAt"/> is when the
/// last report arrived. A part that has not been reported is null, and so is its time.
/// </summary>
/// <remarks>
/// Two reports with equal parts can still compare as different: <see cref="SquadEnemyEstimate.ContactIds"/> is a list,
/// and records compare lists by reference. To see that a part has changed, compare its time.
/// </remarks>
/// <param name="SquadId">The squad.</param>
/// <param name="LeaderId">
/// The squad's leader, as last known to the platoon leader. It can be out of date: when a squad leader falls and a
/// successor takes over, this names the fallen one until the change is reported (backlog 0024, R8). So address an order to
/// <paramref name="SquadId"/> (<c>PlatoonOrder</c>, backlog 0025), never to this id, and do not take it as a sign that the
/// leader is in action.
/// </param>
public sealed record SquadReport(string SquadId, string LeaderId)
{
    /// <summary>Where the squad is: its leader's own position, local meters.</summary>
    public Vec2? Position { get; init; }

    /// <summary>When <see cref="Position"/> was said.</summary>
    public double? PositionAt { get; init; }

    /// <summary>The kind of contact the squad has with the enemy.</summary>
    public SquadContact? Contact { get; init; }

    /// <summary>
    /// The enemy as the squad leader estimates it. Also null when the squad reported that it has no enemy;
    /// <see cref="EnemyAt"/> tells that apart from no report.
    /// </summary>
    public SquadEnemyEstimate? Enemy { get; init; }

    /// <summary>When <see cref="Contact"/> and <see cref="Enemy"/> were said.</summary>
    public double? EnemyAt { get; init; }

    /// <summary>
    /// The id of the platoon leader's order that <see cref="Stage"/> is about; null if the squad acts on no order of the
    /// platoon leader's (only those have an id, backlog 0025).
    /// </summary>
    public int? OrderId { get; init; }

    /// <summary>The type name of that order, for example <c>TakeObjective</c>.</summary>
    public string? Task { get; init; }

    /// <summary>How far the squad is with its order.</summary>
    public SquadStage Stage { get; init; }

    /// <summary>When <see cref="Stage"/> was said.</summary>
    public double? StageAt { get; init; }

    /// <summary>The squad's own state: how many are fit, wounded and killed.</summary>
    public SquadStrength? Strength { get; init; }

    /// <summary>When <see cref="Strength"/> was said.</summary>
    public double? StrengthAt { get; init; }

    /// <summary>The squad's ammunition.</summary>
    public AmmunitionColour? Ammunition { get; init; }

    /// <summary>When <see cref="Ammunition"/> was said.</summary>
    public double? AmmunitionAt { get; init; }

    /// <summary>True if the squad leader estimates that the squad can carry out its task.</summary>
    public bool? CanCarryOut { get; init; }

    /// <summary>When <see cref="CanCarryOut"/> was said.</summary>
    public double? CanCarryOutAt { get; init; }

    /// <summary>When the squad's last report reached the platoon leader.</summary>
    public double? ReportedAt { get; init; }

    /// <summary>
    /// The last of the platoon leader's orders that the squad ended; the end of an order without an id is not kept here.
    /// Kept beside <see cref="Stage"/>, which a squad that starts its next order at once would overwrite before the
    /// platoon leader looks.
    /// </summary>
    public EndedOrder? LastEnded { get; init; }

    /// <summary>
    /// The last of the platoon leader's orders that the squad did not take up. It never became the squad's order, so it is
    /// in neither <see cref="Stage"/> nor <see cref="LastEnded"/>.
    /// </summary>
    public OrderNotTaken? LastNotTaken { get; init; }

    /// <summary>A squad the platoon leader has heard nothing from yet.</summary>
    /// <param name="squadId">The squad.</param>
    /// <param name="leaderId">Its leader.</param>
    /// <returns>A report with the stage <see cref="SquadStage.NoReport"/> and every part null.</returns>
    public static SquadReport NoReport(string squadId, string leaderId) => new(squadId, leaderId);
}

/// <summary>How far a squad is with its order, as it reported.</summary>
public enum SquadStage
{
    /// <summary>
    /// The squad has not reported a stage yet. It may have reported something else, such as a contact:
    /// <see cref="SquadReport.ReportedAt"/> tells whether it has reported at all.
    /// </summary>
    NoReport,

    /// <summary>The squad leader has taken up the order.</summary>
    Starting,

    /// <summary>The squad is carrying the order out.</summary>
    Underway,

    /// <summary>
    /// The squad finished the order; <see cref="SquadReport.LastEnded"/> says how. It may still hold the place the order
    /// sent it to.
    /// </summary>
    Done,

    /// <summary>
    /// The squad broke the order off before finishing it, for example a strike on an enemy that turned out too strong;
    /// <see cref="SquadReport.LastEnded"/> says why.
    /// </summary>
    Interrupted,

    /// <summary>The squad has halted on an enemy. The order still stands.</summary>
    Halted,

    /// <summary>The squad holds level with an enemy too strong for it. The order still stands.</summary>
    HoldsLevel,

    /// <summary>The squad cannot move.</summary>
    CannotMove,
}

/// <summary>The kind of contact a squad has with the enemy, as in a situation report.</summary>
public enum SquadContact
{
    /// <summary>No contact.</summary>
    None,

    /// <summary>The squad observes the enemy without a fight.</summary>
    Reconnaissance,

    /// <summary>The squad is in a fight.</summary>
    Combat,
}

/// <summary>A squad's ammunition as a share of the standard load, as in a situation report.</summary>
public enum AmmunitionColour
{
    /// <summary>Over 80 %.</summary>
    Green,

    /// <summary>Over 50 %.</summary>
    Yellow,

    /// <summary>Over 10 %.</summary>
    Red,

    /// <summary>10 % or less.</summary>
    Black,
}

/// <summary>The squad's own state.</summary>
/// <param name="Fit">Members fit to fight.</param>
/// <param name="Wounded">Wounded members.</param>
/// <param name="Killed">Killed members.</param>
public sealed record SquadStrength(int Fit, int Wounded, int Killed);

/// <summary>A squad leader's estimate of the enemy its squad has met. An estimate, not an observed fact.</summary>
/// <param name="Fighters">How many enemies it knows of.</param>
/// <param name="HeavyMachineGun">True if it knows of a heavy machine gun.</param>
/// <param name="Strong">True if it judges the enemy too strong for its squad.</param>
/// <param name="ContactIds">
/// The enemies the estimate is about, by the ids of the platoon leader's <see cref="IAgentView.Contacts"/>, ordered by id.
/// </param>
public sealed record SquadEnemyEstimate(int Fighters, bool HeavyMachineGun, bool Strong, IReadOnlyList<string> ContactIds);

/// <summary>An order a squad has ended.</summary>
/// <param name="OrderId">The id of the platoon leader's order.</param>
/// <param name="End">How it ended.</param>
/// <param name="SaidAt">When the squad leader said so.</param>
/// <param name="ReportedAt">When the report reached the platoon leader.</param>
public sealed record EndedOrder(int OrderId, OrderEnd End, double SaidAt, double ReportedAt);

/// <summary>An order a squad did not take up (backlog 0025), so it had no effect.</summary>
/// <param name="OrderId">The id of the platoon leader's order.</param>
/// <param name="Reason">Why the squad did not take it up.</param>
/// <param name="Rejection">Why the order was rejected, if it was <see cref="OrderNotTakenReason.Refused"/>; otherwise null.</param>
/// <param name="SaidAt">When the squad said so.</param>
/// <param name="ReportedAt">When the report reached the platoon leader.</param>
public sealed record OrderNotTaken(
    int OrderId, OrderNotTakenReason Reason, OrderRejectionReason? Rejection, double SaidAt, double ReportedAt);

/// <summary>Why a squad did not take up an order.</summary>
public enum OrderNotTakenReason
{
    /// <summary>The squad could not take the order when it arrived, or when it was to take effect after a wait.</summary>
    Refused,

    /// <summary>The order waited for a drill under fire to end, and its time limit ran out.</summary>
    WaitTimedOut,

    /// <summary>A mission order from a person or a scenario file cancelled it while it waited.</summary>
    CancelledByPerson,
}

/// <summary>How a squad's order ended.</summary>
public enum OrderEnd
{
    /// <summary>The squad arrived where a movement order sent it.</summary>
    Arrived,

    /// <summary>The squad holds its objective.</summary>
    ObjectiveHeld,

    /// <summary>The squad came within assault distance of the enemy.</summary>
    AssaultDistance,

    /// <summary>Every enemy the squad leader knew of is out of action.</summary>
    EnemyDefeated,

    /// <summary>The enemy turned out too strong; the squad stopped and holds.</summary>
    EnemyStrong,

    /// <summary>The squad broke contact.</summary>
    ContactBroken,

    /// <summary>Another order replaced it.</summary>
    NewOrder,
}
