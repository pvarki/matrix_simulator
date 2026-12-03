using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Systems;

/// <summary>
/// Finds a firing / defensive position in an area for an expected threat (backlog 0007), where
/// <see cref="FiringPositionSearch"/> (0005) finds one against a known enemy. The threat is a sector, so each candidate
/// is judged against sample points spread across the sector at <see cref="Distances"/> from the candidate:
/// <list type="bullet">
/// <item>Cover: the share of the samples from which a standing attacker cannot see the fighter lying prone there.</item>
/// <item>Field of fire: the share of the samples the fighter sees crouching, in weapon range. A candidate with none is
/// rejected, however well hidden.</item>
/// <item>Elevation: the candidate's ground above the mean ground at the samples, capped (a small bonus).</item>
/// <item>Cost: the way there, as a share of a cap (a small penalty).</item>
/// </list>
/// The highest score wins; ties go to the point nearest the fighter, then grid order. Candidates are the points of
/// 0003's grid that the fighter can walk to (slope, cliffs, hard boundaries, forest edges: ADR 0009, ADR 0010) and stand
/// on. Deterministic: fixed grid and sample order, no hashing. The distances, weights and caps are starting values
/// <b>[PROPOSAL]</b> to calibrate; they are not configuration yet.
/// </summary>
internal static class DefendPositionSearch
{
    /// <summary>How far from a candidate the sample points of the threat sector lie.</summary>
    private static readonly double[] Distances = [50, 100, 150, 200, 250, 300];

    /// <summary>Directions sampled across the threat sector (its edges and the points between).</summary>
    private const int Directions = 5;

    private const double CoverWeight = 0.4;
    private const double FieldOfFireWeight = 0.4;
    private const double ElevationWeight = 0.1;
    private const double CostWeight = 0.1;

    /// <summary>An elevation of this many metres above the threat's ground scores 1.</summary>
    private const double ElevationCapMeters = 10;

    /// <summary>A way of this many metres scores a cost of 1.</summary>
    private const double CostCapMeters = 200;

    /// <summary>How far outside the area's bounds the search reaches, so a way round an obstacle is found.</summary>
    private const double DetourMeters = 60;

    private const int MaxAlternatives = 5;

    /// <summary>The longest side of the bounds of an area a fighter may be ordered to search (<b>[PROPOSAL]</b>).</summary>
    internal const double MaxAreaSideMeters = 300;

    /// <summary>The farthest corner of the area's bounds may lie this far from the fighter (<b>[PROPOSAL]</b>).</summary>
    internal const double MaxDistanceMeters = 500;

    /// <summary>The chosen position's route and why it was chosen.</summary>
    internal sealed record Choice(List<Vec2> Route, PositionScore Score, IReadOnlyList<ScoredPosition> Alternatives, bool NoCoverAvailable);

    /// <summary>The best position in <paramref name="area"/> for <paramref name="threat"/>, or null if there is none.</summary>
    public static Choice? Choose(Simulation simulation, Unit agent, Orders.DefenceArea area, ObservationSector threat)
    {
        if (simulation.Terrain is not IWorldQuery world || agent.Profile is null || agent.Combatant is null)
        {
            return null;
        }

        var rules = simulation.Config.Combat;
        var (southWest, northEast) = area.Bounds;
        var start = agent.Position.Xy;
        var farthest = new[] { southWest, northEast, new Vec2(southWest.X, northEast.Y), new Vec2(northEast.X, southWest.Y) }
            .Max(corner => corner.DistanceTo(start));
        var grid = new CoverSearch.Grid(world, agent, rules.Doctrine.Drill.SearchGridMeters, farthest + DetourMeters, []);
        grid.Explore();

        var directions = SampleDirections(threat);
        var range = agent.Combatant.Weapon.MaxRangeMeters;
        var scored = new List<(Vec2 Point, PositionScore Score, int Node)>();
        foreach (var node in grid.Reached())
        {
            var point = grid.Point(node);
            if (!area.Contains(point) || !SquadSlots.CanStand(simulation, agent, null, point))
            {
                continue;
            }

            var score = Score(world, rules, range, point, directions, grid.RouteTo(node));
            if (score.FieldOfFire > 0)
            {
                scored.Add((point, score, node));
            }
        }

        if (scored.Count == 0)
        {
            return null;
        }

        // Highest total first; the sort is stable, so ties keep the grid's order (nearest the fighter first).
        var ranked = scored.OrderByDescending(s => s.Score.Total).ToList();
        var best = ranked[0];
        return new Choice(
            grid.RouteTo(best.Node),
            best.Score,
            ranked.Skip(1).Take(MaxAlternatives).Select(s => new ScoredPosition(s.Point, s.Score)).ToList(),
            scored.All(s => s.Score.Cover <= 0));
    }

    private static PositionScore Score(
        IWorldQuery world, CombatRules rules, double range, Vec2 point, IReadOnlyList<Vec2> directions, IReadOnlyList<Vec2> route)
    {
        var ground = world.GroundHeight(point.X, point.Y);
        var crouchEye = point.WithZ(ground + rules.Crouching.EyeHeight);
        var proneAim = point.WithZ(ground + rules.Prone.AimHeight);
        int samples = 0, seen = 0, exposed = 0;
        double groundAtSamples = 0;
        foreach (var direction in directions)
        {
            foreach (var distance in Distances)
            {
                var sample = point + (direction * distance);
                if (!world.IsInside(sample.X, sample.Y))
                {
                    continue; // nothing to see or be seen from beyond the map
                }

                var sampleGround = world.GroundHeight(sample.X, sample.Y);
                samples++;
                groundAtSamples += sampleGround;
                var target = sample.WithZ(sampleGround + rules.Standing.AimHeight);
                if (crouchEye.DistanceTo(target) <= range && LineOfSight.Between(world, crouchEye, target, rules).IsVisible(rules))
                {
                    seen++;
                }

                var attackerEye = sample.WithZ(sampleGround + rules.Standing.EyeHeight);
                if (LineOfSight.Between(world, attackerEye, proneAim, rules).IsVisible(rules))
                {
                    exposed++;
                }
            }
        }

        if (samples == 0)
        {
            return new PositionScore(0, 0, 0, 0, 0);
        }

        var cover = 1 - ((double)exposed / samples);
        var field = (double)seen / samples;
        var elevation = Math.Clamp((ground - (groundAtSamples / samples)) / ElevationCapMeters, 0, 1);
        var cost = Math.Clamp(Length(route) / CostCapMeters, 0, 1);
        var total = (CoverWeight * cover) + (FieldOfFireWeight * field) + (ElevationWeight * elevation) - (CostWeight * cost);
        return new PositionScore(cover, field, elevation, cost, total);
    }

    /// <summary>Unit vectors across the sector, from one edge to the other, the middle one at its centre.</summary>
    private static List<Vec2> SampleDirections(ObservationSector threat)
    {
        var centre = threat.Centre.Normalized();
        var directions = new List<Vec2>(Directions);
        for (var k = 0; k < Directions; k++)
        {
            var angle = ((((double)k / (Directions - 1)) - 0.5) * threat.WidthDegrees) * Math.PI / 180;
            var (sin, cos) = Math.SinCos(angle);
            directions.Add(new Vec2((centre.X * cos) - (centre.Y * sin), (centre.X * sin) + (centre.Y * cos)));
        }

        return directions;
    }

    private static double Length(IReadOnlyList<Vec2> route)
    {
        double length = 0;
        for (var i = 1; i < route.Count; i++)
        {
            length += route[i - 1].DistanceTo(route[i]);
        }

        return length;
    }
}
