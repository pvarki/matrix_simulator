using Twin.Sim.Decisions;
using Twin.Sim.Geometry;

namespace Twin.Sim.Orders;

/// <summary>
/// A squad leader's report about a platoon leader's order (backlog 0024, R1 and R5): that the squad starts on it, or how it
/// ended. The payload of the message the platoon leader receives.
/// </summary>
/// <param name="OrderId">The order.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="LeaderId">The squad's leader, who reports; another member may have sent it.</param>
/// <param name="Task">The order's type name, for example <c>TakeObjective</c>.</param>
/// <param name="Stage"><see cref="SquadStage.Starting"/>, <see cref="SquadStage.Done"/> or <see cref="SquadStage.Interrupted"/>.</param>
/// <param name="End">How the order ended; null for a start.</param>
/// <param name="Position">Where the squad's leader was when it reported, local meters.</param>
/// <param name="SaidAt">When it reported; the message arrives later.</param>
public sealed record OrderReport(
    int OrderId, string SquadId, string LeaderId, string Task, SquadStage Stage, OrderEnd? End, Vec2 Position, double SaidAt)
{
    /// <summary>Adds the report to the state hash (docs/adr/0005).</summary>
    internal void AddTo(StateHasher hash)
    {
        hash.Add(OrderId);
        hash.Add(SquadId);
        hash.Add(LeaderId);
        hash.Add(Task);
        hash.Add((long)Stage);
        hash.Add((long?)End);
        hash.Add(Position);
        hash.Add(SaidAt);
    }
}
