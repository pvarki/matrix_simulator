using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Testing;

/// <summary>
/// Vocabulary for squad movement (backlog 0004, S2a): running until a squad has settled, and checking members against
/// their slots. A slot is where the simulation wants a member now (<see cref="Twin.Sim.Simulation.SlotOf"/>).
/// </summary>
public static class SquadMovementAssertions
{
    /// <summary>
    /// True when the squad has settled: its leader has no order and is idle, and every able member that follows the
    /// squad is idle too.
    /// </summary>
    public static bool SquadSettled(this ScenarioRun sim, string squadId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var squad = sim.Squad(squadId);
        if (squad.LeaderId is not { } leaderId)
        {
            return false;
        }

        var leader = sim.Unit(leaderId);
        return leader.CurrentOrder is null && leader.Activity == UnitActivity.Idle &&
            squad.Members.Where(m => squad.IsFollowing(m.UnitId))
                .Select(m => sim.Unit(m.UnitId))
                .Where(u => u.Health is not (Twin.Sim.Combat.Health.OutOfAction or Twin.Sim.Combat.Health.Pinned))
                .All(u => u.Activity == UnitActivity.Idle);
    }

    /// <summary>Runs until the squad has settled (<see cref="SquadSettled"/>); fails with a diagnostic after <paramref name="timeout"/>.</summary>
    public static ScenarioRun RunUntilSquadSettled(this ScenarioRun sim, string squadId, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.RunUntil(s => s.SquadSettled(squadId), timeout, $"squad {squadId} settled");
    }

    /// <summary><paramref name="unitId"/> has a slot and is within <paramref name="toleranceMeters"/> of it.</summary>
    public static void ShouldBeInSlot(this ScenarioRun sim, string unitId, double toleranceMeters)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var position = sim.Unit(unitId).Position.Xy;
        var slot = sim.Simulation.SlotOf(unitId) ?? throw new ScenarioAssertionException(
            $"Expected '{unitId}' to have a slot (to follow its squad), but it has none.{Environment.NewLine}{sim.Describe()}");
        if (position.DistanceTo(slot) > toleranceMeters)
        {
            throw new ScenarioAssertionException(
                $"Expected '{unitId}' within {toleranceMeters} m of its slot {slot}, but it is at {position}, " +
                $"{position.DistanceTo(slot):0.##} m away, at t={sim.TimeSeconds:0.##} s.{Environment.NewLine}{sim.Describe()}");
        }
    }

    /// <summary>Every member of the squad other than its leader is within <paramref name="toleranceMeters"/> of its slot.</summary>
    public static void ShouldAllBeInSlots(this ScenarioRun sim, string squadId, double toleranceMeters)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var squad = sim.Squad(squadId);
        foreach (var member in squad.Members.Where(m => m.UnitId != squad.LeaderId))
        {
            sim.ShouldBeInSlot(member.UnitId, toleranceMeters);
        }
    }

    /// <summary>
    /// The lag of a following member (backlog 0004 S2e): how far it still has to walk to its slot itself, in the
    /// formation's direction at the slot (<see cref="Twin.Sim.Simulation.SlotForwardOf"/>). Its distance to the slot if it
    /// is behind or abreast of it; only its distance sideways if it is ahead of it, because it waits for the slot to come
    /// to it. Throws if the member has no slot.
    /// </summary>
    public static double LagOf(this ScenarioRun sim, string unitId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var slot = sim.Simulation.SlotOf(unitId) ?? throw new ScenarioAssertionException(
            $"Expected '{unitId}' to have a slot (to follow its squad), but it has none.{Environment.NewLine}{sim.Describe()}");
        var forward = (sim.Simulation.SlotForwardOf(unitId) ?? throw new ScenarioAssertionException(
            $"Expected '{unitId}' to have a formation direction at its slot, but it has none.")).Normalized();
        var offset = sim.Unit(unitId).Position.Xy - slot;
        var ahead = offset.Dot(forward);
        return ahead > 0 ? Math.Abs((offset.X * forward.Y) - (offset.Y * forward.X)) : offset.Length;
    }

    /// <summary>A following member is in place (backlog 0004 S2e): its lag is at most <see cref="SpecSquad.RegroupMeters"/>.</summary>
    public static bool IsInPlace(this ScenarioRun sim, string unitId) => sim.LagOf(unitId) <= SpecSquad.RegroupMeters;

    /// <summary>
    /// The squad's members that follow it and can move (not pinned, not out of action), other than its leader: the ones
    /// whose lag paces the leader.
    /// </summary>
    public static IReadOnlyList<string> AbleFollowers(this ScenarioRun sim, string squadId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var squad = sim.Squad(squadId);
        return squad.Members
            .Where(m => m.UnitId != squad.LeaderId && squad.IsFollowing(m.UnitId))
            .Where(m => sim.Unit(m.UnitId).Health is not (Twin.Sim.Combat.Health.OutOfAction or Twin.Sim.Combat.Health.Pinned))
            .Select(m => m.UnitId)
            .ToList();
    }

    /// <summary>The largest lag among the squad's able followers (<see cref="AbleFollowers"/>), and whose it is.</summary>
    public static (string UnitId, double Lag) LargestLag(this ScenarioRun sim, string squadId) =>
        sim.AbleFollowers(squadId).Select(id => (id, sim.LagOf(id))).MaxBy(x => x.Item2);

    /// <summary>
    /// The leader's speed for a given largest lag (backlog 0004 S2e): <paramref name="fullMps"/> (its speed factor times its
    /// terrain speed) up to a lag of <see cref="SpecSquad.RegroupMeters"/>, falling evenly to 0 at
    /// <see cref="SpecSquad.StragglerMeters"/>.
    /// </summary>
    public static double PacedLeaderSpeed(double fullMps, double largestLag) =>
        fullMps * Math.Clamp((SpecSquad.StragglerMeters - largestLag) / (SpecSquad.StragglerMeters - SpecSquad.RegroupMeters), 0, 1);

    /// <summary>
    /// Where a slot <paramref name="slot"/> lies when the leader is at <paramref name="leader"/> on a straight route
    /// heading <paramref name="heading"/> (any length): <c>along</c> metres ahead, <c>across</c> metres to the left.
    /// </summary>
    public static Vec2 OnStraightRoute(Vec2 leader, Vec2 heading, FormationSlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        var forward = heading.Normalized();
        var left = new Vec2(-forward.Y, forward.X);
        return leader + (forward * slot.Along) + (left * slot.Across);
    }
}
