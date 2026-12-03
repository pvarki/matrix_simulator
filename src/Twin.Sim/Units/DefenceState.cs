using Twin.Sim.Geometry;

namespace Twin.Sim.Units;

/// <summary>
/// A fighter's progress on a <see cref="Orders.DefendPosition"/> order (backlog 0007): the route to the chosen position,
/// how far along it the fighter is, and whether it has occupied the position.
/// </summary>
internal sealed class DefenceState(ObservationSector threat, List<Vec2> route)
{
    /// <summary>The threat sector the fighter observes once it has occupied the position.</summary>
    public ObservationSector Threat { get; } = threat;

    /// <summary>The route to the position, starting where the fighter set out.</summary>
    public List<Vec2> Route { get; } = route;

    /// <summary>The next point of <see cref="Route"/>.</summary>
    public int Next { get; set; } = 1;

    /// <summary>True once the fighter has reached the position.</summary>
    public bool Occupied { get; set; }

    /// <summary>Adds every field to the state hash.</summary>
    public void AddTo(StateHasher hash)
    {
        hash.Add(Threat.Centre);
        hash.Add(Threat.WidthDegrees);
        hash.AddAll(Route, hash.Add);
        hash.Add(Next);
        hash.Add(Occupied);
    }
}
