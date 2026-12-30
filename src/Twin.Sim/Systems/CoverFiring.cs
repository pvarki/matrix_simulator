using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Systems;

/// <summary>
/// The machine gunner's cover fire while another team of its squad bounds (backlog 0016, CF1–CF7, CF11), on while
/// <see cref="SquadDoctrine.CoverFire"/> is set.
/// <list type="bullet">
/// <item>With each bound (<see cref="Start"/>) every machine gunner not in the bounding team works out its own cover zone
/// (<see cref="CoverZone"/>), and the squad leader commands it the zone it works out (<see cref="CoverBound"/>). The gunner
/// takes the command when it arrives, from the tick it is due, and walks the commanded zone from its first aim point.</item>
/// <item>Where its free fire would come (<see cref="FireSystem"/>), the gunner fires at the next aim point of the zone
/// that it can fire at: in range, not hidden by the terrain from its eye (the aim point at a crouching fighter's eye height
/// above the ground there), and no own fighter in its fire sector. With none in the zone it walks the rest of the group;
/// with none there either and own troops in the way, it looks once for a place up to the side step away across its line
/// of fire, the side away from the bounding team first, and moves there. Its team then bounds next
/// (<see cref="SquadAdvancing"/>). Terrain alone makes it hold its fire, not move.</item>
/// <item>With an enemy it can fire at within the margin of the strip it walks, a share of its bursts are aimed at it
/// (<see cref="FireSystem"/>'s aimed fire): of several, the one nearest the strip's first end. An aimed burst does not move
/// the walk on.</item>
/// <item>A direction burst (<see cref="DirectionFired"/>) may hit an enemy the gunner sees near the aim point, and puts
/// pressure on every enemy near it, seen or not: rounds aimed at the ground in front of a fighter crack over it.</item>
/// </list>
/// </summary>
internal static class CoverFiring
{
    /// <summary>Places to the side are tried this far apart, nearest first (CF5b).</summary>
    private const double SidestepStepMeters = 1;

    /// <summary>What lies between the gunner and an aim point.</summary>
    private enum Line
    {
        /// <summary>It may fire there.</summary>
        Clear,

        /// <summary>The terrain lets it, but an own fighter stands in its fire sector.</summary>
        OwnTroops,

        /// <summary>Out of range, or the terrain hides it.</summary>
        Hidden,
    }

    /// <summary>
    /// The leader has ordered <paramref name="bound"/> (CF4): every machine gunner of the squad not in the bounding team, in
    /// action and following its squad, works out its own zone from what it knows, and the leader commands it the zone it
    /// works out from what it knows. No command when the leader knows of no enemy.
    /// </summary>
    public static void Start(Simulation simulation, Squad squad, Unit leader, BoundToPosition bound)
    {
        if (simulation.Config.SquadDoctrine.CoverFire is not { } rules)
        {
            return;
        }

        var movers = bound.Spots.Keys.Select(simulation.GetUnit).Where(u => u.Health != Health.OutOfAction).Select(u => u.Position.Xy).ToList();
        foreach (var member in squad.Members)
        {
            if (member.Role != SquadRole.MachineGunner || member.Team == bound.Team || !squad.IsFollowing(member.UnitId) ||
                simulation.GetUnit(member.UnitId) is not { Health: not Health.OutOfAction, Combatant: not null } gunner)
            {
                continue;
            }

            var here = gunner.Position.Xy;
            var own = CoverZone.Choose(here, movers, Known(simulation, gunner), rules);
            var zone = CoverZone.Choose(here, movers, Known(simulation, leader), rules);
            var command = zone is null ? null : new CoverBound(gunner.Id, bound.Team, zone.From, zone.To);
            gunner.Cover = new CoverTask(bound, own, command);
            if (command is not null)
            {
                SquadSystem.Command(simulation, squad, leader, command);
            }
        }
    }

    /// <summary>The leader's cover command has reached <paramref name="gunner"/> (CF4): it walks the commanded zone.</summary>
    public static void Take(Simulation simulation, Unit gunner, CoverBound command)
    {
        if (gunner.Cover is { Commanded: false } task && ReferenceEquals(task.Command, command) &&
            simulation.Config.SquadDoctrine.CoverFire is { } rules)
        {
            task.Take(command, rules.BurstSpacingMeters);
        }
    }

    /// <summary>
    /// The gunner's cover in force: of its squad's bound under way, while it follows its squad. A cover that has lapsed is
    /// dropped.
    /// </summary>
    public static CoverTask? Task(Simulation simulation, Unit gunner)
    {
        if (gunner.Cover is not { } task)
        {
            return null;
        }

        if (simulation.SquadOf(gunner.Id) is { } squad && ReferenceEquals(squad.Advance?.Bound, task.Bound) && squad.IsFollowing(gunner.Id))
        {
            return task;
        }

        gunner.Cover = null;
        return null;
    }

    /// <summary>True while a team of the unit's squad other than its own bounds (CF8).</summary>
    public static bool AnotherTeamBounds(Simulation simulation, Unit unit) =>
        simulation.SquadOf(unit.Id) is { Advance.Bound: { } bound } squad && squad.Member(unit.Id).Team != bound.Team;

    /// <summary>
    /// The gunner's next cover burst (CF3–CF5b, CF11): aimed at an enemy in the strip when its turn has come, otherwise a
    /// direction burst at the next aim point it can fire at; with none, it may step aside.
    /// </summary>
    public static void Fire(Simulation simulation, Unit shooter, Combatant combatant, CoverTask task, double now)
    {
        if (simulation.Config.SquadDoctrine.CoverFire is not { } rules || simulation.Terrain is not IWorldQuery world)
        {
            return;
        }

        TakeIfDue(simulation, shooter, task, rules);
        if (task.From is not { } zoneFrom || task.To is not { } zoneTo)
        {
            return; // no enemy known when the bound began, and no command yet
        }

        var eye = shooter.EyePosition;
        var restOf = CoverZone.RestOf(zoneFrom, zoneTo, Known(simulation, shooter), rules);
        var zone = task.AimPoints.Select(p => LineTo(simulation, shooter, world, eye, p)).ToList();
        var rest = restOf.AimPoints.Select(p => LineTo(simulation, shooter, world, eye, p)).ToList();
        bool shifted;
        if (zone.Contains(Line.Clear))
        {
            shifted = false;
        }
        else if (!zone.Contains(Line.OwnTroops))
        {
            return; // the terrain hides the whole zone: no shift and no step aside (CF5, CF5b)
        }
        else if (rest.Contains(Line.Clear))
        {
            shifted = true; // own troops block every aim point the terrain leaves open: the rest of the group (CF3b)
        }
        else
        {
            StepAside(simulation, shooter, task, rules, world); // and nothing of the rest is open either (CF5b)
            return;
        }

        var (from, to) = shifted ? (restOf.From!.Value, restOf.To!.Value) : (zoneFrom, zoneTo);
        // Bursts counts only bursts actually fired, so aimed and direction bursts keep alternating (CF11).
        var target = InStrip(simulation, shooter, from, to, rules);
        if (target is not null && task.Aimed + 1 <= (rules.AimedShare * (task.Bursts + 1)) + Tolerance.Epsilon)
        {
            Aim(simulation, shooter, combatant, task, target, now);
            return;
        }

        var points = shifted ? restOf.AimPoints : task.AimPoints;
        var lines = shifted ? rest : zone;
        var next = shifted ? task.RestNext : task.Next;
        for (var k = 0; k < points.Count; k++)
        {
            var i = (next + k) % points.Count;
            if (lines[i] != Line.Clear || !WorthABurst(simulation, shooter, combatant, world, points[i]))
            {
                continue; // an aim point it cannot fire at, or not worth its rounds, is skipped (CF5, backlog 0024 D2)
            }

            Direction(simulation, shooter, combatant, points[i], world, rules, now);
            if (target is not null)
            {
                task.Bursts++;
            }

            if (shifted)
            {
                task.RestNext = (i + 1) % points.Count;
            }
            else
            {
                task.Next = (i + 1) % points.Count;
            }

            return;
        }

        if (target is not null)
        {
            Aim(simulation, shooter, combatant, task, target, now); // no aim point worth a burst: the enemy in sight is (backlog 0024 D2)
        }
    }

    /// <summary>An aimed burst at <paramref name="target"/>, counted for the aimed share (CF11).</summary>
    private static void Aim(Simulation simulation, Unit shooter, Combatant combatant, CoverTask task, Unit target, double now)
    {
        task.Bursts++;
        task.Aimed++;
        var mode = FireSystem.ModeFor(simulation, shooter, target, FireMode.Aimed);
        FireSystem.Fire(simulation, shooter, combatant, target, mode, now, shooter.NextShotTime,
            FireSystem.CoverFactor(simulation, shooter, now, shooter.Position.Xy.DistanceTo(target.Position.Xy)));
    }

    /// <summary>
    /// How many aim points of the whole group (the zone and the rest) a crouching gunner at <paramref name="place"/> could
    /// fire at now (CF5b).
    /// </summary>
    public static int ClearAimPoints(Simulation simulation, Unit gunner, CoverTask task, Vec2 place)
    {
        if (simulation.Terrain is not IWorldQuery world || !world.IsInside(place.X, place.Y))
        {
            return 0;
        }

        var eye = place.WithZ(world.GroundHeight(place.X, place.Y) + simulation.Config.Combat.For(Posture.Crouching).EyeHeight);
        var rest = task.From is { } from && task.To is { } to && simulation.Config.SquadDoctrine.CoverFire is { } rules
            ? CoverZone.RestOf(from, to, Known(simulation, gunner), rules).AimPoints
            : [];
        return task.AimPoints.Concat(rest).Count(p => LineTo(simulation, gunner, world, eye, p) == Line.Clear);
    }

    /// <summary>The leader's command acts from the tick it is due, before the gunner fires in it.</summary>
    private static void TakeIfDue(Simulation simulation, Unit gunner, CoverTask task, CoverFireRules rules)
    {
        if (task.Commanded || task.Command is not { } command || simulation.SquadOf(gunner.Id) is not { } squad)
        {
            return;
        }

        var now = simulation.TimeSeconds;
        if (squad.Deliveries.Any(d => d.UnitId == gunner.Id && ReferenceEquals(d.Command, command) && now >= d.Due - CombatQueries.TimeEpsilon))
        {
            task.Take(command, rules.BurstSpacingMeters);
        }
    }

    /// <summary>
    /// Own troops block fire at the whole group (CF5b): the gunner looks once for the nearest place to either side of its
    /// line of fire to the zone, up to the side step away, from which it could fire at an aim point, the side away from
    /// the bounding team first, and moves there. The place must be reachable as a bound's spot is (no cliff, slope too
    /// steep, unpermitted hard boundary or the advance's corridor edge on the way; the forest edge does not stop it, backlog
    /// 0006 AB3). Its team bounds next, found or not.
    /// </summary>
    private static void StepAside(Simulation simulation, Unit shooter, CoverTask task, CoverFireRules rules, IWorldQuery world)
    {
        if (task.Blocked)
        {
            return; // it has looked already
        }

        task.Blocked = true;
        if (task.From is not { } from || task.To is not { } to)
        {
            return;
        }

        if (simulation.SquadOf(shooter.Id) is not { } squad)
        {
            return;
        }

        var here = shooter.Position.Xy;
        var forward = ((from + to) * 0.5) - here;
        if (forward.Length <= Tolerance.Epsilon)
        {
            return;
        }

        forward = forward.Normalized();
        var away = new Vec2(forward.Y, -forward.X);
        var movers = task.Bound.Spots.Keys.Select(simulation.GetUnit).Where(u => u.Health != Health.OutOfAction).ToList();
        if (movers.Count > 0 && (movers.Aggregate(Vec2.Zero, (sum, u) => sum + u.Position.Xy) * (1.0 / movers.Count) - here).Dot(away) > 0)
        {
            away *= -1;
        }

        for (var k = 1; k * SidestepStepMeters <= rules.SidestepMeters + Tolerance.Epsilon; k++)
        {
            foreach (var side in new[] { away, away * -1 })
            {
                var place = here + (side * (k * SidestepStepMeters));
                if (FiringPositionSearch.Reachable(simulation, world, squad, shooter, place, squad.Advance?.Corridor, forestEdgeFree: true) &&
                    ClearAimPoints(simulation, shooter, task, place) > 0)
                {
                    task.Aside = place;
                    FiringPositionSystem.Head(simulation, shooter, [here, place]);
                    return;
                }
            }
        }
    }

    /// <summary>
    /// The enemy for an aimed burst (CF11): one the shooter can fire at, within the margin of the strip from
    /// <paramref name="from"/> to <paramref name="to"/>, whose score (<see cref="FireSystem.Score"/>) reaches the return-fire
    /// bar (backlog 0024 D2); of several, the one nearest <paramref name="from"/>.
    /// </summary>
    private static Unit? InStrip(Simulation simulation, Unit shooter, Vec2 from, Vec2 to, CoverFireRules rules)
    {
        var bar = simulation.Config.Combat.Doctrine.Targeting.ReturnFireThreshold - Tolerance.Epsilon;
        var here = shooter.Position.Xy;
        return simulation.Units
            .Where(u => Segments.DistanceToSegment(u.Position.Xy, from, to) <= rules.ZoneMarginMeters + Tolerance.Epsilon &&
                FireSystem.CanEngage(simulation, shooter, u) &&
                FireSystem.Score(simulation, shooter, shooter.Combatant!, u, shooter.FireArea?.Covers(u.Position.Xy - here) ?? false) >= bar)
            .OrderBy(u => u.Position.Xy.DistanceTo(from))
            .ThenBy(u => u.Id, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    /// <summary>
    /// True if a direction burst at <paramref name="aim"/> is worth its rounds (backlog 0024 D2): its score reaches the
    /// return-fire bar. It is scored as a shot at a crouching fighter standing at the aim point, out in the open: hit chance
    /// (<see cref="HitModel.RelativeProbability"/>) × closeness × ammunition × friendly factor × sector bonus.
    /// </summary>
    private static bool WorthABurst(Simulation simulation, Unit shooter, Combatant combatant, IWorldQuery world, Vec2 aim)
    {
        var targeting = simulation.Config.Combat.Doctrine.Targeting;
        var friendly = CombatQueries.FriendlyFactor(simulation, shooter, aim);
        if (friendly <= 0)
        {
            return false;
        }

        var distance = shooter.EyePosition.DistanceTo(AimAt(simulation, world, aim));
        var hit = HitModel.RelativeProbability(
            combatant.Weapon, simulation.Config.Combat, distance, Posture.Crouching, shooter.IsSuppressed,
            shooter.Health == Health.Wounded, combatant.Experience, FireMode.Aimed, targetPitProtection: 0);
        var closeness = targeting.ClosenessMeters / Math.Max(distance, targeting.MinDistanceMeters);
        var ammunition = targeting.Ammunition(distance, shooter.RoundsLeft, combatant.Weapon.Rounds);
        var area = shooter.FireArea?.Covers(aim - shooter.Position.Xy) ?? false ? targeting.FireAreaBonus : 1;
        return hit * closeness * ammunition * friendly * area >= targeting.ReturnFireThreshold - Tolerance.Epsilon;
    }

    /// <summary>
    /// A direction burst at <paramref name="aim"/> (CF6, CF7, CF9): it spends rounds and is heard like any burst; it may hit
    /// an enemy the gunner sees near the aim point, and puts 0003's bystander pressure on every enemy near it at √(m² + b²),
    /// with m the snap miss distance at that range and b its distance from the aim point, weakened by the forest on the way
    /// to the aim point, whether or not the terrain hides the enemy from the gunner.
    /// </summary>
    private static void Direction(
        Simulation simulation, Unit shooter, Combatant combatant, Vec2 aim, IWorldQuery world, CoverFireRules cover, double now)
    {
        var rules = simulation.Config.Combat;
        var weapon = combatant.Weapon;
        var rounds = FireSystem.Spend(simulation, shooter, combatant, FireMode.Snap, now, shooter.NextShotTime,
            FireSystem.CoverFactor(simulation, shooter, now, shooter.Position.Xy.DistanceTo(aim)));
        simulation.Log(new DirectionFired(now, shooter.Id, aim, rounds));
        FireSystem.Heard(simulation, shooter, combatant, weapon, now);

        var eye = shooter.EyePosition;
        var target = AimAt(simulation, world, aim);
        var transmission = LineOfSight.Between(world, eye, target, rules).Transmission;
        var miss = SuppressionModel.MissDistance(rules, eye.DistanceTo(target), FireMode.Snap, combatant.Experience, ObservationQuality.Seen);
        foreach (var other in simulation.Units)
        {
            if (!IsEnemy(shooter, other) || other.Position.Xy.DistanceTo(aim) > cover.HitRadiusMeters + Tolerance.Epsilon ||
                !CombatQueries.Sees(simulation, shooter, other))
            {
                continue;
            }

            var sight = CombatQueries.Sight(simulation, shooter, other);
            var probability = cover.HitFactor * HitModel.Probability(weapon, rules, eye.DistanceTo(other.AimPoint), sight.Transmission,
                other.Posture, shooter.IsSuppressed, shooter.Health == Health.Wounded, combatant.Experience, FireMode.Snap);
            if (HitModel.Roll(simulation.RandomFor(shooter.Id, RandomPurpose.Fire), HitModel.BurstProbability(probability, rounds)))
            {
                FireSystem.Hit(simulation, other, rules, now);
            }
        }

        var cutoff = FireSystem.PressureCutoff(rules);
        foreach (var other in simulation.Units)
        {
            if (!IsEnemy(shooter, other))
            {
                continue; // own rounds have no effect (decision of 2026-11-17)
            }

            var near = other.Position.Xy.DistanceTo(aim);
            var passing = Math.Sqrt((miss * miss) + (near * near));
            if (passing > cutoff)
            {
                continue;
            }

            CombatQueries.AddPressure(simulation, other, rounds * SuppressionModel.RoundPressure(weapon, rules, passing, transmission, other.Posture));
            if (passing <= rules.Suppression.UnderFireMeters)
            {
                FireSystem.UnderFire(simulation, other, shooter, now);
            }

            CombatQueries.UpdateActivity(other);
        }
    }

    private static bool IsEnemy(Unit shooter, Unit other) =>
        other.Combatant is { } combatant && combatant.Side != shooter.Combatant!.Side && other.Health != Health.OutOfAction;

    /// <summary>What lies between an eye at <paramref name="eye"/> and the aim point <paramref name="aim"/> (CF5).</summary>
    private static Line LineTo(Simulation simulation, Unit shooter, IWorldQuery world, Vec3 eye, Vec2 aim)
    {
        if (!world.IsInside(aim.X, aim.Y))
        {
            return Line.Hidden;
        }

        var target = AimAt(simulation, world, aim);
        if (eye.DistanceTo(target) > shooter.Combatant!.Weapon.MaxRangeMeters || !LineOfSight.Between(world, eye, target, simulation.Config.Combat).Clear)
        {
            return Line.Hidden;
        }

        return CombatQueries.SectorClear(simulation, shooter, eye.Xy, aim) ? Line.Clear : Line.OwnTroops;
    }

    /// <summary>The aim point in space: a crouching fighter's eye height above the ground there (CF5).</summary>
    private static Vec3 AimAt(Simulation simulation, IWorldQuery world, Vec2 aim) =>
        aim.WithZ(world.GroundHeight(aim.X, aim.Y) + simulation.Config.Combat.For(Posture.Crouching).EyeHeight);

    /// <summary>The believed positions of the enemies in action the unit has a contact of, by enemy id (ADR 0019).</summary>
    private static List<Vec2> Known(Simulation simulation, Unit unit) =>
        [.. unit.Belief.Contacts.Where(c => simulation.GetUnit(c.EnemyId).Health != Health.OutOfAction).Select(c => c.Position)];
}
