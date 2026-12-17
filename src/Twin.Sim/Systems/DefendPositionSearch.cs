using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Decisions;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Systems;

/// <summary>
/// Finds a firing / defensive position in an area for an expected threat (backlog 0007), where
/// <see cref="FiringPositionSearch"/> (0005) finds one against a known enemy. The threat is a sector, so a spot is
/// judged against sample points spread across the sector at <see cref="Distances"/> from it:
/// <list type="bullet">
/// <item>Cover: the share of the samples from which a standing attacker cannot see the fighter lying prone there.</item>
/// <item>Field of fire: the share of the samples the fighter sees crouching, in weapon range. A spot with none is
/// rejected, however well hidden.</item>
/// <item>Elevation: the spot's ground above the mean ground at the samples, capped (a small bonus).</item>
/// <item>Cost: the way there, as a share of a cap (a small penalty).</item>
/// <item>Pit: the protection of a pit at the spot as a share of the most a pit gives, weighted as cover (backlog
/// 0014).</item>
/// </list>
/// <para>
/// The search works within a fixed effort, like a soldier looking around (decided 2026-12-03): scoring every reachable
/// point took seconds on real terrain. It looks at spots on a lattice over the area, coarse enough that there are at
/// most <see cref="MaxSpots"/>, and takes a quick look at each (the sector's centre and both edges, at one distance).
/// Spots in quick-look order get the full score until enough with a field of fire are found; then the lattice is halved
/// around the best spot down to the search grid, with the effort for that set aside first. The best spot found wins,
/// which need not be the best point of the whole area. The effort is counted in sight lines, at most
/// <see cref="MaxSightLines"/>, never in time, so the choice is deterministic (ADR 0005); ties go to the earlier spot in
/// grid order (nearest the fighter first). Before the lattice, the deepest pits worth a look in the ground searched get
/// the full score as spots of their own, as a pit often lies between the grid's points (<see cref="PitsLooked"/>,
/// backlog 0014). Spots are the points of 0003's grid that the fighter can walk to (slope,
/// cliffs, hard boundaries, forest edges: ADR 0009, ADR 0010) and stand on. The walk stays in a box around the fighter
/// and the area, 60 m wider on each side, and only if that reaches no point of the area does it walk the whole radius
/// (a long way round an obstacle). The distances, weights, caps and effort are starting values <b>[PROPOSAL]</b> to
/// calibrate; they are not configuration yet.
/// </para>
/// </summary>
internal static class DefendPositionSearch
{
    /// <summary>How far from a spot the sample points of the threat sector lie.</summary>
    private static readonly double[] Distances = [50, 100, 150, 200, 250, 300];

    /// <summary>The quick look: along the sector's centre at a near and a far distance, and along both edges between.</summary>
    private const double QuickNear = 100, QuickFar = 200, QuickEdge = 150;

    /// <summary>Directions sampled across the threat sector (its edges and the points between).</summary>
    private const int Directions = 5;

    /// <summary>Sight lines a full score casts at most: each sample is looked at both ways.</summary>
    private static readonly int FullScoreSightLines = 2 * Directions * Distances.Length;

    /// <summary>Sight lines a quick look casts at most.</summary>
    private const int QuickLookSightLines = 2 * 4;

    private const double CoverWeight = 0.4;
    private const double FieldOfFireWeight = 0.4;
    private const double ElevationWeight = 0.1;
    private const double CostWeight = 0.1;

    /// <summary>The cost weight while improving a held position in calm time: the walk hardly matters (backlog 0008).</summary>
    private const double CalmCostWeight = 0.02;

    /// <summary>Forest at the spot (backlog 0008, <b>[PROPOSAL]</b>).</summary>
    private const double ConcealmentWeight = 0.1;

    /// <summary>A forest edge facing the threat; multiplied by 1 + elevation, so higher ground scores more (0008).</summary>
    private const double ForestEdgeWeight = 0.15;

    /// <summary>
    /// In calm time, the penalty for open ground: a spot loses this × (1 − its forest points), so open ground or a lone
    /// bush loses it in full and deep forest not at all (0008, changed 2026-12-03, <b>[PROPOSAL]</b>).
    /// </summary>
    private const double CalmOpenGroundWeight = 0.2;

    /// <summary>
    /// The penalty for being off the best distance to the nearest teammate (0008, decided 2026-12-04, <b>[PROPOSAL]</b>).
    /// </summary>
    private const double SpacingWeight = 0.4;

    /// <summary>
    /// The best distance to the nearest teammate follows the squad doctrine's interval between neighbours (0004,
    /// <see cref="Squads.SquadDoctrine.IntervalMeters"/>): the interval in forest, this many times it in the open
    /// (0008, decided 2026-12-04, <b>[PROPOSAL]</b>).
    /// </summary>
    private const double OpenSpacingFactor = 2;

    /// <summary>
    /// Too far from the nearest teammate, the penalty grows over this span beyond the best distance, so a teammate well
    /// off still pulls; too close, it grows over the best distance itself (0008, changed 2026-12-04, <b>[PROPOSAL]</b>).
    /// </summary>
    private const double FarSpacingSpanMeters = 50;

    /// <summary>
    /// The penalty for a teammate standing in the fighter's line of fire, toward the threat (0008, decided 2026-12-04,
    /// <b>[PROPOSAL]</b>).
    /// </summary>
    private const double FireLaneWeight = 0.4;

    /// <summary>A teammate ahead within this angle of the threat's centre direction stands in the line of fire (0008).</summary>
    private const double FireLaneDegrees = 30;

    /// <summary>
    /// A sample point a teammate in position also sees counts this much less (backlog 0009 stage D3b, <b>[PROPOSAL]</b>):
    /// members of a placed squad spread their fields of fire. Seeing such a point still pays.
    /// </summary>
    private const double OverlapWeight = 0.1;

    /// <summary>
    /// A member of a placed squad takes only spots that see at least this share of what the best-seeing spot it looked at
    /// sees (backlog 0009 stage D3b, <b>[PROPOSAL]</b>).
    /// </summary>
    private const double CoverItsSectorShare = 0.5;

    /// <summary>The penalty for lying outside the ordered area beyond the free margin (0008).</summary>
    private const double OutsideAreaWeight = 0.4;

    /// <summary>Up to this far outside the ordered area a spot in the open carries no penalty (0008).</summary>
    private const double FreeMarginMeters = 30;

    /// <summary>The free margin for a spot in forest: keeping in touch is harder there (0008, changed 2026-12-03).</summary>
    private const double ForestFreeMarginMeters = 20;

    /// <summary>Beyond the free margin the penalty is ((d - margin) / this)², at most 1 (0008).</summary>
    private const double OutsideScaleMeters = 30;

    /// <summary>A forest spot counts as an edge if open ground lies within this far along the threat's centre (0008).</summary>
    private const double EdgeLookMeters = 10;

    /// <summary>
    /// Forest this deep counts in full (0008, changed 2026-12-03): the gap from the spot's map cell to the nearest open
    /// cell. Shallower forest counts in proportion, a lone forest cell not at all.
    /// </summary>
    private const double FullForestDepthMeters = 5;

    /// <summary>While improving, the fighter looks within this far of where it is (0008, <b>[PROPOSAL]</b>).</summary>
    internal const double ImproveRadiusMeters = 40;

    /// <summary>An elevation of this many metres above the threat's ground scores 1.</summary>
    private const double ElevationCapMeters = 10;

    /// <summary>A way of this many metres scores a cost of 1.</summary>
    private const double CostCapMeters = 200;

    /// <summary>How far outside the area's bounds the search reaches, so a way round an obstacle is found.</summary>
    private const double DetourMeters = 60;

    private const int MaxAlternatives = 5;

    /// <summary>At most this many spots on the first lattice get a quick look (<b>[PROPOSAL]</b>).</summary>
    internal const int MaxSpots = 60;

    /// <summary>Spots with a field of fire the first pass looks for before it stops (<b>[PROPOSAL]</b>).</summary>
    private const int FullyScored = 10;

    /// <summary>
    /// The search looks at this many of the deepest pits worth a look in the ground it searches, as spots of their own
    /// (backlog 0014, decided 2026-12-07: a soldier notices holes nearby; <b>[PROPOSAL]</b>): a pit lies off the search
    /// grid as often as not.
    /// </summary>
    internal const int PitsLooked = 5;

    /// <summary>Around the best spot, this many of the best neighbours at each finer lattice get the full score.</summary>
    private const int RefinedPerStep = 1;

    /// <summary>One refinement step at most: a quick look at four neighbours and the full score for the best.</summary>
    private static readonly int RefineStepSightLines = (4 * QuickLookSightLines) + (RefinedPerStep * FullScoreSightLines);

    /// <summary>The most sight lines one choice casts (<b>[PROPOSAL]</b>, about 50 ms on st1).</summary>
    internal const int MaxSightLines = 1500;

    /// <summary>The longest side of the bounds of an area a fighter may be ordered to search (<b>[PROPOSAL]</b>).</summary>
    internal const double MaxAreaSideMeters = 300;

    /// <summary>The farthest corner of the area's bounds may lie this far from the fighter (<b>[PROPOSAL]</b>).</summary>
    internal const double MaxDistanceMeters = 500;

    /// <summary>What the search found: a position (<see cref="Route"/> not null) or why there is none.</summary>
    internal sealed record Choice(
        List<Vec2>? Route,
        PositionScore? Score,
        IReadOnlyList<ScoredPosition> Alternatives,
        bool NoCoverAvailable,
        int SpotsLooked,
        int SightLines,
        PositionNotFoundReason? NotFound);

    /// <summary>
    /// The best position found in <paramref name="area"/> for <paramref name="threat"/>, or why there is none.
    /// <paramref name="permits"/> are the crossings the order allows: none for an order of the operator's, the squad's
    /// defence's for a position the squad gave (<see cref="DefencePreparation.Permits"/>). The pits in
    /// <paramref name="pitsSetAside"/> count for nothing and are not looked at: none for an order of the operator's, the
    /// squad's defence's for a position the squad gave (<see cref="DefencePreparation.PitsSetAside"/>).
    /// </summary>
    public static Choice? Choose(
        Simulation simulation, Unit agent, Orders.DefenceArea area, ObservationSector threat, IReadOnlyList<CrossingPermit> permits,
        IReadOnlyList<Pit> pitsSetAside)
    {
        if (simulation.Terrain is not IWorldQuery world || agent.Profile is null || agent.Combatant is null)
        {
            return null;
        }

        var (grid, cells, order) = WalkArea(simulation, agent, area, world, permits);
        return Search(new Looker(simulation, world, simulation.Config.Combat, agent.Combatant.Weapon.MaxRangeMeters, threat, area, calm: false, Teammates(simulation, agent), simulation.Config.SquadDoctrine.IntervalMeters, SquadSpacing(agent), pitsSetAside),
            grid, cells, order, Pits(simulation, agent, area.Contains, pitsSetAside));
    }

    /// <summary>
    /// A place for a fighter coming level (backlog 0006 A2g, CL2): the best position in <paramref name="area"/>, as
    /// <see cref="Choose"/> finds it, among only the spots from which <paramref name="canFire"/> holds. It spaces itself at
    /// the squad interval from <paramref name="teammates"/> (where they stand, or where they are going) and keeps out of
    /// their lines of fire. Null if the fighter cannot search; a choice with no route if there is no such spot.
    /// </summary>
    public static Choice? ChooseLevel(
        Simulation simulation, Unit agent, Orders.DefenceArea area, ObservationSector threat, IReadOnlyList<CrossingPermit> permits,
        Func<Vec2, bool> canFire, IReadOnlyList<Vec2> teammates)
    {
        if (simulation.Terrain is not IWorldQuery world || agent.Profile is null || agent.Combatant is null)
        {
            return null;
        }

        var interval = simulation.Config.SquadDoctrine.IntervalMeters;
        var (grid, cells, order) = WalkArea(simulation, agent, area, world, permits, canFire);
        return Search(new Looker(simulation, world, simulation.Config.Combat, agent.Combatant.Weapon.MaxRangeMeters, threat, area, calm: false, new Team([], teammates), interval, interval, []),
            grid, cells, order, []);
    }

    /// <summary>
    /// The way to the reachable point of <paramref name="area"/> nearest its centre (backlog 0009, stage D3b): where a
    /// squad member with no field of fire in its slice goes to hold and keep looking, or a member walking back to a spot it
    /// remembers (backlog 0013). Null if no point can be reached. <paramref name="permits"/> as for <see cref="Choose"/>.
    /// </summary>
    public static List<Vec2>? RouteInto(Simulation simulation, Unit agent, Orders.DefenceArea area, IReadOnlyList<CrossingPermit> permits)
    {
        if (simulation.Terrain is not IWorldQuery world || agent.Profile is null)
        {
            return null;
        }

        var (grid, cells, order) = WalkArea(simulation, agent, area, world, permits);
        if (order.Count == 0)
        {
            return null;
        }

        // Nearest the centre; of equals, the one nearest the fighter (grid order).
        var best = order.OrderBy(c => grid.Point(cells[c].Node).DistanceTo(area.Centre)).ThenBy(c => cells[c].Index).First();
        return grid.RouteTo(cells[best].Node);
    }

    /// <summary>
    /// Walks the grid from the fighter toward <paramref name="area"/> and collects the reachable points of the area it
    /// can stand on (0007): within a box around the fighter and the area, or, finding none, the whole radius. With
    /// <paramref name="accept"/>, only the points it accepts.
    /// </summary>
    private static (SearchGrid Grid, SortedDictionary<(int I, int J), (int Node, int Index)> Cells, List<(int I, int J)> Order) WalkArea(
        Simulation simulation, Unit agent, Orders.DefenceArea area, IWorldQuery world, IReadOnlyList<CrossingPermit> permits,
        Func<Vec2, bool>? accept = null)
    {
        Func<Vec2, bool> candidate = accept is null ? area.Contains : p => area.Contains(p) && accept(p);
        var spacing = simulation.Config.Combat.Doctrine.Drill.SearchGridMeters;
        var (southWest, northEast) = area.Bounds;
        var start = agent.Position.Xy;
        var farthest = new[] { southWest, northEast, new Vec2(southWest.X, northEast.Y), new Vec2(northEast.X, southWest.Y) }
            .Max(corner => corner.DistanceTo(start));
        // The walk stays near the way from the fighter to the area: within the radius and a box around both.
        var detour = new Vec2(DetourMeters, DetourMeters);
        var box = (new Vec2(Math.Min(start.X, southWest.X), Math.Min(start.Y, southWest.Y)) - detour,
            new Vec2(Math.Max(start.X, northEast.X), Math.Max(start.Y, northEast.Y)) + detour);
        var walked = Walk(simulation, agent, candidate, world, spacing, farthest + DetourMeters, permits, box);
        if (walked.Order.Count == 0)
        {
            // The only way may run round an obstacle outside the box: walk the whole radius, as without the box.
            walked = Walk(simulation, agent, candidate, world, spacing, farthest + DetourMeters, permits, null);
        }

        return walked;
    }

    /// <summary>The best distance to its neighbours a squad leader set on the fighter's order (stage D3b); null otherwise.</summary>
    private static double? SquadSpacing(Unit agent) => agent.CurrentOrder is Orders.DefendPosition { SpacingMeters: { } spacing } ? spacing : null;

    /// <summary>
    /// The best position found within <see cref="ImproveRadiusMeters"/> of where <paramref name="agent"/> stands, scored with
    /// the calm weights (backlog 0008): the ordered area is a penalty here, not a limit. Null if the fighter cannot search.
    /// <paramref name="attempt"/> shifts the lattice of spots looked at (half a step, in turn along both axes, then each),
    /// so that looks in a row see different spots. <paramref name="permits"/> and <paramref name="pitsSetAside"/> as for
    /// <see cref="Choose"/>.
    /// </summary>
    public static Choice? Improve(
        Simulation simulation, Unit agent, Orders.DefenceArea area, ObservationSector threat, IReadOnlyList<CrossingPermit> permits,
        IReadOnlyList<Pit> pitsSetAside, int attempt = 0)
    {
        if (simulation.Terrain is not IWorldQuery world || agent.Profile is null || agent.Combatant is null)
        {
            return null;
        }

        var spacing = simulation.Config.Combat.Doctrine.Drill.SearchGridMeters;
        var start = agent.Position.Xy;
        var looker = new Looker(simulation, world, simulation.Config.Combat, agent.Combatant.Weapon.MaxRangeMeters, threat, area, calm: true, Teammates(simulation, agent), simulation.Config.SquadDoctrine.IntervalMeters, SquadSpacing(agent), pitsSetAside);
        var (grid, cells, order) = Walk(
            simulation, agent, p => p.DistanceTo(start) <= ImproveRadiusMeters && looker.OutsideArea(p) < 1, world, spacing,
            ImproveRadiusMeters + DetourMeters, permits, null);
        var pits = Pits(simulation, agent, p => p.DistanceTo(start) <= ImproveRadiusMeters && looker.OutsideArea(p) < 1, pitsSetAside);
        return Search(looker, grid, cells, order, pits, attempt);
    }

    /// <summary>
    /// How the spot where <paramref name="agent"/> stands scores with the calm weights (backlog 0008).
    /// <paramref name="pitsSetAside"/> as for <see cref="Choose"/>.
    /// </summary>
    public static PositionScore? ScoreHere(
        Simulation simulation, Unit agent, Orders.DefenceArea area, ObservationSector threat, IReadOnlyList<Pit>? pitsSetAside = null)
    {
        if (simulation.Terrain is not IWorldQuery world || agent.Combatant is null)
        {
            return null;
        }

        var here = agent.Position.Xy;
        return new Looker(simulation, world, simulation.Config.Combat, agent.Combatant.Weapon.MaxRangeMeters, threat, area, calm: true, Teammates(simulation, agent), simulation.Config.SquadDoctrine.IntervalMeters, SquadSpacing(agent), pitsSetAside ?? [])
            .Score(here, quick: false, [here]);
    }

    /// <summary>
    /// How <paramref name="point"/> scores for <paramref name="agent"/> as a squad leader sees it (backlog 0009, stage D3):
    /// the calm score for the whole of <paramref name="threat"/>, without the walk there and without teammates (no spacing,
    /// no line of fire); and which of the sector's sample points (directions by distances, from the spot) it sees: null
    /// for a point off the map (stage D3b). Null if the spot cannot be scored. <paramref name="pitsSetAside"/> as for
    /// <see cref="Choose"/>.
    /// </summary>
    public static (PositionScore Score, IReadOnlyList<bool?> Seen)? LookForSquad(
        Simulation simulation, Unit agent, Vec2 point, Orders.DefenceArea area, ObservationSector threat, IReadOnlyList<Pit> pitsSetAside)
    {
        if (simulation.Terrain is not IWorldQuery world || agent.Combatant is null)
        {
            return null;
        }

        var seen = new List<bool?>();
        var score = new Looker(simulation, world, simulation.Config.Combat, agent.Combatant.Weapon.MaxRangeMeters, threat, area, calm: true, new Team([], []), simulation.Config.SquadDoctrine.IntervalMeters, null, pitsSetAside)
            .Score(point, quick: false, [point], seen);
        return (score, seen);
    }

    /// <summary>
    /// The quick look of <see cref="LookForSquad"/> (four sample points, as a fighter's own search looks at a spot first):
    /// for the leader to pick, among a few spots, the one worth a full look (stage D3b). Null without a terrain or weapon.
    /// <paramref name="pitsSetAside"/> as for <see cref="Choose"/>.
    /// </summary>
    public static PositionScore? QuickLookForSquad(
        Simulation simulation, Unit agent, Vec2 point, Orders.DefenceArea area, ObservationSector threat, IReadOnlyList<Pit> pitsSetAside)
    {
        if (simulation.Terrain is not IWorldQuery world || agent.Combatant is null)
        {
            return null;
        }

        return new Looker(simulation, world, simulation.Config.Combat, agent.Combatant.Weapon.MaxRangeMeters, threat, area, calm: true, new Team([], []), simulation.Config.SquadDoctrine.IntervalMeters, null, pitsSetAside)
            .Score(point, quick: true, [point]);
    }

    /// <summary>
    /// The sample points of <paramref name="threat"/> in front of <paramref name="at"/>, in the order of a full score:
    /// every direction across the sector at every distance (stage D3b).
    /// </summary>
    public static IReadOnlyList<Vec2> SamplePoints(ObservationSector threat, Vec2 at) =>
        [.. SampleDirections(threat).SelectMany(d => Distances.Select(r => at + (d * r)))];

    /// <summary>
    /// Whether <paramref name="viewer"/>, crouching at <paramref name="from"/>, sees each of <paramref name="points"/>
    /// (a standing figure there, within its weapon's range), as the full score judges it (stage D3b).
    /// </summary>
    public static bool[] Sees(Simulation simulation, Unit viewer, Vec2 from, IReadOnlyList<Vec2> points)
    {
        var sees = new bool[points.Count];
        if (simulation.Terrain is not IWorldQuery world || viewer.Combatant is null)
        {
            return sees;
        }

        var rules = simulation.Config.Combat;
        var eye = from.WithZ(world.GroundHeight(from.X, from.Y) + rules.Crouching.EyeHeight);
        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            if (!world.IsInside(p.X, p.Y))
            {
                continue;
            }

            var target = p.WithZ(world.GroundHeight(p.X, p.Y) + rules.Standing.AimHeight);
            sees[i] = eye.DistanceTo(target) <= viewer.Combatant.Weapon.MaxRangeMeters &&
                      LineOfSight.Between(world, eye, target, rules).IsVisible(rules);
        }

        return sees;
    }

    /// <summary>
    /// Where the fighter's teammates are (backlog 0008): live fighters of the same side with the same unit id, other than
    /// the fighter itself, and among them its chain neighbours. The group's members are numbered in the order they were
    /// placed (<see cref="Unit.PlacedOrder"/>); member k's chain neighbours are the live members just before and after it,
    /// so the chain closes over a member out of action. A teammate walking to a defensive position counts where it is
    /// going; one about to choose its position in this same tick does not count yet. A fighter without a unit id has no
    /// teammates. A member of a squad placed in a defence area (backlog 0009) spaces itself against its squad instead: the
    /// members that have taken their positions, slice by slice from left to right (<see cref="SquadDefending.Chain"/>).
    /// </summary>
    private static Team Teammates(Simulation simulation, Unit agent)
    {
        var members = SquadDefending.Chain(simulation, agent);
        if (members is null)
        {
            if (agent.Combatant is not { UnitId: { } group } own)
            {
                return new Team([], []);
            }

            // A teammate about to choose its own position in this tick is left out: where it stands says nothing about
            // where it will be. The chain closes over it, as over one out of action.
            members = simulation.Units
                .Where(u => (u.Id == agent.Id || (u.Health != Combat.Health.OutOfAction && !simulation.IsAboutToDefend(u.Id))) &&
                            u.Combatant is { } c && c.Side == own.Side && c.UnitId == group)
                .OrderBy(u => u.PlacedOrder)
                .ToList();
        }

        static Vec2 PointOf(Unit u) => u.Defence is { Occupied: false, Route.Count: > 0 } walking ? walking.Route[^1] : u.Position.Xy;
        var index = members.FindIndex(u => u.Id == agent.Id);
        var neighbours = new List<Vec2>(2);
        if (index > 0)
        {
            neighbours.Add(PointOf(members[index - 1]));
        }

        if (index >= 0 && index < members.Count - 1)
        {
            neighbours.Add(PointOf(members[index + 1]));
        }

        return new Team(neighbours, members.Where(u => u.Id != agent.Id).Select(PointOf).ToList());
    }

    /// <summary>A fighter's teammates: its chain neighbours (one or two) and all of them.</summary>
    private sealed record Team(IReadOnlyList<Vec2> Neighbours, IReadOnlyList<Vec2> All);

    private static Choice Search(
        Looker looker, SearchGrid grid, SortedDictionary<(int I, int J), (int Node, int Index)> cells, List<(int I, int J)> order,
        IReadOnlyList<Pit> pits, int attempt = 0)
    {
        if (order.Count == 0)
        {
            return new Choice(null, null, [], false, 0, 0, PositionNotFoundReason.NoReachablePoint);
        }

        var step = LatticeStep(order);
        var half = step / 2;
        (int I, int J)[] shifts = [(0, 0), (half, half), (half, 0), (0, half)];
        var shift = shifts[((attempt % shifts.Length) + shifts.Length) % shifts.Length];
        var looked = order.Where(c => OnLattice((c.I - shift.I, c.J - shift.J), step)).ToList();
        if (looked.Count == 0)
        {
            looked = [order[0]];
        }

        // Quick look at every spot of the first lattice. Spots that saw into the sector come first: a hidden but blind
        // spot can total as much as an open one that sees, and it is rejected in the end. Then the full score, down the
        // list, until enough spots with a field of fire are found or the effort runs out.
        // The refinement's share of the effort is set aside first, so the lattice can be halved down to the search grid.
        var refineSteps = 0;
        for (var s = step; s > 1; s /= 2)
        {
            refineSteps++;
        }

        var reserve = refineSteps * RefineStepSightLines;
        var seen = new SortedSet<(int I, int J)>(looked);
        var scored = new List<(Vec2 Point, PositionScore Score, int Node, (int I, int J) Cell)>();

        // The deepest pits first (backlog 0014), each a spot of its own: a pit often lies between the grid's points. A pit
        // at a grid point is that point's full score, which the lattice then does not repeat.
        var scoredPoints = new SortedSet<(int I, int J)>();
        var pitsLooked = 0;
        foreach (var pit in pits)
        {
            if (pitsLooked >= PitsLooked || !looker.CanAfford(FullScoreSightLines))
            {
                break;
            }

            if (WayOnto(grid, cells, pit.Centre) is not var (point, node, cell))
            {
                continue; // out of reach: it takes no one's place among the pits looked at
            }

            pitsLooked++;
            scored.Add((point, looker.Score(point, quick: false, RouteTo(grid, point, node)), node, cell));
            if (point == grid.Point(node))
            {
                scoredPoints.Add(cell);
            }
        }

        // A pit at a grid point has its full score already: neither the lattice nor its halving looks at that point again
        // or counts it a second time among the spots looked at (review of PR #73).
        seen.UnionWith(scoredPoints);
        var lattice = looked.Where(c => !scoredPoints.Contains(c)).ToList();
        var fromPits = scored.Count(s => s.Score.FieldOfFire > 0);
        var quick = QuickLooks(looker, grid, cells, lattice);
        foreach (var (cell, _) in quick)
        {
            if (scored.Count(s => s.Score.FieldOfFire > 0) - fromPits >= FullyScored || !looker.CanAfford(FullScoreSightLines + reserve))
            {
                break;
            }

            scored.Add(Full(looker, grid, cells, cell));
        }

        // Halve the lattice around the best spot so far until it reaches the search grid.
        var spots = pitsLooked + lattice.Count;
        for (step /= 2; step >= 1 && scored.Count > 0; step /= 2)
        {
            var best = Best(scored, cells);
            var neighbours = Neighbours(best.Cell, step).Where(c => cells.ContainsKey(c) && !seen.Contains(c)).ToList();
            if (!looker.CanAfford((neighbours.Count * QuickLookSightLines) + FullScoreSightLines))
            {
                break;
            }

            spots += neighbours.Count;
            seen.UnionWith(neighbours);
            var nearby = QuickLooks(looker, grid, cells, neighbours);
            foreach (var (cell, _) in nearby.Take(RefinedPerStep))
            {
                if (!looker.CanAfford(FullScoreSightLines))
                {
                    break;
                }

                scored.Add(Full(looker, grid, cells, cell));
            }
        }

        var usable = scored.Where(s => s.Score.FieldOfFire > 0).ToList();
        if (usable.Count == 0)
        {
            return new Choice(null, null, [], false, spots, looker.SightLines, PositionNotFoundReason.NoFieldOfFire);
        }

        if (looker.CoversItsSector)
        {
            // A member of a placed squad must cover its share of the sector (stage D3b): of the spots it looked at it takes
            // only those that see at least half as much as the best-seeing one. Cover then decides among them; a well
            // hidden spot that sees little no longer beats one that sees the whole share.
            var widest = usable.Max(s => s.Score.FieldOfFire);
            usable = [.. usable.Where(s => s.Score.FieldOfFire >= CoverItsSectorShare * widest)];
        }

        // Highest total first; ties go to the spot earlier in grid order (nearest the fighter first).
        var ranked = usable.OrderByDescending(s => s.Score.Total).ThenBy(s => cells[s.Cell].Index).ToList();
        var chosen = ranked[0];
        return new Choice(
            RouteTo(grid, chosen.Point, chosen.Node),
            chosen.Score,
            ranked.Skip(1).Take(MaxAlternatives).Select(s => new ScoredPosition(s.Point, s.Score)).ToList(),
            usable.All(s => s.Score.Cover <= 0),
            spots,
            looker.SightLines,
            null);
    }

    /// <summary>
    /// Walks the grid from the fighter (inside <paramref name="box"/> if given) and collects the reachable points of the
    /// area it can stand on, by their integer grid coordinates, in grid order (nearest the fighter first).
    /// </summary>
    private static (SearchGrid Grid, SortedDictionary<(int I, int J), (int Node, int Index)> Cells, List<(int I, int J)> Order) Walk(
        Simulation simulation, Unit agent, Func<Vec2, bool> candidate, IWorldQuery world, double spacing, double radius,
        IReadOnlyList<CrossingPermit> permits, (Vec2 Min, Vec2 Max)? box)
    {
        // The order may cover the forest edge (backlog 0013's backup positions); otherwise the walk stays in the forest.
        var grid = new SearchGrid(world, agent.Position.Xy, agent.Profile!, spacing, radius, [], permits, box: box);
        grid.Explore();
        var cells = new SortedDictionary<(int I, int J), (int Node, int Index)>();
        var order = new List<(int I, int J)>();
        foreach (var node in grid.Reached())
        {
            var point = grid.Point(node);
            if (!candidate(point) || !SquadSlots.CanStand(simulation, agent, null, point))
            {
                continue;
            }

            var key = ((int)Math.Round((point.X - grid.Start.X) / spacing), (int)Math.Round((point.Y - grid.Start.Y) / spacing));
            cells[key] = (node, order.Count);
            order.Add(key);
        }

        return (grid, cells, order);
    }

    /// <summary>
    /// Quick looks at <paramref name="spots"/> while the effort lasts, best first: spots that saw into the sector come
    /// first, as a hidden but blind spot can total as much as an open one that sees, and it is rejected in the end.
    /// </summary>
    private static List<((int I, int J) Cell, PositionScore Score)> QuickLooks(
        Looker looker, SearchGrid grid, SortedDictionary<(int I, int J), (int Node, int Index)> cells, List<(int I, int J)> spots)
    {
        var looks = new List<((int I, int J) Cell, PositionScore Score)>();
        foreach (var cell in spots)
        {
            if (!looker.CanAfford(QuickLookSightLines))
            {
                break;
            }

            var node = cells[cell].Node;
            looks.Add((cell, looker.Score(grid.Point(node), quick: true, grid.RouteTo(node))));
        }

        return looks.OrderByDescending(s => s.Score.FieldOfFire > 0).ThenByDescending(s => s.Score.Total).ToList();
    }

    private static (Vec2 Point, PositionScore Score, int Node, (int I, int J) Cell) Full(
        Looker looker, SearchGrid grid, SortedDictionary<(int I, int J), (int Node, int Index)> cells, (int I, int J) cell)
    {
        var node = cells[cell].Node;
        var point = grid.Point(node);
        return (point, looker.Score(point, quick: false, grid.RouteTo(node)), node, cell);
    }

    /// <summary>
    /// The pits worth a look whose centre lies in the ground searched (<paramref name="searched"/>) and where
    /// <paramref name="agent"/> can stand, deepest first; of equals, the older first (backlog 0014). The search looks at
    /// the first <see cref="PitsLooked"/> of them it can reach. A pit is worth a look if it adds at least
    /// <see cref="DefendPositionImprovement.MinGain"/> to a score, the least gain that moves a calm fighter: about three
    /// and a half minutes of digging (decided 2026-12-07). It is a cut-off for the effort: every soldier standing idle
    /// starts a pit, and a shallower one is scarcely worth a look; a spot of the lattice in it still counts it. The pits
    /// in <paramref name="setAside"/> are not looked at (<see cref="Choose"/>).
    /// </summary>
    private static List<Pit> Pits(Simulation simulation, Unit agent, Func<Vec2, bool> searched, IReadOnlyList<Pit> setAside)
    {
        var digging = simulation.Config.Digging;
        return [.. simulation.Pits
            .Where(p => digging.ScoreWeight * p.Protection / digging.MaxProtection >= DefendPositionImprovement.MinGain &&
                        !setAside.Contains(p) && searched(p.Centre) && SquadSlots.CanStand(simulation, agent, null, p.Centre))
            .OrderByDescending(p => p.DugSeconds)];
    }

    /// <summary>
    /// The way onto a pit's centre (backlog 0014): by way of the nearest of the four grid points around it that the walk
    /// reached and from which the agent may step onto the centre (<see cref="SearchGrid.CanStepOff"/>: no leaving
    /// the forest without a permit, no cliff, no slope too steep). The point is the grid point itself if the centre lies
    /// on it. Null if there is no such way.
    /// </summary>
    private static (Vec2 Point, int Node, (int I, int J) Cell)? WayOnto(
        SearchGrid grid, SortedDictionary<(int I, int J), (int Node, int Index)> cells, Vec2 centre)
    {
        var i = (int)Math.Floor((centre.X - grid.Start.X) / grid.Spacing);
        var j = (int)Math.Floor((centre.Y - grid.Start.Y) / grid.Spacing);
        (int I, int J)[] around = [(i, j), (i + 1, j), (i, j + 1), (i + 1, j + 1)];
        foreach (var cell in around.Where(cells.ContainsKey)
            .OrderBy(c => grid.Point(cells[c].Node).DistanceTo(centre)).ThenBy(c => cells[c].Index))
        {
            var node = cells[cell].Node;
            var nearest = grid.Point(node);
            if (nearest.DistanceTo(centre) <= 1e-9)
            {
                return (nearest, node, cell);
            }

            if (grid.CanStepOff(node, centre))
            {
                return (centre, node, cell);
            }
        }

        return null;
    }

    /// <summary>
    /// The way to <paramref name="point"/>: along the grid to <paramref name="node"/>, then onto the point if it lies off
    /// the grid (a pit's centre).
    /// </summary>
    private static List<Vec2> RouteTo(SearchGrid grid, Vec2 point, int node)
    {
        var route = grid.RouteTo(node);
        if (point != grid.Point(node))
        {
            route.Add(point);
        }

        return route;
    }

    private static (Vec2 Point, PositionScore Score, int Node, (int I, int J) Cell) Best(
        List<(Vec2 Point, PositionScore Score, int Node, (int I, int J) Cell)> scored,
        SortedDictionary<(int I, int J), (int Node, int Index)> cells)
    {
        // The best spot with a field of fire; only if there is none, the best of the blind ones. Ties go to grid order.
        var best = scored[0];
        foreach (var s in scored)
        {
            if ((s.Score.FieldOfFire > 0, s.Score.Total, -cells[s.Cell].Index)
                .CompareTo((best.Score.FieldOfFire > 0, best.Score.Total, -cells[best.Cell].Index)) > 0)
            {
                best = s;
            }
        }

        return best;
    }

    /// <summary>The smallest lattice step, in grid cells, that leaves at most <see cref="MaxSpots"/> spots.</summary>
    private static int LatticeStep(List<(int I, int J)> cells)
    {
        var step = 1;
        while (cells.Count(c => OnLattice(c, step)) > MaxSpots)
        {
            step++;
        }

        return step;
    }

    private static bool OnLattice((int I, int J) cell, int step) =>
        (((cell.I % step) + step) % step) == 0 && (((cell.J % step) + step) % step) == 0;

    /// <summary>The four lattice neighbours <paramref name="step"/> cells away (south, west, east, north).</summary>
    private static IEnumerable<(int I, int J)> Neighbours((int I, int J) cell, int step)
    {
        yield return (cell.I, cell.J - step);
        yield return (cell.I - step, cell.J);
        yield return (cell.I + step, cell.J);
        yield return (cell.I, cell.J + step);
    }

    /// <summary>
    /// Scores spots for one threat and counts the sight lines it casts. A pit in <paramref name="pitsSetAside"/> adds
    /// nothing to a spot in it (<see cref="Choose"/>).
    /// </summary>
    private sealed class Looker(
        Simulation simulation, IWorldQuery world, CombatRules rules, double range, ObservationSector threat, Orders.DefenceArea area, bool calm,
        Team team, double interval, double? squadSpacing, IReadOnlyList<Pit> pitsSetAside)
    {
        private readonly Vec2 _ahead = threat.Centre.Normalized();

        // Which sample points (by offset) the teammates in position see, for a member of a placed squad (stage D3b):
        // worked out once, at the first full score.
        private bool[]? _teamSees;

        /// <summary>
        /// The penalty for lying outside the ordered area: 0 within the free margin (smaller in forest), then squared, at
        /// most 1.
        /// </summary>
        public double OutsideArea(Vec2 point)
        {
            var margin = world.ClassAt(point.X, point.Y) == TerrainClass.Forest ? ForestFreeMarginMeters : FreeMarginMeters;
            var beyond = area.DistanceOutside(point) - margin;
            return beyond <= 0 ? 0 : Math.Min(1, (beyond / OutsideScaleMeters) * (beyond / OutsideScaleMeters));
        }

        /// <summary>
        /// The gap from the spot's map cell to the nearest cell that is not forest, in metres: 0 for a cell next to open
        /// ground, one cell size with one forest cell between, and so on. Cells off the map do not count as open. With
        /// <paramref name="behindOnly"/>, open cells in front of the spot (toward the threat) are left out. Looks no farther
        /// than <see cref="FullForestDepthMeters"/>: beyond that the depth is infinite, as it counts in full anyway.
        /// </summary>
        private double ForestDepth(Vec2 point, bool behindOnly)
        {
            var size = world.CellSize;
            var bounds = world.Bounds;
            var i = (int)Math.Floor((point.X - bounds.MinX) / size);
            var j = (int)Math.Floor((point.Y - bounds.MinY) / size);
            var reach = (int)Math.Ceiling(FullForestDepthMeters / size) + 1;
            var depth = double.PositiveInfinity;
            for (var l = j - reach; l <= j + reach; l++)
            {
                for (var k = i - reach; k <= i + reach; k++)
                {
                    var centre = new Vec2(bounds.MinX + ((k + 0.5) * size), bounds.MinY + ((l + 0.5) * size));
                    if (!world.IsInside(centre.X, centre.Y) || world.ClassAt(centre.X, centre.Y) == TerrainClass.Forest)
                    {
                        continue;
                    }

                    if (behindOnly && (((centre.X - point.X) * _ahead.X) + ((centre.Y - point.Y) * _ahead.Y)) > 1e-9)
                    {
                        continue; // open ground in front of the spot is what an edge looks out over
                    }

                    var gapX = Math.Max(0, Math.Abs(k - i) - 1);
                    var gapY = Math.Max(0, Math.Abs(l - j) - 1);
                    depth = Math.Min(depth, size * Math.Sqrt((gapX * gapX) + (gapY * gapY)));
                }
            }

            return depth;
        }

        /// <summary>True if the spot is forest and open ground lies within <see cref="EdgeLookMeters"/> toward the threat.</summary>
        private bool ForestEdge(Vec2 point)
        {
            for (var d = 2.0; d <= EdgeLookMeters + 1e-9; d += 2)
            {
                var p = point + (_ahead * d);
                if (world.IsInside(p.X, p.Y) && world.ClassAt(p.X, p.Y) != TerrainClass.Forest)
                {
                    return true;
                }
            }

            return false;
        }
        // Offsets from a spot to its threat samples: every direction at every distance for the full score; for the quick
        // look the centre near and far and both edges between.
        private readonly List<Vec2> _full = [.. SampleDirections(threat).SelectMany(d => Distances.Select(r => d * r))];
        private readonly List<Vec2> _quick = QuickOffsets(SampleDirections(threat));

        public int SightLines { get; private set; }

        /// <summary>True for a member of a placed squad, which must cover its share of the sector (stage D3b).</summary>
        public bool CoversItsSector => squadSpacing is not null;

        public bool CanAfford(int sightLines) => SightLines + sightLines <= MaxSightLines;

        public PositionScore Score(Vec2 point, bool quick, IReadOnlyList<Vec2> route, List<bool?>? seenOut = null)
        {
            var offsets = quick ? _quick : _full;
            var teamSees = !quick && squadSpacing is not null && team.All.Count > 0 ? TeamSees() : null;
            var overlapped = 0;
            var ground = world.GroundHeight(point.X, point.Y);
            var crouchEye = point.WithZ(ground + rules.Crouching.EyeHeight);
            var proneAim = point.WithZ(ground + rules.Prone.AimHeight);
            int samples = 0, seen = 0, exposed = 0;
            double groundAtSamples = 0;
            for (var k = 0; k < offsets.Count; k++)
            {
                var sample = point + offsets[k];
                if (!world.IsInside(sample.X, sample.Y))
                {
                    seenOut?.Add(null);
                    continue; // nothing to see or be seen from beyond the map
                }

                var sampleGround = world.GroundHeight(sample.X, sample.Y);
                samples++;
                groundAtSamples += sampleGround;
                var target = sample.WithZ(sampleGround + rules.Standing.AimHeight);
                var sees = false;
                if (crouchEye.DistanceTo(target) <= range)
                {
                    SightLines++;
                    if (LineOfSight.Between(world, crouchEye, target, rules).IsVisible(rules))
                    {
                        seen++;
                        sees = true;
                        if (teamSees is not null && teamSees[k])
                        {
                            overlapped++;
                        }
                    }
                }

                seenOut?.Add(sees);

                var attackerEye = sample.WithZ(sampleGround + rules.Standing.EyeHeight);
                SightLines++;
                if (LineOfSight.Between(world, attackerEye, proneAim, rules).IsVisible(rules))
                {
                    exposed++;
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
            var inForest = world.ClassAt(point.X, point.Y) == TerrainClass.Forest;
            var concealment = inForest ? Math.Min(1, ForestDepth(point, behindOnly: false) / FullForestDepthMeters) : 0.0;
            var edge = inForest && ForestEdge(point) ? Math.Min(1, ForestDepth(point, behindOnly: true) / FullForestDepthMeters) : 0.0;
            var outside = OutsideArea(point);
            var total = (CoverWeight * cover) + (FieldOfFireWeight * field) + (ElevationWeight * elevation)
                - ((calm ? CalmCostWeight : CostWeight) * cost) + (ConcealmentWeight * concealment)
                + (ForestEdgeWeight * edge * (1 + elevation)) - (OutsideAreaWeight * outside)
                - (calm ? CalmOpenGroundWeight * (1 - concealment) : 0);
            var spacing = Spacing(point, inForest);
            var fireLane = FireLane(point);
            total -= (SpacingWeight * spacing) + (FireLaneWeight * fireLane) + (OverlapWeight * overlapped / samples);
            var digging = simulation.Config.Digging;
            var pit = simulation.PitAt(point) is { } dug && !pitsSetAside.Contains(dug) ? dug.Protection / digging.MaxProtection : 0;
            total += digging.ScoreWeight * pit;
            return new PositionScore(cover, field, elevation, cost, total, concealment, edge, outside, spacing, fireLane, pit);
        }

        /// <summary>
        /// For each full-score sample offset, whether a teammate in position sees the point at that offset from where it
        /// stands (stage D3b). Not counted against the effort: it is what the fighter knows of where the others look.
        /// </summary>
        private bool[] TeamSees()
        {
            if (_teamSees is not null)
            {
                return _teamSees;
            }

            _teamSees = new bool[_full.Count];
            foreach (var mate in team.All)
            {
                var ground = world.GroundHeight(mate.X, mate.Y);
                var eye = mate.WithZ(ground + rules.Crouching.EyeHeight);
                for (var k = 0; k < _full.Count; k++)
                {
                    var sample = mate + _full[k];
                    if (_teamSees[k] || !world.IsInside(sample.X, sample.Y))
                    {
                        continue;
                    }

                    var target = sample.WithZ(world.GroundHeight(sample.X, sample.Y) + rules.Standing.AimHeight);
                    _teamSees[k] = eye.DistanceTo(target) <= range && LineOfSight.Between(world, eye, target, rules).IsVisible(rules);
                }
            }

            return _teamSees;
        }

        /// <summary>
        /// How squarely a teammate stands in line with the spot along the threat's centre direction, ahead or behind: 1
        /// straight in line, falling linearly to 0 at <see cref="FireLaneDegrees"/>, the largest over the teammates. Both
        /// pay: the fighter behind cannot fire past its teammate, and the one in front masks it (changed 2026-12-04).
        /// </summary>
        private double FireLane(Vec2 point)
        {
            double worst = 0;
            foreach (var mate in team.All)
            {
                var v = mate - point;
                var forward = Math.Abs((v.X * _ahead.X) + (v.Y * _ahead.Y));
                if (forward <= 1e-9)
                {
                    continue; // straight beside
                }

                var degrees = Math.Atan2(Math.Abs((v.X * _ahead.Y) - (v.Y * _ahead.X)), forward) * 180 / Math.PI;
                worst = Math.Max(worst, Math.Max(0, 1 - (degrees / FireLaneDegrees)));
            }

            return worst;
        }

        /// <summary>
        /// How far the spot is from the best distance to its teammates (the doctrine interval in forest, twice it in the
        /// open): the larger of the mean over its chain neighbours of the curve and the too-close part alone against the
        /// nearest of all teammates. The curve is ((d − best) / best)² when too close and
        /// ((d − best) / <see cref="FarSpacingSpanMeters"/>)² when too far, at most 1. 0 without a teammate.
        /// </summary>
        private double Spacing(Vec2 point, bool inForest)
        {
            if (team.All.Count == 0)
            {
                return 0;
            }

            // A squad leader's spacing (stage D3b) holds in forest and in the open alike; "too far" is judged against it.
            var best = squadSpacing ?? (inForest ? interval : OpenSpacingFactor * interval);
            var farSpan = squadSpacing is { } spread ? FarSpacingSpanMeters * spread / (OpenSpacingFactor * interval) : FarSpacingSpanMeters;
            double Curve(double d, bool tooCloseOnly)
            {
                if (d >= best && tooCloseOnly)
                {
                    return 0;
                }

                var off = (d - best) / (d < best ? best : farSpan);
                return Math.Min(1, off * off);
            }

            var chain = team.Neighbours.Count == 0 ? 0 : team.Neighbours.Average(n => Curve(n.DistanceTo(point), tooCloseOnly: false));
            var crowding = Curve(team.All.Min(t => t.DistanceTo(point)), tooCloseOnly: true);
            return Math.Max(chain, crowding);
        }
    }

    private static List<Vec2> QuickOffsets(List<Vec2> directions)
    {
        var centre = directions[Directions / 2];
        return [centre * QuickNear, centre * QuickFar, directions[0] * QuickEdge, directions[^1] * QuickEdge];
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
