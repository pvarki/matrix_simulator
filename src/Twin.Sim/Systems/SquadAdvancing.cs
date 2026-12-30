using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Systems;

/// <summary>
/// The squad leader's advance by bounds, caterpillar style (backlog 0006, part A1). After <see cref="TakeObjective"/>, and
/// once the leader knows of an enemy, the teams take turns point, command, support: each bound goes past the front to the
/// best terrain from which the team can fire (<see cref="FiringPositionSearch.BoundSpots"/>), one team at a time, and the
/// next bound waits until the team that moved is ready to fire. The advance ends when every member is at the objective,
/// or when the front team is at assault distance and the others have come level. The bounds are squad commands
/// (<see cref="BoundToPosition"/>); the members move as to a 0005 firing position. Run each tick by
/// <see cref="SquadAdvanceSystem"/>.
/// </summary>
internal static class SquadAdvancing
{
    /// <summary>The leader takes the objective (AD1): moves there in formation, or, knowing of an enemy, starts the bounds.</summary>
    public static void Start(
        Simulation simulation, Squad squad, Unit leader, Vec2 objective, Order brief, AdvanceMode mode = AdvanceMode.Take,
        Vec2? final = null, bool holdWhenOutOfContact = false, bool back = false, bool brokenOff = false)
    {
        squad.StrikeDecisionAt = null;
        squad.Deliveries.RemoveAll(d => d.Command is BoundToPosition); // a new objective replaces any bound on its way
        // An objective outside the corridor overrides it: the squad has no corridor any more, so 0005 is not held to it
        // either once the advance is over. One inside keeps it for the bounds, whatever happens to the squad's (AB1, AB2).
        // A formation move of an earlier advance leaves the squad a corridor cut short at that objective: the advance kept
        // the whole one.
        var current = squad.Advance?.Corridor ?? squad.Corridor;
        var kept = current is { } corridor &&
            Segments.DistanceToPolyline(objective, corridor.Centerline) <= corridor.OuterLimit ? corridor : null;
        if (kept is null)
        {
            squad.Corridor = null;
        }

        // A new order: permits and refusals of the last one lapse, and a member waiting at a boundary does not ask any more
        // (as on any movement order, 0004 S2b). The objective order covers the forest edge on the way (AB3): the squad has
        // a permit for it, which the leader's corridor route and the members' ways take too.
        squad.StartAfresh();
        squad.AddPermit(new CrossingPermit(HardBoundary.ForestEdgeId, leader.Position.Xy, double.PositiveInfinity));
        squad.Advance = new SquadAdvance(objective, leader.Position.Xy, Turns(squad), kept, mode, final)
        {
            HoldWhenOutOfContact = holdWhenOutOfContact,
            Back = back,
            BrokenOff = brokenOff,
            Intent = brief is BreakContact breakContact ? breakContact.Intent : BreakContactIntent.ToPoint,
        };
        CombatQueries.EndOrder(leader);
        squad.TeamFiring.Clear(); // 0005's team decisions stand aside (AD10): none is left to fire when the advance ends
        if (KnownEnemies(simulation, leader).Count == 0)
        {
            MoveInFormation(simulation, squad, leader, objective);
            return;
        }

        if (mode == AdvanceMode.BreakContact)
        {
            squad.Advance.LastContactAt = simulation.TimeSeconds; // in contact: the time out of it counts from now at the earliest
        }

        leader.CurrentOrder = null; // the leader bounds with its team: it must be free to move to a spot
        if (mode != AdvanceMode.Strike)
        {
            squad.SuspendedOrder = null; // the platoon leader's new order replaces the suspended one; the leader's own strike
                                         // keeps it, for ResumeMovement (A2)
        }

        foreach (var member in InAction(simulation, squad))
        {
            SquadAlerts.Alert(member); // everyone stops where it is: only the bounding team moves (AD2)
        }

        SquadSystem.Command(simulation, squad, leader, brief);
    }

    /// <summary>
    /// The attack and defend orders (A2, AW10, AW11). Defend where the squad stands: it holds there, with no advance (0005
    /// applies); elsewhere it goes there by bounds. Attack: the squad strikes the enemies the leader knows of first, if any,
    /// and goes on to the objective.
    /// </summary>
    public static void StartMission(Simulation simulation, Squad squad, Unit leader, Order order)
    {
        switch (order)
        {
            case Defend defend when leader.Position.Xy.DistanceTo(defend.Position) <= simulation.Config.SquadDoctrine.Advance.ObjectiveRadiusMeters:
                squad.StrikeDecisionAt = null;
                CombatQueries.EndOrder(leader);
                leader.CurrentOrder = null;
                squad.SuspendedOrder = null;
                break;
            case Defend defend:
                Start(simulation, squad, leader, defend.Position, defend, AdvanceMode.Defend);
                break;
            case Attack attack:
                var enemies = KnownEnemies(simulation, leader);
                Start(simulation, squad, leader, enemies.Count > 0 ? Middle(enemies) : attack.Objective, attack, AdvanceMode.Attack,
                    attack.Objective);
                break;
            default:
                throw new ArgumentException($"{order.GetType().Name} is not a mission order.", nameof(order));
        }
    }

    /// <summary>
    /// An attack, or a taking of an objective, turns to a new target (AW11, AW13, AW17): the enemies it strikes, or, with
    /// none of them in action any more, on to its objective. The bounds go on from where the squad is.
    /// </summary>
    private static void Retarget(
        Simulation simulation, Squad squad, Unit leader, SquadAdvance advance, Vec2 target, SortedSet<string>? targetIds = null)
    {
        var kept = advance.Corridor is { } corridor &&
            Segments.DistanceToPolyline(target, corridor.Centerline) <= corridor.OuterLimit ? corridor : null;
        if (kept is null)
        {
            squad.Corridor = null;
        }

        squad.SuspendedOrder = null; // a leg of the attack replaces the last one's formation move
        squad.Advance = new SquadAdvance(target, leader.Position.Xy, advance.Turns, kept, advance.Mode, advance.Final)
        {
            NextTurn = advance.NextTurn,
            TargetIds = targetIds ?? new SortedSet<string>(StringComparer.Ordinal),
            ExposedAskedAt = advance.ExposedAskedAt, // the platoon leader's leave (A2g, EW5) is for the rest of the advance
            ExposedAnswer = advance.ExposedAnswer,
            BreakOffAskedAt = advance.BreakOffAskedAt, // so is its answer to breaking off (0029, BO3)
            BreakOffAnswer = advance.BreakOffAnswer,
            StartedAt = advance.StartedAt,
            CannotMoveReported = advance.CannotMoveReported, // a new target does not free a team that cannot rush (A4, BF3-BF4)
        };
        foreach (var (team, at) in advance.CannotBound)
        {
            squad.Advance.CannotBound[team] = at;
        }
        if (KnownEnemies(simulation, leader).Count == 0)
        {
            MoveInFormation(simulation, squad, leader, target); // the next contact starts the bounds afresh, coming level too
            return;
        }

        // A new target keeps the coming-level stage under way (A2g, CL1, CL4), or that the leader has looked since the last
        // bound.
        squad.Advance.LevelChecked = advance.LevelChecked;
        squad.Advance.Bounded = advance.Bounded;
        squad.Advance.Levels.AddRange(advance.Levels);
        squad.Advance.LevelTaken.UnionWith(advance.LevelTaken);
        foreach (var (team, rusher) in advance.LevelRushers)
        {
            squad.Advance.LevelRushers[team] = rusher;
        }
    }

    /// <summary>
    /// With no enemy about, the squad that has come to the objective in formation closes up on it: each team takes a line
    /// across the axis at the squad interval, the first team in the turn order ahead of the objective, the next on it, the
    /// last behind it, so the whole squad is within the objective's radius (AD7). A squad that has broken contact closes up on
    /// its rally point from farther off: there a member whose spot cannot be used takes the nearest that can.
    /// </summary>
    private static void CloseUp(Simulation simulation, Squad squad, Unit leader, SquadAdvance advance)
    {
        advance.ClosedUp = true;
        var interval = simulation.Config.SquadDoctrine.IntervalMeters;
        var across = new Vec2(-advance.AxisDirection.Y, advance.AxisDirection.X);
        var taken = new List<Vec2>();
        for (var k = 0; k < advance.Turns.Count; k++)
        {
            var team = advance.Turns[k];
            var members = TeamMembers(simulation, squad, team);
            if (members.Count == 0)
            {
                continue;
            }

            var middle = advance.Objective + (advance.AxisDirection * (interval * (((advance.Turns.Count - 1) / 2.0) - k)));
            var spots = new SortedDictionary<string, Vec2>(StringComparer.Ordinal);
            for (var i = 0; i < members.Count; i++)
            {
                // A spot off the map, on ground the member cannot stand on, or outside the objective's radius is not taken:
                // that member stays where it is, or, out of contact, takes the nearest spot at the rally point it can use.
                var spot = middle + (across * ((i - ((members.Count - 1) / 2.0)) * interval));
                bool Usable(Vec2 at) => at.DistanceTo(advance.Objective) <= simulation.Config.SquadDoctrine.Advance.ObjectiveRadiusMeters &&
                    SquadSlots.CanStand(simulation, members[i], advance.Corridor, at);
                var chosen = Usable(spot) ? spot
                    : advance.ContactBroken ? NearestUsable(simulation, advance, spot, taken, Usable) ?? members[i].Position.Xy
                    : members[i].Position.Xy;
                spots[members[i].Id] = chosen;
                taken.Add(chosen);
            }

            SquadSystem.Command(simulation, squad, leader, new BoundToPosition(team, middle, spots, CloseUp: true));
        }
    }

    /// <summary>
    /// The usable spot nearest <paramref name="spot"/> within the objective's radius, on a grid of half the squad interval
    /// around the objective and at least that far from the spots <paramref name="taken"/>; null if there is none.
    /// </summary>
    private static Vec2? NearestUsable(Simulation simulation, SquadAdvance advance, Vec2 spot, List<Vec2> taken, Func<Vec2, bool> usable)
    {
        var step = simulation.Config.SquadDoctrine.IntervalMeters / 2;
        var steps = (int)Math.Floor(simulation.Config.SquadDoctrine.Advance.ObjectiveRadiusMeters / step);
        Vec2? nearest = null;
        for (var x = -steps; x <= steps; x++)
        {
            for (var y = -steps; y <= steps; y++)
            {
                var at = advance.Objective + new Vec2(x * step, y * step);
                if ((nearest is not { } best || at.DistanceTo(spot) < best.DistanceTo(spot) - Tolerance.Epsilon) &&
                    taken.TrueForAll(t => t.DistanceTo(at) >= step - Tolerance.Epsilon) && usable(at))
                {
                    nearest = at;
                }
            }
        }

        return nearest;
    }

    /// <summary>A member that cannot move: pinned, or heavily suppressed (it does not hold a bound up, AD2).</summary>
    private static bool Immobile(Unit unit) => unit.Health == Health.Pinned || unit.IsHeavilySuppressed;

    /// <summary>
    /// True if a bound to <paramref name="spots"/> would move none of the members of <paramref name="team"/>, a team that
    /// has bounded in this advance, where it still has to go: each member in action is <see cref="Immobile"/>, still on a
    /// route, already at its spot, or already where the bound is to take it (level with <paramref name="front"/> at
    /// assault distance, within the objective's radius at the objective; AD7). Members unable to move do not hold a bound
    /// up (AD2), so such a bound would count as done at once, and the leader would order it again and again: every tick
    /// for a team none of whose members can move, at every delivery for one kept short of the objective or of level by a
    /// member that cannot (at assault distance the others' spots shift a little whenever they move, as the team's place
    /// does). A bound that
    /// moves a member where it still has to go is ordered whatever the fire situation (AD6), and so is a team's first bound.
    /// With every member in action level (or at the objective) the team's place is too, and no bound is looked for.
    /// </summary>
    private static bool MovesNobody(
        Simulation simulation, Squad squad, SquadAdvance advance, string team, SortedDictionary<string, Vec2> spots, double front,
        bool atObjective)
    {
        if (!advance.BoundedTeams.Contains(team))
        {
            return false;
        }

        var rules = simulation.Config.SquadDoctrine.Advance;
        return TeamMembers(simulation, squad, team).All(m => Immobile(m) || m.FiringRoute is not null || There(m.Position.Xy) ||
            (spots.TryGetValue(m.Id, out var spot) && m.Position.Xy.DistanceTo(spot) <= 1e-6));

        bool There(Vec2 at) => advance.AtAssaultDistance
            ? front - advance.Progress(at) <= rules.InLineDepthMeters + 1e-6
            : atObjective && at.DistanceTo(advance.Objective) <= rules.ObjectiveRadiusMeters + 1e-6;
    }

    /// <summary>
    /// True if the way from <paramref name="leader"/> to <paramref name="destination"/> lies 90° or more off the bearing to
    /// the middle of the enemies it knows of (a move back, A2e, BC7; a destination at its own place counts). Such a
    /// destination lies no nearer that middle than the leader. False when it knows of none.
    /// </summary>
    internal static bool GoesBack(Simulation simulation, Unit leader, Vec2 destination)
    {
        var enemies = KnownEnemies(simulation, leader);
        return enemies.Count > 0 && (destination - leader.Position.Xy).Dot(Middle(enemies) - leader.Position.Xy) <= Tolerance.Epsilon;
    }

    private static Vec2 Middle(List<FiringPositionSearch.Target> enemies) =>
        enemies.Aggregate(Vec2.Zero, (sum, e) => sum + e.Known) * (1.0 / enemies.Count);

    /// <summary>
    /// No contact (AD1): a plain squad move to the objective in formation, as on <see cref="MoveTo"/>; the bounds start on
    /// contact. Also when every enemy the leader knew of is out of action.
    /// </summary>
    private static void MoveInFormation(Simulation simulation, Squad squad, Unit leader, Vec2 objective)
    {
        // A normal movement order (AC1): through the corridor it keeps, as on MoveThroughCorridor, to the objective;
        // without one, straight, as on MoveTo. Also straight when the leader is not on the corridor's way to the objective
        // (it is past the objective, or off the corridor): a corridor order could not route from there. Permits and
        // refusals stay those of this advance (Start sets them).
        Order move = new MoveTo(objective);
        if (squad.Advance?.Corridor is { } corridor)
        {
            var way = corridor with { Centerline = ToObjective(corridor.Centerline, objective) };
            if (Segments.DistanceToPolyline(leader.Position.Xy, way.Centerline) <= way.OuterLimit)
            {
                move = new MoveThroughCorridor(way);
            }
        }

        CombatQueries.EndOrder(leader);
        leader.CurrentOrder = move;
        SquadAlerts.Resume(simulation, squad, leader, newOrder: move);
        squad.EdgeDeployment = null;
        squad.NewMovementOrder(move, leader.Id);
        SquadSystem.Command(simulation, squad, leader, move);
    }

    /// <summary>
    /// The advance ends (AD7, AD8): bounds on their way are called off. At the objective or at assault distance the squad
    /// then holds where it is; an order to the leader ends the advance, or the hold, for good, and so does a new enemy the
    /// leader learns of (the hold only, AB4, in <see cref="SquadAlerts.Learn"/>).
    /// </summary>
    public static void End(Simulation simulation, Squad squad, Unit leader, AdvanceEndReason reason)
    {
        if (squad.Advance is not { } advance)
        {
            return;
        }

        squad.Deliveries.RemoveAll(d => d.Command is BoundToPosition);
        if (!advance.Holding && !advance.ContactBroken)
        {
            simulation.Log(new AdvanceEnded(simulation.TimeSeconds, leader.Id, squad.Id, reason));
        }

        if (reason == AdvanceEndReason.Order)
        {
            squad.Advance = null;
            return;
        }

        EndBound(advance);
        advance.LevelDone();
        advance.CannotBound.Clear(); // a held squad makes no bounds: the teams hold and fire alike
        advance.CannotMoveReported = false;
        advance.Request = null;
        advance.Holding = true;
        // A held objective is defended (product owner, 2026-12-02): after any advance the squad holds and waits for the
        // platoon leader; the leader does not strike on its own (A2, AW4, AW9).
        squad.HoldsOnOrder = true;

        if (advance.Mode == AdvanceMode.Defend)
        {
            squad.Advance = null; // at the point it defends, the squad fights from firing positions (0005, AW10)
        }
    }

    /// <summary>
    /// Breaking contact (A2e, BC3): keeps the time of the last contact (a member in action in sight of an enemy in action,
    /// or under fire) while the leader knows of an enemy. Once none has come for
    /// <see cref="AdvanceRules.OutOfContactSeconds"/>, the squad has broken contact: it bounds no more, the enemies of the
    /// contact are dropped (BC4), and it moves on to the rally point in formation, or, with none, holds where it is (BC5).
    /// True if it broke contact this tick.
    /// </summary>
    private static bool OutOfContact(Simulation simulation, Squad squad, Unit leader, SquadAdvance advance)
    {
        var now = simulation.TimeSeconds;
        var members = InAction(simulation, squad);
        var side = leader.Combatant?.Side;
        var lastFire = members.Count > 0 ? members.Max(m => m.UnderFireAt) : double.NegativeInfinity;
        var freshFire = lastFire > (advance.LastContactAt ?? double.NegativeInfinity);
        if (KnownEnemies(simulation, leader).Count == 0 && !freshFire && (advance.LastContactAt is null || advance.ContactBroken))
        {
            // No contact: a move in formation to the rally point (BC1), or on to it after the contact was broken. Once in
            // contact, the count runs on even when every enemy the leader knew of is out of action.
            return false;
        }

        if (advance.ContactBroken && !ContactAgain(simulation, squad, leader))
        {
            // A new contact after the last was broken, by fire (a new enemy seen goes through SquadAlerts.Learn): to the
            // point, the leader decides as in any contact (A2e2, BC4b).
            DecideSoon(simulation, squad, leader);
            return true;
        }

        if (freshFire)
        {
            advance.LastContactAt = lastFire;
        }

        var enemies = simulation.Units
            .Where(u => u.Combatant is { } c && c.Side != side && u.Health != Health.OutOfAction)
            .OrderBy(u => u.Id, StringComparer.Ordinal)
            .ToList();
        if (members.Any(m => enemies.Any(e => CombatQueries.Sees(simulation, m, e))))
        {
            advance.LastContactAt = now;
        }

        advance.LastContactAt ??= now;
        if (now - advance.LastContactAt.Value < simulation.Config.SquadDoctrine.Advance.OutOfContactSeconds - CombatQueries.TimeEpsilon)
        {
            return false;
        }

        simulation.Log(new AdvanceEnded(now, leader.Id, squad.Id, AdvanceEndReason.ContactBroken));
        advance.ContactBroken = true;
        EndBound(advance);
        advance.BoundedTeams.Clear();
        advance.Request = null;
        advance.SearchAfter = null;
        squad.Deliveries.RemoveAll(d => d.Command is BoundToPosition);
        SquadAlerts.DropContact(simulation, squad);
        if (advance.HoldWhenOutOfContact)
        {
            End(simulation, squad, leader, AdvanceEndReason.ContactBroken); // holds where it is and waits (BC5)
        }
        else if (advance.BeyondRallyPoint || advance.BrokenOff)
        {
            CloseUp(simulation, squad, leader, advance); // on in team lines, and hold there (A2e2, BC3b; 0029, BO4)
        }
        else
        {
            MoveInFormation(simulation, squad, leader, advance.Objective); // on to the rally point (BC3)
        }

        return true;
    }

    /// <summary>The leader's decisions this tick: whether the bound under way is done, whether the advance ends, the next bound.</summary>
    public static void Update(Simulation simulation, Squad squad)
    {
        if (squad.Advance is not { Holding: false } advance || squad.LeaderId is not { } leaderId)
        {
            return;
        }

        var leader = simulation.GetUnit(leaderId);
        if (leader.Health == Health.OutOfAction)
        {
            return; // the successor carries on once it has taken over
        }

        if (advance.Mode == AdvanceMode.BreakContact && OutOfContact(simulation, squad, leader, advance))
        {
            return;
        }

        if (advance.Mode == AdvanceMode.BreakContact && advance is { LastContactAt: not null, ContactBroken: false } &&
            KnownEnemies(simulation, leader).Count == 0)
        {
            return; // in contact with no enemy left in action: it bounds no more and waits until it is out of contact (BC3)
        }

        if (advance.Mode == AdvanceMode.Attack && BreaksOff(simulation, squad, leader, advance))
        {
            return;
        }

        CanBoundAgain(simulation, squad, advance);
        var finished = advance.Bound; // a machine gunner that own troops kept from covering it may bound next (0016 CF5b)
        if (advance.Bound is { } bound)
        {
            if (!advance.BoundUnderFire && UnderFire(simulation, advance, bound))
            {
                advance.BoundUnderFire = true; // the team goes on by rushes (A4, BF1)
            }

            if (advance.BoundUnderFire && NoOneCanRush(simulation, squad, advance, bound) is { } stuck)
            {
                StopBound(simulation, squad, advance, bound, stuck);
                if (advance.Bound is not null)
                {
                    return;
                }
            }
            else
            {
                if (!ReadyToFire(simulation, squad, bound))
                {
                    return;
                }

                EndBound(advance);
            }
        }

        var rules = simulation.Config.SquadDoctrine.Advance;
        var members = InAction(simulation, squad);
        var enemies = KnownEnemies(simulation, leader);
        var targets = advance.Mode is AdvanceMode.Attack or AdvanceMode.Take ? Targets(simulation, squad, leader, advance, enemies) : [];
        if (advance.Mode is AdvanceMode.Attack or AdvanceMode.Take)
        {
            if (targets.Count == 0 && advance.Striking)
            {
                Retarget(simulation, squad, leader, advance, advance.Final); // the enemy struck down: on to the objective (AW13)
                return;
            }

            // An enemy to strike away from where the squad goes: to its positions (AW11, AW17), also when it has moved away
            // from the positions the squad took (AW13). One at the objective is taken with it (an attack on its position).
            // On a strike the objective is the middle of the enemies it strikes (AW2): one learned of, or put out of action,
            // moves it.
            var ids = new SortedSet<string>(targets.Select(t => t.Enemy.Id), StringComparer.Ordinal);
            if (targets.Count > 0 && (Middle(targets).DistanceTo(advance.Objective) > rules.ObjectiveRadiusMeters ||
                (advance.Striking && !ids.SetEquals(advance.TargetIds) && Middle(targets).DistanceTo(advance.Objective) > 1e-6)))
            {
                Retarget(simulation, squad, leader, advance, Middle(targets), ids);
                return;
            }
        }

        // Held: every member in action at the objective, and none still on its way there (a squad that came in formation
        // may still be settling into its slots).
        if (members.Count > 0 && members.All(m => m.Position.Xy.DistanceTo(advance.Objective) <= rules.ObjectiveRadiusMeters + 1e-6) &&
            members.All(m => m.Velocity.Length <= Tolerance.Epsilon && (m.FiringRoute is null || Immobile(m))))
        {
            if (advance.Striking)
            {
                // On the enemy's positions with an enemy there still in action: the squad stays and fights (AW13). If the
                // enemy has moved since the squad set out (its known positions followed, A2c) so that a member is no longer
                // on its positions, it is struck where it is now. A move within the objective radius changes nothing, so a
                // crawling enemy does not restart the advance at every step.
                if (targets.Count > 0 && Middle(targets) is var middle &&
                    members.Any(m => m.Position.Xy.DistanceTo(middle) > rules.ObjectiveRadiusMeters + 1e-6))
                {
                    Retarget(simulation, squad, leader, advance, middle, new SortedSet<string>(advance.TargetIds, StringComparer.Ordinal));
                }

                return;
            }

            if (advance is { Mode: AdvanceMode.BreakContact, LastContactAt: not null, ContactBroken: false })
            {
                // At the rally point still in contact (A2e2, BC3b): the squad has not broken contact. Entirely, it bounds on
                // to the next good point behind it, the rally point from then on; to the point, it holds there and the
                // leader decides as in any contact (A2).
                if (advance.Intent == BreakContactIntent.Entirely)
                {
                    if (NextPoint(simulation, leader, advance) is { } next)
                    {
                        advance.RallyAt(next);
                        return;
                    }

                    // No point past it on the map: the squad holds and fires there, and does not strike (BC4b's entirely).
                    End(simulation, squad, leader, AdvanceEndReason.ObjectiveHeld);
                    return;
                }

                End(simulation, squad, leader, AdvanceEndReason.ObjectiveHeld);
                DecideSoon(simulation, squad, leader);
                return;
            }

            if (advance.ContactBroken && (advance.BeyondRallyPoint || advance.BrokenOff))
            {
                // Closed up where its attack started (0029, BO4) or at the next point out of the enemy's sight (A2e2, BC3b):
                // the leader has reached its destination, as it does at a rally point it moved to in formation (BC3).
                simulation.Log(new Arrived(simulation.TimeSeconds, leader.Id, leader.Position.Xy));
            }

            End(simulation, squad, leader, AdvanceEndReason.ObjectiveHeld);
            return;
        }

        if (advance.Request is not null && !Answered(simulation, squad, leader, advance))
        {
            return; // waiting for the platoon leader's answer: the squad holds and fires
        }

        if (advance is { BreakOffAskedAt: not null, BreakOffAnswer: null })
        {
            return; // waiting for leave to break off (0029): the squad holds and fires (0012 WT2)
        }

        if (advance.ExposedAskedAt is not null)
        {
            // Waiting for leave to bound into the enemy's sight (A2g, EW5): the squad holds and fires. It acts on the answer
            // from the next tick.
            ExposedAnswered(simulation, leader, advance);
            return;
        }

        if (advance.Strike && enemies.Count == 0 && !InAction(simulation, squad).Any(m => KnownEnemies(simulation, m).Count > 0))
        {
            End(simulation, squad, leader, AdvanceEndReason.EnemyDefeated); // every enemy it knew of is out of action (AW4)
            return;
        }

        if (advance.Strike && enemies.Count > 0 && !Weak(squad, leader, enemies))
        {
            End(simulation, squad, leader, AdvanceEndReason.EnemyStrong); // the enemy turned out strong: stop and hold (AW7)
            return;
        }

        if (enemies.Count == 0)
        {
            // Moving in formation until the leader knows of an enemy; with every enemy it knew of out of action, the
            // squad moves on to the objective in formation. A formation move through the corridor that found no route
            // (not a refused boundary, which it keeps to) goes straight instead.
            var blocked = leader.Activity == UnitActivity.Blocked && leader.CurrentOrder is MoveThroughCorridor && !squad.Refusals.Any();
            if ((leader.CurrentOrder is null || blocked) && !advance.ClosedUp && leader.Position.Xy.DistanceTo(advance.Objective) > 1)
            {
                if (blocked)
                {
                    CombatQueries.EndOrder(leader);
                    leader.CurrentOrder = new MoveTo(advance.Objective);
                    squad.NewMovementOrder(leader.CurrentOrder, leader.Id);
                    SquadSystem.Command(simulation, squad, leader, leader.CurrentOrder);
                }
                else
                {
                    MoveInFormation(simulation, squad, leader, advance.Objective);
                }
            }
            else if (leader.CurrentOrder is null && !advance.ClosedUp && members.All(m => m.Velocity.Length <= Tolerance.Epsilon))
            {
                CloseUp(simulation, squad, leader, advance); // arrived in formation: the teams close up on the objective
            }

            return;
        }

        // In contact the bounds place the members: a member waiting at a boundary does not ask any more.
        squad.PendingRequest = null;

        if (EveryTeamCannotBound(simulation, squad, advance))
        {
            // Every team has reported it cannot bound (A4, BF4): the squad holds and fires. The leader looks again after the
            // retry time; if no team can rush by then, it tells its platoon leader, once.
            if (!advance.CannotMoveReported &&
                simulation.TimeSeconds >= advance.CannotBound.Values.Max() + rules.RetrySeconds - CombatQueries.TimeEpsilon)
            {
                simulation.Log(new SquadCannotMoveReported(simulation.TimeSeconds, leader.Id));
                advance.CannotMoveReported = true;
            }

            return;
        }

        if (advance.SearchAfter is { } after && simulation.TimeSeconds < after - CombatQueries.TimeEpsilon)
        {
            return; // found nothing a moment ago; looks again later
        }

        var places = new SortedDictionary<string, Vec2>(StringComparer.Ordinal);
        foreach (var team in advance.Turns)
        {
            if (TeamMembers(simulation, squad, team) is { Count: > 0 } teamMembers)
            {
                places[team] = Mean(teamMembers);
            }
        }

        if (places.Count == 0)
        {
            return;
        }

        var front = places.Values.Max(advance.Progress);
        var frontPlace = places.Values.First(p => advance.Progress(p) >= front - Tolerance.Epsilon);
        // No bound ends inside assault distance (AB5), so the front is at it once no bound of the shortest length past the
        // front could stay outside it.
        if (!advance.ToTheEnd && advance.Mode is not (AdvanceMode.Pass or AdvanceMode.BreakContact) &&
            enemies.Min(e => e.Known.DistanceTo(frontPlace)) <= rules.AssaultDistanceMeters + rules.BoundMinAheadMeters + 1e-6)
        {
            advance.AtAssaultDistance = true;
        }

        if (advance.AtAssaultDistance && places.Values.All(p => front - advance.Progress(p) <= rules.InLineDepthMeters + 1e-6))
        {
            End(simulation, squad, leader, AdvanceEndReason.AssaultDistance);
            return;
        }

        // Before every bound the teams behind that cannot affect the enemy come level first, and the turns go on once they
        // are ready to fire (A2g, CL1, CL4). After the first bound only a team that cannot see the enemy, or reach it, comes
        // level: one masked by its own team in front bounds past it in its turn. Not when breaking contact or moving back.
        var back = advance.Mode == AdvanceMode.BreakContact || advance.Back;
        if (advance.Levels.Count > 0)
        {
            if (!SquadLevelling.Ready(simulation, squad, advance))
            {
                return;
            }

            advance.LevelDone();
        }
        else if (!advance.LevelChecked)
        {
            advance.LevelChecked = true;
            if (!back && !advance.AtAssaultDistance &&
                SquadLevelling.Start(simulation, squad, leader, advance, places, front, enemies, sightOnly: advance.Bounded))
            {
                return;
            }
        }

        var atObjective = frontPlace.DistanceTo(advance.Objective) <= rules.ObjectiveRadiusMeters ||
            front + rules.BoundMinAheadMeters > advance.Progress(advance.Objective);
        var waitForTeamBehind = false;
        void TeamBehindWaits() => waitForTeamBehind = true;

        // A concealed bound first (A2g, EW1–EW3). Breaking contact or moving back, each team in turn bounds by a concealed
        // way if it has one and otherwise as before A2g (EW6), so the teams keep their turns. In an advance, into the
        // enemy's sight only with the platoon leader's leave (EW5).
        var leave = !back && advance.ExposedAnswer == LeaderAnswer.Grant;
        var concealed = Concealed(simulation, advance, enemies);
        (int Index, string Team, Vec2 Middle, SortedDictionary<string, Vec2> Spots, TeamRoute? Route)? Find(string? only) =>
            FindBound(simulation, squad, advance, places, front, atObjective, enemies, concealed, orOpen: back, only, TeamBehindWaits) ??
            (leave ? FindBound(simulation, squad, advance, places, front, atObjective, enemies, concealed: null, only: only, teamBehindWaits: TeamBehindWaits) : null);

        // A machine gunner that own troops kept from covering the bound just over: its team bounds next (0016 CF5b).
        var found = GunnerBoundsNext(simulation, squad, finished, Find) ?? Find(null);
        if (Bound(simulation, squad, leader, advance, found) ||
            (!back && !leave && AskToBoundIntoSight(simulation, squad, leader, advance, places, front, atObjective, enemies)))
        {
            return;
        }

        if (advance.AtAssaultDistance)
        {
            if (!waitForTeamBehind)
            {
                // At assault distance no team behind has a level point outside it (AB5): the ones that cannot come level
                // stay where they are, and the advance ends there rather than waiting for ever.
                End(simulation, squad, leader, AdvanceEndReason.AssaultDistance);
                return;
            }

            // A team behind still on its way from its last bound, or unable to move for now, is waited for (AD7).
        }
        else if (Ask(simulation, squad, leader, advance, places, front, atObjective, enemies))
        {
            return; // asks to bound across a drawn boundary (AC2)
        }

        // No team has anywhere to go: the squad holds and fires where it is, and the leader looks again later.
        advance.SearchAfter = simulation.TimeSeconds + rules.RetrySeconds;
    }

    /// <summary>
    /// With nowhere to go, the leader asks its platoon leader to cross a drawn hard boundary of the corridor it keeps
    /// (AC2): it looks again as if the boundaries it has not been refused were not there, and asks for the first one the
    /// best of those bounds would cross. True if it asked.
    /// </summary>
    private static bool Ask(
        Simulation simulation, Squad squad, Unit leader, SquadAdvance advance, SortedDictionary<string, Vec2> places, double front,
        bool atObjective, IReadOnlyList<FiringPositionSearch.Target> enemies)
    {
        if (advance.Corridor is not { } corridor ||
            corridor.HardBoundaries.Where(b => !squad.WasRefused(b.Id)).ToList() is not { Count: > 0 } askable)
        {
            return false;
        }

        var refused = corridor.HardBoundaries.Where(b => squad.WasRefused(b.Id)).ToList();
        var open = new SquadAdvance(
            advance.Objective, advance.AxisStart, advance.Turns, corridor with { HardBoundaries = refused }, advance.Mode, advance.Final)
        {
            NextTurn = advance.NextTurn,
            AtAssaultDistance = advance.AtAssaultDistance,
        };
        foreach (var requireFire in new[] { true, false })
        {
            for (var k = 0; k < advance.Turns.Count; k++)
            {
                var team = advance.Turns[(advance.NextTurn + k) % advance.Turns.Count];
                if (!places.TryGetValue(team, out var place) || advance.CannotBound.ContainsKey(team) ||
                    Search(simulation, squad, open, team, place, front, atObjective, enemies, requireFire, concealed: null) is not { } found ||
                    MovesNobody(simulation, squad, advance, team, found.Spots, front, atObjective))
                {
                    continue;
                }

                // The first crossing of an askable boundary on the members' ways to their spots.
                (string Id, Vec2 At, double Distance)? first = null;
                foreach (var member in TeamMembers(simulation, squad, team))
                {
                    var from = member.Position.Xy;
                    foreach (var boundary in askable)
                    {
                        if (Segments.FirstIntersection(from, found.Spots[member.Id], boundary.Line) is { } at &&
                            !squad.Permits.Any(p => p.Covers(boundary.Id, at)) &&
                            (first is null || from.DistanceTo(at) < first.Value.Distance - Tolerance.Epsilon))
                        {
                            first = (boundary.Id, at, from.DistanceTo(at));
                        }
                    }
                }

                if (first is not { } crossing)
                {
                    continue;
                }

                var now = simulation.TimeSeconds;
                simulation.Log(new PermissionRequested(now, leader.Id, crossing.Id, crossing.At));
                advance.Request = new CrossingRequest(crossing.Id, crossing.At, now,
                    (TeamMembers(simulation, squad, team).Count - 1) / 2.0 * simulation.Config.SquadDoctrine.IntervalMeters);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The platoon leader answers the request (AC2), as it does a squad's (0004 S2b): a grant becomes a squad permit for
    /// the crossing; a denial or no answer within the timeout refuses the boundary for the rest of the advance. True once
    /// answered.
    /// </summary>
    private static bool Answered(Simulation simulation, Squad squad, Unit leader, SquadAdvance advance)
    {
        var request = advance.Request!;
        var now = simulation.TimeSeconds;
        var platoonLeader = simulation.PlatoonLeader?.Reply(new LeaderRequest(LeaderRequestKind.CrossBoundary, leader.Id));
        var timeout = simulation.Config.Permission.TimeoutSeconds;
        var waited = now - request.AskedAt;
        if (platoonLeader is { Answer: not LeaderAnswer.NoAnswer } && platoonLeader.DelaySeconds <= timeout &&
            waited >= platoonLeader.DelaySeconds - CombatQueries.TimeEpsilon)
        {
            simulation.Log(new PermissionAnswered(now, leader.Id, request.BoundaryId, platoonLeader.Answer));
            if (platoonLeader.Answer == LeaderAnswer.Grant)
            {
                squad.AddPermit(new CrossingPermit(request.BoundaryId, request.At, platoonLeader.PermitRadiusMeters + request.HalfWidth));
            }
            else
            {
                squad.Refuse(request.BoundaryId);
            }
        }
        else if (waited >= timeout - CombatQueries.TimeEpsilon)
        {
            simulation.Log(new PermissionTimedOut(now, leader.Id, request.BoundaryId));
            squad.Refuse(request.BoundaryId);
        }
        else
        {
            return false;
        }

        advance.Request = null;
        advance.SearchAfter = null;
        return true;
    }

    /// <summary>
    /// No team has a concealed bound (A2g, EW5). If one has a bound into the enemy's sight, the squad leader asks its
    /// platoon leader for leave, once, and the squad holds and fires while it waits; an answer given at once takes effect at
    /// once. After a denial, or no answer, the squad holds and the leader looks for a concealed bound again after
    /// <see cref="AdvanceRules.RetrySeconds"/>; at assault distance the advance ends instead (AB5). True if it asked, waits
    /// or holds; false if no team has a bound into the enemy's sight either, or the advance is to end at assault distance,
    /// so the advance goes on as before A2g.
    /// </summary>
    private static bool AskToBoundIntoSight(
        Simulation simulation, Squad squad, Unit leader, SquadAdvance advance, SortedDictionary<string, Vec2> places, double front,
        bool atObjective, IReadOnlyList<FiringPositionSearch.Target> enemies)
    {
        var now = simulation.TimeSeconds;
        var retry = now + simulation.Config.SquadDoctrine.Advance.RetrySeconds;
        if (advance.ExposedAnswer is not null)
        {
            if (advance.AtAssaultDistance)
            {
                return false; // the teams that cannot come level unseen stay where they are, and the advance ends (AB5)
            }

            advance.SearchAfter = retry; // denied: nobody goes into the enemy's sight
            return true;
        }

        if (FindBound(simulation, squad, advance, places, front, atObjective, enemies, concealed: null) is not { } open)
        {
            return false;
        }

        simulation.Log(new ExposedBoundRequested(now, leader.Id));
        advance.ExposedAskedAt = now;
        if (!ExposedAnswered(simulation, leader, advance))
        {
            return true; // waits for the answer
        }

        if (advance.ExposedAnswer == LeaderAnswer.Grant)
        {
            // A concealed route may now go farther, or else the bound goes into the enemy's sight as before A2g.
            Bound(simulation, squad, leader, advance,
                FindBound(simulation, squad, advance, places, front, atObjective, enemies, Concealed(simulation, advance, enemies)) ?? open);
        }
        else
        {
            advance.SearchAfter = retry;
        }

        return true;
    }

    /// <summary>
    /// The platoon leader answers the request to bound into the enemy's sight (A2g, EW5), after its delay; with no answer
    /// within the permission timeout (0004 S2b) the request counts as denied, logged as <see cref="LeaderAnswer.NoAnswer"/>.
    /// The answer holds for the rest of the advance. True once answered.
    /// </summary>
    private static bool ExposedAnswered(Simulation simulation, Unit leader, SquadAdvance advance)
    {
        if (AnswerTo(simulation, leader, LeaderRequestKind.BoundIntoSight, advance.ExposedAskedAt!.Value) is not { } given)
        {
            return false;
        }

        simulation.Log(new ExposedBoundAnswered(simulation.TimeSeconds, leader.Id, given));
        advance.ExposedAnswer = given;
        advance.ExposedAskedAt = null;
        advance.SearchAfter = null;
        return true;
    }

    /// <summary>
    /// The platoon leader's answer by now to a request of <paramref name="kind"/> that <paramref name="leader"/> made at
    /// <paramref name="askedAt"/>: its reply after the reply's delay, <see cref="LeaderAnswer.NoAnswer"/> once the permission
    /// timeout has run out, or null while waiting.
    /// </summary>
    private static LeaderAnswer? AnswerTo(Simulation simulation, Unit leader, LeaderRequestKind kind, double askedAt)
    {
        var reply = simulation.PlatoonLeader?.Reply(new LeaderRequest(kind, leader.Id));
        var timeout = simulation.Config.Permission.TimeoutSeconds;
        var waited = simulation.TimeSeconds - askedAt;
        if (reply is { Answer: not LeaderAnswer.NoAnswer } && reply.DelaySeconds <= timeout &&
            waited >= reply.DelaySeconds - CombatQueries.TimeEpsilon)
        {
            return reply.Answer;
        }

        return waited >= timeout - CombatQueries.TimeEpsilon ? LeaderAnswer.NoAnswer : null;
    }

    /// <summary>
    /// An attack after heavy losses (backlog 0029, BO1 to BO3): with <see cref="AdvanceRules.BreakOffShare"/> of the squad out
    /// of action the leader, knowing of an enemy, asks its platoon leader for leave to break off, once per attack. Until the
    /// answer the squad finishes the bound under way and begins no other (<see cref="Update"/>); after a refusal, or with no
    /// answer in time, the attack goes on. On its leave the squad breaks contact as soon as the leader knows of an enemy to
    /// break it from. True if it broke off this tick.
    /// </summary>
    private static bool BreaksOff(Simulation simulation, Squad squad, Unit leader, SquadAdvance advance)
    {
        var enemies = KnownEnemies(simulation, leader);
        if (advance.BreakOffAskedAt is null)
        {
            if (enemies.Count == 0)
            {
                return false;
            }

            var lost = squad.Members.Count(m => simulation.GetUnit(m.UnitId).Health == Health.OutOfAction);
            if (lost < (simulation.Config.SquadDoctrine.Advance.BreakOffShare * squad.Members.Count) - Tolerance.Epsilon)
            {
                return false;
            }

            advance.BreakOffAskedAt = simulation.TimeSeconds;
        }

        advance.BreakOffAnswer ??= AnswerTo(simulation, leader, LeaderRequestKind.BreakOff, advance.BreakOffAskedAt.Value);
        if (advance.BreakOffAnswer != LeaderAnswer.Grant || enemies.Count == 0)
        {
            return false;
        }

        BreakOff(simulation, squad, leader, advance, enemies);
        return true;
    }

    /// <summary>
    /// The squad breaks contact with no rally point: by bounds straight away from the middle of the enemies its leader knows
    /// of; out of contact it holds and waits (backlog 0006 A2e, BC5).
    /// </summary>
    private static void BreakAwayFrom(Simulation simulation, Squad squad, Unit leader, List<FiringPositionSearch.Target> enemies)
    {
        var far = AwayFrom(simulation, leader, Middle(enemies), OwnBreakContactBounds);
        Start(simulation, squad, leader, far, new BreakContact(far), AdvanceMode.BreakContact, holdWhenOutOfContact: true);
    }

    /// <summary>
    /// The squad breaks off its attack (backlog 0029, BO4): it breaks contact entirely, back to where the attack started, and
    /// goes on there also once it is out of contact, leaving its fallen (0004, decision 18). If the leader is there already, or
    /// the start lies no farther from the enemies it knows of, it goes straight away from them instead. A member on its way
    /// forward, on a bound or coming level, stops first.
    /// </summary>
    private static void BreakOff(
        Simulation simulation, Squad squad, Unit leader, SquadAdvance advance, List<FiringPositionSearch.Target> enemies)
    {
        var from = Middle(enemies);
        var back = advance.StartedAt.DistanceTo(from) - leader.Position.Xy.DistanceTo(from);
        var rally = back >= simulation.Config.SquadDoctrine.Advance.ObjectiveRadiusMeters
            ? advance.StartedAt
            : AwayFrom(simulation, leader, from, NextPointBounds);
        InAction(simulation, squad).Where(m => m.FiringRoute is not null).ToList().ForEach(StopOnTheWay);
        Start(simulation, squad, leader, rally, new BreakContact(rally, BreakContactIntent.Entirely), AdvanceMode.BreakContact,
            brokenOff: true);
        if (rally.DistanceTo(leader.Position.Xy) <= Tolerance.Epsilon)
        {
            // The map ends behind the leader: the squad holds where it is, and does not look for its next point toward the enemy.
            squad.Advance!.AxisDirection = Away(leader, from);
        }
    }

    /// <summary>The direction straight away from <paramref name="from"/> where <paramref name="leader"/> stands, a unit vector.</summary>
    private static Vec2 Away(Unit leader, Vec2 from) =>
        (leader.Position.Xy - from).Length > Tolerance.Epsilon ? (leader.Position.Xy - from).Normalized() : new Vec2(0, -1);

    /// <summary>The point <paramref name="bounds"/> longest bounds straight away from <paramref name="from"/>, or as far as the map goes.</summary>
    private static Vec2 AwayFrom(Simulation simulation, Unit leader, Vec2 from, double bounds)
    {
        var away = Away(leader, from);
        var rules = simulation.Config.SquadDoctrine.Advance;
        var length = bounds * rules.BoundMaxMeters;
        while (length > 0 && !simulation.Terrain.Contains(leader.Position.Xy + (away * length)))
        {
            length -= rules.BoundMinAheadMeters; // a point on the map: the bounds stop at its edge
        }

        return leader.Position.Xy + (away * Math.Max(0, length));
    }

    /// <summary>
    /// The search for concealed bounds (A2g, EW1–EW3) against the enemies the leader knows of: routes within
    /// <see cref="AdvanceRules.BoundMaxMeters"/> of a team's place and inside the corridor's limits, or with the platoon
    /// leader's leave (EW5) within <see cref="AdvanceRules.DetourMaxMeters"/> and outside them. Null without ground heights.
    /// </summary>
    private static ConcealedSearch? Concealed(Simulation simulation, SquadAdvance advance, IReadOnlyList<FiringPositionSearch.Target> enemies)
    {
        if (simulation.Terrain is not IWorldQuery world)
        {
            return null;
        }

        var rules = simulation.Config.SquadDoctrine.Advance;
        var leave = advance.ExposedAnswer == LeaderAnswer.Grant;
        return new ConcealedSearch(
            new EnemySight(simulation, world, enemies.Select(e => e.Known)), leave ? rules.DetourMaxMeters : rules.BoundMaxMeters, corridorLimits: !leave,
            advance.Progress);
    }

    /// <summary>The squad leader commands the bound <paramref name="found"/>, if there is one (AD6). True if it did.</summary>
    private static bool Bound(
        Simulation simulation, Squad squad, Unit leader, SquadAdvance advance,
        (int Index, string Team, Vec2 Middle, SortedDictionary<string, Vec2> Spots, TeamRoute? Route)? found)
    {
        if (found is not { } bound)
        {
            return false;
        }

        var command = new BoundToPosition(bound.Team, bound.Middle, bound.Spots, Route: bound.Route);
        advance.Bound = command;
        advance.BoundAt = simulation.TimeSeconds;
        advance.BoundUnderFire = false;
        advance.Rusher = null;
        advance.SearchAfter = null;
        advance.LevelChecked = false; // after this bound the leader looks again whether a team must come level (A2g, CL4)
        advance.Bounded = true;
        advance.BoundedTeams.Add(bound.Team);
        advance.NextTurn = (bound.Index + 1) % advance.Turns.Count;
        SquadSystem.Command(simulation, squad, leader, command);
        CoverFiring.Start(simulation, squad, leader, command); // its machine gunners cover it (backlog 0016)
        return true;
    }

    /// <summary>
    /// The intermediate point of the first team in turn that has one (AD4): first one from which the team can fire, then
    /// one without (AD5). Concealed ones only with <paramref name="concealed"/> (A2g); otherwise as before A2g. With
    /// <paramref name="orOpen"/> (EW6) a team with no concealed one at all, with or without fire, takes one as before A2g.
    /// With <paramref name="only"/>, that team's alone (0016 CF5b). A bound that would move nobody (<see cref="MovesNobody"/>)
    /// is passed over; <paramref name="teamBehindWaits"/> is told if its team is still behind the front (AD7).
    /// </summary>
    private static (int Index, string Team, Vec2 Middle, SortedDictionary<string, Vec2> Spots, TeamRoute? Route)? FindBound(
        Simulation simulation, Squad squad, SquadAdvance advance, SortedDictionary<string, Vec2> places, double front,
        bool atObjective, IReadOnlyList<FiringPositionSearch.Target> enemies, ConcealedSearch? concealed, bool orOpen = false,
        string? only = null, Action? teamBehindWaits = null)
    {
        var rules = simulation.Config.SquadDoctrine.Advance;
        foreach (var requireFire in new[] { true, false })
        {
            for (var k = 0; k < advance.Turns.Count; k++)
            {
                var index = (advance.NextTurn + k) % advance.Turns.Count;
                var team = advance.Turns[index];
                if ((only is not null && team != only) || !places.TryGetValue(team, out var place) || advance.CannotBound.ContainsKey(team))
                {
                    continue; // no one left, or it cannot bound until one of its members can rush again (A4, BF3)
                }

                var found = Search(simulation, squad, advance, team, place, front, atObjective, enemies, requireFire, concealed);
                if (found is null && orOpen && concealed is not null &&
                    (!requireFire || Search(simulation, squad, advance, team, place, front, atObjective, enemies, requireFire: false, concealed) is null))
                {
                    found = Search(simulation, squad, advance, team, place, front, atObjective, enemies, requireFire, concealed: null);
                }

                if (found is not { } bound)
                {
                    continue;
                }

                if (MovesNobody(simulation, squad, advance, team, bound.Spots, front, atObjective))
                {
                    if (front - advance.Progress(place) > rules.InLineDepthMeters + 1e-6)
                    {
                        teamBehindWaits?.Invoke();
                    }

                    continue;
                }

                return (index, team, bound.Middle, bound.Spots, bound.Route);
            }
        }

        return null;
    }

    /// <summary>
    /// The team of a machine gunner that own troops kept from firing at the whole enemy group during the bound just over
    /// (backlog 0016, CF5b), with its bound as <paramref name="find"/> finds it for that team (a concealed one first, A2g):
    /// it bounds next, whether or not the gunner found a place to the side, unless the gunner could fire at more aim points
    /// from that place than from its spot in its team's bound. Null if no gunner was kept from it, or its team has no bound.
    /// </summary>
    private static (int Index, string Team, Vec2 Middle, SortedDictionary<string, Vec2> Spots, TeamRoute? Route)? GunnerBoundsNext(
        Simulation simulation, Squad squad, BoundToPosition? finished,
        Func<string, (int Index, string Team, Vec2 Middle, SortedDictionary<string, Vec2> Spots, TeamRoute? Route)?> find)
    {
        if (finished is null)
        {
            return null;
        }

        foreach (var member in squad.Members)
        {
            if (member.Role != SquadRole.MachineGunner ||
                simulation.GetUnit(member.UnitId) is not { Health: not Health.OutOfAction, Cover: { Blocked: true } task } gunner ||
                !ReferenceEquals(task.Bound, finished) || find(member.Team) is not { } bound)
            {
                continue;
            }

            if (task.Aside is { } aside && bound.Spots.TryGetValue(gunner.Id, out var spot) &&
                CoverFiring.ClearAimPoints(simulation, gunner, task, aside) > CoverFiring.ClearAimPoints(simulation, gunner, task, spot))
            {
                continue; // the place aside lets it fire better than its spot ahead: the turns go on
            }

            return bound;
        }

        return null;
    }

    /// <summary>
    /// The corridor's centerline up to its point nearest <paramref name="objective"/>, then the objective (AC1): a corridor
    /// order whose destination is the objective.
    /// </summary>
    private static List<Vec2> ToObjective(IReadOnlyList<Vec2> centerline, Vec2 objective)
    {
        var bestSegment = 0;
        var bestPoint = centerline[0];
        var bestDistance = double.PositiveInfinity;
        for (var i = 0; i + 1 < centerline.Count; i++)
        {
            var a = centerline[i];
            var ab = centerline[i + 1] - a;
            var t = ab.Length <= 1e-12 ? 0 : Math.Clamp((objective - a).Dot(ab) / ab.Dot(ab), 0, 1);
            var point = a + (ab * t);
            var distance = point.DistanceTo(objective);
            if (distance < bestDistance - Tolerance.Epsilon)
            {
                bestDistance = distance;
                bestSegment = i;
                bestPoint = point;
            }
        }

        var line = centerline.Take(bestSegment + 1).ToList();
        if (bestPoint.DistanceTo(line[^1]) > 1e-6)
        {
            line.Add(bestPoint);
        }

        if (objective.DistanceTo(line[^1]) > 1e-6)
        {
            line.Add(objective);
        }

        return line.Count >= 2 ? line : [centerline[0], objective];
    }

    /// <summary>
    /// How far, in bounds of <see cref="AdvanceRules.BoundMaxMeters"/>, the point lies that a squad breaking contact on its
    /// own bounds toward (BC5): far enough that it is out of contact long before it gets there.
    /// </summary>
    private const double OwnBreakContactBounds = 10;

    /// <summary>
    /// How far past a rally point still in the enemy's sight, in bounds of <see cref="AdvanceRules.BoundMaxMeters"/>, the
    /// squad leader looks for the next point when breaking contact entirely (A2e2, BC3b).
    /// </summary>
    private const double NextPointBounds = 2;

    /// <summary>The step along the axis at which the squad leader looks for the next point (BC3b), in meters.</summary>
    private const double NextPointStepMeters = 5;

    /// <summary>
    /// A new contact after the squad broke contact (A2e2, BC4b), on its way to the rally point or holding there. Entirely,
    /// the squad breaks contact again toward the rally point, counting from now, and the leader does not strike: true. To
    /// the point, the break-contact order has done its work: the advance ends and the leader decides as in any contact (A2),
    /// striking a weak enemy and holding against a strong one: false. False also when the squad is not breaking contact.
    /// </summary>
    public static bool ContactAgain(Simulation simulation, Squad squad, Unit leader)
    {
        if (squad.Advance is not { Mode: AdvanceMode.BreakContact, ContactBroken: true } advance)
        {
            return false;
        }

        if (advance.Intent == BreakContactIntent.Entirely)
        {
            advance.ContactBroken = false;
            advance.Holding = false;
            advance.ClosedUp = false; // closed up at the rally point before, the squad must close up there again
            advance.LastContactAt = simulation.TimeSeconds;
            squad.Deliveries.RemoveAll(d => d.Command is BoundToPosition); // a close-up on its way is called off
            squad.HoldsOnOrder = true;
            CombatQueries.EndOrder(leader); // the move to the rally point in formation gives way to the bounds
            leader.CurrentOrder = null;
            squad.SuspendedOrder = null;
            foreach (var member in InAction(simulation, squad))
            {
                if (member.FiringRoute is not null)
                {
                    StopOnTheWay(member); // on its way to close up on the rally point
                }

                SquadAlerts.Alert(member); // everyone stops where it is: only the bounding team moves (AD2)
            }

            return true;
        }

        squad.Advance = null;
        squad.HoldsOnOrder = false;
        return false;
    }

    /// <summary>The leader decides whether to strike its reaction time from now, as on learning of an enemy (A2, AW1).</summary>
    private static void DecideSoon(Simulation simulation, Squad squad, Unit leader)
    {
        squad.HoldsOnOrder = false;
        if (leader.Combatant is { } combatant)
        {
            squad.StrikeDecisionAt ??= simulation.TimeSeconds + simulation.Config.SquadDoctrine.ReactionSeconds(combatant.Experience);
        }
    }

    /// <summary>
    /// Breaking contact entirely, at a rally point still in the enemy's sight (A2e2, BC3b): the next good point along the
    /// axis past it, at most <see cref="NextPointBounds"/> bounds further and on the map. The nearest point from which, and
    /// from every point of the objective's radius before it toward the enemy, a standing fighter is out of sight of every
    /// known enemy's last known position: the squad gathers within that radius. With none, the farthest. Null if no point
    /// past the rally point is on the map, or the leader knows of no enemy.
    /// </summary>
    private static Vec2? NextPoint(Simulation simulation, Unit leader, SquadAdvance advance)
    {
        var enemies = KnownEnemies(simulation, leader);
        if (simulation.Terrain is not World.IWorldQuery world || enemies.Count == 0)
        {
            return null;
        }

        var combat = simulation.Config.Combat;
        var rules = simulation.Config.SquadDoctrine.Advance;
        var eye = combat.For(Posture.Standing).EyeHeight;
        bool Hidden(Vec2 point) => enemies.All(e => !LineOfSight.Between(
            world,
            e.Known.WithZ(world.GroundHeight(e.Known.X, e.Known.Y) + eye),
            point.WithZ(world.GroundHeight(point.X, point.Y) + eye),
            combat).IsVisible(combat));

        Vec2? farthest = null;
        var radiusSteps = (int)Math.Floor(rules.ObjectiveRadiusMeters / NextPointStepMeters);
        for (var d = NextPointStepMeters; d <= (NextPointBounds * rules.BoundMaxMeters) + Tolerance.Epsilon; d += NextPointStepMeters)
        {
            var point = advance.Objective + (advance.AxisDirection * d);
            if (!simulation.Terrain.Contains(point))
            {
                break;
            }

            farthest = point;
            if (Enumerable.Range(0, radiusSteps + 1).All(k => Hidden(point - (advance.AxisDirection * (k * NextPointStepMeters)))))
            {
                return point;
            }
        }

        return farthest;
    }

    /// <summary>
    /// The leader's own decision in contact (backlog 0006 A2), its reaction time after the last new enemy it learned of, or
    /// after a movement order given in contact (AW16b): against a weak enemy, with no standing order from its platoon leader
    /// and no advance under way, it strikes: it takes the middle of the enemy's positions as its objective (AW1, AW2).
    /// Against a strong one it holds and fires (AW5). On a movement order only a weak enemy on or near the route is struck;
    /// past any other the squad goes on by bounds to its destination, firing (AW15b).
    /// </summary>
    public static void Decide(Simulation simulation, Squad squad)
    {
        if (squad.StrikeDecisionAt is not { } at || simulation.TimeSeconds < at - CombatQueries.TimeEpsilon)
        {
            return;
        }

        squad.StrikeDecisionAt = null;
        var movingBack = squad.MovingBack;
        squad.MovingBack = false;
        if (squad.Advance is { Holding: false } || squad.HoldsOnOrder || squad.Quiet || squad.LeaderId is not { } leaderId ||
            simulation.GetUnit(leaderId) is not { Health: not Health.OutOfAction } leader)
        {
            return;
        }

        // The platoon leader's hold-fire rule stands over the leader's own idea (AW18).
        if (CombatQueries.RulesOf(simulation, leader) == RulesOfEngagement.HoldFire)
        {
            return;
        }

        var enemies = KnownEnemies(simulation, leader);
        if (enemies.Count == 0)
        {
            return;
        }

        var weak = Weak(squad, leader, enemies);
        if (squad.FiredOn && !weak)
        {
            // A reconnoitring squad fired on by a strong enemy breaks contact on its own (A2e, BC5). A weak one it strikes as
            // in any contact (A2, RC2b), below.
            BreakAwayFrom(simulation, squad, leader, enemies);
            return;
        }

        if (movingBack)
        {
            // A move back given in contact (A2e, BC7): no strike; by bounds to its destination, no bound toward the enemy.
            // Back at the leader's own place, the move is done: the squad holds.
            if (Route(squad, leader) is { } way && (squad.SuspendedOrder ?? leader.CurrentOrder) is { } back)
            {
                Start(simulation, squad, leader, way[^1], back, AdvanceMode.Pass, back: true);
            }

            return;
        }

        if (Route(squad, leader) is { } route && (squad.SuspendedOrder ?? leader.CurrentOrder) is { } movement &&
            !(weak && enemies.Any(e => Segments.DistanceToPolyline(e.Known, route) <= NearRoute(simulation, route))))
        {
            // On a movement order an enemy off the route, or a strong one, does not stop the squad: it goes on to its
            // destination by bounds, firing at the enemy (AW15b). A strong enemy on the route that the squad met on the
            // move halts it: it holds and fires (AW5). A move ordered in contact (the order set the squad moving again)
            // passes a strong one near the route too: there must be a way to move in a fight (AW16b, AW16c).
            if (!enemies.Any(e => Segments.DistanceToPolyline(e.Known, route) <= NearRoute(simulation, route)) || !squad.IsHalted)
            {
                Start(simulation, squad, leader, route[^1], movement, AdvanceMode.Pass);
            }

            return;
        }

        if (!weak)
        {
            return;
        }

        var middle = Middle(enemies);
        Start(simulation, squad, leader, middle, new TakeObjective(middle), AdvanceMode.Strike);
    }

    /// <summary>
    /// The enemies an attack or a taking of an objective strikes on the way (AW11, AW17): an attack every enemy the leader
    /// knows of; the taking of an objective, while the enemy is weak, those on or near its route to the objective (AW14).
    /// </summary>
    private static List<FiringPositionSearch.Target> Targets(
        Simulation simulation, Squad squad, Unit leader, SquadAdvance advance, List<FiringPositionSearch.Target> enemies)
    {
        if (advance.Mode == AdvanceMode.Attack)
        {
            return [.. enemies];
        }

        if (enemies.Count == 0 || !Weak(squad, leader, enemies))
        {
            return []; // a strong enemy does not divert the squad: it goes on to the objective (AW17)
        }

        Vec2[] route = [leader.Position.Xy, advance.Final];
        var near = NearRoute(simulation, route);
        return [.. enemies.Where(e => Segments.DistanceToPolyline(e.Known, route) <= near)];
    }

    /// <summary>
    /// The leader's remaining route on its movement order (AW14): straight to a <see cref="MoveTo"/>'s destination, or the
    /// rest of a corridor's centerline from the point nearest the leader. The order may be suspended by a halt. Null with
    /// no movement order.
    /// </summary>
    private static List<Vec2>? Route(Squad squad, Unit leader)
    {
        var at = leader.Position.Xy;
        return (squad.SuspendedOrder ?? leader.CurrentOrder) switch
        {
            MoveTo move => [at, move.Destination],
            MoveThroughCorridor corridor => RestOf(corridor.Corridor.Centerline, at),
            _ => null,
        };
    }

    /// <summary>The rest of <paramref name="line"/> from the point on it nearest <paramref name="from"/>.</summary>
    private static List<Vec2> RestOf(IReadOnlyList<Vec2> line, Vec2 from)
    {
        var best = (Index: 0, Point: line[0], Distance: double.PositiveInfinity);
        for (var i = 0; i + 1 < line.Count; i++)
        {
            var along = line[i + 1] - line[i];
            var t = along.Dot(along) > 1e-12 ? Math.Clamp((from - line[i]).Dot(along) / along.Dot(along), 0, 1) : 0;
            var point = line[i] + (along * t);
            if (point.DistanceTo(from) < best.Distance - Tolerance.Epsilon)
            {
                best = (i, point, point.DistanceTo(from));
            }
        }

        return [best.Point, .. line.Skip(best.Index + 1)];
    }

    /// <summary>How near <paramref name="route"/> an enemy must be to count as on or near it: a share of its length, capped (AW14).</summary>
    private static double NearRoute(Simulation simulation, IReadOnlyList<Vec2> route)
    {
        var length = 0.0;
        for (var i = 0; i + 1 < route.Count; i++)
        {
            length += route[i].DistanceTo(route[i + 1]);
        }

        return simulation.Config.SquadDoctrine.Advance.NearRouteMeters(length);
    }

    /// <summary>
    /// A weak enemy (0004 UF8): at most three fighters by the leader's estimate or its own picture, whichever is larger,
    /// and no heavy machine gun heard.
    /// </summary>
    private static bool Weak(Squad squad, Unit leader, List<FiringPositionSearch.Target> enemies) =>
        Math.Max(squad.EnemyEstimate.Fighters, enemies.Count) <= 3 && !squad.EnemyEstimate.HeavyMachineGun && !leader.KnowsHeavyMachineGun;

    /// <summary>
    /// The forward watch in an advance in contact (backlog 0006 A2d, WD1), or null if <paramref name="unit"/> does not keep it:
    /// the team on a bound watches straight along the direction of advance as it runs; of the members in place, the foremost
    /// fighter, the one nobody is past, watches forward too, until the first fighter of a team bounding past has passed his
    /// level. Everyone else watches and fires at the enemy, as before.
    /// </summary>
    public static Vec2? ForwardWatch(Simulation simulation, Squad squad, Unit unit)
    {
        if (squad.Advance is not { Holding: false } advance || squad.LeaderId is not { } leaderId ||
            KnownEnemies(simulation, simulation.GetUnit(leaderId)).Count == 0)
        {
            return null;
        }

        if (unit.FiringRoute is not null || unit.Velocity.Xy.Length > Tolerance.Epsilon)
        {
            return advance.AxisDirection; // on its way to its spot in a bound
        }

        var level = advance.Progress(unit.Position.Xy);
        return InAction(simulation, squad).All(m => m.Id == unit.Id || advance.Progress(m.Position.Xy) <= level + Tolerance.Epsilon)
            ? advance.AxisDirection
            : null;
    }

    /// <summary>True for a squad that is advancing or holding after it: 0005's own firing-position moves stand aside (AD10).</summary>
    public static bool Advancing(Squad squad) => squad.Advance is not null;

    /// <summary>
    /// The intermediate point for <paramref name="team"/> (AD3, AD7): past the front within the longest bound, not past
    /// the objective; at the objective, a line within its radius; at assault distance, level with the front and no
    /// farther. Null if there is none, or the team needs no bound (already at the objective, or level).
    /// </summary>
    private static (Vec2 Middle, SortedDictionary<string, Vec2> Spots, TeamRoute? Route)? Search(
        Simulation simulation, Squad squad, SquadAdvance advance, string team, Vec2 place, double front, bool atObjective,
        IReadOnlyList<FiringPositionSearch.Target> enemies, bool requireFire, ConcealedSearch? concealed)
    {
        var rules = simulation.Config.SquadDoctrine.Advance;
        var members = TeamMembers(simulation, squad, team);
        var progress = advance.Progress(place);
        var corridor = advance.Corridor;

        // No intermediate point lies nearer than assault distance to an enemy the leader knows of (AB5).
        // A strike goes to the end, into the enemy's positions (A2, AW3).
        // A pass takes its destination even within assault distance of an enemy: the order's destination stands (AW15b).
        // Breaking contact, the bounds go away from the enemy, whatever its distance (A2e, BC2).
        bool OutsideAssaultDistance(Vec2 middle) =>
            OnTheWay(middle) && NotTowardTheEnemy(middle) &&
            (advance.ToTheEnd || advance.Mode == AdvanceMode.BreakContact || (advance.Mode == AdvanceMode.Pass && atObjective) ||
                enemies.All(e => e.Known.DistanceTo(middle) >= rules.AssaultDistanceMeters - 1e-6));

        // Past an enemy the squad keeps to its route, within the objective's radius of it, and does not go for the enemy
        // (AW15b). A corridor it keeps limits the bounds instead: its centerline may bend.
        bool OnTheWay(Vec2 middle) => advance.Mode != AdvanceMode.Pass || corridor is not null ||
            Segments.DistanceToPolyline(middle, [advance.AxisStart, advance.Objective]) <= rules.ObjectiveRadiusMeters + 1e-6;

        // A move back by bounds goes back: no bound ends nearer the enemy than the team is (A2e, BC7).
        bool NotTowardTheEnemy(Vec2 middle) => !advance.Back || enemies.Count == 0 ||
            enemies.Min(e => e.Known.DistanceTo(middle)) >= enemies.Min(e => e.Known.DistanceTo(place)) - 1e-6;

        if (advance.AtAssaultDistance)
        {
            if (front - progress <= rules.InLineDepthMeters + 1e-6)
            {
                return null; // already level
            }

            return FiringPositionSearch.BoundSpots(simulation, squad, members, enemies, place, rules.BoundMaxMeters, place, requireFire,
                corridor, (middle, _) => advance.Progress(middle) <= front + 1e-6 &&
                    front - advance.Progress(middle) <= rules.InLineDepthMeters + 1e-6 && OutsideAssaultDistance(middle), concealed);
        }

        if (atObjective)
        {
            if (members.All(m => m.Position.Xy.DistanceTo(advance.Objective) <= rules.ObjectiveRadiusMeters + 1e-6))
            {
                return null; // there already
            }

            return FiringPositionSearch.BoundSpots(simulation, squad, members, enemies, advance.Objective, rules.ObjectiveRadiusMeters, place,
                requireFire, corridor, (middle, spots) =>
                    spots.Values.All(s => s.DistanceTo(advance.Objective) <= rules.ObjectiveRadiusMeters + 1e-6) && OutsideAssaultDistance(middle),
                concealed);
        }

        var objective = advance.Progress(advance.Objective);
        return FiringPositionSearch.BoundSpots(simulation, squad, members, enemies, place, rules.BoundMaxMeters, place, requireFire,
            corridor, (middle, _) =>
            {
                var along = advance.Progress(middle);
                return along >= front + rules.BoundMinAheadMeters - 1e-6 && along <= objective + 1e-6 &&
                    middle.DistanceTo(place) <= rules.BoundMaxMeters + 1e-6 && OutsideAssaultDistance(middle);
            }, concealed);
    }

    /// <summary>
    /// True once a member of the bounding team, in action, has come under fire since the bound was commanded, or is
    /// suppressed (backlog 0006 A4, BF1).
    /// </summary>
    private static bool UnderFire(Simulation simulation, SquadAdvance advance, BoundToPosition bound) =>
        bound.Spots.Keys.Select(simulation.GetUnit).Any(u => u.Health != Health.OutOfAction &&
            (u.IsSuppressed || u.UnderFireAt >= (advance.BoundAt ?? double.PositiveInfinity) - CombatQueries.TimeEpsilon));

    /// <summary>
    /// On a bound under fire with no rush under way and the command delivered: the members still on their way if none of
    /// them can rush (each suppressed or pinned, BF3); null otherwise.
    /// </summary>
    private static List<Unit>? NoOneCanRush(Simulation simulation, Squad squad, SquadAdvance advance, BoundToPosition bound)
    {
        if (advance.Rusher is not null || !Delivered(squad, bound))
        {
            return null;
        }

        var onTheWay = bound.Spots.Keys.Select(simulation.GetUnit)
            .Where(u => u.Health != Health.OutOfAction && u.FiringRoute is not null).ToList();
        return onTheWay.Count > 0 && !onTheWay.Any(BoundRushes.CanRush) ? onTheWay : null;
    }

    /// <summary>
    /// None of the members still on their way can rush (BF3). If no member of the team in action can rush either, the team
    /// stops its bound where it is, its team leader reports <see cref="BoundImpossible"/>, and the team gets no bound
    /// until one of its members can rush again; the leader gives the turn to the next team. Otherwise the members that
    /// can rush are at their spots: those still on their way stay where they are, and the bound ends once the others are
    /// ready to fire, as it would without them.
    /// </summary>
    private static void StopBound(Simulation simulation, Squad squad, SquadAdvance advance, BoundToPosition bound, List<Unit> stuck)
    {
        stuck.ForEach(StopOnTheWay);

        var team = TeamMembers(simulation, squad, bound.Team);
        if (team.Any(BoundRushes.CanRush))
        {
            if (ReadyToFire(simulation, squad, bound))
            {
                EndBound(advance);
            }

            return;
        }

        var now = simulation.TimeSeconds;
        // The team leader reports; with its place empty (out of action, a successor not yet in), the first member in action.
        var reporter = team.FirstOrDefault(u => u.Id == squad.TeamLeaderId(bound.Team))?.Id ?? team.FirstOrDefault()?.Id ?? stuck[0].Id;
        simulation.Log(new BoundImpossible(now, reporter, bound.Team));
        advance.CannotBound[bound.Team] = now;
        EndBound(advance);
    }

    /// <summary>The member drops its way to its spot and stops where it is.</summary>
    private static void StopOnTheWay(Unit unit)
    {
        unit.FiringRoute = null;
        unit.FileAhead = null;
        unit.RushStage = RushStage.None;
        unit.Velocity = Vec3.Zero;
        CombatQueries.SetActivity(unit, UnitActivity.Idle);
    }

    /// <summary>The bound under way is over: done, or stopped.</summary>
    private static void EndBound(SquadAdvance advance)
    {
        advance.Bound = null;
        advance.BoundAt = null;
        advance.BoundUnderFire = false;
        advance.Rusher = null;
    }

    /// <summary>
    /// A team that reported it cannot bound gets bounds again once one of its members in action can rush (BF3); the squad
    /// leader may then report again that the squad cannot move (BF4). A team with nobody left in action is dropped.
    /// </summary>
    private static void CanBoundAgain(Simulation simulation, Squad squad, SquadAdvance advance)
    {
        foreach (var team in advance.CannotBound.Keys.ToList())
        {
            var members = TeamMembers(simulation, squad, team);
            if (members.Any(BoundRushes.CanRush))
            {
                advance.CannotBound.Remove(team);
                advance.CannotMoveReported = false;
            }
            else if (members.Count == 0)
            {
                advance.CannotBound.Remove(team); // nobody left in action: it counts for BF4 as a team that has reported
            }
        }
    }

    /// <summary>True if every team with a member in action has reported it cannot bound (BF4).</summary>
    private static bool EveryTeamCannotBound(Simulation simulation, Squad squad, SquadAdvance advance) =>
        advance.CannotBound.Count > 0 &&
        advance.Turns.All(team => advance.CannotBound.ContainsKey(team) || TeamMembers(simulation, squad, team).Count == 0);

    /// <summary>
    /// True if the member's team reported it cannot bound (backlog 0006 A4, BF3): its members still crawl to better firing
    /// positions where they can (0005).
    /// </summary>
    public static bool TeamCannotBound(Squad squad, Unit unit) =>
        squad.Advance is { } advance && advance.CannotBound.ContainsKey(squad.Member(unit.Id).Team);

    /// <summary>
    /// The team that moved is ready to fire (AD2): the bound has reached every member (or lapsed), and each member able to
    /// move (in action, not pinned, not heavily suppressed) has arrived, stopped and taken a firing posture, its posture
    /// change done.
    /// </summary>
    private static bool ReadyToFire(Simulation simulation, Squad squad, BoundToPosition bound)
    {
        if (!Delivered(squad, bound))
        {
            return false;
        }

        foreach (var id in bound.Spots.Keys)
        {
            var unit = simulation.GetUnit(id);
            if (unit.Health is Health.OutOfAction or Health.Pinned || unit.IsHeavilySuppressed)
            {
                continue; // unable to move: does not hold the next bound up
            }

            if (unit.FiringRoute is not null || unit.PostureChangeUntil is not null || unit.DesiredPosture != unit.Posture ||
                unit.Posture == Posture.Standing)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// True once <paramref name="bound"/> has reached <paramref name="unitId"/>, or with none every member it moves: no
    /// delivery of it to them, direct or relayed, is still on its way.
    /// </summary>
    internal static bool Delivered(Squad squad, BoundToPosition bound, string? unitId = null) =>
        !squad.Deliveries.Any(d => ReferenceEquals(d.Command, bound) && (unitId is null
            ? bound.Spots.ContainsKey(d.UnitId) || d.RelayTo.Any(bound.Spots.ContainsKey)
            : d.UnitId == unitId || d.RelayTo.Contains(unitId)));

    /// <summary>The teams in turn order (AD4): the point team(s), the squad leader's, then the machine gunner's.</summary>
    private static List<string> Turns(Squad squad)
    {
        string? TeamOf(SquadRole role) => squad.Members.FirstOrDefault(m => m.Role == role)?.Team;
        var command = TeamOf(SquadRole.SquadLeader);
        var support = TeamOf(SquadRole.MachineGunner) ?? TeamOf(SquadRole.SecondInCommand);
        var turns = squad.Teams.Where(t => t != command && t != support).ToList();
        if (command is not null)
        {
            turns.Add(command);
        }

        if (support is not null && support != command)
        {
            turns.Add(support);
        }

        return turns;
    }

    private static List<FiringPositionSearch.Target> KnownEnemies(Simulation simulation, Unit leader) =>
        [.. leader.Belief.Contacts
            .Select(c => new FiringPositionSearch.Target(simulation.GetUnit(c.EnemyId), c.Position))
            .Where(t => t.Enemy.Health != Health.OutOfAction)];

    /// <summary>
    /// The members in action that follow the squad: a member detached by an order of its own takes no part in the advance,
    /// its bounds or its contact (A2e2, BC9; 0004 S1).
    /// </summary>
    private static List<Unit> InAction(Simulation simulation, Squad squad) =>
        [.. squad.Members.Where(m => squad.IsFollowing(m.UnitId)).Select(m => simulation.GetUnit(m.UnitId)).Where(u => u.Health != Health.OutOfAction)];

    /// <summary>The members of <paramref name="team"/> that follow the squad and are in action.</summary>
    internal static List<Unit> TeamMembers(Simulation simulation, Squad squad, string team) =>
        [.. squad.Members.Where(m => m.Team == team && squad.IsFollowing(m.UnitId)).Select(m => simulation.GetUnit(m.UnitId))
            .Where(u => u.Health != Health.OutOfAction)];

    private static Vec2 Mean(List<Unit> units) =>
        units.Aggregate(Vec2.Zero, (sum, u) => sum + u.Position.Xy) * (1.0 / units.Count);
}
