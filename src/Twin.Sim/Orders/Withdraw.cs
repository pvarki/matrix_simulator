namespace Twin.Sim.Orders;

/// <summary>
/// A platoon leader's order to a defending squad (backlog 0023): withdraw to the backup positions now. The leader commands
/// the squad back at once, as when it decides to withdraw itself, even on a <see cref="DefendArea"/> with
/// <see cref="DefendArea.NoRetreat"/>; the squad then defends from the backup positions without preparing new ones.
/// Accepted only by the leader of a squad defending an area whose members all remember their backup positions.
/// </summary>
public sealed record Withdraw : Order
{
    internal override void AddTo(StateHasher hash) => hash.Add(nameof(Withdraw));
}
