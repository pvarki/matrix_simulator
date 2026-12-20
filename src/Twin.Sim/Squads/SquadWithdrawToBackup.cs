using Twin.Sim.Orders;

namespace Twin.Sim.Squads;

/// <summary>
/// The squad leader's command to withdraw (backlog 0023): each member goes to the backup spot it remembered in the
/// preparation (backlog 0013), in a hurry if <paramref name="Hurry"/>, and holds it.
/// </summary>
/// <param name="Hurry">True if the leader was in contact when it gave the command: the members hurry.</param>
internal sealed record SquadWithdrawToBackup(bool Hurry) : Order
{
    /// <inheritdoc />
    public override string ToString() => "Withdraw";

    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(SquadWithdrawToBackup));
        hash.Add(Hurry);
    }
}
