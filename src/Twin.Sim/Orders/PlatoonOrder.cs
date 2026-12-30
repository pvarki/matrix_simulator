using Twin.Sim.Radio;

namespace Twin.Sim.Orders;

/// <summary>
/// An order from a platoon leader to one of its squads (backlog 0025), sent with <see cref="Simulation.TrySendOrder"/>. It
/// is for the squad and not for its leader: whoever leads the squad when it arrives carries it out.
/// </summary>
/// <param name="SquadId">The squad the order is for.</param>
/// <param name="Order">What the squad is to do: one of today's squad orders, not a squad leader's own fire command and not
/// an order for one fighter.</param>
public sealed record PlatoonOrder(string SquadId, Order Order)
{
    /// <summary>True if a platoon leader may give <paramref name="order"/>. A new order is left out until it is added here.</summary>
    internal static bool MayGive(Order order) => order is
        MoveTo or MoveThroughCorridor or TakeObjective or Attack or Defend or DefendArea or Reconnoitre or BreakContact or
        ResumeMovement or Stop or SetSquadFormation or SetSquadPosture;

    /// <summary>
    /// True if <paramref name="order"/> gives a squad a new mission or stops it, so that it ends the squad's defence of an
    /// area (ADR 0017, P15). Such an order also replaces a waiting one (backlog 0025).
    /// </summary>
    internal static bool IsMission(Order order) => order is
        MoveTo or MoveThroughCorridor or Stop or Watch or TakeObjective or Defend or Attack or Reconnoitre or BreakContact or
        DefendArea;

    /// <summary>
    /// True if <paramref name="order"/> is a mission that is itself a movement: it stands beside a newer
    /// <see cref="ResumeMovement"/>, which would end any other mission (backlog 0025).
    /// </summary>
    internal static bool IsMovement(Order order) => order is MoveTo or MoveThroughCorridor or Reconnoitre;
}

/// <summary>Why an order was not sent (backlog 0025). That a squad cannot take an order shows only when it arrives.</summary>
public enum SendOrderRejectionReason
{
    /// <summary>No squad has the id.</summary>
    UnknownSquad,

    /// <summary>The order is not one a platoon leader gives a squad.</summary>
    NotAPlatoonOrder,
}

/// <summary>Why an order was not sent, returned by <see cref="Simulation.TrySendOrder"/>.</summary>
/// <param name="Reason">Why it was rejected.</param>
/// <param name="Text">The rejection as a sentence.</param>
public sealed record SendOrderRejection(SendOrderRejectionReason Reason, string Text);

/// <summary>What <see cref="Simulation.TrySendOrder"/> returns: the order's id, or one reason why it was not sent.</summary>
/// <param name="OrderId">The order's id, unique in the run, counting from 1; null if it was not sent.</param>
/// <param name="Rejection">Why the order itself was rejected; otherwise null.</param>
/// <param name="Refusal">Why the radio net refused the message; otherwise null.</param>
public sealed record SendOrderResult(int? OrderId, SendOrderRejection? Rejection, TransmitRefusal? Refusal);

/// <summary>
/// A squad's answer over the net that it cannot take an order (backlog 0025): the payload of the message the platoon
/// leader receives.
/// </summary>
/// <param name="OrderId">The order.</param>
/// <param name="SquadId">The squad that refused it.</param>
/// <param name="Reason">Why the squad cannot take it.</param>
/// <param name="Text">The reason as a sentence.</param>
public sealed record OrderRefusal(int OrderId, string SquadId, OrderRejectionReason Reason, string Text)
{
    /// <summary>Adds the refusal to the state hash (docs/adr/0005).</summary>
    internal void AddTo(StateHasher hash)
    {
        hash.Add(OrderId);
        hash.Add(SquadId);
        hash.Add((long)Reason);
        hash.Add(Text);
    }
}

/// <summary>Why an order that waited at its squad lapsed (backlog 0025).</summary>
public enum OrderLapseReason
{
    /// <summary>
    /// The drill under fire, or the squad's time without a leader, went on past the wait's time limit
    /// (<see cref="Squads.SquadDoctrine.PlatoonOrderWaitSeconds"/>).
    /// </summary>
    WaitTimedOut,

    /// <summary>A person or a scenario file gave the squad a mission order, a stop or <see cref="ResumeMovement"/>.</summary>
    CancelledByPerson,
}

/// <summary>
/// A squad's message over the net that an order it had received lapsed while it waited there (backlog 0025): the
/// payload of the message the platoon leader receives.
/// </summary>
/// <param name="OrderId">The order.</param>
/// <param name="SquadId">The squad it waited at.</param>
/// <param name="Reason">Why it lapsed.</param>
public sealed record OrderLapse(int OrderId, string SquadId, OrderLapseReason Reason);
