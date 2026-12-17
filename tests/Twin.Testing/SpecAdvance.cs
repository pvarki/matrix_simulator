using System.Globalization;
using System.Text.RegularExpressions;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Testing;

/// <summary>
/// Values and vocabulary of backlog 0006 (advancing by bounds, caterpillar style) as the tests use them. All values are
/// **[PROPOSAL]** starting values, gathered here so that calibrating them later does not change what a test checks.
/// </summary>
public static partial class SpecAdvance
{
    /// <summary>A bound's intermediate point lies at least this far ahead of the front, along the axis, in metres (AD3).</summary>
    public const double BoundMinAheadMeters = 10;

    /// <summary>A bound's intermediate point lies at most this far from the bounding team's place, in metres (AD3).</summary>
    public const double BoundMaxMeters = 100;

    /// <summary>Teams whose progress differs by at most this much are in line, in metres (AD4, AD7).</summary>
    public const double InLineDepthMeters = 10;

    /// <summary>The squad holds its objective when every member in action is this near it, in metres (AD7).</summary>
    public const double ObjectiveRadiusMeters = 30;

    /// <summary>The front team stops advancing this near the nearest enemy its squad leader knows of, in metres (AD7).</summary>
    public const double AssaultDistanceMeters = 50;

    /// <summary>
    /// An enemy is on or near the squad's route within this fraction of the remaining route's length (AW14). The
    /// simulation's default (not part of <see cref="Rules"/>); to be honed (backlog 0006 Q8).
    /// </summary>
    public const double NearRouteFraction = 0.5;

    /// <summary>...but never farther than this from the route, in metres (AW14). The simulation's default; to be honed.</summary>
    public const double NearRouteMaxMeters = 100;

    /// <summary>How near the route an enemy must be to count as on or near it, for a remaining route this long (AW14).</summary>
    public static double NearRouteMeters(double routeLengthMeters) => Math.Min(NearRouteFraction * routeLengthMeters, NearRouteMaxMeters);

    /// <summary>The name of the squad leader's bound command, as it starts <see cref="CommandIssued.Command"/> (AD6).</summary>
    public const string BoundCommand = "Bound";

    /// <summary>
    /// A member's way to its spot may be in a known enemy's sight for at most this share of the bound's progress along the
    /// axis (A2g, EW1). The tests measure a share of the walked way's length, which the stricter rule meets.
    /// </summary>
    public const double ExposedShare = 0.2;

    /// <summary>A bound's score loses this per metre of a member's way over open ground in a known enemy's sight (A2g, EW3).</summary>
    public const double ExposedWayWeightPerMeter = 10;

    /// <summary>...and this per metre of open ground out of the enemy's sight (A2g, EW3).</summary>
    public const double OpenWayWeightPerMeter = 3;

    /// <summary>With the platoon leader's grant, a concealed route may reach this far from the team's place, in metres (A2g, EW5).</summary>
    public const double DetourMaxMeters = 200;

    /// <summary>The advance rules with the values above.</summary>
    public static AdvanceRules Rules { get; } = new(
        BoundMinAheadMeters: BoundMinAheadMeters,
        BoundMaxMeters: BoundMaxMeters,
        InLineDepthMeters: InLineDepthMeters,
        ObjectiveRadiusMeters: ObjectiveRadiusMeters,
        AssaultDistanceMeters: AssaultDistanceMeters,
        ExposedShare: ExposedShare,
        ExposedWayWeightPerMeter: ExposedWayWeightPerMeter,
        OpenWayWeightPerMeter: OpenWayWeightPerMeter,
        DetourMaxMeters: DetourMaxMeters,
        RetrySeconds: RetrySeconds,
        RushMinSeconds: RushMinSeconds,
        RushMaxSeconds: RushMaxSeconds,
        RushSpeedFactor: RushSpeedFactor);

    /// <summary>
    /// <see cref="SpecSpotting.Doctrine"/> (0004's squad doctrine with spotting) with the advance rules above; 0005's
    /// firing-position values are the simulation's defaults, which <see cref="SpecFiringPositions"/> states.
    /// </summary>
    public static SquadDoctrine Doctrine { get; } = SpecSpotting.Doctrine with { Advance = Rules };

    /// <summary>
    /// A bound the squad leader ordered (AD6): when, to which team, and the intermediate point (the middle of the team's
    /// line of spots).
    /// </summary>
    public sealed record Bound(double Time, string LeaderId, string Team, Vec2 Point, CommandIssued Command);

    /// <summary>
    /// Every bound ordered so far, in order. A bound is logged as <see cref="CommandIssued"/> whose text is
    /// <c>Bound &lt;team&gt; (&lt;x&gt;, &lt;y&gt;)</c>, invariant culture, for example <c>Bound point (112, 51.5)</c>.
    /// </summary>
    public static IReadOnlyList<Bound> Bounds(ScenarioRun sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var bounds = new List<Bound>();
        foreach (var command in sim.Events.OfType<CommandIssued>())
        {
            if (!command.Command.StartsWith(BoundCommand + " ", StringComparison.Ordinal))
            {
                continue;
            }

            var match = BoundText().Match(command.Command);
            if (!match.Success)
            {
                throw new ScenarioAssertionException($"Bound command '{command.Command}' is not 'Bound <team> (<x>, <y>)'.");
            }

            var point = new Vec2(
                double.Parse(match.Groups["x"].Value, CultureInfo.InvariantCulture),
                double.Parse(match.Groups["y"].Value, CultureInfo.InvariantCulture));
            bounds.Add(new Bound(command.Time, command.AgentId, match.Groups["team"].Value, point, command));
        }

        return bounds;
    }

    /// <summary>The members of <paramref name="team"/> in squad <paramref name="squadId"/>, in squad order.</summary>
    public static IReadOnlyList<string> TeamMembers(ScenarioRun sim, string team, string squadId = "r1")
    {
        ArgumentNullException.ThrowIfNull(sim);
        return [.. sim.Squad(squadId).Members.Where(m => m.Team == team).Select(m => m.UnitId)];
    }

    /// <summary>A team's place (AD3): the mean position of its members in action.</summary>
    public static Vec2 Place(ScenarioRun sim, string team, string squadId = "r1")
    {
        var inAction = TeamMembers(sim, team, squadId).Select(sim.Unit).Where(u => u.Health != Health.OutOfAction).ToList();
        if (inAction.Count == 0)
        {
            throw new ScenarioAssertionException($"Team '{team}' has nobody in action.");
        }

        return new Vec2(inAction.Average(u => u.Position.X), inAction.Average(u => u.Position.Y));
    }

    /// <summary>
    /// How far along <paramref name="axisDirection"/> (a unit vector, from <paramref name="axisStart"/>) a point lies: the
    /// tests' measure of progress toward the objective along the axis.
    /// </summary>
    public static double Along(Vec2 point, Vec2 axisStart, Vec2 axisDirection) => (point - axisStart).Dot(axisDirection);

    /// <summary>The teams that have a member on its way to a firing position this tick (a bound, AD2).</summary>
    public static IReadOnlyList<string> TeamsMoving(ScenarioRun sim, string squadId = "r1")
    {
        ArgumentNullException.ThrowIfNull(sim);
        var squad = sim.Squad(squadId);
        return [.. squad.Members
            .Where(m => sim.Unit(m.UnitId).Activity == UnitActivity.MovingToFiringPosition)
            .Select(m => m.Team).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// The members of a bound's team that are not ready to fire (AD2): in action and able to move, but still on their way,
    /// changing posture, standing, or farther from the intermediate point than the team's line reaches (half of it, the
    /// squad interval, plus 2 m). Empty when the team is ready.
    /// </summary>
    public static IReadOnlyList<string> NotReadyToFire(ScenarioRun sim, Bound bound, string squadId = "r1")
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(bound);
        return [.. TeamMembers(sim, bound.Team, squadId).Where(id =>
        {
            var unit = sim.Unit(id);
            if (unit.Health is Health.OutOfAction or Health.Pinned)
            {
                return false; // unable to move: does not hold the next bound up
            }

            return unit.Activity is UnitActivity.MovingToFiringPosition or UnitActivity.ChangingPosture ||
                unit.Posture == Posture.Standing ||
                unit.Position.Xy.DistanceTo(bound.Point) > SpecSquad.IntervalMeters + 2;
        })];
    }

    [GeneratedRegex(@"^Bound (?<team>\S+) \((?<x>-?[0-9.]+), (?<y>-?[0-9.]+)\)$", RegexOptions.CultureInvariant)]
    private static partial Regex BoundText();
}
