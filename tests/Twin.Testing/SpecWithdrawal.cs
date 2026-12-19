using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;

namespace Twin.Testing;

/// <summary>
/// Vocabulary of backlog 0023's withdrawal (criteria 12-18): a defending squad withdraws to the backup positions it
/// remembered in its preparation (backlog 0013), on its leader's own decision or on a platoon leader's
/// <c>Withdraw</c>.
/// </summary>
public static class SpecWithdrawal
{
    /// <summary>A member this close to a remembered spot stands in it (as in the tests of backlog 0013).</summary>
    public const double AtSpotMeters = 0.5;

    /// <summary>Every <see cref="SquadWithdrawalDecided"/> logged so far, in order.</summary>
    public static IReadOnlyList<SquadWithdrawalDecided> Decisions(ScenarioRun sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return [.. sim.Events.OfType<SquadWithdrawalDecided>()];
    }

    /// <summary>
    /// The members among <paramref name="members"/> that are in action but not within <paramref name="toleranceMeters"/>
    /// of their remembered spot of <paramref name="kind"/> (or remember none), each described for a failure message.
    /// Members out of action are left out: they move nowhere.
    /// </summary>
    public static IReadOnlyList<string> AwayFromRemembered(
        ScenarioRun sim, IEnumerable<string> members, PositionKind kind, double toleranceMeters = AtSpotMeters)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(members);
        var away = new List<string>();
        foreach (var id in members)
        {
            var unit = sim.Unit(id);
            if (unit.Health == Health.OutOfAction)
            {
                continue;
            }

            if (!unit.RememberedPositions.TryGetValue(kind, out var remembered))
            {
                away.Add($"{id} remembers no {kind} position");
                continue;
            }

            var distance = unit.Position.Xy.DistanceTo(remembered.Spot);
            if (distance > toleranceMeters)
            {
                away.Add($"{id} at {unit.Position.Xy}, {distance:0.#} m from its {kind} spot {remembered.Spot}");
            }
        }

        return away;
    }

    /// <summary>
    /// True when every member in action among <paramref name="members"/> stands within <paramref name="toleranceMeters"/>
    /// of its remembered spot of <paramref name="kind"/>: "the squad is in its backup positions", for example.
    /// </summary>
    public static bool AllInActionAtRemembered(
        ScenarioRun sim, IEnumerable<string> members, PositionKind kind, double toleranceMeters = AtSpotMeters) =>
        AwayFromRemembered(sim, members, kind, toleranceMeters).Count == 0;

    /// <summary>
    /// Runs <paramref name="sim"/> until every member in action among <paramref name="members"/> stands in its remembered
    /// spot of <paramref name="kind"/>, or <paramref name="within"/> has passed, whichever comes first. It never fails by a
    /// timeout: a test then judges where the members stand (with <see cref="AwayFromRemembered"/>), so a squad that stays
    /// put fails with the members away from their spots and where they stand.
    /// </summary>
    public static ScenarioRun RunToRemembered(ScenarioRun sim, IReadOnlyCollection<string> members, PositionKind kind, TimeSpan within)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var deadline = sim.TimeSeconds + within.TotalSeconds;
        return sim.RunUntil(
            s => AllInActionAtRemembered(s, members, kind) || s.TimeSeconds >= deadline,
            within + TimeSpan.FromSeconds(1), $"every member in action in its {kind} spot, or {within.TotalSeconds:0} s");
    }

    /// <summary>
    /// An upper bound on the straight way from a primary spot to a backup spot of a squad defending a circle of
    /// <paramref name="areaRadiusMeters"/> (backlog 0013): a primary spot lies within the radius and 0008's free margin
    /// of the centre, the primary line as far ahead or behind; a backup spot lies up to
    /// <see cref="SpecDefence.BackupFarMeters"/> and the free margin behind that line, and as far across as a primary
    /// spot. Along the threat that is at most 2·(r + margin) + far + margin, across at most 2·(r + margin).
    /// </summary>
    public static double LongestWayToBackupMeters(double areaRadiusMeters)
    {
        var reach = areaRadiusMeters + SpecDefence.FreeMarginMeters;
        var along = (2 * reach) + SpecDefence.BackupFarMeters + SpecDefence.FreeMarginMeters;
        var across = 2 * reach;
        return Math.Sqrt((along * along) + (across * across));
    }

    /// <summary>
    /// A timeout for a squad to reach its backup positions on open ground: <see cref="LongestWayToBackupMeters"/> at a
    /// crouched walk on open ground (<see cref="SpecV01.Infantry"/>, <see cref="SpecShooting.Crouching"/>), without the
    /// hurry of backlog 0023, plus <paramref name="commandSeconds"/> for the command to reach every member. It bounds a
    /// run only; whether a withdrawal moves faster than a walk is criterion 18's own test.
    /// </summary>
    public static TimeSpan ToBackupTimeout(double areaRadiusMeters, double commandSeconds = 60) =>
        TimeSpan.FromSeconds(
            (LongestWayToBackupMeters(areaRadiusMeters) / (SpecV01.Infantry.OpenMps * SpecShooting.Crouching.SpeedFactor)) +
            commandSeconds);

    /// <summary>The nearest distance between any of <paramref name="from"/> and any of <paramref name="to"/>, in meters.</summary>
    public static double NearestMeters(IEnumerable<Vec2> from, IEnumerable<Vec2> to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        var targets = to.ToList();
        return from.Min(a => targets.Min(b => a.DistanceTo(b)));
    }
}
