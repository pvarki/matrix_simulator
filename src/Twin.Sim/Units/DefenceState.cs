using Twin.Sim.Geometry;

namespace Twin.Sim.Units;

/// <summary>
/// A fighter's progress on a <see cref="Orders.DefendPosition"/> order (backlog 0007): the route to the chosen position,
/// how far along it the fighter is, and whether it has occupied the position. While it holds the position in calm time it
/// keeps looking for a better one (backlog 0008): the good-enough threshold, when it looks next and whether it is settled.
/// </summary>
internal sealed class DefenceState(ObservationSector threat, List<Vec2> route, double threshold)
{
    /// <summary>The threat sector the fighter observes once it has occupied the position.</summary>
    public ObservationSector Threat { get; } = threat;

    /// <summary>The route to the position, starting where the fighter set out.</summary>
    public List<Vec2> Route { get; private set; } = route;

    /// <summary>The next point of <see cref="Route"/>.</summary>
    public int Next { get; set; } = 1;

    /// <summary>True once the fighter has reached the position.</summary>
    public bool Occupied { get; set; }

    /// <summary>A spot scoring at least this is good enough (backlog 0008); it drops after each move.</summary>
    public double Threshold { get; set; } = threshold;

    /// <summary>Simulated time of the next look for a better position; NaN until the position is first occupied.</summary>
    public double NextLookAt { get; set; } = double.NaN;

    /// <summary>
    /// True once the fighter has stopped looking: its spot is good enough, or several looks in a row found nothing better.
    /// </summary>
    public bool Settled { get; set; }

    /// <summary>Looks in a row that found nothing better since the last move; each looks at a shifted set of spots.</summary>
    public int FailedLooks { get; set; }

    /// <summary>
    /// True when the fighter's squad gave the order (backlog 0009's positions in a slice, 0013's walks back), not the
    /// operator: its calm looks then take the crossing permits of its squad's defence (backlog 0013's backup positions).
    /// </summary>
    public bool FromSquad { get; init; }

    /// <summary>
    /// True while the fighter hurries in contact to a spot it remembers (backlog 0023): it moves at
    /// <see cref="Squads.DefenceFightRules.HurrySpeedFactor"/> times its upright walking speed, whatever its posture.
    /// Cleared on arrival and on a new route.
    /// </summary>
    public bool Hurried { get; set; }

    /// <summary>Sets the fighter off along a new route to a better position.</summary>
    public void MoveTo(List<Vec2> route)
    {
        Route = route;
        Next = 1;
        Occupied = false;
        FailedLooks = 0;
        Hurried = false;
    }

    /// <summary>Adds every field to the state hash.</summary>
    public void AddTo(StateHasher hash)
    {
        hash.Add(Threat.Centre);
        hash.Add(Threat.WidthDegrees);
        hash.AddAll(Route, hash.Add);
        hash.Add(Next);
        hash.Add(Occupied);
        hash.Add(Threshold);
        hash.Add(NextLookAt);
        hash.Add(Settled);
        hash.Add(FailedLooks);
        hash.Add(FromSquad);
        hash.Add(Hurried);
    }
}
