using Twin.Sim.Decisions;
using Twin.Sim.Orders;

namespace Twin.Sim.Events;

/// <summary>A platoon leader sent an order to a squad (backlog 0025). It is not there yet: it goes over the radio net.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">Who gave the order.</param>
/// <param name="OrderId">The order, unique in the run.</param>
/// <param name="SquadId">The squad it is for.</param>
/// <param name="Order">The order's type.</param>
public sealed record PlatoonOrderSent(double Time, string AgentId, int OrderId, string SquadId, string Order) : SimEvent(Time, AgentId);

/// <summary>
/// A platoon leader's order reached its squad (backlog 0025): a radio of the squad received it. It takes effect on the
/// next tick, or waits for the squad's drill under fire or for a new leader, unless <see cref="PlatoonOrderRefused"/> or
/// <see cref="PlatoonOrderLapsed"/> follows. An order that a newer one replaces, or that comes after it, has no effect
/// either, and no event says so.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">Who got it: the squad's leader now; while nobody leads the squad, the member who heard it.</param>
/// <param name="OrderId">The order.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="SenderId">Who gave the order.</param>
/// <param name="Order">The order's type.</param>
public sealed record PlatoonOrderArrived(double Time, string AgentId, int OrderId, string SquadId, string SenderId, string Order)
    : SimEvent(Time, AgentId);

/// <summary>
/// A squad could not take a platoon leader's order when it arrived, when a successor took command or when its wait for a
/// drill under fire was over (backlog 0025), so the order has no effect. The squad tells the sender over the net.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad's leader.</param>
/// <param name="OrderId">The order.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Reason">Why the squad cannot take it.</param>
/// <param name="Text">The reason as a sentence.</param>
public sealed record PlatoonOrderRefused(double Time, string AgentId, int OrderId, string SquadId, OrderRejectionReason Reason, string Text)
    : SimEvent(Time, AgentId);

/// <summary>
/// A platoon leader's order lapsed while it waited at its squad (backlog 0025): it never takes
/// effect. The squad tells the sender over the net, if anyone in it has a working radio.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad's leader; while nobody leads the squad, the member who heard the order.</param>
/// <param name="OrderId">The order.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Reason">Why it lapsed.</param>
public sealed record PlatoonOrderLapsed(double Time, string AgentId, int OrderId, string SquadId, OrderLapseReason Reason)
    : SimEvent(Time, AgentId);

/// <summary>
/// A squad leader reported about a platoon leader's order (backlog 0024): its squad starts on it, or it has ended. The report
/// goes over the net as an <see cref="OrderReport"/>, if anyone in the squad has a working radio.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad's leader.</param>
/// <param name="OrderId">The order.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Stage"><see cref="SquadStage.Starting"/>, <see cref="SquadStage.Done"/> or <see cref="SquadStage.Interrupted"/>.</param>
/// <param name="End">How the order ended; null for a start.</param>
public sealed record OrderReported(double Time, string AgentId, int OrderId, string SquadId, SquadStage Stage, OrderEnd? End)
    : SimEvent(Time, AgentId);
