using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Perception;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// Watching and spotting (backlog 0004 S5a1). First every agent's watch direction is set: toward its nearest attacker in
/// the drill under fire; the centre of the fire area its squad leader gave it (S5b); while it stands still, toward the last known position of the enemy it learned of last (moving
/// on ends that); the direction of its last <see cref="Orders.Watch"/> order until its next order; while it follows a
/// squad, its S2c observation sectors (<see cref="Unit.ObservationSectors"/>, backlog 0004 decision 20): it watches the
/// centre of each, the first one being its <see cref="Unit.WatchDirection"/>; otherwise its direction of movement, or
/// unchanged. Then every fighter watches every enemy it has not spotted yet: an
/// enemy in its field of view and visible builds up spotting progress <c>dt / t_spot</c> under the conditions of the
/// moment (<see cref="ObservationRules"/>) and is spotted at 1; a muzzle flash in the field of view spots its shooter at
/// once; leaving the field of view or the line of sight starts the progress again. A spotted enemy is known
/// (<see cref="SquadAlerts.Learn"/>), and its contact follows it while seen and is last seen once out of sight (backlog
/// 0015 B2). Runs after movement and the drill, before firing. While <see cref="ObservationRules.IsOff"/> it only keeps an
/// observed contact of every enemy each fighter sees; then only a <see cref="Orders.Watch"/> order turns an agent.
/// </summary>
internal sealed class SpottingSystem : ISimSystem
{
    /// <inheritdoc />
    public void Update(Simulation simulation, double dtSeconds)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        var rules = simulation.Config.Combat.Observation;
        ContactAgeing.Age(simulation);
        if (rules.IsOff)
        {
            ObserveInSight(simulation, rules);
            return;
        }

        Watch(simulation);

        foreach (var observer in simulation.Units)
        {
            if (observer.Combatant is not { } combatant)
            {
                continue;
            }

            if (observer.Health == Health.OutOfAction)
            {
                foreach (var enemyId in observer.Belief.EnemyIds.ToList())
                {
                    LoseSight(simulation, observer, enemyId); // it sees nothing
                }

                continue;
            }

            foreach (var target in simulation.Units)
            {
                if (target == observer || target.Combatant?.Side is not { } side || side == combatant.Side)
                {
                    observer.SpotProgress.Remove(target.Id);
                    continue;
                }

                if (target.Health == Health.OutOfAction)
                {
                    observer.SpotProgress.Remove(target.Id);
                    LoseSight(simulation, observer, target.Id); // no longer watched
                    continue;
                }

                if (!observer.Spotted.Contains(target.Id))
                {
                    Observe(simulation, rules, observer, combatant, target, dtSeconds);
                }
                else
                {
                    Track(simulation, rules, observer, target);
                }
            }
        }
    }

    /// <summary>
    /// With observation off (ADR 0019, "Observation off"): every enemy in action a fighter in action sees now is an
    /// observed contact, its position following the enemy by <see cref="ObservationRules.TrackStepMeters"/>, and an enemy
    /// it no longer sees is no contact (backlog 0015 B2.4), so the contacts agree with <see cref="CombatQueries.Knows"/>;
    /// but an attacker's contact stays where the fire placed it, or where it was last seen, until the enemy is seen again or
    /// out of action (B3). Nothing is
    /// spotted, reported or halted for; only fired-upon contacts are logged.
    /// </summary>
    private static void ObserveInSight(Simulation simulation, ObservationRules rules)
    {
        var now = simulation.TimeSeconds;
        foreach (var observer in simulation.Units)
        {
            if (observer.Combatant is not { } combatant)
            {
                continue;
            }

            if (observer.Health == Health.OutOfAction)
            {
                foreach (var contact in observer.Belief.Contacts.ToList())
                {
                    Unobserved(simulation, observer, contact); // it sees nothing
                }

                continue;
            }

            foreach (var target in simulation.Units)
            {
                if (target == observer || target.Combatant?.Side is not { } side || side == combatant.Side)
                {
                    continue;
                }

                var contact = observer.Belief.ByEnemy.GetValueOrDefault(target.Id);
                if (target.Health == Health.OutOfAction)
                {
                    if (contact is not null)
                    {
                        Unobserved(simulation, observer, contact);
                    }
                }
                else if (!CombatQueries.Sees(simulation, observer, target))
                {
                    // An attacker stays where the fire placed it or where it was last seen (B3); any other enemy goes.
                    if (contact is { Source: ContactSource.Observed } && observer.Attackers.Contains(target.Id))
                    {
                        Perceive.LostSight(observer, target.Id, now);
                    }
                    else if (contact is { Source: ContactSource.Observed })
                    {
                        Perceive.Dropped(observer, target.Id);
                    }
                }
                else if (contact is not null && target.Position.Xy.DistanceTo(contact.Position) <= rules.TrackStepMeters)
                {
                    Perceive.StillObserved(observer, target.Id, target.Posture, now);
                }
                else
                {
                    Perceive.Observed(observer, target.Id, target.Position.Xy, target.Posture, now);
                }
            }
        }
    }

    /// <summary>With observation off, the observer no longer has the enemy of <paramref name="contact"/> to observe.</summary>
    private static void Unobserved(Simulation simulation, Unit observer, Contact contact)
    {
        if (contact.Source == ContactSource.Observed)
        {
            Perceive.Dropped(observer, contact.EnemyId); // not logged with observation off
        }
        else
        {
            ContactAgeing.Drop(simulation, observer, contact.EnemyId); // its FiredUpon was logged
        }
    }

    private static void Observe(
        Simulation simulation, ObservationRules rules, Unit observer, Combatant combatant, Unit target, double dt)
    {
        var toTarget = target.Position.Xy - observer.Position.Xy;
        var angle = observer.WatchesSectors
            ? BestSectorAngle(observer, toTarget) // the best sector counts
            : AngleDegrees(observer.WatchDirection, toTarget);
        if (angle >= rules.FieldOfViewHalfAngleDegrees)
        {
            observer.SpotProgress.Remove(target.Id); // looked away: the time starts again
            return;
        }

        var combat = simulation.Config.Combat;
        var sight = CombatQueries.Sight(simulation, observer, target);
        var flashing = simulation.TimeSeconds < target.FlashUntil - CombatQueries.TimeEpsilon;
        if (flashing && sight.IsVisible(combat, muzzleFlash: true))
        {
            Spot(simulation, observer, target);
            return;
        }

        if (!sight.IsVisible(combat))
        {
            observer.SpotProgress.Remove(target.Id); // out of sight: the time starts again
            return;
        }

        var angleFactor = angle <= rules.FocusHalfAngleDegrees ? 1 : rules.FieldOfViewFactor;
        var distance = observer.EyePosition.DistanceTo(target.AimPoint);
        var seconds = rules.BaseSeconds(combatant.Experience) * (1 + (distance / rules.ReferenceDistanceMeters)) * angleFactor /
            combat.For(target.Posture).SizeFactor / sight.Transmission;
        var progress = observer.SpotProgress.GetValueOrDefault(target.Id) + (dt / seconds);
        if (progress >= 1 - Tolerance.Epsilon)
        {
            Spot(simulation, observer, target);
        }
        else
        {
            observer.SpotProgress[target.Id] = progress;
        }
    }

    /// <summary>
    /// An enemy the observer has spotted. While it sees it (in its field of view and line of sight, as for spotting) its
    /// contact is observed and its position follows the enemy, and a squad member reports a move (backlog 0006 A2c, ET1,
    /// ET2). When it loses sight of it the contact is last seen, where it was, until it sees it again (backlog 0015 B2);
    /// an enemy it has since heard reported elsewhere is observed where it is, with no report (B4.12). The changes are
    /// logged (<see cref="ContactLost"/>, <see cref="EnemyTracked"/>) so the replay can rebuild them.
    /// </summary>
    private static void Track(Simulation simulation, ObservationRules rules, Unit observer, Unit target)
    {
        if (observer.Belief.ByEnemy.GetValueOrDefault(target.Id) is not { } contact)
        {
            return;
        }

        var now = simulation.TimeSeconds;
        var toTarget = target.Position.Xy - observer.Position.Xy;
        var angle = observer.WatchesSectors
            ? observer.ObservationSectors.Min(s => AngleDegrees(s.Centre, toTarget))
            : AngleDegrees(observer.WatchDirection, toTarget);
        var combat = simulation.Config.Combat;
        var sight = angle < rules.FieldOfViewHalfAngleDegrees ? CombatQueries.Sight(simulation, observer, target) : null;
        var flashing = now < target.FlashUntil - CombatQueries.TimeEpsilon;
        if (sight is null || !sight.IsVisible(combat, muzzleFlash: flashing))
        {
            LoseSight(simulation, observer, target.Id);
            return;
        }

        // Seen (a muzzle flash counts, as for spotting); the position follows only a clear view of it (ET1).
        var position = target.Position.Xy;
        if (contact.Source == ContactSource.Reported)
        {
            // It heard of the enemy and now sees it. A reported position is no position to keep: seen, if only by its
            // flash, the enemy is where it is. The squad is not told (ET2 reports moves, not corrections): it reports
            // only a move from here (backlog 0015 B4.12).
            Perceive.Observed(observer, target.Id, position, target.Posture, now);
            simulation.Log(new EnemyTracked(now, observer.Id, target.Id, position));
            observer.ReportedAt[target.Id] = position;
            SquadAlerts.Moved(simulation, observer, position);
            return;
        }

        if (position.DistanceTo(contact.Position) <= rules.TrackStepMeters || !sight.IsVisible(combat))
        {
            if (contact.Source == ContactSource.Observed)
            {
                Perceive.StillObserved(observer, target.Id, target.Posture, now);
            }
            else
            {
                // In sight again where it was believed: observed again, the position kept. A guess from fire is no
                // position to keep: seen, if only by its flash, the enemy is where it is, as Spot places it (B3). The
                // squad is not told: ET2 reports moves, not corrections.
                var seenAt = contact.Source == ContactSource.FiredUpon ? position : contact.Position;
                Perceive.Observed(observer, target.Id, seenAt, target.Posture, now);
                simulation.Log(new EnemyTracked(now, observer.Id, target.Id, seenAt));
            }

            return;
        }

        Perceive.Observed(observer, target.Id, position, target.Posture, now);
        simulation.Log(new EnemyTracked(now, observer.Id, target.Id, position));
        SquadAlerts.Moved(simulation, observer, position);
        SquadAlerts.ReportMove(simulation, observer, target.Id, position);
    }

    /// <summary>
    /// The observer no longer sees <paramref name="enemyId"/>: out of sight, or either of them out of action. An observed
    /// contact becomes last seen, where it was, and the loss is logged (<see cref="ContactLost"/>) once; other contacts
    /// stay. Spotting runs before firing, so a unit put out of action is noticed on the next tick.
    /// </summary>
    private static void LoseSight(Simulation simulation, Unit observer, string enemyId)
    {
        if (observer.Belief.ByEnemy.GetValueOrDefault(enemyId)?.Source != ContactSource.Observed)
        {
            return;
        }

        var now = simulation.TimeSeconds;
        Perceive.LostSight(observer, enemyId, now);
        simulation.Log(new ContactLost(now, observer.Id, enemyId));
    }

    private static void Spot(Simulation simulation, Unit observer, Unit target)
    {
        observer.SpotProgress.Remove(target.Id);
        observer.Spotted.Add(target.Id);
        var position = target.Position.Xy;
        simulation.Log(new EnemySpotted(simulation.TimeSeconds, observer.Id, target.Id, position));
        SquadAlerts.Learn(simulation, observer, target.Id, position, ContactSource.Observed, seenPosture: target.Posture);
    }

    /// <summary>The smallest angle between <paramref name="toTarget"/> and the centre of any of the unit's sectors.</summary>
    private static double BestSectorAngle(Unit observer, Vec2 toTarget)
    {
        var best = double.PositiveInfinity;
        foreach (var sector in observer.ObservationSectors)
        {
            var angle = AngleDegrees(sector.Centre, toTarget);
            if (angle < best)
            {
                best = angle;
            }
        }

        return best;
    }

    /// <summary>The angle in degrees between two directions; 0 when either has no length.</summary>
    private static double AngleDegrees(Vec2 a, Vec2 b)
    {
        if (a.Length <= Tolerance.Epsilon || b.Length <= Tolerance.Epsilon)
        {
            return 0;
        }

        return Math.Acos(Math.Clamp(a.Normalized().Dot(b.Normalized()), -1, 1)) * 180 / Math.PI;
    }

    private static void Watch(Simulation simulation)
    {
        foreach (var unit in simulation.Units)
        {
            unit.WatchesSectors = false;
            if (WatchToward(simulation, unit) is { } direction && direction.Length > Tolerance.Epsilon)
            {
                unit.WatchDirection = direction.Normalized();
            }
        }
    }

    /// <summary>The unit's attacker in action nearest <paramref name="here"/>, the first by ordinal id on a tie; null if none.</summary>
    private static Unit? NearestAttacker(Simulation simulation, Unit unit, Vec2 here)
    {
        Unit? nearest = null;
        var nearestDistance = 0.0;
        foreach (var attacker in CombatQueries.Attackers(simulation, unit))
        {
            var distance = attacker.Position.Xy.DistanceTo(here);
            if (nearest is null || distance < nearestDistance ||
                (distance == nearestDistance && string.CompareOrdinal(attacker.Id, nearest.Id) < 0))
            {
                nearest = attacker;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    private static Vec2? WatchToward(Simulation simulation, Unit unit)
    {
        var here = unit.Position.Xy;
        if (unit.Drill is not null && NearestAttacker(simulation, unit, here) is { } attacker)
        {
            return attacker.Position.Xy - here;
        }

        if (unit.AssignedWatch is { } assigned && !unit.HoldsWatch)
        {
            unit.WatchesSectors = unit.ObservationSectors.Count > 0; // ObservationSystem applies its sectors
            return assigned.Sectors[0].Centre; // the watch its leader gave it by direction (backlog 0006 A2d, RC3)
        }

        if (!unit.HoldsWatch && simulation.SquadOf(unit.Id) is { } advancing &&
            SquadAdvancing.ForwardWatch(simulation, advancing, unit) is { } forward)
        {
            return forward; // the forward watch while the squad bounds in contact (backlog 0006 A2d, WD1)
        }

        if (unit.FireArea is { } area && !unit.HoldsWatch)
        {
            return area.Centre; // it watches the fire area its leader gave it (backlog 0004 S5b)
        }

        var moving = unit.Velocity.Xy.Length > Tolerance.Epsilon;
        if (moving)
        {
            unit.WatchTarget = null; // it watches a known enemy until it moves on
        }
        else if (unit.WatchTarget is { } target)
        {
            return target - here;
        }

        if (unit.HoldsWatch)
        {
            return null; // ordered to watch this way
        }

        if (simulation.SquadOf(unit.Id) is { } squad && squad.IsFollowing(unit.Id) && unit.ObservationSectors.Count > 0)
        {
            unit.WatchesSectors = true;
            return unit.ObservationSectors[0].Centre;
        }

        return moving ? unit.Velocity.Xy : null;
    }
}

/// <summary>
/// Spot reports (backlog 0004 S5a1). A spotter's report falls due its command reaction time after the spotting. A report
/// is spoken (<see cref="ReportMethod.Voice"/>): every squad mate within <see cref="SquadDoctrine.VoiceRangeMeters"/> who
/// did not know of the enemy learns of it. While the leader does not know of it, the member nearest the leader of those
/// who have the report (the speaker itself, if nobody heard; never the leader) repeats it
/// <see cref="SquadDoctrine.RelaySeconds"/> later, again and again, so a broken chain is tried again; a relay due when the
/// leader knows is dropped, and one whose speaker is out of action passes to the member nearest that speaker of those who
/// have the report. Each step it also halts a squad whose leader knows of an enemy
/// the squad has not halted for (a successor who knew of it, for example). Contact reports from the drill under fire are
/// spoken the same way, with the class of the attacker's weapon (backlog 0004 S5a2), and the system keeps the leader's
/// <see cref="Squad.EnemyEstimate"/>. Runs after spotting, before firing.
/// </summary>
internal sealed class SpotReportSystem : ISimSystem
{
    /// <inheritdoc />
    public void Update(Simulation simulation, double dtSeconds)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        var now = simulation.TimeSeconds;
        foreach (var squad in simulation.Squads)
        {
            SquadAlerts.HaltForKnownEnemies(simulation, squad);
            bool IsDue(Squad.SpotReport r) => now >= r.Due - CombatQueries.TimeEpsilon;
            var due = squad.PendingReports.Where(IsDue).ToList();
            squad.PendingReports.RemoveAll(IsDue);
            foreach (var report in due)
            {
                Speak(simulation, squad, report);
            }

            Estimate(simulation, squad);
        }
    }

    /// <summary>The leader's enemy estimate, logged when it changes (backlog 0004 S5a2). Not kept without observation.</summary>
    private static void Estimate(Simulation simulation, Squad squad)
    {
        if (simulation.Config.Combat.Observation.IsOff)
        {
            return;
        }

        // While the leader's place is empty there is no estimate; a successor's estimate is what it knows.
        var leader = squad.LeaderId is { } leaderId && simulation.GetUnit(leaderId) is { Health: not Health.OutOfAction } unit ? unit : null;
        var estimate = leader is null ? EnemyEstimate.None : new EnemyEstimate(leader.Belief.Count, leader.KnowsHeavyMachineGun);
        if (leader is not null && squad.LastBrokenContact is { } broken)
        {
            estimate = WithBrokenContact(simulation, leader, broken, estimate);
        }

        if (estimate != squad.EnemyEstimate)
        {
            squad.EnemyEstimate = estimate;
            simulation.Log(new EnemyEstimateChanged(
                simulation.TimeSeconds, leader?.Id ?? squad.LeaderId ?? string.Empty, squad.Id, estimate.Fighters, estimate.HeavyMachineGun));
        }
    }

    /// <summary>
    /// The leader's estimate once the squad has broken contact (backlog 0006 A2e2, BC4b): a known enemy seen within
    /// <see cref="AdvanceRules.SameEnemyDegrees"/> of the bearing to the broken contact's enemy is taken for that enemy, and
    /// those enemies are judged by what the leader knew of it (at least its fighters, and its heavy machine gun). Enemies
    /// elsewhere are counted as they are known. Unchanged when no known enemy comes from that direction.
    /// </summary>
    private static EnemyEstimate WithBrokenContact(Simulation simulation, Unit leader, Squad.BrokenContact broken, EnemyEstimate estimate)
    {
        var here = leader.Position.Xy;
        var toBroken = broken.Middle - here;
        if (toBroken.Length < Tolerance.Epsilon)
        {
            return estimate;
        }

        var limit = Math.Cos(simulation.Config.SquadDoctrine.Advance.SameEnemyDegrees * Math.PI / 180);
        var same = leader.Belief.Positions.Count(known =>
            (known - here).Length > Tolerance.Epsilon && (known - here).Normalized().Dot(toBroken.Normalized()) >= limit - 1e-12);
        if (same == 0)
        {
            return estimate;
        }

        var elsewhere = leader.Belief.Count - same;
        return new EnemyEstimate(elsewhere + Math.Max(same, broken.Fighters), estimate.HeavyMachineGun || broken.HeavyMachineGun);
    }

    private static void Speak(Simulation simulation, Squad squad, Squad.SpotReport report)
    {
        var now = simulation.TimeSeconds;
        if (report.IsRelay && Leader(simulation, squad) is { } knowing && HasHeard(knowing, report))
        {
            return; // the leader has this report or newer news (B4): nothing left to pass on
        }

        var speaker = simulation.GetUnit(report.ReporterId);
        if (speaker.Health == Health.OutOfAction)
        {
            if (!report.IsRelay || NearestKnower(simulation, squad, report, speaker.Position.Xy) is not { } instead)
            {
                return; // a spotter out of action says nothing, and nobody else knows yet
            }

            speaker = instead;
        }

        // A first report says where the speaker believes the enemy now, with the report error if it saw it; a relay or a
        // repeat says word for word what was said (backlog 0015 B4).
        if (!report.IsRelay)
        {
            // The news is as old as the speaker's belief. A speaker that no longer knows of the enemy (its guess from fire
            // was forgotten before it spoke) says nothing: a report is never more precise than the speaker's belief.
            if (speaker.Belief.ByEnemy.GetValueOrDefault(report.EnemyId) is not { } own)
            {
                return;
            }

            var (said, radius) = ReportError.Say(simulation, speaker, own);
            report = report with { EnemyPosition = said, Radius = radius, NewsAt = SquadAlerts.NewsTime(speaker, own) };
        }
        else if (speaker.Belief.ByEnemy.GetValueOrDefault(report.EnemyId) is { } heard)
        {
            // Never more precise than the speaker's belief: a relay passes the report on word for word, with the larger of
            // the report's radius and its own contact's, grown to now.
            report = report with
            {
                Radius = Math.Max(report.Radius, simulation.Config.Combat.Observation.RadiusAt(heard, now)),
            };
        }

        var actual = simulation.GetUnit(report.EnemyId).Position.Xy;
        speaker.Reported.Add(report.EnemyId);
        simulation.Log(new SpotReported(now, speaker.Id, report.EnemyId, report.EnemyPosition, ReportMethod.Voice));
        var range = simulation.Config.SquadDoctrine.VoiceRangeMeters;
        foreach (var hearer in squad.Members.Select(m => simulation.GetUnit(m.UnitId)))
        {
            if (hearer != speaker && hearer.Health != Health.OutOfAction && report.Class == WeaponClass.HeavyMachineGun &&
                hearer.Position.Xy.DistanceTo(speaker.Position.Xy) <= range)
            {
                hearer.KnowsHeavyMachineGun = true; // the report names the weapon (backlog 0004 S5a2)
            }

            if (hearer == speaker || hearer.Health == Health.OutOfAction || hearer.Position.Xy.DistanceTo(speaker.Position.Xy) > range ||
                Perceive.Observes(hearer, report.EnemyId))
            {
                continue; // seeing beats hearing (B4)
            }

            // An enemy the hearer knows only from fire it received is news too: the report is how it learns of it (B3).
            if (hearer.Belief.ByEnemy.GetValueOrDefault(report.EnemyId) is not { } known || hearer.KnownOnlyFromFire.Contains(report.EnemyId))
            {
                simulation.Log(new SpotReceived(now, hearer.Id, speaker.Id, report.EnemyId, report.EnemyPosition)
                {
                    Radius = report.Radius,
                    Actual = actual,
                });
                SquadAlerts.Learn(simulation, hearer, report.EnemyId, report.EnemyPosition, ContactSource.Reported, radius: report.Radius);
                hearer.HeardNewsAt[report.EnemyId] = report.NewsAt;
            }
            else if (known.Position.DistanceTo(report.EnemyPosition) > 1e-6 && IsNews(report, SquadAlerts.NewsTime(hearer, known), known.Source))
            {
                // A known enemy's new position (A2c, ET2): the hearer takes it if it is news to it (B4); not a new contact (ET3).
                simulation.Log(new SpotReceived(now, hearer.Id, speaker.Id, report.EnemyId, report.EnemyPosition)
                {
                    Radius = report.Radius,
                    Actual = actual,
                });
                Perceive.Reported(hearer, report.EnemyId, report.EnemyPosition, report.Radius, now);
                hearer.ReportedAt[report.EnemyId] = report.EnemyPosition;
                hearer.HeardNewsAt[report.EnemyId] = report.NewsAt;
                SquadAlerts.Moved(simulation, hearer, report.EnemyPosition);
            }
            else if (IsNews(report, SquadAlerts.NewsTime(hearer, known), known.Source))
            {
                // The position it already believes, said again as newer news: it has heard it, and nothing moves.
                hearer.HeardNewsAt[report.EnemyId] = report.NewsAt;
            }
        }

        var leader = Leader(simulation, squad);
        if (leader is not null && HasHeard(leader, report) ||
            squad.PendingReports.Any(r => r.EnemyId == report.EnemyId))
        {
            return;
        }

        // While the leader's place is empty the speaker keeps repeating it where it is.
        if (NearestKnower(simulation, squad, report, leader?.Position.Xy ?? speaker.Position.Xy) is { } next)
        {
            squad.PendingReports.Add(report with
            {
                ReporterId = next.Id,
                Due = report.Due + simulation.Config.SquadDoctrine.RelaySeconds,
                IsRelay = true,
            });
        }
    }

    /// <summary>The squad's leader if it has one in action, else null.</summary>
    private static Unit? Leader(Simulation simulation, Squad squad) =>
        squad.LeaderId is { } id && simulation.GetUnit(id) is { Health: not Health.OutOfAction } leader ? leader : null;

    /// <summary>
    /// True if <paramref name="report"/> is news to a hearer whose news of the enemy is from <paramref name="knownAt"/>, with
    /// a contact from <paramref name="source"/> (backlog 0015 B4): the report's news is newer, or as new and the hearer only
    /// guessed or heard (a newer report wins; the hearer's own last sight beats a report as new as it).
    /// </summary>
    private static bool IsNews(Squad.SpotReport report, double knownAt, ContactSource source) =>
        report.NewsAt > knownAt + Tolerance.Epsilon ||
        report.NewsAt >= knownAt - Tolerance.Epsilon && source != ContactSource.LastSeen;

    /// <summary>
    /// True if <paramref name="unit"/> sees the reported enemy, or has news of it no older than the report's: it has heard
    /// this report or newer news (backlog 0015 B4), also when the report only said again the position it believes
    /// (<see cref="Unit.HeardNewsAt"/>). A report of a move is passed on until the leader has it (backlog 0006 A2c).
    /// </summary>
    private static bool HasHeard(Unit unit, Squad.SpotReport report) =>
        unit.Belief.ByEnemy.GetValueOrDefault(report.EnemyId) is { } known &&
        (known.Source == ContactSource.Observed ||
         SquadAlerts.NewsTime(unit, known) >= report.NewsAt - Tolerance.Epsilon ||
         unit.HeardNewsAt.TryGetValue(report.EnemyId, out var heardAt) && heardAt >= report.NewsAt - Tolerance.Epsilon);

    /// <summary>
    /// Of the members in action who have this report or newer news of the enemy, or see it (<see cref="HasHeard"/>), the
    /// one nearest <paramref name="point"/>; null if none (backlog 0015 B4.7). Never the leader: the relay is for it, and a
    /// leader with an older contact would repeat a report it has not heard.
    /// </summary>
    private static Unit? NearestKnower(Simulation simulation, Squad squad, Squad.SpotReport report, Vec2 point) =>
        squad.Members
            .Select(m => simulation.GetUnit(m.UnitId))
            .Where(u => u.Health != Health.OutOfAction && u.Id != squad.LeaderId && HasHeard(u, report))
            .OrderBy(u => u.Position.Xy.DistanceTo(point)).ThenBy(u => u.Id, StringComparer.Ordinal)
            .FirstOrDefault();
}

/// <summary>
/// What a squad does when its members learn of an enemy (backlog 0004 S5a1): the member stops and crouches, a spotter
/// reports it, and when the leader learns of an enemy it did not know of the whole squad halts at once, crouching, with
/// the leader's movement order suspended until <see cref="ResumeMovement"/>.
/// </summary>
internal static class SquadAlerts
{
    /// <summary>
    /// How new <paramref name="unit"/>'s news of <paramref name="known"/>'s enemy is (backlog 0015 B4): for a contact it heard
    /// of, when that report was first said (<see cref="Unit.HeardNewsAt"/>); otherwise when it set the contact itself.
    /// </summary>
    internal static double NewsTime(Unit unit, Contact known) =>
        known.Source == ContactSource.Reported && unit.HeardNewsAt.TryGetValue(known.EnemyId, out var said)
            ? said
            : known.TimeSeconds;

    /// <summary>
    /// <paramref name="unit"/> knows of <paramref name="enemyId"/> at <paramref name="position"/> now, from
    /// <paramref name="source"/>: its contact is set there (an observed contact stays observed, <see cref="Perceive"/>).
    /// If it did not know of it before, it watches there, and in a squad it stops and crouches, reports it if it spotted it
    /// (<paramref name="source"/> is <see cref="ContactSource.Observed"/>), and halts the squad if it leads it; a leader
    /// whose squad holds after an advance ends the hold (backlog 0006, AB4).
    /// </summary>
    public static void Learn(
        Simulation simulation, Unit unit, string enemyId, Vec2 position, ContactSource source, Posture? seenPosture = null,
        double radius = 0)
    {
        // Not ||: Noticed must always run, as it marks the enemy as taken in.
        var heard = unit.Belief.ByEnemy.GetValueOrDefault(enemyId)?.Source == ContactSource.Reported;
        var isNew = !unit.Belief.ByEnemy.ContainsKey(enemyId) | Perceive.Noticed(unit, enemyId);
        var spotted = source == ContactSource.Observed;
        var now = simulation.TimeSeconds;
        switch (source)
        {
            case ContactSource.Observed:
                Perceive.Observed(
                    unit, enemyId, position,
                    seenPosture ?? throw new ArgumentException("An observed contact needs the posture it was seen in.", nameof(seenPosture)), now);
                break;
            case ContactSource.FiredUpon:
                break; // the fire set the contact as it was received, and logged it (B3); the report only tells of it
            default:
                Perceive.Reported(unit, enemyId, position, radius, now);
                break;
        }

        if (!isNew)
        {
            if (spotted && heard)
            {
                // It heard of the enemy and now sees it: no correction is reported, only a move from here (B4.12).
                unit.ReportedAt[enemyId] = position;
            }

            Moved(simulation, unit, position); // a known enemy's new position (A2c, ET5)
            return;
        }

        unit.ReportedAt[enemyId] = position;

        unit.WatchTarget = position;
        if (simulation.SquadOf(unit.Id) is not { } squad)
        {
            return;
        }

        Alert(unit);
        if (spotted && !unit.Reported.Contains(enemyId))
        {
            var due = simulation.TimeSeconds + simulation.Config.SquadDoctrine.ReactionSeconds(unit.Combatant!.Experience);
            squad.PendingReports.Add(new Squad.SpotReport(unit.Id, enemyId, position, due, IsRelay: false));
        }

        if (squad.LeaderId == unit.Id)
        {
            // A new enemy after the squad broke contact (backlog 0006 A2e2, BC4b): entirely, it breaks contact again; to the
            // point, the break-contact order has done its work and the leader decides below as in any contact.
            SquadAdvancing.ContactAgain(simulation, squad, unit);
            if (squad.Advance is { Holding: true })
            {
                squad.Advance = null; // a new enemy ends the hold after an advance: 0005 applies again (backlog 0006, AB4)
            }

            var reaction = simulation.Config.SquadDoctrine.ReactionSeconds(unit.Combatant!.Experience);
            if (squad.Quiet)
            {
                // A reconnaissance contact (backlog 0006 A2d, RC2): the squad halts and stays quiet; no strike, no fire
                // distribution. The leader gives its teams their watch by direction its reaction time later (RC3).
                Halt(simulation, squad, unit, enemyId);
                squad.WatchAssignmentDue ??= simulation.TimeSeconds + reaction;
                return;
            }

            if (squad.Advance is null && !squad.HoldsOnOrder)
            {
                // The leader decides whether to strike its reaction time after the last new enemy it learns of (A2, AW1).
                squad.StrikeDecisionAt = simulation.TimeSeconds + reaction;
            }

            Halt(simulation, squad, unit, enemyId);
            // The leader distributes fire its reaction time after it learns of a new enemy (backlog 0004 S5b); a leader holding
            // fire does not (its squad may not fire, and fire areas would turn its members' watch).
            if (CombatQueries.RulesOf(simulation, unit) != RulesOfEngagement.HoldFire)
            {
                squad.FireCommandDue ??= simulation.TimeSeconds + simulation.Config.SquadDoctrine.ReactionSeconds(unit.Combatant.Experience);
            }
        }
    }

    /// <summary>
    /// A unit has learned a known enemy's new position (seen, heard reported, or fired on by it; backlog 0006 A2c). If it
    /// leads a squad whose fire it has distributed, and the bearing to the enemy from where the leader is now lies outside
    /// the squad's front (as last distributed, from wherever the leader then stood), it distributes fire again its reaction
    /// time later, as on a new enemy, so its members' fire areas and watch turn to it (ET5). A leader holding fire gives
    /// no fire distribution (backlog 0004 S5b).
    /// </summary>
    public static void Moved(Simulation simulation, Unit unit, Vec2 position)
    {
        if (simulation.SquadOf(unit.Id) is not { } squad || squad.LeaderId != unit.Id || squad.Quiet || squad.Front is not { } front ||
            unit.Combatant is null || CombatQueries.RulesOf(simulation, unit) == RulesOfEngagement.HoldFire ||
            front.Covers(position - unit.Position.Xy))
        {
            return;
        }

        squad.FireCommandDue ??= simulation.TimeSeconds + simulation.Config.SquadDoctrine.ReactionSeconds(unit.Combatant!.Experience);
    }

    /// <summary>
    /// Takes back the watch the leader gave its members by direction (backlog 0006 A2d, RC3): each looks as before.
    /// </summary>
    public static void TakeBackWatch(Simulation simulation, Squad squad)
    {
        foreach (var member in squad.Members)
        {
            simulation.GetUnit(member.UnitId).AssignedWatch = null;
        }

        squad.Deliveries.RemoveAll(d => d.Command is SquadWatchAssignment);
    }

    /// <summary>
    /// A squad member sees a known enemy at <paramref name="position"/>: farther than
    /// <see cref="SquadDoctrine.TrackReportMeters"/> from where it last reported or learned it, it reports the move as it
    /// would a spotting, its reaction time later (backlog 0006 A2c, ET2). Not a new contact: nobody stops or halts (ET3).
    /// The move report draws the report error anew: the unit's earlier words are cleared (backlog 0015 B4.10, B4.11).
    /// A unit that heard of the enemy and then sees it has learned it where it sees it: that correction is no move (B4.12).
    /// </summary>
    public static void ReportMove(Simulation simulation, Unit unit, string enemyId, Vec2 position)
    {
        if (simulation.SquadOf(unit.Id) is not { } squad ||
            unit.ReportedAt.TryGetValue(enemyId, out var reported) &&
            reported.DistanceTo(position) <= simulation.Config.SquadDoctrine.TrackReportMeters ||
            squad.PendingReports.Any(r => r.ReporterId == unit.Id && r.EnemyId == enemyId && !r.IsRelay))
        {
            return;
        }

        unit.ReportedAt[enemyId] = position;
        unit.SaidAt.Remove(enemyId); // the move report draws anew (B4.10, B4.11)
        var due = simulation.TimeSeconds + simulation.Config.SquadDoctrine.ReactionSeconds(unit.Combatant!.Experience);
        squad.PendingReports.Add(new Squad.SpotReport(unit.Id, enemyId, position, due, IsRelay: false));
    }

    /// <summary>
    /// A member reported contact in the drill under fire (backlog 0004 S5a2): it knows of its attacker from now on, and the
    /// report is spoken at once as a spot report, with the class of the attacker's weapon, which it heard (when observation
    /// is modelled; with <see cref="ObservationRules.Off"/> nothing is reported).
    /// </summary>
    public static void ContactReported(Simulation simulation, Unit unit, string attackerId, Vec2 position)
    {
        if (simulation.Config.Combat.Observation.IsOff)
        {
            return;
        }

        var attacker = simulation.GetUnit(attackerId);
        var weaponClass = attacker.Combatant?.Weapon.Class;
        if (weaponClass == WeaponClass.HeavyMachineGun)
        {
            unit.KnowsHeavyMachineGun = true;
        }

        Learn(simulation, unit, attackerId, position, ContactSource.FiredUpon);
        if (simulation.SquadOf(unit.Id) is { } squad && !unit.Reported.Contains(attackerId))
        {
            squad.PendingReports.Add(new Squad.SpotReport(unit.Id, attackerId, position, simulation.TimeSeconds, IsRelay: false, weaponClass));
        }
    }

    /// <summary>
    /// Halts the squad if its leader knows of an enemy the squad has not halted for (a successor who knew of it), other than
    /// from fire it received alone. Not with
    /// observation off, where a contact is only an enemy in sight and nothing is halted for (ADR 0019).
    /// </summary>
    public static void HaltForKnownEnemies(Simulation simulation, Squad squad)
    {
        if (simulation.Config.Combat.Observation.IsOff || squad.LeaderId is not { } leaderId || simulation.GetUnit(leaderId) is not { Health: not Health.OutOfAction } leader)
        {
            return;
        }

        // An enemy known only from fire received is not news to the squad until the drill reports it (B3).
        foreach (var enemyId in leader.Belief.EnemyIds.Where(e => !squad.HaltedFor.Contains(e) && !leader.KnownOnlyFromFire.Contains(e)).ToList())
        {
            Halt(simulation, squad, leader, enemyId);
        }
    }

    /// <summary>
    /// The leader orders its halted squad on: it takes up its suspended movement order, or <paramref name="newOrder"/>,
    /// which it has already been given, instead; every member learns of the enemies the leader knows, stops watching them
    /// and takes back the posture it moved in before the halt. Those enemies do not halt the squad again.
    /// </summary>
    public static void Resume(Simulation simulation, Squad squad, Unit leader, Order? newOrder = null)
    {
        EndFireDistribution(simulation, squad); // moving on drops the fire areas (backlog 0004 S5b)
        if (!squad.IsHalted)
        {
            return;
        }

        var now = simulation.TimeSeconds;
        squad.IsHalted = false;
        simulation.Log(new SquadResumed(now, leader.Id, squad.Id));
        if (newOrder is null && squad.SuspendedOrder is { } order)
        {
            CombatQueries.EndOrder(leader);
            leader.CurrentOrder = order;
        }

        squad.SuspendedOrder = null;
        foreach (var enemyId in leader.Belief.EnemyIds)
        {
            squad.HaltedFor.Add(enemyId);
        }

        var briefed = new SortedDictionary<string, (Vec2 Position, double Radius)>(StringComparer.Ordinal);
        foreach (var member in squad.Members)
        {
            var unit = simulation.GetUnit(member.UnitId);
            if (unit.Health == Health.OutOfAction)
            {
                continue;
            }

            if (unit != leader)
            {
                // The briefing is a report (ADR 0019): each enemy the member does not know of yet; its own contacts stay. The
                // leader says each enemy once, the same to every member, with the report error only for one it sees or has
                // seen, and the position it already said if it reported the enemy (B4.11).
                foreach (var contact in leader.Belief.Contacts.Where(c => !unit.Belief.ByEnemy.ContainsKey(c.EnemyId)))
                {
                    if (!briefed.TryGetValue(contact.EnemyId, out var said))
                    {
                        said = ReportError.Say(simulation, leader, contact);
                        briefed.Add(contact.EnemyId, said);
                    }

                    Perceive.Reported(unit, contact.EnemyId, said.Position, said.Radius, now);
                    unit.HeardNewsAt[contact.EnemyId] = NewsTime(leader, contact);
                    simulation.Log(new SpotReceived(now, unit.Id, leader.Id, contact.EnemyId, said.Position)
                    {
                        Radius = said.Radius,
                        Actual = simulation.GetUnit(contact.EnemyId).Position.Xy,
                    });
                }
            }

            unit.IsAlerted = false;
            unit.WatchTarget = null;
            if (unit.PostureBeforeAlert is { } posture && unit.Drill is null)
            {
                CombatQueries.WantPosture(unit, posture);
            }

            unit.PostureBeforeAlert = null;
        }
    }

    /// <summary>
    /// The squad has broken contact (backlog 0006 A2e, BC4): the enemies of that contact are dropped. Every member forgets
    /// the enemies it knew of (their positions, its spotting of them, its reports, the fire it took from them), so they are
    /// no longer a contact: a movement order is a normal one, the leader does not strike them, and seeing one again is a new
    /// enemy that halts the squad (S5a1). The squad's fire distribution, its reports on their way and its halt for them go too.
    /// </summary>
    public static void DropContact(Simulation simulation, Squad squad)
    {
        // Only the members following the squad (A2e2, BC9): a detached member fights on its own order and keeps its enemies.
        var following = squad.Members.Where(m => squad.IsFollowing(m.UnitId)).ToList();
        var dropped = new SortedSet<string>(StringComparer.Ordinal);
        var positions = new SortedDictionary<string, Vec2>(StringComparer.Ordinal);
        var heavyMachineGun = squad.EnemyEstimate.HeavyMachineGun;
        foreach (var member in following)
        {
            var unit = simulation.GetUnit(member.UnitId);
            dropped.UnionWith(unit.Belief.EnemyIds);
            dropped.UnionWith(unit.Attackers);
            heavyMachineGun |= unit.KnowsHeavyMachineGun;
        }

        // The squad's picture of where that enemy was: the leader's, then what its members knew besides.
        foreach (var member in following.OrderBy(m => m.UnitId == squad.LeaderId ? 0 : 1))
        {
            foreach (var contact in simulation.GetUnit(member.UnitId).Belief.Contacts)
            {
                positions.TryAdd(contact.EnemyId, contact.Position);
            }
        }

        // The leader remembers what it knew of the enemy it broke contact with (A2e2, BC4b): where it was, how strong. A
        // contact by fire alone, with no position known, leaves nothing to judge a new enemy by: an older memory goes too.
        squad.LastBrokenContact = positions.Count > 0
            ? new Squad.BrokenContact([.. positions.Values], Math.Max(squad.EnemyEstimate.Fighters, positions.Count), heavyMachineGun)
            : null;

        foreach (var member in following)
        {
            var unit = simulation.GetUnit(member.UnitId);
            foreach (var enemyId in dropped)
            {
                if (unit.Belief.ByEnemy.ContainsKey(enemyId))
                {
                    ContactAgeing.Drop(simulation, unit, enemyId);
                }

                unit.Spotted.Remove(enemyId);
                unit.SpotProgress.Remove(enemyId);
                unit.ReportedAt.Remove(enemyId);
                unit.HeardNewsAt.Remove(enemyId);
                unit.SaidAt.Remove(enemyId);
                unit.Reported.Remove(enemyId);
            }

            unit.Attackers.RemoveAll(dropped.Contains);
            unit.KnownAttackers.RemoveAll(dropped.Contains);
            unit.KnowsHeavyMachineGun = false;
            unit.WatchTarget = null;
        }

        squad.HaltedFor.ExceptWith(dropped);
        squad.PendingReports.RemoveAll(r => dropped.Contains(r.EnemyId));
        squad.StrikeDecisionAt = null;
        squad.FiredOn = false;
        EndFireDistribution(simulation, squad);
    }

    /// <summary>
    /// The squad moves on (backlog 0004 S5b): its fire distribution ends at once, without a cease fire: members drop their
    /// fire areas and watch their observation sectors again, and in contact fire at the first enemy they spot. A fire
    /// distribution or cease fire still on its way is called off, so every member is left alike (PR review, 2026-12-01).
    /// So is a team move to a firing position (backlog 0005; PR 24 review): one delivered later would leave its members
    /// holding a firing position the squad is no longer fighting from, and the squad would wait for them for good.
    /// </summary>
    private static void EndFireDistribution(Simulation simulation, Squad squad)
    {
        squad.Front = null;
        squad.FireCommandDue = null;
        squad.Deliveries.RemoveAll(d => d.Command is SquadFireDistribution or SquadCeaseFire or MoveTeamToFiringPosition);
        foreach (var member in squad.Members)
        {
            var unit = simulation.GetUnit(member.UnitId);
            unit.FireArea = null;
            unit.CeasedFire = false;
            unit.FiringRoute = null; // and nobody holds a firing position any more (backlog 0005)
            unit.FileAhead = null;
            unit.HoldsFiringPosition = false;
            unit.CannotFireSince = null;
            unit.ReportedCannotFire = null;
        }

        squad.TeamFiring.Clear();
    }

    /// <summary>The member stops where it is and crouches (unless the drill under fire decides its posture).</summary>
    internal static void Alert(Unit unit)
    {
        if (unit.IsAlerted)
        {
            return;
        }

        unit.IsAlerted = true;
        // In the drill the drill decides the posture; the one to go back to is the posture from before the drill (S5a2).
        unit.PostureBeforeAlert ??= unit.Drill?.PostureBefore ?? unit.DesiredPosture;
        if (unit.CurrentOrder is null && unit.Drill is null)
        {
            unit.Velocity = Vec3.Zero;
            CombatQueries.SetActivity(unit, UnitActivity.Idle);
        }

        if (unit.Drill is null)
        {
            CombatQueries.WantPosture(unit, Posture.Crouching);
        }
    }

    private static void Halt(Simulation simulation, Squad squad, Unit leader, string enemyId)
    {
        if (!squad.HaltedFor.Add(enemyId) || squad.IsHalted)
        {
            return;
        }

        squad.IsHalted = true;
        simulation.Log(new SquadHalted(simulation.TimeSeconds, leader.Id, squad.Id, enemyId));
        if (leader.CurrentOrder is MoveTo or MoveThroughCorridor)
        {
            squad.SuspendedOrder = leader.CurrentOrder;
            CombatQueries.EndOrder(leader);
        }
        else if (leader.Drill?.SuspendedOrder is MoveTo or MoveThroughCorridor)
        {
            squad.SuspendedOrder = leader.Drill.SuspendedOrder; // the leader's drill dropped it; the halt keeps it (S5a2)
        }

        foreach (var member in squad.Members)
        {
            var unit = simulation.GetUnit(member.UnitId);
            if (unit.Health != Health.OutOfAction)
            {
                Alert(unit);
            }
        }
    }
}
