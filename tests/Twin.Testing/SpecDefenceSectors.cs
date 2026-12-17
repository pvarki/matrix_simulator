using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;

namespace Twin.Testing;

/// <summary>
/// Vocabulary of backlog 0023's sectors (criteria 5–10): which sector an enemy lies in, which team the leader put on
/// which sector, whether a member stood at one of its remembered spots, and ground that hides an enemy until it stands
/// up. "Left" and "right" are as seen facing the threat (<see cref="SpecDefence"/>).
/// </summary>
public static class SpecDefenceSectors
{
    /// <summary>
    /// The sector <paramref name="point"/> lies in, seen from <paramref name="from"/> facing <paramref name="threat"/>
    /// (backlog 0023): the front within <see cref="SpecDefenceFight.FrontHalfWidthDegrees"/> of the threat's centre, the
    /// left or right flank beyond it. A point behind counts in the nearer flank.
    /// </summary>
    public static DefenceSector SectorOf(Vec2 point, Vec2 from, Vec2 threat)
    {
        var turn = SpecDefence.TurnDegrees(threat, point - from);
        if (Math.Abs(turn) <= SpecDefenceFight.FrontHalfWidthDegrees)
        {
            return DefenceSector.Front;
        }

        return turn > 0 ? DefenceSector.Left : DefenceSector.Right;
    }

    /// <summary>
    /// The teams of a placement from left to right as seen facing its threat: the order of its slices (backlog 0009). For
    /// the primary placement of the reference squad: the left team, the middle team and the right team.
    /// </summary>
    public static IReadOnlyList<string> TeamsLeftToRight(SquadDefenceAssigned placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return [.. placement.Slices.Select(s => s.Team)];
    }

    /// <summary>
    /// Each team's sector in <paramref name="assigned"/>, sorted by team name (ordinal), so that two assignments, or an
    /// assignment and an expectation, compare with <c>Assert.Equal</c>.
    /// </summary>
    public static IReadOnlyList<(string Team, DefenceSector Sector)> SectorsByTeam(SquadSectorsAssigned assigned)
    {
        ArgumentNullException.ThrowIfNull(assigned);
        return [.. assigned.Teams.Select(t => (t.Team, t.Sector)).OrderBy(t => t.Team, StringComparer.Ordinal)];
    }

    /// <summary>
    /// <paramref name="count"/> points on a line across the direction from <paramref name="from"/> to
    /// <paramref name="centre"/>, centred on <paramref name="centre"/>, <paramref name="spacingMeters"/> apart: from the
    /// left to the right as seen from <paramref name="from"/>. Where to stand a group of enemies that faces a squad.
    /// </summary>
    public static IReadOnlyList<Vec2> PointsAcross(Vec2 centre, Vec2 from, int count, double spacingMeters)
    {
        var left = SpecDefence.Left(centre - from);
        return [.. Enumerable.Range(0, count).Select(i => centre + (left * (((count - 1) / 2.0 - i) * spacingMeters)))];
    }

    /// <summary>
    /// Raises a square ring of mounds around <paramref name="centre"/>: four walls <paramref name="thicknessMeters"/> thick
    /// and <paramref name="heightMeters"/> high, their inner faces <paramref name="innerHalfSizeMeters"/> from the centre
    /// along x and y. With <c>0.8</c> m (as in backlog 0013's EX6) the ring hides a fighter lying prone inside it from every
    /// side, but not one standing.
    /// </summary>
    public static TestMap WithMoundRing(
        this TestMap map, Vec2 centre, double innerHalfSizeMeters, double thicknessMeters, double heightMeters)
    {
        ArgumentNullException.ThrowIfNull(map);
        var inner = innerHalfSizeMeters;
        var outer = innerHalfSizeMeters + thicknessMeters;
        return map
            .WithMound(centre.X - outer, centre.Y - outer, centre.X + outer, centre.Y - inner, heightMeters)  // south
            .WithMound(centre.X - outer, centre.Y + inner, centre.X + outer, centre.Y + outer, heightMeters)  // north
            .WithMound(centre.X - outer, centre.Y - inner, centre.X - inner, centre.Y + inner, heightMeters)  // west
            .WithMound(centre.X + inner, centre.Y - inner, centre.X + outer, centre.Y + inner, heightMeters); // east
    }

    /// <summary>
    /// Expects <paramref name="unitId"/> to have stood within <paramref name="toleranceMeters"/> of the spot it remembers
    /// for <paramref name="kind"/> (backlog 0013) after the tick at <paramref name="timeSeconds"/>. Fails if it remembers
    /// no such spot, or stood farther from it, naming its other remembered spots.
    /// </summary>
    public static void ShouldHaveStoodAtRemembered(
        this ScenarioRun sim, string unitId, PositionKind kind, double timeSeconds, double toleranceMeters)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var unit = sim.Unit(unitId);
        var spots = string.Join(", ", unit.RememberedPositions.Select(p => $"{p.Key} {p.Value.Spot}"));
        if (!unit.RememberedPositions.TryGetValue(kind, out var remembered))
        {
            throw new ScenarioAssertionException(
                $"Expected '{unitId}' to stand at its remembered {kind} spot at t={timeSeconds:0.#} s, but it remembers no " +
                $"{kind} position (it remembers: {spots}).{Environment.NewLine}{UnitAssertions.DescribeUnit(unit)}");
        }

        var stood = sim.PositionAt(unitId, timeSeconds);
        var off = stood.DistanceTo(remembered.Spot);
        if (off > toleranceMeters)
        {
            throw new ScenarioAssertionException(
                $"Expected '{unitId}' to stand at its remembered {kind} spot {remembered.Spot} (±{toleranceMeters} m) at " +
                $"t={timeSeconds:0.#} s, but it stood at {stood}, {off:0.#} m away (it remembers: {spots})." +
                $"{Environment.NewLine}{UnitAssertions.DescribeUnit(unit)}");
        }
    }
}
