namespace Twin.Sim.Orders;

/// <summary>
/// Why an order was rejected (ADR 0020): returned by <see cref="Simulation.TryIssue"/>, carried by the exception
/// <see cref="Simulation.Issue"/> throws, and logged as <see cref="Events.OrderRejected"/>.
/// </summary>
/// <param name="Reason">Why it was rejected.</param>
/// <param name="Text">The same message <see cref="Simulation.Issue"/> throws with.</param>
public sealed record OrderRejection(OrderRejectionReason Reason, string Text);
