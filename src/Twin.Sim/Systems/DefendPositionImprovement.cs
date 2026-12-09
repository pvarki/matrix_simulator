using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Orders;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// A fighter holding a defensive position keeps looking for a better one while there is no contact (backlog 0008).
/// Called by <see cref="DefendPositionMovement.Update"/> each tick once the position is occupied. Every
/// <see cref="LookEverySeconds"/> of simulated time, while the fighter is calm (it knows of no enemy, is not in the drill
/// and is not suppressed):
/// <list type="number">
/// <item>it scores the spot where it stands with the calm weights; if that is at least the threshold, it is settled;</item>
/// <item>otherwise it searches around where it stands (<see cref="DefendPositionSearch.Improve"/>); if the best spot
/// beats the current one by <see cref="MinGain"/>, it walks there, logs <see cref="PositionImproved"/> and the threshold
/// drops by <see cref="ThresholdStep"/>; if not, it looks again next time at a shifted set of spots, and after
/// <see cref="LooksBeforeSettling"/> such looks in a row it is settled.</item>
/// </list>
/// Once it knows of an enemy (<see cref="Simulation.KnowsOf"/>: spotted or reported, or seen while spotting is off) it stops
/// looking for good; contact ends the order anyway (0003's drill). The values are
/// starting values <b>[PROPOSAL]</b>.
/// </summary>
internal static class DefendPositionImprovement
{
    /// <summary>The good-enough threshold before the first move.</summary>
    internal const double StartThreshold = 0.75;

    /// <summary>How much the threshold drops with each move.</summary>
    internal const double ThresholdStep = 0.05;

    /// <summary>A better spot must beat the current one by at least this to be worth the move.</summary>
    internal const double MinGain = 0.03;

    /// <summary>How often a calm fighter looks around, in simulated seconds.</summary>
    internal const double LookEverySeconds = 10;

    /// <summary>After this many looks in a row find nothing better (each at shifted spots), the fighter is settled.</summary>
    internal const int LooksBeforeSettling = 4;

    /// <summary>
    /// A calm move at least this long is walked upright, which is faster; the fighter crouches again on arrival
    /// (decided 2026-12-03, <b>[PROPOSAL]</b>). Shorter moves are made crouching.
    /// </summary>
    internal const double StandUpMeters = 10;

    /// <summary>One tick of a fighter holding its position.</summary>
    public static void Update(Simulation simulation, Unit unit, DefenceState defence)
    {
        if (defence.Settled || unit.CurrentOrder is not DefendPosition order)
        {
            return;
        }


        if (double.IsNaN(defence.NextLookAt))
        {
            defence.NextLookAt = simulation.TimeSeconds + LookEverySeconds;
            return;
        }

        if (simulation.TimeSeconds < defence.NextLookAt - CombatQueries.TimeEpsilon)
        {
            return;
        }

        defence.NextLookAt = simulation.TimeSeconds + LookEverySeconds;
        if (KnowsOfAnEnemy(simulation, unit))
        {
            defence.Settled = true; // contact: no more moving about for a better spot
            return;
        }

        if (unit.Drill is not null || unit.IsSuppressed || unit.IsImmobilized || unit.HeldBySquad)
        {
            return; // not calm now; look again later
        }

        var aside = defence.FromSquad ? DefencePreparation.PitsSetAside(simulation, unit) : [];
        if (DefendPositionSearch.ScoreHere(simulation, unit, order.Area, order.Threat, aside) is not { } here)
        {
            return;
        }

        // A fighter that cannot fire from where it holds (a squad member that found no position, backlog 0009) is never
        // content there, and any spot it can fire from is worth the move: a blind spot behind cover can score as much.
        var blind = here.FieldOfFire <= 0;
        if (!blind && here.Total >= defence.Threshold)
        {
            defence.Settled = true;
            return;
        }

        var permits = defence.FromSquad ? DefencePreparation.Permits(simulation, unit) : [];
        var choice = DefendPositionSearch.Improve(simulation, unit, order.Area, order.Threat, permits, aside, defence.FailedLooks);
        if (choice is not { Route: { Count: > 1 } route, Score: { } better } || (!blind && better.Total < here.Total + MinGain))
        {
            defence.FailedLooks++;
            defence.Settled = defence.FailedLooks >= LooksBeforeSettling;
            return;
        }

        simulation.Log(new PositionImproved(
            simulation.TimeSeconds, unit.Id, unit.Position.Xy, route[^1], here, better, defence.Threshold));
        defence.Threshold -= ThresholdStep;
        defence.MoveTo(route);
        if (Length(route) >= StandUpMeters)
        {
            CombatQueries.WantPosture(unit, Posture.Standing); // calm: upright for a long move, crouching again on arrival
        }
    }

    private static double Length(List<Geometry.Vec2> route)
    {
        double length = 0;
        for (var i = 1; i < route.Count; i++)
        {
            length += route[i - 1].DistanceTo(route[i]);
        }

        return length;
    }

    /// <summary>True if the fighter knows of a live enemy, as <see cref="Simulation.KnowsOf"/> has it.</summary>
    internal static bool KnowsOfAnEnemy(Simulation simulation, Unit unit) =>
        unit.Combatant is { } own && simulation.Units.Any(other =>
            other.Combatant is { } theirs && theirs.Side != own.Side && other.Health != Combat.Health.OutOfAction &&
            CombatQueries.Knows(simulation, unit, other));
}
