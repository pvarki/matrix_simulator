using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// The chain of command (backlog 0004, S1). A squad leader's command reaches each member after a delay
/// (<see cref="SquadDoctrine"/>):
/// <list type="bullet">
/// <item>an experienced member, a team leader, and any member of the leader's own team act after their own reaction
/// time;</item>
/// <item>any other inexperienced member acts when its team leader passes the command on: the team leader's reaction,
/// the relay time, then its own reaction. If the team has no leader when the command is given, the command lapses for
/// it.</item>
/// </list>
/// When a leader is out of action its place is empty at once; the successor (for the squad: the second-in-command, then
/// the members whose role is <see cref="SquadRole.TeamLeader"/>, then anyone, in squad order; for a team: its next member
/// in squad order) takes over after the takeover time. A team leader passes on a command it has acted on even if it is
/// out of action before the relay time has passed. Runs after firing, so a leader shot out of action leaves its place on the same step.
/// Suppression slows all of it (backlog 0004 S5a2): a suppressed member reacts, relays and takes over
/// <see cref="SquadDoctrine.SuppressedDelayFactor"/> times slower, a heavily suppressed one
/// <see cref="SquadDoctrine.HeavilySuppressedDelayFactor"/> times, judged when the command reaches it, when it passes the
/// command on, or when its takeover starts. A squad posture command that reaches a member in the drill is taken when the
/// drill ends. The leader distributes the squad's fire (backlog 0004 S5b) on its own, its reaction time after it learns
/// of a new enemy, or when ordered (<see cref="DirectSquadFire"/>); each member takes its fire area when the command
/// reaches it.
/// </summary>
internal sealed class SquadSystem : ISimSystem
{
    /// <inheritdoc />
    public void Update(Simulation simulation, double dtSeconds)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        foreach (var squad in simulation.Squads)
        {
            Deliver(simulation, squad);
            FillTeamLeaders(simulation, squad);
            FillLeader(simulation, squad);
            RepeatOrder(simulation, squad);
            SquadDefending.Update(simulation, squad); // a squad that has come to the area it defends is placed (backlog 0009)
            DefenceWithdrawal.Update(simulation, squad); // the leader withdraws when outnumbered (backlog 0023)
            DefenceFighting.Update(simulation, squad); // the leader puts its teams on the sectors the enemy comes from (backlog 0023)
            FiredOn(simulation, squad);
            if (squad.FireCommandDue is { } due && simulation.TimeSeconds >= due - CombatQueries.TimeEpsilon && squad.LeaderId is { } leaderId)
            {
                squad.FireCommandDue = null; // with the leader's place empty it waits for the successor
                DistributeFire(simulation, squad, simulation.GetUnit(leaderId)); // on its own, having learned of an enemy (S5b)
            }

            if (squad.WatchAssignmentDue is { } watchDue && simulation.TimeSeconds >= watchDue - CombatQueries.TimeEpsilon &&
                squad.LeaderId is { } watchLeaderId)
            {
                squad.WatchAssignmentDue = null; // with the leader's place empty it waits for the successor
                SquadWatch.Reconnaissance(simulation, squad, simulation.GetUnit(watchLeaderId)); // in a reconnaissance contact (0006 RC3)
            }
        }
    }

    /// <summary>
    /// A reconnoitring squad fired on (backlog 0006 A2d, RC2b): the reconnaissance contact becomes a contact. The squad is
    /// no longer quiet and fights returning fire, whatever its rules (Q12); the leader takes back the watch by direction,
    /// distributes fire and decides whether to strike its reaction time later, as on a new enemy (S5b, A2).
    /// </summary>
    private static void FiredOn(Simulation simulation, Squad squad)
    {
        if (!squad.Quiet || !squad.Members.Any(m => simulation.GetUnit(m.UnitId) is { Health: not Health.OutOfAction } u &&
                CombatQueries.Attackers(simulation, u).Count > 0))
        {
            return;
        }

        squad.Quiet = false;
        squad.FiredOn = true;
        squad.WatchAssignmentDue = null;
        SquadAlerts.TakeBackWatch(simulation, squad);
        if (squad.LeaderId is not { } leaderId || simulation.GetUnit(leaderId) is not { Health: not Health.OutOfAction, Combatant: { } combatant } leader ||
            leader.Belief.Count == 0)
        {
            return; // a successor that knows of enemies distributes fire and decides on taking over
        }

        var due = simulation.TimeSeconds + simulation.Config.SquadDoctrine.ReactionSeconds(combatant.Experience);
        squad.FireCommandDue ??= due;
        if (squad.Advance is null && !squad.HoldsOnOrder)
        {
            squad.StrikeDecisionAt ??= due;
        }
    }

    /// <summary>
    /// The leader commands its squad: logs <see cref="CommandIssued"/>, carries the command out itself at once, and sends
    /// it on its way to every other member.
    /// </summary>
    internal static void Command(Simulation simulation, Squad squad, Unit leader, Order command)
    {
        var now = simulation.TimeSeconds;
        var doctrine = simulation.Config.SquadDoctrine;
        var commandId = simulation.NextCommandId();
        simulation.Log(new CommandIssued(now, leader.Id, squad.Id, commandId, command.ToString()));
        if (command is SetSquadFormation formation && formation.Formation != squad.Formation)
        {
            // Only a change is logged; a command for the formation the squad is in still goes out to the members.
            squad.Formation = formation.Formation;
            simulation.Log(new FormationChanged(now, leader.Id, squad.Id, formation.Formation));
        }

        CarryOut(simulation, squad, leader, command);

        foreach (var member in squad.Members)
        {
            if (member.UnitId == leader.Id || IsOut(simulation, member.UnitId))
            {
                continue;
            }

            var teamLeader = squad.TeamLeaderId(member.Team);
            var experience = ExperienceOf(simulation, member.UnitId);
            if (SquadDoctrine.ActsDirectly(experience) || teamLeader == member.UnitId || teamLeader == leader.Id)
            {
                var relayTo = teamLeader == member.UnitId ? WaitingForTheirTeamLeader(simulation, squad, member) : [];
                squad.Deliveries.Add(new Squad.Delivery(
                    member.UnitId, commandId, command, now + (doctrine.ReactionSeconds(experience) * Slowed(simulation, member.UnitId)), relayTo));
            }

            // Otherwise the member waits for its team leader to pass the command on, or, with no team leader, the
            // command lapses for it.
        }
    }

    /// <summary>
    /// The leader distributes the squad's fire over the enemies it knows of (backlog 0004 S5b): the front spans the bearings
    /// to them from the leader, widened by <see cref="SquadDoctrine.FrontMarginDegrees"/> on each side; each team with a
    /// member in action gets an equal share left to right in the open line's team order, widened by
    /// <see cref="SquadDoctrine.TeamShareWidening"/>; the machine gunners get the whole front. Nothing happens if the
    /// leader knows of no enemy.
    /// </summary>
    internal static void DistributeFire(Simulation simulation, Squad squad, Unit leader)
    {
        var doctrine = simulation.Config.SquadDoctrine;
        var here = leader.Position.Xy;
        var bearings = leader.Belief.Positions.Select(p => p - here).Where(d => d.Length > Tolerance.Epsilon).Select(d => d.Normalized()).ToList();
        if (bearings.Count == 0)
        {
            return;
        }

        // Signed angles (positive to the left) from the mean direction, so the front never wraps round.
        var mean = bearings.Aggregate(new Vec2(0, 0), (sum, d) => sum + d);
        var reference = mean.Length > Tolerance.Epsilon ? mean.Normalized() : bearings[0];
        var angles = bearings.Select(d => SignedDegrees(reference, d)).ToList();
        var left = angles.Max() + doctrine.FrontMarginDegrees;
        var right = angles.Min() - doctrine.FrontMarginDegrees;
        var width = left - right;
        var front = new FireArea(Rotated(reference, (left + right) / 2), width);

        // Only teams with a member in action get a share (PR review, 2026-12-01).
        var teams = FormationSlots.LineOrder(squad.Definition)
            .Where(id => !IsOut(simulation, id))
            .Select(id => squad.Member(id).Team).Distinct().ToList();
        var share = width / teams.Count;
        var areas = new SortedDictionary<string, FireArea>(StringComparer.Ordinal);
        foreach (var member in squad.Members)
        {
            if (member.Role == SquadRole.MachineGunner)
            {
                areas[member.UnitId] = front;
                continue;
            }

            var i = teams.IndexOf(member.Team);
            if (i < 0)
            {
                continue; // its whole team is out of action
            }

            var centre = left - ((i + 0.5) * share);
            areas[member.UnitId] = new FireArea(Rotated(reference, centre), share * (1 + doctrine.TeamShareWidening));
        }

        squad.Front = front;
        Command(simulation, squad, leader, new SquadFireDistribution(front, areas));
    }

    /// <summary>The angle from <paramref name="from"/> to <paramref name="to"/> in degrees, positive counter-clockwise (left).</summary>
    private static double SignedDegrees(Vec2 from, Vec2 to) =>
        Math.Atan2((from.X * to.Y) - (from.Y * to.X), from.Dot(to)) * 180 / Math.PI;

    /// <summary><paramref name="direction"/> turned counter-clockwise (left) by <paramref name="degrees"/>.</summary>
    internal static Vec2 Rotated(Vec2 direction, double degrees)
    {
        var a = degrees * Math.PI / 180;
        return new Vec2((direction.X * Math.Cos(a)) - (direction.Y * Math.Sin(a)), (direction.X * Math.Sin(a)) + (direction.Y * Math.Cos(a)));
    }

    private static List<string> WaitingForTheirTeamLeader(Simulation simulation, Squad squad, SquadMember teamLeader) =>
        squad.Members
            .Where(m => m.Team == teamLeader.Team && m.UnitId != teamLeader.UnitId &&
                !SquadDoctrine.ActsDirectly(ExperienceOf(simulation, m.UnitId)))
            .Select(m => m.UnitId)
            .ToList();

    /// <summary>As <see cref="Slowed"/>, for a successor that may not exist.</summary>
    private static double SlowedOrOne(Simulation simulation, string? unitId) => unitId is null ? 1 : Slowed(simulation, unitId);

    /// <summary>How many times slower the member reacts in its suppression state now (backlog 0004 S5a2).</summary>
    private static double Slowed(Simulation simulation, string unitId)
    {
        var unit = simulation.GetUnit(unitId);
        return simulation.Config.SquadDoctrine.DelayFactor(unit.IsSuppressed, unit.IsHeavilySuppressed);
    }

    /// <summary>A member's experience: its own as a fighter (<see cref="Simulation.AddSquad"/> accepts only fighters).</summary>
    private static Experience ExperienceOf(Simulation simulation, string unitId) =>
        simulation.GetUnit(unitId).Combatant!.Experience;

    private static void Deliver(Simulation simulation, Squad squad)
    {
        var now = simulation.TimeSeconds;
        var doctrine = simulation.Config.SquadDoctrine;
        bool IsDue(Squad.Delivery d) => now >= d.Due - CombatQueries.TimeEpsilon;
        var due = squad.Deliveries.Where(IsDue).ToList();
        squad.Deliveries.RemoveAll(IsDue);
        foreach (var delivery in due)
        {
            if (IsOut(simulation, delivery.UnitId))
            {
                continue; // it never acts, and passes nothing on
            }

            var unit = simulation.GetUnit(delivery.UnitId);
            simulation.Log(new CommandReceived(now, unit.Id, delivery.CommandId));
            CarryOut(simulation, squad, unit, delivery.Command);
            foreach (var recipient in delivery.RelayTo)
            {
                // Counted from when the team leader was due to act, so ticks never add up to extra delay.
                // A suppressed team leader passes it on later, and a suppressed recipient acts later (S5a2).
                var relayed = delivery.Due + (doctrine.RelaySeconds * Slowed(simulation, unit.Id)) +
                    (doctrine.ReactionSeconds(ExperienceOf(simulation, recipient)) * Slowed(simulation, recipient));
                squad.Deliveries.Add(new Squad.Delivery(recipient, delivery.CommandId, delivery.Command, relayed, []));
            }
        }
    }

    /// <summary>
    /// The unit acts on a command: takes the posture, or moves to its slot in the new formation. A member's posture change
    /// starts on the next step (this system runs after <see cref="CombatStatusSystem"/>); the leader's, carried out when its
    /// order takes effect, starts on the same step.
    /// </summary>
    private static void CarryOut(Simulation simulation, Squad squad, Unit unit, Order command)
    {
        switch (command)
        {
            case SetSquadPosture posture when unit.Drill is not null:
                unit.PostureAfterDrill = posture.Posture; // the drill keeps its posture; this one comes after it (S5a2)
                break;
            case SetSquadPosture posture:
                CombatQueries.WantPosture(unit, posture.Posture);
                break;
            case SetSquadFormation formation:
                squad.SetMemberFormation(unit.Id, formation.Formation);
                break;
            case MoveTo or MoveThroughCorridor:
                squad.Heard(unit.Id, command); // the movement order brief: the member now knows the squad's order
                SquadDefending.SetOff(simulation, squad, unit); // on its way to an area to defend, upright (backlog 0009)
                break;
            case SquadWatchAssignment assignment:
                // Its watch by direction (backlog 0006 A2d, RC3); a team that comes up alongside another goes to its spot.
                if (assignment.Watches.TryGetValue(unit.Id, out var watch))
                {
                    unit.AssignedWatch = watch;
                    unit.WatchTarget = null;
                }

                if (assignment.Moves.TryGetValue(unit.Id, out var alongside))
                {
                    FiringPositionSystem.Head(simulation, unit, [unit.Position.Xy, alongside]);
                }

                break;
            case SquadDefenceAssignment assignment:
                SquadDefending.TakePosition(simulation, squad, unit, assignment); // its position in its team's slice (backlog 0009)
                break;
            case SquadRememberPositions remember:
                DefencePreparation.Remember(squad, unit, remember); // the position it holds, for later (backlog 0013)
                break;
            case SquadReturnToPositions back:
                DefencePreparation.GoBack(simulation, squad, unit, back); // back to a position it remembers (backlog 0013)
                break;
            case SquadTakeSectors sectors:
                DefenceFighting.TakeSector(simulation, squad, unit, sectors); // to its spot for its team's sector (backlog 0023)
                break;
            case SquadWithdrawToBackup withdraw:
                DefenceWithdrawal.TakeBackup(simulation, squad, unit, withdraw); // to its backup spot (backlog 0023)
                break;
            case SquadFireDistribution distribution:
                unit.FireArea = distribution.Areas.GetValueOrDefault(unit.Id); // its fire area (S5b)
                unit.CeasedFire = false;
                break;
            case SquadCeaseFire:
                unit.FireArea = null;
                unit.CeasedFire = true;
                if (squad.LeaderId == unit.Id)
                {
                    squad.Front = null;
                    squad.FireCommandDue = null; // a distribution due for a new enemy is called off too
                }

                break;
            case ComeLevel level when squad.Member(unit.Id).Team == level.Team && squad.IsFollowing(unit.Id) &&
                squad.Advance is { } advance && advance.Levels.Contains(level):
                SquadLevelling.Take(simulation, squad, advance, unit, level); // its place in its team's slice of the line (0006 A2g, CL2)
                break;
            case BoundToPosition bound when bound.Spots.TryGetValue(unit.Id, out var boundSpot):
                // The leader's bound answers the fire, as an order does: it ends the member's drill under fire (0006).
                ContactDrillSystem.End(simulation, unit);
                ContactDrillSystem.Answer(unit);
                if (bound.Route is { } route && route.Ways.TryGetValue(unit.Id, out var way))
                {
                    // Round by the team's concealed route, in file behind the one ahead of it (0006 A2g, EW2).
                    FiringPositionSystem.Head(simulation, unit, [unit.Position.Xy, .. way]);
                    var place = route.File.ToList().IndexOf(unit.Id);
                    unit.FileAhead = place > 0 ? route.File[place - 1] : null;
                }
                else
                {
                    FiringPositionSystem.Head(simulation, unit, [unit.Position.Xy, boundSpot]); // its spot in its team's bound (0006)
                }

                unit.ReportedCannotFire = null;
                if (SquadAdvancing.ForwardWatch(simulation, squad, unit) is { } forward)
                {
                    unit.WatchDirection = forward; // it sets off watching straight forward (0006 A2d, WD1)
                }

                break;
            case CoverBound cover when cover.Gunner == unit.Id:
                CoverFiring.Take(simulation, unit, cover); // it walks the commanded zone (backlog 0016, CF4)
                break;
            case MoveTeamToFiringPosition move when unit.Drill is null && !FiringPositionSystem.SquadNotFighting(squad) &&
                move.Spots.TryGetValue(unit.Id, out var spot): // not once the squad has moved on (PR 24 review)
                FiringPositionSystem.Head(simulation, unit, [unit.Position.Xy, spot]); // its spot in its team's line (backlog 0005)
                unit.ReportedCannotFire = null;
                break;
            case DeployAtForestEdge when squad.EdgeDeployment is { } line && ReferenceEquals(line.Command, command):
                line.Acted.Add(unit.Id); // it moves to its spot in the open line (S2c)
                break;
            default:
                break;
        }
    }

    private static void FillTeamLeaders(Simulation simulation, Squad squad)
    {
        var now = simulation.TimeSeconds;
        var takeoverSeconds = simulation.Config.SquadDoctrine.TakeoverSeconds;
        for (var team = 0; team < squad.Teams.Count; team++)
        {
            if (squad.TeamLeaderIds[team] is { } current)
            {
                if (!IsOut(simulation, current))
                {
                    continue;
                }

                squad.SetTeamLeader(team, null);
            }

            var name = squad.Teams[team];
            var successor = squad.Members.FirstOrDefault(m => m.Team == name && !IsOut(simulation, m.UnitId))?.UnitId;
            squad.TeamTakeovers[team] = Advance(squad.TeamTakeovers[team], successor, now, takeoverSeconds * SlowedOrOne(simulation, successor), out var takesOver);
            if (takesOver is not null)
            {
                squad.SetTeamLeader(team, takesOver);
                simulation.Log(new TeamLeaderChanged(now, takesOver, squad.Id, name));
            }
        }
    }

    private static void FillLeader(Simulation simulation, Squad squad)
    {
        var now = simulation.TimeSeconds;
        if (squad.LeaderId is { } current)
        {
            if (!IsOut(simulation, current))
            {
                return;
            }

            squad.LeaderId = null;
            squad.PendingRequest = null; // a member's request dies with the leader who heard it; the member asks again
        }

        var successor = SuccessionOrder(squad).FirstOrDefault(id => !IsOut(simulation, id));
        squad.LeaderTakeover = Advance(
            squad.LeaderTakeover, successor, now, simulation.Config.SquadDoctrine.TakeoverSeconds * SlowedOrOne(simulation, successor),
            out var takesOver);
        if (takesOver is not null)
        {
            squad.LeaderId = takesOver;
            simulation.Log(new LeaderChanged(now, takesOver, squad.Id));
            var newLeader = simulation.GetUnit(takesOver);
            if (newLeader.Belief.Count > 0 && CombatQueries.RulesOf(simulation, newLeader) != RulesOfEngagement.HoldFire && !squad.Quiet)
            {
                // A successor that knows of enemies distributes fire its reaction time after taking over (S5b).
                squad.FireCommandDue = now + simulation.Config.SquadDoctrine.ReactionSeconds(newLeader.Combatant!.Experience);
            }

            if (newLeader.Belief.Count > 0 && squad.Advance is null && !squad.HoldsOnOrder && !squad.Quiet)
            {
                // A successor that knows of enemies decides whether to strike its reaction time after taking over (0006 A2).
                squad.StrikeDecisionAt = now + simulation.Config.SquadDoctrine.ReactionSeconds(newLeader.Combatant!.Experience);
            }

            if (squad.MovementOrder is { } order)
            {
                if (squad.KnowsOrder(takesOver))
                {
                    GiveOrder(simulation, simulation.GetUnit(takesOver), order); // it heard the brief: it carries on (S2b)
                }
                else
                {
                    squad.OrderRequestedAt = now; // it did not: it asks the platoon leader
                    simulation.Log(new OrderRequested(now, takesOver, squad.Id));
                }
            }
        }
    }

    /// <summary>
    /// The platoon leader repeats the squad's movement order to a new leader that asked for it, after its delay (S2b); the
    /// new leader then carries it on and briefs its squad. A platoon leader that never answers never repeats it.
    /// </summary>
    private static void RepeatOrder(Simulation simulation, Squad squad)
    {
        if (squad.OrderRequestedAt is not { } askedAt || squad.LeaderId is not { } leaderId || squad.MovementOrder is not { } order ||
            simulation.PlatoonLeader?.Reply(new LeaderRequest(LeaderRequestKind.RepeatOrder, leaderId)) is not { Answer: not LeaderAnswer.NoAnswer } platoonLeader ||
            simulation.TimeSeconds < askedAt + platoonLeader.DelaySeconds - CombatQueries.TimeEpsilon)
        {
            return;
        }

        var leader = simulation.GetUnit(leaderId);
        simulation.Log(new OrderRepeated(simulation.TimeSeconds, leaderId, squad.Id));
        squad.OrderRequestedAt = null;
        squad.Heard(leaderId, order); // members that heard the old brief still know it
        GiveOrder(simulation, leader, order);
        Command(simulation, squad, leader, order);
    }

    /// <summary>The new leader takes the squad's order as an order of its own: it ends a drill under fire, as any order does.</summary>
    private static void GiveOrder(Simulation simulation, Unit leader, Order order)
    {
        ContactDrillSystem.End(simulation, leader);
        ContactDrillSystem.Answer(leader);
        CombatQueries.EndOrder(leader);
        leader.CurrentOrder = order;
    }

    /// <summary>
    /// The second-in-command, then the members with the team leader role, then everyone else, each in squad order. (A
    /// member who took over a team does not move up: the role decides, not who leads the team now.)
    /// </summary>
    private static IEnumerable<string> SuccessionOrder(Squad squad) =>
        squad.Members.Where(m => m.Role == SquadRole.SecondInCommand)
            .Concat(squad.Members.Where(m => m.Role == SquadRole.TeamLeader))
            .Concat(squad.Members.Where(m => m.Role is not (SquadRole.SecondInCommand or SquadRole.TeamLeader)))
            .Select(m => m.UnitId);

    /// <summary>
    /// Moves a takeover on by one step: a new successor starts its takeover time now; one whose time has come takes over
    /// (<paramref name="takesOver"/>) and the takeover ends.
    /// </summary>
    private static Squad.Takeover? Advance(
        Squad.Takeover? pending, string? successor, double now, double takeoverSeconds, out string? takesOver)
    {
        takesOver = null;
        if (successor is null)
        {
            return null;
        }

        if (pending is null || pending.UnitId != successor)
        {
            pending = new Squad.Takeover(successor, now + takeoverSeconds);
        }

        if (now >= pending.Due - CombatQueries.TimeEpsilon)
        {
            takesOver = successor;
            return null;
        }

        return pending;
    }

    private static bool IsOut(Simulation simulation, string unitId) => simulation.GetUnit(unitId).Health == Health.OutOfAction;
}
