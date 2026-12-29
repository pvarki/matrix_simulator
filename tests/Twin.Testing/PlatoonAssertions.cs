using Twin.Sim.Geometry;

namespace Twin.Testing;

/// <summary>Running and checking a platoon on the move (backlog 0025).</summary>
public static class PlatoonAssertions
{
    /// <summary>Every unit of <paramref name="platoon"/>: its leader group and its squads' members.</summary>
    public static IReadOnlyList<string> UnitsOf(PlatoonSpec platoon)
    {
        ArgumentNullException.ThrowIfNull(platoon);
        return platoon.LeaderGroup.Select(m => m.UnitId).Concat(platoon.Squads.SelectMany(s => s.Members.Select(m => m.UnitId))).ToList();
    }

    /// <summary>
    /// Runs until the platoon has stopped: its leader holds no order any more and every unit of the platoon is idle.
    /// Fails with a diagnostic after <paramref name="timeout"/>.
    /// </summary>
    public static ScenarioRun RunUntilPlatoonSettled(this ScenarioRun sim, PlatoonSpec platoon, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var units = UnitsOf(platoon);
        var leader = platoon.LeaderGroup.Single(m => m.Role == Twin.Sim.Platoons.PlatoonRole.PlatoonLeader).UnitId;
        return sim.RunUntil(
            s => s.Unit(leader).CurrentOrder is null && units.All(id => s.Unit(id).IsIdle),
            timeout,
            $"platoon {platoon.Id} settled");
    }

    /// <summary>
    /// The platoon has arrived as decided on 2026-12-17: it is at the destination when its 1st squad is. The 1st squad's
    /// foremost member stands within <paramref name="toleranceMeters"/> of the destination, measured along
    /// <paramref name="forward"/> (the route's last leg), and no unit of the platoon stands more than that past it.
    /// </summary>
    public static void ShouldHaveArrivedWithTheFirstSquad(
        this ScenarioRun sim, PlatoonSpec platoon, Vec2 destination, Vec2 forward, double toleranceMeters)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(platoon);
        double Along(string id) => SpecPlatoon.Offset(destination, forward, sim.Unit(id).Position.Xy).Along;

        var firstSquad = platoon.Squads[0].Members.Select(m => m.UnitId).ToList();
        var front = firstSquad.MaxBy(Along)!;
        if (Math.Abs(Along(front)) > toleranceMeters)
        {
            throw new ScenarioAssertionException(
                $"Expected the 1st squad at {destination}, but its foremost member {front} stopped {Along(front):0.##} m " +
                $"along the route from it (allowed ± {toleranceMeters} m).{Environment.NewLine}{sim.Describe()}");
        }

        var past = UnitsOf(platoon).Where(id => Along(id) > toleranceMeters).ToList();
        if (past.Count > 0)
        {
            throw new ScenarioAssertionException(
                $"Expected nobody past the destination {destination}, but {string.Join(", ", past.Select(id => $"{id} ({Along(id):0.##} m)"))} " +
                $"went past it.{Environment.NewLine}{sim.Describe()}");
        }
    }

    /// <summary>Nobody in the platoon moves more than 1 cm over a further <paramref name="duration"/>.</summary>
    public static void ShouldStayStill(this ScenarioRun sim, PlatoonSpec platoon, TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var settled = UnitsOf(platoon).Select(id => (Id: id, At: sim.Unit(id).Position.Xy)).ToList();
        sim.RunFor(duration);
        var moved = settled.Where(u => sim.Unit(u.Id).Position.Xy.DistanceTo(u.At) >= 0.01).ToList();
        if (moved.Count > 0)
        {
            throw new ScenarioAssertionException(
                $"Expected the platoon to stay still, but {string.Join(", ", moved.Select(u => u.Id))} moved." +
                $"{Environment.NewLine}{sim.Describe()}");
        }
    }
}
