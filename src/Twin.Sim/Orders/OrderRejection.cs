namespace Twin.Sim.Orders;

/// <summary>An order that <see cref="Simulation.TryIssue"/> rejected (ADR 0020).</summary>
/// <param name="Reason">Why it was rejected.</param>
/// <param name="Text">The same message <see cref="Simulation.Issue"/> throws with.</param>
public sealed record OrderRejection(OrderRejectionReason Reason, string Text);
