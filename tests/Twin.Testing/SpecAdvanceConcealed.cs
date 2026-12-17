using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.World;

namespace Twin.Testing;

/// <summary>
/// Backlog 0006 part A2g (EW1–EW6) as the tests measure it: how much of the way a member walked on a bound lay in a known
/// enemy's sight.
/// </summary>
public static partial class SpecAdvance
{
    /// <summary>A walked way is sampled every this many metres when measuring how much of it lay in sight (A2g, EW1).</summary>
    public const double WaySampleMeters = 2;

    /// <summary>
    /// The tests let a walked way lie this many metres more in sight than <see cref="ExposedShare"/> of its length: a member
    /// does not walk its planned way exactly (it steps round its mates and turns to its spot), and both are sampled every
    /// <see cref="WaySampleMeters"/>. **[PROPOSAL]**
    /// </summary>
    public const double ExposedToleranceMeters = 4;

    /// <summary>How long a walked way was, and how many metres of it lay in an enemy's sight (A2g, EW1).</summary>
    /// <param name="LengthMeters">The way's length.</param>
    /// <param name="ExposedMeters">The metres of it in sight.</param>
    public readonly record struct WayExposure(double LengthMeters, double ExposedMeters)
    {
        /// <summary>The share of the way in sight; 0 for a way of no length.</summary>
        public double Share => LengthMeters > 0 ? ExposedMeters / LengthMeters : 0;

        /// <summary>True if more of the way lay in sight than EW1 allows, with <see cref="ExposedToleranceMeters"/>.</summary>
        public bool TooExposed => ExposedMeters > (ExposedShare * LengthMeters) + ExposedToleranceMeters;
    }

    /// <summary>
    /// Where <paramref name="unitId"/> walked between two moments of the run: its trail (<see cref="ScenarioRun.Trail"/>) from
    /// the tick at <paramref name="fromSeconds"/> to the tick at <paramref name="toSeconds"/> (the run starts at 0 s).
    /// </summary>
    public static IReadOnlyList<Vec2> WalkedWay(ScenarioRun sim, string unitId, double fromSeconds, double toSeconds)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var trail = sim.Trail(unitId);
        var tick = sim.Simulation.Config.TickSeconds;
        var from = Math.Clamp((int)Math.Round(fromSeconds / tick), 0, trail.Count - 1);
        var to = Math.Clamp((int)Math.Round(toSeconds / tick), from, trail.Count - 1);
        return [.. trail.Skip(from).Take(to - from + 1)];
    }

    /// <summary>
    /// How much of <paramref name="way"/> lay in the sight of an enemy at one of <paramref name="enemies"/> (A2g, "in
    /// sight"): a point is in sight when a crouching fighter's aim point there is visible, as for spotting, from the eye of a
    /// standing fighter at the enemy's place (the most an enemy there can see). The way is cut into pieces of at most
    /// <see cref="WaySampleMeters"/>; a piece counts as in sight when its middle is.
    /// </summary>
    public static WayExposure Exposure(ScenarioRun sim, IReadOnlyList<Vec2> way, IEnumerable<Vec2> enemies)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(way);
        ArgumentNullException.ThrowIfNull(enemies);
        if (sim.Terrain is not IWorldQuery world)
        {
            throw new ScenarioAssertionException("Measuring a way in sight needs a world with ground heights.");
        }

        var rules = sim.Simulation.Config.Combat;
        var eyes = enemies.Select(e => e.WithZ(world.GroundHeight(e.X, e.Y) + rules.Standing.EyeHeight)).ToList();
        bool InSight(Vec2 p)
        {
            var aim = p.WithZ(world.GroundHeight(p.X, p.Y) + rules.Crouching.AimHeight);
            return eyes.Any(eye => LineOfSight.Between(world, eye, aim, rules).IsVisible(rules));
        }

        double length = 0, exposed = 0;
        for (var i = 1; i < way.Count; i++)
        {
            var (a, b) = (way[i - 1], way[i]);
            var piece = a.DistanceTo(b);
            if (piece <= 1e-9)
            {
                continue;
            }

            var steps = Math.Max(1, (int)Math.Ceiling(piece / WaySampleMeters));
            for (var s = 0; s < steps; s++)
            {
                if (InSight(a + ((b - a) * ((s + 0.5) / steps))))
                {
                    exposed += piece / steps;
                }
            }

            length += piece;
        }

        return new WayExposure(length, exposed);
    }

    /// <summary>
    /// The way each member of a bound's team walked on every bound so far (A2g, EW1): from the tick the bound was ordered to
    /// the tick the next bound was, the advance ended, or now, whichever is first. In bound order, each team's members in
    /// squad order.
    /// </summary>
    public static IReadOnlyList<(Bound Bound, string UnitId, IReadOnlyList<Vec2> Way)> BoundWays(ScenarioRun sim, string squadId = "r1")
    {
        ArgumentNullException.ThrowIfNull(sim);
        var bounds = Bounds(sim);
        var ends = sim.Events.OfType<AdvanceEnded>().Where(e => e.SquadId == squadId).Select(e => e.Time).ToList();
        var ways = new List<(Bound, string, IReadOnlyList<Vec2>)>();
        for (var i = 0; i < bounds.Count; i++)
        {
            var bound = bounds[i];
            var until = i + 1 < bounds.Count ? bounds[i + 1].Time : sim.TimeSeconds;
            until = ends.Where(t => t >= bound.Time).Prepend(until).Min();
            foreach (var member in TeamMembers(sim, bound.Team, squadId))
            {
                ways.Add((bound, member, WalkedWay(sim, member, bound.Time, until)));
            }
        }

        return ways;
    }

    /// <summary>
    /// The members' ways on the bounds so far (<see cref="BoundWays"/>) that lay more in the sight of an enemy at one of
    /// <paramref name="enemies"/> than EW1 allows (<see cref="WayExposure.TooExposed"/>), each described for a failure
    /// message. Empty when every way was concealed.
    /// </summary>
    public static IReadOnlyList<string> ExposedBoundWays(ScenarioRun sim, IReadOnlyList<Vec2> enemies, string squadId = "r1")
    {
        ArgumentNullException.ThrowIfNull(enemies);
        return [.. BoundWays(sim, squadId)
            .Select(w => (w.Bound, w.UnitId, w.Way, Exposure: Exposure(sim, w.Way, enemies)))
            .Where(w => w.Exposure.TooExposed)
            .Select(w => FormattableString.Invariant(
                $"t={w.Bound.Time:0.#}: {w.UnitId} ({w.Bound.Team}) walked {w.Exposure.LengthMeters:0.#} m from ({w.Way[0].X:0.#}, {w.Way[0].Y:0.#}) to ({w.Way[^1].X:0.#}, {w.Way[^1].Y:0.#}), {w.Exposure.ExposedMeters:0.#} m ({w.Exposure.Share:P0}) in sight"))];
    }
}
