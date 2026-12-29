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
