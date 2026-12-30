using Twin.Sim.Events;
using Twin.Sim.Radio;

namespace Twin.Sim.Orders;

/// <summary>
/// The platoon leaders' orders between sending and taking effect (backlog 0025): gives an order its id, hands it to the
/// radio net, and gives it to the squad when one of the squad's radios has received it. An order is validated on arrival;
/// one the squad cannot take is refused, and the refusal goes back over the net.
/// </summary>
internal sealed class PlatoonOrderTraffic
{
    // The orders that have reached their squad: another radio of the squad can hear the same order, now or later.
    private readonly SortedSet<int> _arrived = [];
    private int _lastOrderId;

    /// <summary>Sends an order; see <see cref="Simulation.TrySendOrder"/>.</summary>
    public SendOrderResult Send(Simulation simulation, string senderId, PlatoonOrder order)
    {
        if (!simulation.HasSquad(order.SquadId))
        {
            return Rejected(SendOrderRejectionReason.UnknownSquad, $"No squad with id '{order.SquadId}'.");
        }

        var type = order.Order.GetType().Name;
        if (!PlatoonOrder.MayGive(order.Order))
        {
            return Rejected(SendOrderRejectionReason.NotAPlatoonOrder, $"{type} is not an order a platoon leader gives a squad.");
        }

        var sent = new SentOrder(_lastOrderId + 1, senderId, order);
        if (simulation.TryTransmit(senderId, MessageKind.Order, sent).Refusal is { } refusal)
        {
            return new SendOrderResult(null, null, refusal);
        }

        _lastOrderId = sent.Id;
        simulation.Log(new PlatoonOrderSent(simulation.TimeSeconds, senderId, sent.Id, order.SquadId, type));
        return new SendOrderResult(sent.Id, null, null);
    }

    /// <summary>
    /// <paramref name="listenerId"/>'s radio has received <paramref name="message"/>. If it is an order for the listener's
    /// squad that has not reached the squad yet, the squad's leader gets it: it takes effect on the next tick, as an order
    /// given with <see cref="Simulation.Issue"/> now would, or is refused. While the leader's place is empty nobody gets
    /// it and it is lost (backlog 0025: what happens then is settled with the other waits).
    /// </summary>
    public void Receive(Simulation simulation, string listenerId, RadioMessage message)
    {
        if (message.Payload is not SentOrder sent || simulation.SquadOf(listenerId) is not { } squad ||
            squad.Id != sent.Order.SquadId || squad.LeaderId is not { } leaderId || !_arrived.Add(sent.Id))
        {
            return;
        }

        var order = sent.Order.Order;
        simulation.Log(new PlatoonOrderArrived(
            simulation.TimeSeconds, leaderId, sent.Id, squad.Id, sent.SenderId, order.GetType().Name));
        if (OrderValidator.Check(simulation, leaderId, order) is not { } rejection)
        {
            simulation.Queue(leaderId, order);
            return;
        }

        simulation.Log(new PlatoonOrderRefused(
            simulation.TimeSeconds, leaderId, sent.Id, squad.Id, rejection.Reason, rejection.Text));
        var speaker = simulation.Radio.NetOf(leaderId) == message.NetId ? leaderId : listenerId;
        simulation.TryTransmit(
            speaker, MessageKind.AdvanceReport, new OrderRefusal(sent.Id, squad.Id, rejection.Reason, rejection.Text));
    }

    /// <summary>Adds the orders' state to the state hash (docs/adr/0005); an order on its way is hashed with its message.</summary>
    public void AddTo(StateHasher hash)
    {
        hash.Add(_lastOrderId);
        hash.AddAll(_arrived, id => hash.Add(id));
    }

    private static SendOrderResult Rejected(SendOrderRejectionReason reason, string text) =>
        new(null, new SendOrderRejection(reason, text), null);
}

/// <summary>
/// A platoon leader's order as it goes over the net (backlog 0025). It names its sender itself: another radio may pass the
/// message on.
/// </summary>
/// <param name="Id">The order's id.</param>
/// <param name="SenderId">Who gave the order.</param>
/// <param name="Order">The order and the squad it is for.</param>
internal sealed record SentOrder(int Id, string SenderId, PlatoonOrder Order)
{
    /// <summary>Adds every value of the order to the state hash; a record's text would leave out what a list holds.</summary>
    public void AddTo(StateHasher hash)
    {
        hash.Add(Id);
        hash.Add(SenderId);
        hash.Add(Order.SquadId);
        hash.Add(Order.Order);
    }
}
