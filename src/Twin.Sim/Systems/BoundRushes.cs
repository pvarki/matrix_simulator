using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Systems;

/// <summary>
/// A bound under fire (backlog 0006 A4, BF1–BF2). Once a member of the bounding team comes under fire, the team goes on by
/// rushes, one member at a time, while the others lie prone and cover it. Two or more teams coming level at once go the
/// same way, each team by rushes of its own, side by side (A2g, CL5):
/// <list type="bullet">
/// <item>Everyone goes down first. The member with the longest way left to its spot rushes next, once it lies prone;
/// the next rushes when the last is down again (BF1).</item>
/// <item>A rush lasts <see cref="AdvanceRules.RushMinSeconds"/> to <see cref="AdvanceRules.RushMaxSeconds"/> from
/// getting up to lying prone again, and runs at <see cref="AdvanceRules.RushSpeedFactor"/> times walking speed, crouched
/// (BF2). Before it gets up the member picks its rush place on its way by its own picture (BF2a, <see cref="Plan"/>).</item>
/// </list>
/// The squad leader's side (a team that cannot rush, BF3–BF4) is in <see cref="SquadAdvancing"/>.
/// </summary>
internal static class BoundRushes
{
    /// <summary>The rush place is looked for in steps of this along the way, in metres (0005's way step).</summary>
    private const double StepMeters = 2;

    /// <summary>...and this far to either side of it, in metres (BF2a).</summary>
    private const double SideMeters = 2;

    /// <summary>A rush runs at least this long, in seconds, whatever the rules say: one that does not move never ends.</summary>
    private const double MinRunSeconds = 0.5;

    /// <summary>True if the member is on its squad's bound under way and the bound is under fire: it rushes in turn.</summary>
    internal static bool OnBoundUnderFire(Squad squad, Unit unit) =>
        squad.Advance is { Bound: { } bound, BoundUnderFire: true } && bound.Spots.ContainsKey(unit.Id);

    /// <summary>
    /// True if the member moves by rushes in turn: on a bound under fire (BF1), or in a team coming level by rushes (CL5).
    /// </summary>
    internal static bool InRushes(Squad squad, Unit unit) => OnBoundUnderFire(squad, unit) || SquadLevelling.ByRushes(squad, unit);

    /// <summary>
    /// True if the order that moves the member by rushes (the bound, or its team's coming-level order) has reached it. Until
    /// then it lies prone and waits.
    /// </summary>
    internal static bool Reached(Squad squad, Unit unit) => OnBoundUnderFire(squad, unit)
        ? SquadAdvancing.Delivered(squad, squad.Advance!.Bound!, unit.Id)
        : squad.Advance!.LevelTaken.Contains(unit.Id);

    /// <summary>True if the member rushes now: the bound's rusher, or its team's while coming level.</summary>
    internal static bool IsRusher(Squad squad, Unit unit) =>
        squad.Advance is { } advance && (advance.Rusher == unit.Id || advance.LevelRushers.ContainsValue(unit.Id));

    /// <summary>
    /// True if the member could rush now or soon: in action, not pinned and not suppressed (lightly suppressed members may
    /// still crawl, BF3).
    /// </summary>
    internal static bool CanRush(Unit unit) =>
        unit.Health is not (Health.OutOfAction or Health.Pinned) && !unit.IsSuppressed && unit.Profile is not null;

    /// <summary>
    /// Once a tick, before the members move: ends the rush under way once its member lies prone again (or cannot go on),
    /// and starts the next one (BF1), on a bound under fire and in each team coming level by rushes (CL5).
    /// </summary>
    internal static void Pick(Simulation simulation, Squad squad)
    {
        if (squad.Advance is not { } advance)
        {
            return;
        }

        if (advance is { Bound: { } bound, BoundUnderFire: true })
        {
            advance.Rusher = PickIn(
                simulation, squad, m => bound.Spots.ContainsKey(m.UnitId), advance.Rusher, SquadAdvancing.Delivered(squad, bound), WayLeft);
        }

        if (!advance.LevelByRushes)
        {
            return;
        }

        // Coming level, the way left is measured straight to the place: the search's route runs in steps of its grid, and
        // their bends would decide between members about as far from their places (CL5).
        foreach (var order in advance.Levels.Where(l => !l.Front))
        {
            var rusher = PickIn(
                simulation, squad, m => m.Team == order.Team && squad.IsFollowing(m.UnitId),
                advance.LevelRushers.GetValueOrDefault(order.Team), SquadLevelling.Delivered(squad, order),
                unit => unit.Position.Xy.DistanceTo(unit.FiringRoute![^1]));
            if (rusher is null)
            {
                advance.LevelRushers.Remove(order.Team);
            }
            else
            {
                advance.LevelRushers[order.Team] = rusher;
            }
        }
    }

    /// <summary>
    /// <see cref="Pick"/> for one group of members moving by rushes (a bounding team, or a team coming level): the rusher it
    /// has after this tick, given the one it had, whether its order has reached every member, and how far a member on its
    /// way still has to go.
    /// </summary>
    private static string? PickIn(
        Simulation simulation, Squad squad, Func<SquadMember, bool> inGroup, string? rusherId, bool delivered, Func<Unit, double> wayLeft)
    {
        if (rusherId is null && !delivered)
        {
            return null; // the first rush waits until every member knows the order: the longest way left is not known before
        }

        if (rusherId is not null)
        {
            var rusher = simulation.GetUnit(rusherId);
            var down = rusher.RushStage == RushStage.Down && rusher.Posture == Posture.Prone && rusher.PostureChangeUntil is null;
            if (!down && !Interrupted(rusher))
            {
                return rusherId;
            }

            if (!down && CanRush(rusher) && rusher.Drill is null)
            {
                CombatQueries.WantPosture(rusher, Posture.Prone);
            }

            rusher.RushStage = RushStage.None;
        }

        // The longest way left goes next, among those that can rush (ties by squad order); it waits until it lies prone.
        Unit? next = null;
        var longest = double.NegativeInfinity;
        foreach (var member in squad.Members)
        {
            if (!inGroup(member))
            {
                continue;
            }

            var unit = simulation.GetUnit(member.UnitId);
            if (unit.FiringRoute is null || !CanRush(unit))
            {
                continue;
            }

            var left = wayLeft(unit);
            if (left > longest + Tolerance.Epsilon)
            {
                longest = left;
                next = unit;
            }
        }

        if (next is null || next.Drill is not null || next.CurrentOrder is not null || next.Posture != Posture.Prone ||
            next.PostureChangeUntil is not null || simulation.Terrain is not IWorldQuery world)
        {
            return null;
        }

        var (route, stop) = Plan(simulation, world, next, [next.Position.Xy, .. next.FiringRoute!.Skip(next.FiringRouteNext)]);
        next.FiringRoute = route;
        next.FiringRouteNext = 1;
        next.RushStop = stop;
        next.FileAhead = null;
        next.RushStage = RushStage.Up;
        next.RushSince = simulation.TimeSeconds;
        ChangePostureNow(simulation, next, Posture.Crouching);
        return next.Id;
    }

    /// <summary>
    /// A member moving by rushes with its way still ahead of it, or that its order has not reached yet: the rusher gets up
    /// and runs to its rush place; the others wait their turn lying prone, covering it.
    /// </summary>
    internal static void Step(Simulation simulation, Squad squad, Unit unit, double dt)
    {
        unit.Velocity = Vec3.Zero;
        CombatQueries.SetActivity(unit, unit.FiringRoute is null ? UnitActivity.Idle : UnitActivity.MovingToFiringPosition);
        if (!IsRusher(squad, unit) || unit.RushStage is RushStage.None or RushStage.Down)
        {
            if (unit.RushStage == RushStage.None && CanRush(unit))
            {
                CombatQueries.WantPosture(unit, Posture.Prone); // down, and covering the one who rushes
            }

            return;
        }

        var now = simulation.TimeSeconds;
        var getUp = CombatRulesOf(simulation, unit).PostureChangeSeconds;
        if (unit.RushStage == RushStage.Up)
        {
            // Up, then off: it runs from the tick after it is up, so getting up takes its whole time.
            if (unit.Posture != Posture.Crouching || unit.PostureChangeUntil is not null || now <= unit.RushSince + getUp + CombatQueries.TimeEpsilon)
            {
                return;
            }

            unit.RushStage = RushStage.Running;
            unit.RushSince = now;
        }

        if (simulation.Terrain is not IWorldQuery world || unit.Profile is not { } profile)
        {
            return;
        }

        var route = unit.FiringRoute!;
        var rules = simulation.Config.SquadDoctrine.Advance;
        var factor = rules.RushSpeedFactor * (unit.Health == Health.Wounded ? CombatRulesOf(simulation, unit).WoundedSpeedFactor : 1);
        var previous = unit.Position;
        var position = previous.Xy;
        var remaining = dt;
        while (remaining > 0 && unit.FiringRouteNext <= unit.RushStop)
        {
            var target = route[unit.FiringRouteNext];
            var speed = profile.SegmentSpeed(world, position, target) * factor;
            var needed = position.DistanceTo(target) / speed;
            if (needed <= remaining)
            {
                position = target;
                remaining -= needed;
                unit.FiringRouteNext++;
            }
            else
            {
                position += (target - position).Normalized() * (speed * remaining);
                remaining = 0;
            }
        }

        unit.Position = position.WithZ(world.GroundHeight(position.X, position.Y));
        if (unit.FiringRouteNext <= unit.RushStop)
        {
            unit.Velocity = (unit.Position - previous) * (1 / dt);
            return;
        }

        // At its rush place: down at once. At its spot the bound is done for it, and it goes down there too (BF2).
        unit.RushStage = RushStage.Down;
        unit.RushSince = now;
        ChangePostureNow(simulation, unit, Posture.Prone);
        if (unit.FiringRouteNext >= route.Count)
        {
            unit.FiringRoute = null;
            unit.FileAhead = null;
            CombatQueries.SetActivity(unit, UnitActivity.Idle);
        }
    }

    /// <summary>
    /// The member's rush along <paramref name="rest"/> (where it lies, then the rest of its way): its way with the rush
    /// place put in, and the rush place's index there (BF2a).
    /// <list type="bullet">
    /// <item>Candidates: points of the way it reaches running from <c>RushMinSeconds</c> to <c>RushMaxSeconds</c>, less
    /// getting up and lying down, every 2 m and at both ends, and 2 m to either side of each. If its spot is within reach,
    /// the rush goes there.</item>
    /// <item>Score: 0005's cover, concealment and height above the enemy, against the enemies it knows of, where it
    /// believes them to be: cover is the share of them that cannot see it lying prone; height is above the nearest.</item>
    /// <item>If a candidate lets it see one of them lying prone, within range, only such candidates count: it must cover
    /// the next rush.</item>
    /// <item>Ties go to the farthest: the fewest rushes, the least time up.</item>
    /// </list>
    /// Its own picture only: an enemy it does not know of, and where an enemy really is, do not change the place.
    /// </summary>
    internal static (List<Vec2> Route, int Stop) Plan(Simulation simulation, IWorldQuery world, Unit unit, IReadOnlyList<Vec2> rest)
    {
        var rules = simulation.Config.SquadDoctrine.Advance;
        var combat = unit.CombatRules ?? simulation.Config.Combat;
        var profile = unit.Profile!;
        var squad = simulation.SquadOf(unit.Id);
        var updown = 2 * combat.PostureChangeSeconds;
        var earliest = Math.Max(MinRunSeconds, rules.RushMinSeconds - updown);
        var latest = Math.Max(earliest, rules.RushMaxSeconds - updown);
        var factor = rules.RushSpeedFactor * (unit.Health == Health.Wounded ? combat.WoundedSpeedFactor : 1);

        // Running time and distance to each point of the way.
        var times = new double[rest.Count];
        var lengths = new double[rest.Count];
        for (var i = 1; i < rest.Count; i++)
        {
            var length = rest[i - 1].DistanceTo(rest[i]);
            lengths[i] = lengths[i - 1] + length;
            times[i] = times[i - 1] + (length / (profile.SegmentSpeed(world, rest[i - 1], rest[i]) * factor));
        }

        if (times[^1] <= latest + Tolerance.Epsilon)
        {
            return ([.. rest], rest.Count - 1); // its spot is within reach
        }

        // Points along the way within reach, each with its segment and its running time.
        var along = new List<(int Segment, Vec2 Point, double Time)>();
        void AddAt(int segment, double fraction)
        {
            var point = rest[segment] + ((rest[segment + 1] - rest[segment]) * fraction);
            var time = times[segment] + ((times[segment + 1] - times[segment]) * fraction);
            along.Add((segment, point, time));
        }

        for (var i = 0; i + 1 < rest.Count; i++)
        {
            var span = times[i + 1] - times[i];
            if (span <= 0 || times[i + 1] < earliest - Tolerance.Epsilon || times[i] > latest + Tolerance.Epsilon)
            {
                continue;
            }

            foreach (var time in new[] { earliest, latest })
            {
                if (time >= times[i] - Tolerance.Epsilon && time <= times[i + 1] + Tolerance.Epsilon)
                {
                    AddAt(i, Math.Clamp((time - times[i]) / span, 0, 1));
                }
            }

            var segmentLength = lengths[i + 1] - lengths[i];
            for (var mark = (Math.Floor(lengths[i] / StepMeters) + 1) * StepMeters; mark < lengths[i + 1] - Tolerance.Epsilon; mark += StepMeters)
            {
                var fraction = (mark - lengths[i]) / segmentLength;
                var time = times[i] + (span * fraction);
                if (time >= earliest - Tolerance.Epsilon && time <= latest + Tolerance.Epsilon)
                {
                    AddAt(i, fraction);
                }
            }
        }

        var enemies = unit.Belief.Contacts.Select(c => c.Position).ToList();
        (int Segment, Vec2 Point, double Time, double Score, bool Sees, int Side)? best = null;
        foreach (var (segment, point, time) in along)
        {
            var direction = (rest[segment + 1] - rest[segment]).Normalized();
            var side = new Vec2(-direction.Y, direction.X);
            foreach (var offset in new[] { 0, -1, 1 })
            {
                var candidate = point + (side * (offset * SideMeters));
                if (!world.IsInside(candidate.X, candidate.Y) || profile.BaseSpeed(world.ClassAt(candidate.X, candidate.Y)) <= 0 ||
                    (offset != 0 && squad is not null &&
                     (!FiringPositionSearch.Walkable(world, squad, profile, rest[segment], candidate, squad.Corridor, forestEdgeFree: true) ||
                      !FiringPositionSearch.Walkable(world, squad, profile, candidate, rest[segment + 1], squad.Corridor, forestEdgeFree: true))))
                {
                    continue; // a step aside must not cross a cliff, a drawn boundary or ground it cannot pass
                }

                var (score, sees) = Score(simulation, world, unit, candidate, enemies);
                if (best is not { } b || Better(sees, score, time, b.Sees, b.Score, b.Time))
                {
                    best = (segment, candidate, time, score, sees, offset);
                }
            }
        }

        if (best is not { } chosen)
        {
            return ([.. rest], rest.Count - 1); // nowhere to stop on the way: on to its spot
        }

        List<Vec2> route = [.. rest.Take(chosen.Segment + 1), chosen.Point, .. rest.Skip(chosen.Segment + 1)];
        return (route, chosen.Segment + 1);
    }

    /// <summary>
    /// True if a candidate beats the best so far: one that sees an enemy beats one that does not, then the higher score,
    /// then the farther one. Equal ones keep the first (on the way before its sides).
    /// </summary>
    private static bool Better(bool sees, double score, double time, bool bestSees, double bestScore, double bestTime)
    {
        if (sees != bestSees)
        {
            return sees;
        }

        if (Math.Abs(score - bestScore) > Tolerance.Epsilon)
        {
            return score > bestScore;
        }

        return time > bestTime + Tolerance.Epsilon;
    }

    /// <summary>
    /// 0005's score at <paramref name="place"/> against <paramref name="enemies"/> (believed positions), and whether the
    /// member would see one of them lying prone there, within range.
    /// </summary>
    private static (double Score, bool Sees) Score(Simulation simulation, IWorldQuery world, Unit unit, Vec2 place, List<Vec2> enemies)
    {
        var rules = simulation.Config.Combat;
        var weights = simulation.Config.SquadDoctrine.FiringPositions;
        var ground = world.GroundHeight(place.X, place.Y);
        var concealment = world.ClassAt(place.X, place.Y) == TerrainClass.Forest ? 1 : 0;
        if (enemies.Count == 0)
        {
            return (weights.ConcealmentWeight * concealment, false);
        }

        // The enemy's posture is not known: it is taken standing to see the member, and crouching to be seen.
        var proneAim = place.WithZ(ground + rules.Prone.AimHeight);
        var proneEye = place.WithZ(ground + rules.Prone.EyeHeight);
        var range = unit.Combatant?.Weapon.MaxRangeMeters ?? double.PositiveInfinity;
        var covered = 0;
        var sees = false;
        var nearest = enemies[0];
        foreach (var enemy in enemies)
        {
            var enemyGround = world.GroundHeight(enemy.X, enemy.Y);
            if (!LineOfSight.Between(world, enemy.WithZ(enemyGround + rules.Standing.EyeHeight), proneAim, rules).IsVisible(rules))
            {
                covered++;
            }

            var aim = enemy.WithZ(enemyGround + rules.Crouching.AimHeight);
            sees = sees || (proneEye.DistanceTo(aim) <= range && LineOfSight.Between(world, proneEye, aim, rules).IsVisible(rules));
            if (enemy.DistanceTo(place) < nearest.DistanceTo(place))
            {
                nearest = enemy;
            }
        }

        var height = Math.Max(0, ground - world.GroundHeight(nearest.X, nearest.Y));
        var score = (weights.CoverWeight * covered / enemies.Count) + (weights.ConcealmentWeight * concealment) +
            (weights.HeightWeightPerMeter * height);
        return (score, sees);
    }

    /// <summary>
    /// True if the rusher can no longer go on: out of it, suppressed, in the drill, given an order, off its way, or told
    /// another posture while getting up or lying down.
    /// </summary>
    private static bool Interrupted(Unit rusher) =>
        !CanRush(rusher) || rusher.Drill is not null || rusher.CurrentOrder is not null ||
        (rusher.FiringRoute is null && rusher.RushStage != RushStage.Down) || rusher.RushStage == RushStage.None ||
        (rusher.RushStage == RushStage.Up && rusher.DesiredPosture != Posture.Crouching) ||
        (rusher.RushStage == RushStage.Down && rusher.DesiredPosture != Posture.Prone); // a posture command came between

    /// <summary>How far the member still has to go along its way, in metres.</summary>
    private static double WayLeft(Unit unit)
    {
        var route = unit.FiringRoute!;
        var left = 0.0;
        var from = unit.Position.Xy;
        for (var i = unit.FiringRouteNext; i < route.Count; i++)
        {
            left += from.DistanceTo(route[i]);
            from = route[i];
        }

        return left;
    }

    /// <summary>Starts a posture change now, so getting up and lying down take their whole time from this tick.</summary>
    private static void ChangePostureNow(Simulation simulation, Unit unit, Posture posture)
    {
        unit.DesiredPosture = posture;
        unit.PostureChangeUntil = unit.Posture == posture ? null : simulation.TimeSeconds + CombatRulesOf(simulation, unit).PostureChangeSeconds;
    }

    /// <summary>The combat rules the member's posture changes and wounds go by, as <see cref="CombatStatusSystem"/> reads them.</summary>
    private static CombatRules CombatRulesOf(Simulation simulation, Unit unit) => unit.CombatRules ?? simulation.Config.Combat;
}
