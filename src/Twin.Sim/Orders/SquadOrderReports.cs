using Twin.Sim.Combat;
using Twin.Sim.Decisions;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Radio;
using Twin.Sim.Squads;
using Twin.Sim.Systems;
using Twin.Sim.Units;

namespace Twin.Sim.Orders;

/// <summary>
/// What the squad leaders report about the platoon leaders' orders (backlog 0024): that a squad starts, when the order takes
/// effect, and how a task to finish ended. Follows for each squad the platoon order it carries out, and says each report over
/// the net at the end of the tick. An order given directly is not reported, but it can interrupt one that is.
/// </summary>
internal sealed class SquadOrderReports
{
    // How near its destination a leader without a movement order has arrived.
    private const double ArrivedWithinMeters = 1;

    // By squad: the squads that have had a platoon order.
    private readonly SortedDictionary<string, SquadState> _squads = new(StringComparer.Ordinal);

    /// <summary>
    /// <paramref name="order"/> has just taken effect for <paramref name="squad"/>, whose leader is <paramref name="leader"/>.
    /// The platoon leader's newer mission replaces the order the squad carried out, and its own start says so. Any other order
    /// that ends it, from anyone, interrupts it: the platoon leader would otherwise believe that the squad goes on.
    /// </summary>
    /// <param name="squad">The squad.</param>
    /// <param name="leader">Its leader.</param>
    /// <param name="order">The order.</param>
    /// <param name="received">The order as it came over the net; null if it was given directly.</param>
    public void TookEffect(Squad squad, Unit leader, Order order, ReceivedOrder? received)
    {
        if (!_squads.TryGetValue(squad.Id, out var state))
        {
            if (received is null)
            {
                return;
            }

            state = new SquadState();
            _squads.Add(squad.Id, state);
        }

        var isMission = PlatoonOrder.IsMission(order);
        if (state.Task is { } task && (isMission || !Stands(squad, leader, task, order)))
        {
            state.Task = null;
            if (received is null || !isMission)
            {
                state.Unsaid.Add(new Unsaid(task.Received, SquadStage.Interrupted, OrderEnd.NewOrder));
            }
        }

        if (received is null)
        {
            return;
        }

        state.Unsaid.Add(new Unsaid(received, SquadStage.Starting, null));
        if (isMission && order is not Stop)
        {
            state.Task = new SquadTask(received);
        }
    }

    /// <summary>
    /// The squad's <paramref name="advance"/> has ended for <paramref name="reason"/>, other than an order, which goes through
    /// <see cref="TookEffect"/>. On a movement order only bounds past the enemy to its destination are the order itself; an
    /// advance the leader decided on, a strike or breaking contact, leaves it unfinished.
    /// </summary>
    public void AdvanceEnded(Squad squad, Unit leader, SquadAdvance advance, AdvanceEndReason reason)
    {
        if (reason == AdvanceEndReason.Order || !_squads.TryGetValue(squad.Id, out var state) || state.Task is not { } task)
        {
            return;
        }

        var order = task.Received.Order;
        if (order is DefendArea area && (reason == AdvanceEndReason.ObjectiveHeld || SquadDefending.AtTheArea(area, leader.Position.Xy)))
        {
            return; // it has come to the area: the leader now places it
        }

        if (PlatoonOrder.IsMovement(order))
        {
            End(state, task, advance.Mode == AdvanceMode.Pass ? OrderEnd.Arrived : EndOf(reason), done: advance.Mode == AdvanceMode.Pass);
            return;
        }

        // A squad that stopped at assault distance on its way to a position does not defend it, and one that holds at its rally
        // point in sight of the enemy has not broken contact (0006, BC3b).
        var stoppedShort = order is Defend or DefendArea && reason == AdvanceEndReason.AssaultDistance;
        var stillInContact = order is BreakContact && reason == AdvanceEndReason.ObjectiveHeld &&
            advance is { LastContactAt: not null, ContactBroken: false };
        End(state, task, EndOf(reason), done: !stoppedShort && !stillInContact);
    }

    /// <summary>
    /// At the end of the tick, squad by squad in id order: sees whether the squad has finished its order in a way no advance
    /// ends, and has its leader say what is unsaid. While nobody leads the squad its reports wait for the successor.
    /// </summary>
    public void Update(Simulation simulation)
    {
        foreach (var (squadId, state) in _squads)
        {
            var squad = simulation.GetSquad(squadId);
            if (squad.LeaderId is not { } leaderId || simulation.GetUnit(leaderId) is not { Health: not Health.OutOfAction } leader)
            {
                continue;
            }

            if (state.Task is { } task)
            {
                task.LeaderArrived = PlatoonOrder.IsMovement(task.Received.Order) && !OnItsWay(squad, leader) &&
                    (task.LeaderArrived || leader.Position.Xy.DistanceTo(DestinationOf(task.Received.Order)) <= ArrivedWithinMeters);
                if (Finished(simulation, squad, leader, task) is { } end)
                {
                    End(state, task, end, done: true);
                }
            }

            foreach (var unsaid in state.Unsaid)
            {
                Say(simulation, squad, leader, unsaid);
            }

            state.Unsaid.Clear();
        }
    }

    /// <summary>Adds the squads' orders and unsaid reports to the state hash (docs/adr/0005).</summary>
    public void AddTo(StateHasher hash) => hash.AddAll(_squads, squad =>
    {
        hash.Add(squad.Key);
        hash.Add(squad.Value.Task is not null);
        if (squad.Value.Task is { } task)
        {
            task.Received.AddTo(hash);
            hash.Add(task.LeaderArrived);
        }

        hash.AddAll(squad.Value.Unsaid, unsaid =>
        {
            unsaid.Received.AddTo(hash);
            hash.Add((long)unsaid.Stage);
            hash.Add((long?)unsaid.End);
        });
    });

    private static void End(SquadState state, SquadTask task, OrderEnd end, bool done)
    {
        state.Task = null;
        state.Unsaid.Add(new Unsaid(task.Received, done ? SquadStage.Done : SquadStage.Interrupted, end));
    }

    private static void Say(Simulation simulation, Squad squad, Unit leader, Unsaid unsaid)
    {
        var (received, stage, end) = unsaid;
        var now = simulation.TimeSeconds;
        simulation.Log(new OrderReported(now, leader.Id, received.Id, squad.Id, stage, end));
        PlatoonOrderTraffic.Answer(simulation, squad, received.NetId, received.HeardBy,
            end is null ? MessageKind.AdvanceReport : MessageKind.SituationReport,
            new OrderReport(received.Id, squad.Id, leader.Id, received.Order.GetType().Name, stage, end, leader.Position.Xy, now));
    }

    /// <summary>
    /// True if the squad still carries out <paramref name="task"/> after its leader was given <paramref name="given"/>, which
    /// is no mission. ResumeMovement ends an advance. A movement can also be lost with an order to the leader alone, or with
    /// one that ends the leader's drill, which keeps the movement for it.
    /// </summary>
    private static bool Stands(Squad squad, Unit leader, SquadTask task, Order given) => task.Received.Order switch
    {
        DefendArea area => squad.Defence is not null &&
            (OnItsWay(squad, leader) || squad.OrderRequestedAt is not null || SquadDefending.AtTheArea(area, leader.Position.Xy)),
        var order when PlatoonOrder.IsMovement(order) =>
            task.LeaderArrived || OnItsWay(squad, leader) || squad.OrderRequestedAt is not null,
        _ => given is not ResumeMovement,
    };

    // The leader has a movement order, or keeps one through its drill or the squad's halt, or the squad advances by bounds.
    private static bool OnItsWay(Squad squad, Unit leader) =>
        IsMove(leader.CurrentOrder) || IsMove(leader.Drill?.SuspendedOrder) || squad.SuspendedOrder is not null ||
        squad.Advance is { Holding: false };

    private static OrderEnd? Finished(Simulation simulation, Squad squad, Unit leader, SquadTask task)
    {
        switch (task.Received.Order)
        {
            case Defend when squad.Advance is null:
                return OrderEnd.ObjectiveHeld; // it stands there already, so there was no advance to end
            case DefendArea when squad.Defence is { Reconsidered: true }:
                return OrderEnd.ObjectiveHeld; // placed, and the leader keeps it there
            case var order when PlatoonOrder.IsMovement(order):
                return task.LeaderArrived && StandsStill(simulation, squad, leader) ? OrderEnd.Arrived : null;
            default:
                return null;
        }
    }

    // Every member that can move stands still, except those an order of their own took out of the squad's movement.
    private static bool StandsStill(Simulation simulation, Squad squad, Unit leader) =>
        squad.Members.Where(m => squad.IsFollowing(m.UnitId) || m.UnitId == leader.Id)
            .Select(m => simulation.GetUnit(m.UnitId))
            .All(u => u.Health is Health.OutOfAction or Health.Pinned || u.Activity == UnitActivity.Idle);

    private static bool IsMove(Order? order) => order is MoveTo or MoveThroughCorridor;

    private static Vec2 DestinationOf(Order movement) => movement switch
    {
        MoveTo move => move.Destination,
        MoveThroughCorridor through => through.Destination,
        Reconnoitre reconnoitre => reconnoitre.Point,
        _ => throw new ArgumentException($"{movement.GetType().Name} is not a movement order.", nameof(movement)),
    };

    private static OrderEnd EndOf(AdvanceEndReason reason) => reason switch
    {
        AdvanceEndReason.ObjectiveHeld => OrderEnd.ObjectiveHeld,
        AdvanceEndReason.AssaultDistance => OrderEnd.AssaultDistance,
        AdvanceEndReason.EnemyDefeated => OrderEnd.EnemyDefeated,
        AdvanceEndReason.EnemyStrong => OrderEnd.EnemyStrong,
        AdvanceEndReason.ContactBroken => OrderEnd.ContactBroken,
        AdvanceEndReason.Order or _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Not the end of a task."),
    };

    private sealed class SquadState
    {
        /// <summary>The platoon order the squad carries out, until its end; null if none, or one with no end to report.</summary>
        public SquadTask? Task { get; set; }

        /// <summary>The reports to say at the end of the tick, oldest first.</summary>
        public List<Unsaid> Unsaid { get; } = [];
    }

    private sealed class SquadTask(ReceivedOrder received)
    {
        public ReceivedOrder Received { get; } = received;

        /// <summary>
        /// True from when the leader has come to a movement order's destination until it sets off again; its members may still
        /// be on their way.
        /// </summary>
        public bool LeaderArrived { get; set; }
    }

    private sealed record Unsaid(ReceivedOrder Received, SquadStage Stage, OrderEnd? End);
}

/// <summary>A platoon leader's order as its squad received it.</summary>
/// <param name="Id">The order's id.</param>
/// <param name="Order">What the squad is to do.</param>
/// <param name="HeardBy">The member whose radio received it.</param>
/// <param name="NetId">The net it came over; the squad answers on it.</param>
internal sealed record ReceivedOrder(int Id, Order Order, string HeardBy, string NetId)
{
    /// <summary>Adds the order to the state hash (docs/adr/0005).</summary>
    public void AddTo(StateHasher hash)
    {
        hash.Add(Id);
        hash.Add(Order);
        hash.Add(HeardBy);
        hash.Add(NetId);
    }
}
