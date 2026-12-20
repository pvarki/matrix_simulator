using Twin.Sim.Events;
using Twin.Sim.Orders;

namespace Twin.Sim.Squads;

/// <summary>
/// What a defending squad's leader decided in the fight of the defence (backlog 0023): each team's sector, and whether the
/// squad withdrew to its backup positions.
/// </summary>
internal sealed class DefenceFightState
{
    /// <summary>Each team's sector as the leader last assigned it, in squad order; null until the first assignment.</summary>
    public IReadOnlyList<TeamSector>? Sectors { get; set; }

    /// <summary>True once the squad withdrew to its backup positions: the leader assigns no more sectors.</summary>
    public bool Withdrawn { get; set; }

    /// <summary>Adds every field to the state hash.</summary>
    public void AddTo(StateHasher hash)
    {
        hash.Add(Sectors is not null);
        if (Sectors is { } sectors)
        {
            TeamSectors.AddTo(hash, sectors);
        }

        hash.Add(Withdrawn);
    }
}

/// <summary>
/// The squad leader's command to take the sectors it assigned (backlog 0023): each member goes to its remembered spot for
/// its team's sector (the left exchange, primary or right exchange spot), in a hurry if <paramref name="Hurry"/>.
/// </summary>
/// <param name="Teams">Each team and its sector, in squad order.</param>
/// <param name="Hurry">True if the leader was in contact when it gave the command: the members hurry.</param>
internal sealed record SquadTakeSectors(IReadOnlyList<TeamSector> Teams, bool Hurry) : Order
{
    /// <inheritdoc />
    public override string ToString() => "TakeSectors";

    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(SquadTakeSectors));
        TeamSectors.AddTo(hash, Teams);
        hash.Add(Hurry);
    }
}

/// <summary>Hashing of a list of team sectors (backlog 0023).</summary>
internal static class TeamSectors
{
    /// <summary>Adds each team and its sector, in order, to the state hash.</summary>
    internal static void AddTo(StateHasher hash, IReadOnlyList<TeamSector> sectors) =>
        hash.AddAll(sectors, sector =>
        {
            hash.Add(sector.Team);
            hash.Add((long)sector.Sector);
        });
}
