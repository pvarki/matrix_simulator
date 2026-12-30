using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Radio;
using Twin.Sim.Squads;

namespace Twin.Sim.Orders;

/// <summary>
/// The platoon leaders' orders between sending and taking effect (backlog 0025): gives an order its id, hands it to the
/// radio net, and gives it to the squad when one of the squad's radios has received it. An order is validated on arrival;
/// one the squad cannot take is refused, and the refusal goes back over the net. An order that arrives while the squad is
/// in the drill under fire, or has no leader, waits at the squad.
/// </summary>
internal sealed class PlatoonOrderTraffic
{
    // Tolerance for comparing simulated times built from tick counts.
    private const double TimeEpsilon = 1e-9;

    // The orders that have reached their squad: another radio of the squad can hear the same order, now or later.
    private readonly SortedSet<int> _arrived = [];

    // The orders at their squads that have not been given to the squad's leader yet, in the order they arrived.
    private readonly List<WaitingOrder> _waiting = [];

    // By squad: the ids of the newest mission order and the newest ResumeMovement its leader has taken up, 0 for none. They
    // decide which orders come too late.
    private readonly SortedDictionary<string, (int Mission, int Resume)> _newestTakenUp = new(StringComparer.Ordinal);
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
    /// squad that has not reached the squad yet, it is now at the squad. <see cref="UpdateWaiting"/> gives it to the leader,
    /// in the same tick if nothing holds it.
    /// </summary>
    public void Receive(Simulation simulation, string listenerId, RadioMessage message)
    {
        if (message.Payload is not SentOrder sent || simulation.SquadOf(listenerId) is not { } squad ||
            squad.Id != sent.Order.SquadId || !_arrived.Add(sent.Id))
        {
            return;
        }

        simulation.Log(new PlatoonOrderArrived(
            simulation.TimeSeconds, squad.LeaderId ?? listenerId, sent.Id, squad.Id, sent.SenderId, sent.Order.Order.GetType().Name));
        _waiting.Add(new WaitingOrder(sent, listenerId, message.NetId, simulation.TimeSeconds));
    }

    /// <summary>
    /// The orders at their squads, once a tick. A squad's leader takes up each order that has arrived, unless it is older than
    /// one that stands instead (<see cref="TakeUp"/>); while nobody leads the squad, the successor does so on taking command.
    /// If then no member is in the drill under fire before <see cref="ContactDrillStage.ReturningFire"/>, the orders are given
    /// to the leader in the order they arrived. They take effect on the next tick, as orders given with
    /// <see cref="Simulation.Issue"/> now would, or are refused if the leader can no longer take them. An order still waiting
    /// at the time limit lapses.
    /// </summary>
    public void UpdateWaiting(Simulation simulation)
    {
        foreach (var waiting in _waiting.Where(w => !w.IsTakenUp).ToList())
        {
            var squad = simulation.GetSquad(waiting.Sent.Order.SquadId);
            if (squad.LeaderId is { } leaderId)
            {
                TakeUp(simulation, squad, leaderId, waiting);
            }
        }

        var limit = simulation.Config.SquadDoctrine.PlatoonOrderWaitSeconds;
        foreach (var waiting in _waiting.ToList())
        {
            var squad = simulation.GetSquad(waiting.Sent.Order.SquadId);
            if (squad.LeaderId is { } leaderId && !IsInDrill(simulation, squad))
            {
                _waiting.Remove(waiting);
                var order = waiting.Sent.Order.Order;
                if (OrderValidator.Check(simulation, leaderId, order) is { } rejection)
                {
                    Refuse(simulation, squad, leaderId, waiting, rejection);
                }
                else
                {
                    simulation.Queue(leaderId, order, new ReceivedOrder(waiting.Sent.Id, order, waiting.HeardBy, waiting.NetId));
                }
            }
            else if (simulation.TimeSeconds >= waiting.ArrivedAt + limit - TimeEpsilon)
            {
                Lapse(simulation, squad, waiting, OrderLapseReason.WaitTimedOut);
            }
        }
    }

    /// <summary>
    /// A person, a scenario file or a test gives <paramref name="unitId"/> an order. If the unit leads a squad and the order
    /// is a mission or takes up the halted movement, the orders waiting at the squad lapse: they would override it.
    /// </summary>
    public void CancelWaiting(Simulation simulation, string unitId, Order order)
    {
        if (!(PlatoonOrder.IsMission(order) || order is ResumeMovement) ||
            simulation.SquadOf(unitId) is not { } squad || squad.LeaderId != unitId)
        {
            return;
        }

        foreach (var waiting in _waiting.Where(w => w.Sent.Order.SquadId == squad.Id).ToList())
        {
            Lapse(simulation, squad, waiting, OrderLapseReason.CancelledByPerson);
        }
    }

    /// <summary>Adds the orders' state to the state hash (docs/adr/0005); an order on its way is hashed with its message.</summary>
    public void AddTo(StateHasher hash)
    {
        hash.Add(_lastOrderId);
        hash.AddAll(_arrived, id => hash.Add(id));
        hash.AddAll(_waiting, waiting =>
        {
            waiting.Sent.AddTo(hash);
            hash.Add(waiting.HeardBy);
            hash.Add(waiting.NetId);
            hash.Add(waiting.ArrivedAt);
            hash.Add(waiting.IsTakenUp);
        });
        hash.AddAll(_newestTakenUp, newest =>
        {
            hash.Add(newest.Key);
            hash.Add(newest.Value.Mission);
            hash.Add(newest.Value.Resume);
        });
    }

    // The leader drops an order that comes too late and refuses one it cannot take. A mission order it can take replaces the one
    // that waits. ResumeMovement and a movement order give the movement order, whichever comes first: ResumeMovement then has
    // nothing to add, and would call off the leader's decision to go on by bounds. It replaces any other mission that waits,
    // which it would otherwise end in the tick in which both take effect.
    private void TakeUp(Simulation simulation, Squad squad, string leaderId, WaitingOrder arrived)
    {
        var order = arrived.Sent.Order.Order;
        var newest = _newestTakenUp.GetValueOrDefault(squad.Id);
        if (IsTooLate(arrived, newest))
        {
            _waiting.Remove(arrived);
            return;
        }

        if (OrderValidator.Check(simulation, leaderId, order) is { } rejection)
        {
            _waiting.Remove(arrived);
            Refuse(simulation, squad, leaderId, arrived, rejection);
            return;
        }

        if (arrived.IsMission)
        {
            _newestTakenUp[squad.Id] = newest with { Mission = arrived.Sent.Id };
            _waiting.RemoveAll(w => IsWaitingMission(w, squad));
        }
        else if (order is ResumeMovement)
        {
            _newestTakenUp[squad.Id] = newest with { Resume = Math.Max(newest.Resume, arrived.Sent.Id) };
            if (_waiting.Any(w => IsWaitingMission(w, squad) && PlatoonOrder.IsMovement(w.Sent.Order.Order)))
            {
                _waiting.Remove(arrived);
                return;
            }

            _waiting.RemoveAll(w => IsWaitingMission(w, squad));
        }

        arrived.IsTakenUp = true;
    }

    // A relay can bring an order after a newer one. A mission order or ResumeMovement must not override a newer mission, nor a
    // mission order a newer ResumeMovement, unless it is a movement: that is what the squad would have taken up.
    private static bool IsTooLate(WaitingOrder arrived, (int Mission, int Resume) newest)
    {
        var order = arrived.Sent.Order.Order;
        return ((arrived.IsMission || order is ResumeMovement) && arrived.Sent.Id < newest.Mission) ||
            (arrived.IsMission && !PlatoonOrder.IsMovement(order) && arrived.Sent.Id < newest.Resume);
    }

    private static bool IsWaitingMission(WaitingOrder waiting, Squad squad) =>
        waiting.IsTakenUp && waiting.IsMission && waiting.Sent.Order.SquadId == squad.Id;

    private static void Refuse(Simulation simulation, Squad squad, string leaderId, WaitingOrder order, OrderRejection rejection)
    {
        simulation.Log(new PlatoonOrderRefused(
            simulation.TimeSeconds, leaderId, order.Sent.Id, squad.Id, rejection.Reason, rejection.Text));
        Answer(simulation, squad, order.NetId, order.HeardBy, MessageKind.AdvanceReport,
            new OrderRefusal(order.Sent.Id, squad.Id, rejection.Reason, rejection.Text));
    }

    private void Lapse(Simulation simulation, Squad squad, WaitingOrder order, OrderLapseReason reason)
    {
        _waiting.Remove(order);
        var agentId = squad.LeaderId ?? order.HeardBy;
        simulation.Log(new PlatoonOrderLapsed(simulation.TimeSeconds, agentId, order.Sent.Id, squad.Id, reason));
        Answer(simulation, squad, order.NetId, order.HeardBy, MessageKind.AdvanceReport, new OrderLapse(order.Sent.Id, squad.Id, reason));
    }

    /// <summary>
    /// The squad answers on <paramref name="netId"/>, the net the order came over: its leader if it has a working radio there,
    /// else the member who heard the order, else any other member who has one. With none, the sender is not told.
    /// </summary>
    internal static void Answer(Simulation simulation, Squad squad, string netId, string heardBy, MessageKind kind, object payload)
    {
        var speaker = squad.Members.Select(m => m.UnitId)
            .Where(id => simulation.Radio.NetOf(id) == netId && IsInAction(simulation, id))
            .OrderBy(id => id == squad.LeaderId ? 0 : id == heardBy ? 1 : 2)
            .FirstOrDefault();
        if (speaker is not null)
        {
            simulation.TryTransmit(speaker, kind, payload);
        }
    }

    private static bool IsInAction(Simulation simulation, string unitId) =>
        simulation.GetUnit(unitId).Health != Health.OutOfAction;

    private static bool IsInDrill(Simulation simulation, Squad squad) =>
        squad.Members.Any(m => simulation.GetUnit(m.UnitId).DrillStage is not (ContactDrillStage.None or ContactDrillStage.ReturningFire));

    private static SendOrderResult Rejected(SendOrderRejectionReason reason, string text) =>
        new(null, new SendOrderRejection(reason, text), null);

    /// <summary>An order at its squad, not yet given to the squad's leader.</summary>
    /// <param name="sent">The order.</param>
    /// <param name="heardBy">The member whose radio received it.</param>
    /// <param name="netId">The net it came over; the squad answers on it.</param>
    /// <param name="arrivedAt">When it arrived.</param>
    private sealed class WaitingOrder(SentOrder sent, string heardBy, string netId, double arrivedAt)
    {
        public SentOrder Sent { get; } = sent;

        public string HeardBy { get; } = heardBy;

        public string NetId { get; } = netId;

        public double ArrivedAt { get; } = arrivedAt;

        /// <summary>True once a leader of the squad has found that it can take the order.</summary>
        public bool IsTakenUp { get; set; }

        public bool IsMission => PlatoonOrder.IsMission(Sent.Order.Order);
    }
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
