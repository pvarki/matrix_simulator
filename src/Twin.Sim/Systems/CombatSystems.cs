using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Perception;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Systems;

/// <summary>
/// Combat state at the start of a step (backlogs 0002 and 0003): ends the 60 s pin (the agent is then wounded), lets fire
/// pressure decay (it halves every half-life of the agent's experience) and ends suppression when the pressure falls
/// below a quarter of the threshold, keeps pinned and suppressed agents prone, and carries out posture changes, which
/// take the rules' change time. Runs before movement, so an agent that may move again does so in the same step.
/// </summary>
internal sealed class CombatStatusSystem : ISimSystem
{
    /// <inheritdoc />
    public void Update(Simulation simulation, double dtSeconds)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        var now = simulation.TimeSeconds;
        foreach (var unit in simulation.Units)
        {
            if (unit.CombatRules is not { } rules || unit.Health == Health.OutOfAction)
            {
                continue;
            }

            if (unit.Health == Health.Pinned && now >= unit.PinnedUntil - CombatQueries.TimeEpsilon)
            {
                unit.Health = Health.Wounded;
                simulation.Log(new HealthChanged(now, unit.Id, Health.Wounded));
            }

            Decay(simulation, unit, rules, dtSeconds);

            if (unit.Health == Health.Pinned || unit.IsSuppressed)
            {
                CombatQueries.ForceProne(simulation, unit);
            }
            else if (unit.PostureChangeUntil is { } until)
            {
                if (now >= until - CombatQueries.TimeEpsilon)
                {
                    unit.PostureChangeUntil = null;
                    if (unit.Posture != unit.DesiredPosture)
                    {
                        unit.Posture = unit.DesiredPosture;
                        simulation.Log(new PostureChanged(now, unit.Id, unit.Posture));
                    }
                }
            }
            else if (unit.Posture != unit.DesiredPosture)
            {
                unit.PostureChangeUntil = now + rules.PostureChangeSeconds;
            }

            CombatQueries.UpdateActivity(unit);
        }
    }

    private static void Decay(Simulation simulation, Unit unit, CombatRules rules, double dt)
    {
        if (unit.SuppressionPressure <= 0)
        {
            return;
        }

        var values = rules.Suppression.For(unit.Combatant!.Experience);
        unit.SuppressionPressure *= Math.Pow(2, -dt / values.PressureHalfLifeSeconds);
        var now = simulation.TimeSeconds;
        if (unit.IsSuppressed && unit.SuppressionPressure < rules.Suppression.ReleaseFraction * values.SuppressionThreshold)
        {
            unit.IsSuppressed = false;
            unit.IsHeavilySuppressed = false;
            simulation.Log(new SuppressionEnded(now, unit.Id));
        }
        else if (unit.IsHeavilySuppressed && unit.SuppressionPressure < rules.Suppression.HeavyFactor * values.SuppressionThreshold)
        {
            unit.IsHeavilySuppressed = false;
            simulation.Log(new SuppressionStarted(now, unit.Id, Heavy: false));
        }
    }
}

/// <summary>
/// Firing (backlogs 0002 and 0003). Each combatant that can shoot picks a target: the target of its <see cref="FireAt"/>
/// order; in the drill under fire, the nearest visible attacker (snap shots first, then aimed); otherwise, under its
/// rules of engagement, the nearest visible agent that shot at it, or (free fire) a visible enemy. Without an order it
/// scores each other enemy it may fire at and picks the best, if that reaches the threshold (backlog 0024,
/// <see cref="Command.TargetScoringRules"/>): a close enemy before a far one, its fire area first but not only, fewer
/// long shots as its rounds run low; its attackers come before other enemies. Only an enemy the shooter has spotted itself is a target (backlog 0004 S5a1; while spotting
/// is on, an ordered target too). A squad member under return fire in contact fires as under free fire; one with a fire
/// area from its leader prefers enemies in it (a machine gunner also, with snap fire, at known enemies there it has not
/// spotted), and fires at none after a squad cease fire, its own attackers excepted (backlog 0004 S5b). It never fires
/// with a living own fighter on its line of fire (<see cref="CombatQueries.FriendlyFactor(Simulation, Unit, Unit)"/>), nor while heavily
/// suppressed, and keeps no fixed reserve of rounds. Every shot is heard within the weapon's sound range, shows a muzzle
/// flash, and adds fire pressure to its target and to anyone its rounds pass close by; a round passing within the
/// under-fire distance starts the drill of an agent that may return fire. A shot may hit, less often when the target stands still in a pit (backlog 0014: the pit's
/// protection, <see cref="CombatQueries.HitProbability"/>): the first hit pins the target, a second puts it out of action.
/// Each shot sets the shooter's <see cref="Unit.LastShotAt"/>, so it does not dig for a while (<see cref="DiggingSystem"/>).
/// A soldier in a dug-in pit fills up from its stock before it fires (<see cref="AmmunitionSupply"/>, backlog 0029).
/// Units act in id order and every shot draws one number, so a run is deterministic. Shots keep the weapon's rate on average at any
/// tick rate: a shot fired on schedule (on the first tick at or after it was due) counts the next one from when it was due,
/// not from the tick, so the lateness does not build up; fire that starts or resumes counts from now, with no catch-up
/// burst. A shooter that paused for less than one tick keeps its schedule.
/// <para>
/// With <see cref="Squads.SquadDoctrine.CoverFire"/> set (backlog 0016), a squad's machine gunner covers another team's
/// bound with its cover fire (<see cref="CoverFiring"/>) where its free fire would come, and without an order it fires a
/// burst at most every <see cref="Squads.CoverFireRules.CoverSecondsPerBurst"/> while another team bounds and every
/// <see cref="Squads.CoverFireRules.SustainedSecondsPerBurst"/> otherwise, except the drill's snap shots (CF8).
/// </para>
/// </summary>
internal sealed class FireSystem : ISimSystem
{
    /// <summary>Rounds passing farther than this many crack radii add less than 1e-4 of their pressure, so they are ignored.</summary>
    private const double PressureCutoffRadii = 10;

    /// <inheritdoc />
    public void Update(Simulation simulation, double dtSeconds)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        var now = simulation.TimeSeconds;
        foreach (var shooter in simulation.Units)
        {
            if (shooter.CurrentOrder is FireAt done && simulation.GetUnit(done.TargetId).Health == Health.OutOfAction)
            {
                CombatQueries.EndOrder(shooter); // the target is out of action: the order is done
            }

            TrackContact(simulation, shooter, now);
            AmmunitionSupply.TakeFromPit(simulation, shooter);
            if (shooter.Combatant is not { } combatant || shooter.Health is Health.OutOfAction or Health.Pinned ||
                shooter.IsHeavilySuppressed || shooter.PostureChangeUntil is not null || shooter.RoundsLeft <= 0 ||
                now < shooter.NextShotTime - CombatQueries.TimeEpsilon)
            {
                continue;
            }

            switch (ChooseTarget(simulation, shooter, combatant))
            {
                case { Target: { } target } choice:
                    var due = Due(simulation, shooter, target);
                    if (now >= due - CombatQueries.TimeEpsilon)
                    {
                        Fire(simulation, shooter, combatant, target, choice.Mode, now, due);
                    }

                    break;
                case not null when CoverFiring.Task(simulation, shooter) is { } cover:
                    CoverFiring.Fire(simulation, shooter, combatant, cover, now);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>
    /// Keeps the fighter's contact clock (backlog 0024, 2026-12-20): while it sees an enemy, the time it last did; a sighting
    /// after <see cref="Command.TargetScoringRules.NewContactAfterSeconds"/> without one starts a new contact.
    /// </summary>
    private static void TrackContact(Simulation simulation, Unit unit, double now)
    {
        if (unit.Combatant is not { } combatant || unit.Health == Health.OutOfAction || !SeesAnEnemy(simulation, unit, combatant))
        {
            return;
        }

        if (now - unit.LastSawEnemyAt > simulation.Config.Combat.Doctrine.Targeting.NewContactAfterSeconds)
        {
            unit.ContactStartedAt = now;
        }

        unit.LastSawEnemyAt = now;
    }

    private static bool SeesAnEnemy(Simulation simulation, Unit unit, Combatant combatant)
    {
        if (!simulation.Config.Combat.Observation.IsOff)
        {
            return unit.Spotted.Count > 0;
        }

        foreach (var other in simulation.Units)
        {
            if (other.Combatant is { } enemy && enemy.Side != combatant.Side && other.Health != Health.OutOfAction &&
                CombatQueries.Sees(simulation, unit, other))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What a shooter fires at: a unit in a fire mode, or, with no target, its cover fire (backlog 0016).</summary>
    private readonly record struct Choice(Unit? Target, FireMode Mode)
    {
        public static Choice Cover => new(null, FireMode.Snap);
    }

    private static Choice? ChooseTarget(Simulation simulation, Unit shooter, Combatant combatant)
    {
        if (shooter.CurrentOrder is FireAt order)
        {
            var ordered = simulation.GetUnit(order.TargetId);
            if (Engageable(simulation, shooter, ordered))
            {
                return new Choice(ordered, ModeFor(simulation, shooter, ordered, FireMode.Aimed));
            }

            // Doctrine: the duty to return fire may beat an order whose target cannot be engaged now.
            return CombatQueries.RulesOf(simulation, shooter) != RulesOfEngagement.HoldFire && simulation.Config.Combat.Doctrine.ReturnFireOverridesFireAt
                ? Attacker(simulation, shooter, CombatQueries.Attackers(simulation, shooter), FireMode.Aimed)
                : null;
        }

        // A squad reconnoitring gives itself away to nobody, but fired on it always returns fire, at the least to break
        // contact, whatever its rules of engagement (backlog 0006 A2d, RC2, Q12).
        var quiet = simulation.SquadOf(shooter.Id) is { Quiet: true };
        if (CombatQueries.RulesOf(simulation, shooter) == RulesOfEngagement.HoldFire && !quiet)
        {
            return null;
        }

        if (shooter.Drill is { } drill)
        {
            return ChooseInDrill(simulation, shooter, combatant, drill);
        }

        return AttackerOrFree(simulation, shooter, combatant, CombatQueries.Attackers(simulation, shooter), quiet);
    }

    /// <summary>
    /// The shooter's attacker (the duty to return fire, in any fire area), else its free fire, which a
    /// <paramref name="quiet"/> squad does not give. An attacker worth only deterrent fire comes after an enemy worth more, so
    /// a far attacker does not keep the shooter from a near enemy (backlog 0029), but never after cover fire (0016 CF2).
    /// </summary>
    private static Choice? AttackerOrFree(Simulation simulation, Unit shooter, Combatant combatant, IReadOnlyList<Unit> attackers, bool quiet)
    {
        var attacker = Attacker(simulation, shooter, attackers, FireMode.Aimed);
        if (quiet || (attacker is { Target: { } answered } && WorthMoreThanDeterring(simulation, shooter, answered)))
        {
            return attacker;
        }

        var free = Free(simulation, shooter, combatant);
        return attacker is null || (free is { Target: { } other } && WorthMoreThanDeterring(simulation, shooter, other)) ? free : attacker;
    }

    /// <summary>
    /// The share of its weapon's rate the shooter fires at <paramref name="target"/> at (backlog 0029, FD1,
    /// <see cref="Command.TargetScoringRules.RateShare"/>).
    /// </summary>
    private static double RateShare(Simulation simulation, Unit shooter, Unit target)
    {
        var targeting = simulation.Config.Combat.Doctrine.Targeting;
        return targeting.SlowFireShare is <= 0 or >= 1
            ? 1 // the full rate at any enemy: no sight line needed
            : targeting.RateShare(
                CombatQueries.OpenHitChance(simulation, shooter, target), CombatQueries.Exposure(simulation, shooter, target),
                shooter.Position.Xy.DistanceTo(target.Position.Xy));
    }

    /// <summary>True if <paramref name="target"/> is worth more than deterrent fire (backlog 0029).</summary>
    private static bool WorthMoreThanDeterring(Simulation simulation, Unit shooter, Unit target) =>
        RateShare(simulation, shooter, target) >= simulation.Config.Combat.Doctrine.Targeting.OpenFireShare - Tolerance.Epsilon;

    /// <summary>
    /// True if <paramref name="target"/> is near enough to open fire at before the fire fight (backlog 0029, FD4): an enemy
    /// standing in the open there would be worth more than deterrent fire. Its posture, a pit or the forest do not count: they
    /// thin out the fire, but only distance holds it back.
    /// </summary>
    private static bool InOpeningRange(Simulation simulation, Unit shooter, Unit target)
    {
        var targeting = simulation.Config.Combat.Doctrine.Targeting;
        var chance = CombatQueries.OpenHitChance(simulation, shooter, target);
        return targeting.RateShare(chance, exposure: 1, shooter.Position.Xy.DistanceTo(target.Position.Xy)) >= targeting.OpenFireShare - Tolerance.Epsilon;
    }

    /// <summary>
    /// How much a shot at <paramref name="target"/> is worth to the shooter among others, given its <paramref name="score"/>:
    /// the score times how densely it would fire at it (backlog 0029), so it does not wait long for a shot at an enemy
    /// behind trees or in a pit while it sees a better one. Null if the score is under <paramref name="threshold"/>, or if
    /// the enemy is too far off to open fire at and the fire fight has not begun (<paramref name="fighting"/>).
    /// </summary>
    private static double? Worth(Simulation simulation, Unit shooter, Unit target, double? score, double threshold, bool fighting) =>
        score is { } value && value >= threshold - Tolerance.Epsilon && (fighting || InOpeningRange(simulation, shooter, target))
            ? value * RateShare(simulation, shooter, target)
            : null;

    /// <summary>
    /// True once the shooter's fire fight has begun (backlog 0029, FD3 and FD4): it or a member of its squad has fired or been
    /// fired on within <see cref="Command.TargetScoringRules.NewContactAfterSeconds"/>.
    /// </summary>
    private static bool InFireFight(Simulation simulation, Unit shooter)
    {
        var since = simulation.TimeSeconds - simulation.Config.Combat.Doctrine.Targeting.NewContactAfterSeconds;
        bool Fought(Unit unit) => Math.Max(unit.LastShotAt, unit.UnderFireAt) >= since;
        return Fought(shooter) ||
            (simulation.SquadOf(shooter.Id) is { } squad && squad.Members.Any(m => Fought(simulation.GetUnit(m.UnitId))));
    }

    /// <summary>
    /// When the shooter's next shot at <paramref name="target"/> is due (backlog 0029): the wait at its weapon's own rate over
    /// its <see cref="RateShare"/>. It is judged anew each tick, so a near enemy that turns up does not wait for the slow
    /// fire at a far one. At the weapon's own rate: a target it is ordered to fire at (FD5) and the drill's few snap shots.
    /// </summary>
    private static double Due(Simulation simulation, Unit shooter, Unit target)
    {
        var fullRate = (shooter.CurrentOrder is FireAt order && order.TargetId == target.Id) ||
            (shooter.Drill is not null && shooter.DrillStage == ContactDrillStage.SnapShots);
        return fullRate
            ? shooter.NextShotTime
            : Math.Max(shooter.NextShotTime, shooter.LastShotDue + (shooter.LastShotInterval / RateShare(simulation, shooter, target)));
    }

    /// <summary>
    /// Fire without a target of its own: a machine gunner covering another team's bound gives its cover fire instead of its
    /// free fire (backlog 0016, CF1), but none after a squad cease fire; otherwise <see cref="FreeTarget"/>.
    /// </summary>
    private static Choice? Free(Simulation simulation, Unit shooter, Combatant combatant) =>
        shooter.CeasedFire ? null
        : CoverFiring.Task(simulation, shooter) is not null ? Choice.Cover
        : FreeTarget(simulation, shooter, combatant);

    /// <summary>
    /// What a fighter fires at besides its attackers (backlog 0004 S5b, 0024): nothing after a squad cease fire; with a fire
    /// area, under free fire or in contact, the spotted enemy of the best score (<see cref="Score"/>), one in the fire area
    /// scoring <see cref="Command.TargetScoringRules.FireAreaBonus"/> times as much; a machine gunner also scores the known
    /// enemies in its fire area it has not spotted, with snap fire. Of those that score enough, the one worth most
    /// (<see cref="Worth"/>, backlog 0029).
    /// </summary>
    private static Choice? FreeTarget(Simulation simulation, Unit shooter, Combatant combatant)
    {
        if (shooter.CeasedFire)
        {
            return null;
        }

        var area = shooter.FireArea;
        var spotted = area is not null || CombatQueries.RulesOf(simulation, shooter) == RulesOfEngagement.FreeFire ||
            InContact(simulation, shooter);
        var gunner = area is not null && IsMachineGunner(simulation, shooter);
        if (!spotted && !gunner)
        {
            return null;
        }

        var here = shooter.Position.Xy;
        var threshold = simulation.Config.Combat.Doctrine.Targeting.Threshold;
        var fighting = InFireFight(simulation, shooter);
        Unit? best = null;
        var bestSnap = false;
        var bestWorth = 0.0;
        foreach (var u in simulation.Units)
        {
            // A spotted enemy, or for a machine gunner a known one in its fire area it has not spotted (snap fire).
            var aimed = spotted && CanEngage(simulation, shooter, u);
            var snap = !aimed && gunner && shooter.Belief.ByEnemy.GetValueOrDefault(u.Id) is { } known &&
                area!.Covers(known.Position - here) && InRangeEnemy(shooter, u);
            if ((aimed || snap) &&
                Score(simulation, shooter, combatant, u, snap || (area?.Covers(u.Position.Xy - here) ?? false)) is var score &&
                Worth(simulation, shooter, u, score, threshold, fighting) is { } worth && Better(worth, u, bestWorth, best))
            {
                (best, bestSnap, bestWorth) = (u, snap, worth);
            }
        }

        // The fire mode only for the target chosen: a target seen only by its flash gets snap shots.
        return best is null ? null : new Choice(best, bestSnap ? FireMode.Snap : ModeFor(simulation, shooter, best, FireMode.Aimed));
    }

    /// <summary>
    /// True for a squad member under return fire in contact (backlog 0004 S5b): it knows of an enemy, or its squad is halted
    /// on one; it then fires at the first enemy it spots. Not with <see cref="ObservationRules.Off"/>.
    /// </summary>
    private static bool InContact(Simulation simulation, Unit unit) =>
        !simulation.Config.Combat.Observation.IsOff && simulation.SquadOf(unit.Id) is { } squad &&
        (unit.Belief.Count > 0 || squad.IsHalted);

    internal static bool IsMachineGunner(Simulation simulation, Unit unit) =>
        simulation.SquadOf(unit.Id) is { } squad && squad.Member(unit.Id).Role == Squads.SquadRole.MachineGunner;

    /// <summary>
    /// A known enemy the machine gun can put suppressive fire on: in action, in range, in sight, no living own fighter on
    /// the line of fire (a friendly factor above 0, backlog 0024).
    /// </summary>
    internal static bool Suppressible(Simulation simulation, Unit shooter, Unit target) =>
        InRangeEnemy(shooter, target) &&
        CombatQueries.FriendlyFactor(simulation, shooter, target) > 0 &&
        CombatQueries.Sees(simulation, shooter, target);

    /// <summary>An enemy of the shooter in action and within its weapon's range.</summary>
    private static bool InRangeEnemy(Unit shooter, Unit target) =>
        target.Combatant is { } other && other.Side != shooter.Combatant!.Side && target.Health != Health.OutOfAction &&
        shooter.EyePosition.DistanceTo(target.AimPoint) <= shooter.Combatant.Weapon.MaxRangeMeters;

    private static Choice? ChooseInDrill(Simulation simulation, Unit shooter, Combatant combatant, ContactDrill drill)
    {
        var attackers = CombatQueries.Attackers(simulation, shooter);
        switch (shooter.DrillStage)
        {
            case ContactDrillStage.SnapShots:
                var reaction = simulation.Config.Combat.Suppression.For(combatant.Experience).ReactionSeconds;
                if (drill.SnapShotsFired >= simulation.Config.Combat.Doctrine.Drill.SnapShots ||
                    simulation.TimeSeconds < drill.StartedAt + reaction - CombatQueries.TimeEpsilon)
                {
                    return null;
                }

                return Attacker(simulation, shooter, attackers, FireMode.Snap);
            case ContactDrillStage.ReturningFire:
                return AttackerOrFree(simulation, shooter, combatant, attackers, quiet: false);
            default:
                return null; // moving to cover or to a firing position: no fire on the way
        }
    }

    /// <summary>A target seen only by its muzzle flash gets snap shots, never aimed ones.</summary>
    internal static FireMode ModeFor(Simulation simulation, Unit shooter, Unit target, FireMode wanted) =>
        CombatQueries.Observation(simulation, shooter, target) == ObservationQuality.MuzzleFlash ? FireMode.Snap : wanted;

    /// <summary>
    /// The attacker the shooter answers (the duty to return fire, backlog 0003, scored since 0024 D2): of the attackers it
    /// may fire at (<see cref="CanEngage"/>) whose <see cref="Score"/> reaches the return-fire bar
    /// (<see cref="Command.TargetScoringRules.ReturnFireThreshold"/>), the one worth most (<see cref="Worth"/>), in
    /// <paramref name="wanted"/> fire mode (snap if seen only by its flash). Null if none does: the last rounds are kept for
    /// close enemies.
    /// </summary>
    private static Choice? Attacker(Simulation simulation, Unit shooter, IEnumerable<Unit> attackers, FireMode wanted)
    {
        var combatant = shooter.Combatant!;
        var here = shooter.Position.Xy;
        var threshold = simulation.Config.Combat.Doctrine.Targeting.ReturnFireThreshold;
        var fighting = InFireFight(simulation, shooter);
        Unit? best = null;
        var bestWorth = 0.0;
        foreach (var u in attackers)
        {
            if (CanEngage(simulation, shooter, u) &&
                Score(simulation, shooter, combatant, u, shooter.FireArea?.Covers(u.Position.Xy - here) ?? false) is var score &&
                Worth(simulation, shooter, u, score, threshold, fighting) is { } worth && Better(worth, u, bestWorth, best))
            {
                (best, bestWorth) = (u, worth);
            }
        }

        return best is null ? null : new Choice(best, ModeFor(simulation, shooter, best, wanted));
    }

    /// <summary>A higher worth wins; of equal ones, the lower id (ordinal), so the choice never depends on list order.</summary>
    private static bool Better(double worth, Unit unit, double bestWorth, Unit? best) =>
        best is null || worth > bestWorth || (worth == bestWorth && string.CompareOrdinal(unit.Id, best.Id) < 0);

    /// <summary>
    /// The score of a shot at <paramref name="target"/> without an order (backlog 0024, <see cref="Command.TargetScoringRules"/>):
    /// hit chance × closeness × ammunition × friendly factor × sector bonus. Null if a living own fighter blocks the line
    /// of fire or the shooter does not see the target. The friendly factor comes first: it is far cheaper than a sight line.
    /// </summary>
    internal static double? Score(Simulation simulation, Unit shooter, Combatant combatant, Unit target, bool inFireArea)
    {
        var rules = simulation.Config.Combat.Doctrine.Targeting;
        var friendly = CombatQueries.FriendlyFactor(simulation, shooter, target);
        if (friendly <= 0 || !CombatQueries.Sees(simulation, shooter, target))
        {
            return null;
        }

        var distance = shooter.EyePosition.DistanceTo(target.AimPoint);
        var hit = CombatQueries.JudgedHitChance(simulation, shooter, combatant, target);
        var closeness = rules.ClosenessMeters / Math.Max(distance, rules.MinDistanceMeters);
        var ammunition = rules.Ammunition(distance, shooter.RoundsLeft, combatant.Weapon.Rounds);
        return hit * closeness * ammunition * friendly * (inFireArea ? rules.FireAreaBonus : 1);
    }

    /// <summary>An enemy the shooter may fire at, its line of fire aside: in action, spotted by it, in range.</summary>
    internal static bool CanEngage(Simulation simulation, Unit shooter, Unit target) =>
        target != shooter && target.Combatant is { } other && other.Side != shooter.Combatant!.Side &&
        target.Health != Health.OutOfAction &&
        CombatQueries.HasSpotted(simulation, shooter, target) &&
        shooter.EyePosition.DistanceTo(target.AimPoint) <= shooter.Combatant.Weapon.MaxRangeMeters;

    /// <summary>
    /// An enemy the shooter may fire at on a <see cref="FireAt"/> order (not scored): in action, spotted by it, in range, no
    /// living own fighter blocking its line of fire (a friendly factor above 0, backlog 0024 D3), in sight.
    /// </summary>
    internal static bool Engageable(Simulation simulation, Unit shooter, Unit target) =>
        CanEngage(simulation, shooter, target) &&
        CombatQueries.FriendlyFactor(simulation, shooter, target) > 0 &&
        CombatQueries.Sees(simulation, shooter, target); // the line of fire first: it is far cheaper than a sight line

    /// <summary>
    /// Fires a shot or burst that was <paramref name="due"/> then at <paramref name="target"/>: rounds, schedule, flash, the
    /// hit draw, heard, and the pressure. <paramref name="coverFactor"/>: as in <see cref="Spend"/>.
    /// </summary>
    internal static void Fire(
        Simulation simulation, Unit shooter, Combatant combatant, Unit target, FireMode mode, double now, double due, double coverFactor = 1)
    {
        var rules = simulation.Config.Combat;
        var weapon = combatant.Weapon;
        var rounds = Spend(simulation, shooter, combatant, mode, now, due, coverFactor);
        if (shooter.Drill is { } drill && shooter.DrillStage == ContactDrillStage.SnapShots)
        {
            drill.SnapShotsFired++;
        }

        var sight = CombatQueries.Sight(simulation, shooter, target);
        var observation = sight.IsVisible(rules) ? ObservationQuality.Seen : ObservationQuality.MuzzleFlash;
        var distance = shooter.EyePosition.DistanceTo(target.AimPoint);
        var probability = CombatQueries.HitProbability(simulation, shooter, combatant, target, sight, mode);
        var hit = HitModel.Roll(simulation.RandomFor(shooter.Id, RandomPurpose.Fire), HitModel.BurstProbability(probability, rounds));
        simulation.Log(new ShotFired(now, shooter.Id, target.Id, hit, mode, rounds));
        Heard(simulation, shooter, combatant, weapon, now);

        // Fire pressure: on the target at the round's miss distance, on everyone else at their distance from its path.
        var miss = SuppressionModel.MissDistance(rules, distance, mode, combatant.Experience, observation);
        var targetPressure = rounds * SuppressionModel.RoundPressure(weapon, rules, miss, sight.Transmission, target.Posture);
        PassBystanders(simulation, shooter, target, weapon, rounds, miss, now);

        if (hit)
        {
            Hit(simulation, target, rules, now);
        }

        if (target.Health != Health.OutOfAction)
        {
            CombatQueries.AddPressure(simulation, target, targetPressure);
            UnderFire(simulation, target, shooter, now);
        }

        CombatQueries.UpdateActivity(target);
    }

    /// <summary>
    /// The rounds of a shot or burst: taken from the shooter's rounds, down to the last one (no fixed reserve since backlog
    /// 0024), its next shot scheduled from when this one was <paramref name="due"/> and its muzzle flash shown. After a burst
    /// of cover fire the next shot waits <paramref name="coverFactor"/> times as long (<see cref="CoverFactor"/>); how much
    /// longer a shot at an enemy waits is judged when it is chosen (<see cref="Due"/>). Returns how many.
    /// </summary>
    internal static int Spend(
        Simulation simulation, Unit shooter, Combatant combatant, FireMode mode, double now, double due, double coverFactor)
    {
        var weapon = combatant.Weapon;
        var rounds = Math.Min(weapon.RoundsPerBurst, shooter.RoundsLeft);
        shooter.RoundsLeft -= rounds;
        shooter.LastShotDue = now - due < simulation.Config.TickSeconds - CombatQueries.TimeEpsilon
            ? due // on schedule: the next shot counts from when this one was due
            : now; // the first shot, or fire resumed after a pause: no catch-up
        shooter.LastShotInterval = Interval(simulation, shooter, weapon, mode);
        shooter.NextShotTime = shooter.LastShotDue + (shooter.LastShotInterval * coverFactor);
        shooter.FlashUntil = now + weapon.FlashSeconds;
        shooter.LastShotAt = now; // a soldier that fired is still fighting: it does not dig for a while (backlog 0014)
        return rounds;
    }

    /// <summary>
    /// How much longer the next shot waits after a burst of cover fire at a point <paramref name="aimMeters"/> away
    /// (<see cref="Command.TargetScoringRules.CoverIntervalFactor"/>).
    /// </summary>
    internal static double CoverFactor(Simulation simulation, Unit shooter, double now, double aimMeters) =>
        simulation.Config.Combat.Doctrine.Targeting.CoverIntervalFactor(now, shooter.ContactStartedAt, aimMeters);

    /// <summary>
    /// Seconds to the next shot: the weapon's for the fire mode; with cover fire on (backlog 0016, CF8), a squad's machine
    /// gunner without an order and past the drill's snap shots waits at least the cover rate while another team of its
    /// squad bounds, and the sustained rate otherwise.
    /// </summary>
    private static double Interval(Simulation simulation, Unit shooter, WeaponProfile weapon, FireMode mode)
    {
        var own = mode == FireMode.Snap ? weapon.SnapSecondsPerShot : weapon.SecondsPerShot;
        if (simulation.Config.SquadDoctrine.CoverFire is not { } cover || shooter.CurrentOrder is FireAt ||
            (shooter.Drill is not null && shooter.DrillStage == ContactDrillStage.SnapShots) || !IsMachineGunner(simulation, shooter))
        {
            return own;
        }

        return Math.Max(own, CoverFiring.AnotherTeamBounds(simulation, shooter) ? cover.CoverSecondsPerBurst : cover.SustainedSecondsPerBurst);
    }

    /// <summary>Rounds passing farther than this from an agent add too little pressure to count.</summary>
    internal static double PressureCutoff(CombatRules rules) =>
        Math.Max(rules.Suppression.UnderFireMeters, PressureCutoffRadii * rules.Suppression.CrackRadiusMeters);

    /// <summary>Everyone in action within the weapon's sound range hears the shot; an enemy heavy machine gun is recognised.</summary>
    internal static void Heard(Simulation simulation, Unit shooter, Combatant combatant, WeaponProfile weapon, double now)
    {
        foreach (var listener in simulation.Units)
        {
            if (listener != shooter && listener.Combatant is not null && listener.Health != Health.OutOfAction &&
                listener.Position.Xy.DistanceTo(shooter.Position.Xy) <= weapon.SoundRangeMeters)
            {
                simulation.Log(new ShotHeard(now, listener.Id, shooter.Id, shooter.Position.Xy, weapon.Class));
                if (weapon.Class == WeaponClass.HeavyMachineGun && listener.Combatant.Side != combatant.Side)
                {
                    listener.KnowsHeavyMachineGun = true; // an enemy's, recognised by the sound (backlog 0004 S5a2)
                }
            }
        }
    }

    private static void PassBystanders(Simulation simulation, Unit shooter, Unit target, WeaponProfile weapon, int rounds, double miss, double now)
    {
        var rules = simulation.Config.Combat;
        var cutoff = PressureCutoff(rules);
        foreach (var other in simulation.Units)
        {
            // Own rounds have no effect (decision of 2026-11-17).
            if (other == shooter || other == target || other.Combatant is not { } combatant ||
                combatant.Side == shooter.Combatant!.Side || other.Health == Health.OutOfAction ||
                SuppressionModel.MissDistanceBeside(shooter.Position.Xy, target.Position.Xy, other.Position.Xy, miss,
                    weapon.MaxRangeMeters) is not { } passing || passing > cutoff)
            {
                continue;
            }

            var line = CombatQueries.Sight(simulation, shooter, other);
            if (!line.Clear)
            {
                continue; // ground or a building between: the rounds do not reach it
            }

            CombatQueries.AddPressure(simulation, other,
                rounds * SuppressionModel.RoundPressure(weapon, rules, passing, line.Transmission, other.Posture));
            if (passing <= rules.Suppression.UnderFireMeters)
            {
                UnderFire(simulation, other, shooter, now);
            }

            CombatQueries.UpdateActivity(other);
        }
    }

    /// <summary>
    /// The agent is under fire: it places the shooter as the fire tells it (backlog 0015 B3), and the shooter becomes an
    /// attacker (the duty to return fire). Fire from an attacker not yet
    /// answered by a drill or an order may start the drill; so a leader's order given under fire stands.
    /// </summary>
    internal static void UnderFire(Simulation simulation, Unit agent, Unit shooter, double now)
    {
        ContactAgeing.FiredUpon(simulation, agent, shooter);
        agent.UnderFireAt = now;
        if (!agent.Attackers.Contains(shooter.Id))
        {
            agent.Attackers.Add(shooter.Id);
        }

        if (!agent.KnownAttackers.Contains(shooter.Id))
        {
            ContactDrillSystem.Start(simulation, agent, now);
        }
    }

    /// <summary>A hit: the first pins the target, a second puts it out of action.</summary>
    internal static void Hit(Simulation simulation, Unit target, CombatRules rules, double now)
    {
        if (target.Health == Health.Unhurt)
        {
            target.Health = Health.Pinned;
            target.PinnedUntil = now + rules.PinnedSeconds;
        }
        else
        {
            target.Health = Health.OutOfAction;
            target.CurrentOrder = null;
            target.CorridorProgress = null;
            target.Velocity = Vec3.Zero;
            target.SuppressionPressure = 0;
            target.IsHeavilySuppressed = false;
            if (target.IsSuppressed)
            {
                target.IsSuppressed = false;
                simulation.Log(new SuppressionEnded(now, target.Id));
            }

            ContactDrillSystem.End(simulation, target);
        }

        simulation.Log(new HealthChanged(now, target.Id, target.Health));
        simulation.Log(new CasualtyOccurred(now, target.Id, target.Position.Xy, target.Health));
        CombatQueries.ForceProne(simulation, target);
    }
}

/// <summary>Combat helpers shared by the combat systems and <see cref="Simulation.CanSee"/>.</summary>
internal static class CombatQueries
{
    /// <summary>Tolerance when comparing simulated times computed in different ways.</summary>
    public const double TimeEpsilon = Tolerance.Epsilon;

    /// <summary>
    /// The rules of engagement <paramref name="unit"/> fights by: its own, except that a member of a squad fired on while
    /// reconnoitring returns fire even if told to hold it (backlog 0006 A2d, RC2b, Q12). Null for a non-combatant.
    /// </summary>
    public static RulesOfEngagement? RulesOf(Simulation simulation, Unit unit) =>
        unit.Combatant?.Rules is RulesOfEngagement.HoldFire && simulation.SquadOf(unit.Id) is { FiredOn: true }
            ? RulesOfEngagement.ReturnFire
            : unit.Combatant?.Rules;

    private static readonly UnitActivity[] CombatActivities =
        [UnitActivity.Suppressed, UnitActivity.Pinned, UnitActivity.OutOfAction, UnitActivity.ChangingPosture];

    /// <summary>
    /// The chance that a round <paramref name="shooter"/> fires at <paramref name="target"/> along <paramref name="sight"/>
    /// hits (backlog 0002), with the shooter's state and the target's posture and pit (backlog 0014). A pit protects a
    /// target standing still in it, whatever else it does: idle, firing, suppressed, pinned or changing posture. A target
    /// on the move through a pit is hit as in the open (review of PR #73).
    /// </summary>
    public static double HitProbability(Simulation simulation, Unit shooter, Combatant combatant, Unit target, SightLine sight, FireMode mode) =>
        HitModel.Probability(
            combatant.Weapon, simulation.Config.Combat, shooter.EyePosition.DistanceTo(target.AimPoint), sight.Transmission,
            target.Posture, shooter.IsSuppressed, shooter.Health == Health.Wounded, combatant.Experience, mode,
            target.Velocity == Vec3.Zero && simulation.PitAt(target.Position.Xy) is { } pit ? pit.Protection : 0);

    /// <summary>
    /// The chance to hit <paramref name="target"/> from where the shooter is if it stood in the open (backlog 0029, FD1): of an
    /// aimed shot relative to a point-blank one, by range only. The shooter's own state does not count: a suppressed soldier
    /// hits less, but does not judge its enemy farther off.
    /// </summary>
    public static double OpenHitChance(Simulation simulation, Unit shooter, Unit target) =>
        HitModel.RelativeProbability(
            shooter.Combatant!.Weapon, simulation.Config.Combat, shooter.EyePosition.DistanceTo(target.AimPoint), Posture.Standing,
            shooterSuppressed: false, shooterWounded: false, Experience.Regular, FireMode.Aimed, targetPitProtection: 0);

    /// <summary>
    /// The share of <see cref="OpenHitChance"/> that the target's posture and pit and the forest on the sight line leave
    /// (backlog 0029, FD1): 1 for one standing in the open.
    /// </summary>
    public static double Exposure(Simulation simulation, Unit shooter, Unit target)
    {
        var protection = target.Velocity == Vec3.Zero && simulation.PitAt(target.Position.Xy) is { } pit ? pit.Protection : 0;
        return Sight(simulation, shooter, target).Transmission *
            Math.Min(simulation.Config.Combat.For(target.Posture).SizeFactor, 1 - protection);
    }

    /// <summary>
    /// The hit chance a fighter judges a shot at <paramref name="target"/> to have when it scores targets (backlog 0024):
    /// <see cref="HitProbability"/> of an aimed shot relative to a point-blank shot of its weapon, that is without the
    /// weapon's chance at zero range. The fire mode it will fire in (snap at a target seen only by its flash) does not
    /// count: it weighs the target, not the shot.
    /// </summary>
    public static double JudgedHitChance(Simulation simulation, Unit shooter, Combatant combatant, Unit target) =>
        HitModel.RelativeProbability(
            combatant.Weapon, simulation.Config.Combat, shooter.EyePosition.DistanceTo(target.AimPoint), target.Posture, shooter.IsSuppressed, shooter.Health == Health.Wounded, combatant.Experience, FireMode.Aimed,
            target.Velocity == Vec3.Zero && simulation.PitAt(target.Position.Xy) is { } pit ? pit.Protection : 0);

    /// <summary>
    /// How much living own fighters let <paramref name="shooter"/> fire at <paramref name="target"/> (backlog 0024, D3):
    /// <see cref="FriendlyFactor(Simulation, Unit, Vec2)"/> towards the target's position.
    /// </summary>
    public static double FriendlyFactor(Simulation simulation, Unit shooter, Unit target) =>
        FriendlyFactor(simulation, shooter, target.Position.Xy);

    /// <summary>
    /// How much living own fighters let <paramref name="shooter"/> fire towards <paramref name="target"/> (backlog 0024,
    /// D3): of the living fighters of its side in front of it within its weapon's range, the one nearest the line of fire
    /// counts (<see cref="Command.TargetScoringRules.Friendly(double)"/>): 0 less than
    /// <see cref="Command.TargetScoringRules.FriendlyBlockMeters"/> to the side, rising linearly to 1 at
    /// <see cref="Command.TargetScoringRules.ClearSidewaysMeters"/> or more. 1 with none, and for a target closer than
    /// <see cref="Command.TargetScoringRules.CloseEnemyMeters"/>. Fallen fighters never count.
    /// </summary>
    public static double FriendlyFactor(Simulation simulation, Unit shooter, Vec2 target)
    {
        var rules = simulation.Config.Combat.Doctrine.Targeting;
        var from = shooter.Position.Xy;
        var aim = target - from;
        var distance = aim.Length;
        if (distance < rules.CloseEnemyMeters || shooter.Combatant is not { } combatant)
        {
            return 1;
        }

        var direction = aim * (1 / distance);
        var factor = 1.0;
        foreach (var other in simulation.Units)
        {
            if (other == shooter || other.Combatant?.Side != combatant.Side || other.Health == Health.OutOfAction)
            {
                continue;
            }

            factor = Math.Min(factor, rules.Friendly(direction, other.Position.Xy - from, combatant.Weapon.MaxRangeMeters));
            if (factor <= 0)
            {
                return 0;
            }
        }

        return factor;
    }

    /// <summary>The sight line from the observer's eye to the target's aim point (reused while neither end moves).</summary>
    public static SightLine Sight(Simulation simulation, Unit observer, Unit target) =>
        simulation.Terrain is IWorldQuery world
            ? simulation.SightLines.Between(world, observer, target, simulation.Config.Combat)
            : new SightLine(false, 0);

    /// <summary>
    /// True if the shooter has spotted the target itself (backlog 0004 S5a1), the only enemies it fires at; always true
    /// while spotting is off (<see cref="ObservationRules.Off"/>).
    /// </summary>
    public static bool HasSpotted(Simulation simulation, Unit shooter, Unit target) =>
        simulation.Config.Combat.Observation.IsOff || shooter.Spotted.Contains(target.Id);

    /// <summary>
    /// True if the agent knows of the enemy (backlog 0004 S5a1): spotted or reported; while spotting is off, if it sees it.
    /// </summary>
    public static bool Knows(Simulation simulation, Unit agent, Unit enemy) =>
        simulation.Config.Combat.Observation.IsOff ? Sees(simulation, agent, enemy) : agent.Belief.ByEnemy.ContainsKey(enemy.Id);

    /// <summary>True if the observer sees the target, counting the target's muzzle flash.</summary>
    public static bool Sees(Simulation simulation, Unit observer, Unit target) =>
        Sight(simulation, observer, target).IsVisible(
            simulation.Config.Combat, muzzleFlash: simulation.TimeSeconds < target.FlashUntil - TimeEpsilon);

    /// <summary>How well the observer sees the target: <see cref="ObservationQuality.MuzzleFlash"/> if only by its flash.</summary>
    public static ObservationQuality Observation(Simulation simulation, Unit observer, Unit target) =>
        Sight(simulation, observer, target).IsVisible(simulation.Config.Combat) ? ObservationQuality.Seen : ObservationQuality.MuzzleFlash;

    /// <summary>The agents that have shot at the unit and are not out of action, in the order they first did.</summary>
    public static List<Unit> Attackers(Simulation simulation, Unit unit) =>
        unit.Attackers.Select(simulation.GetUnit).Where(u => u.Health != Health.OutOfAction).ToList();

    /// <summary>
    /// True if no other agent of the shooter's side is in its fire sector from <paramref name="from"/> towards
    /// <paramref name="target"/>: within the doctrine's half angle of that direction, in front of it, within the weapon's
    /// range (backlog 0003). Exactly at the half angle counts as outside. Since backlog 0024 only the searches for cover,
    /// firing positions and a cover-fire place, and cover fire's check of its aim points, use it; shots at an enemy use
    /// <see cref="FriendlyFactor(Simulation, Unit, Unit)"/>.
    /// </summary>
    public static bool SectorClear(Simulation simulation, Unit shooter, Vec2 from, Vec2 target)
    {
        var aim = target - from;
        if (aim.Length == 0 || shooter.Combatant is not { } combatant)
        {
            return true;
        }

        var direction = aim.Normalized();
        var limit = Math.Cos(simulation.Config.Combat.Doctrine.Drill.FireSectorHalfAngleDegrees * Math.PI / 180);
        foreach (var other in simulation.Units)
        {
            if (other == shooter || other.Combatant?.Side != combatant.Side)
            {
                continue;
            }

            var toOther = other.Position.Xy - from;
            var length = toOther.Length;
            if (length > 0 && length <= combatant.Weapon.MaxRangeMeters && direction.Dot(toOther * (1 / length)) > limit)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Adds fire pressure to the agent. It is suppressed (and goes prone) when the pressure reaches its threshold τ, and
    /// heavily suppressed from the heavy factor times τ; each change is logged as <see cref="SuppressionStarted"/>.
    /// </summary>
    public static void AddPressure(Simulation simulation, Unit agent, double pressure)
    {
        if (pressure <= 0 || agent.CombatRules is not { } rules || agent.Combatant is not { } combatant)
        {
            return;
        }

        agent.SuppressionPressure += pressure;
        var threshold = rules.Suppression.For(combatant.Experience).SuppressionThreshold;
        var heavy = agent.SuppressionPressure >= rules.Suppression.HeavyFactor * threshold;
        if (!agent.IsSuppressed && agent.SuppressionPressure >= threshold)
        {
            agent.IsSuppressed = true;
            agent.IsHeavilySuppressed = heavy;
            simulation.Log(new SuppressionStarted(simulation.TimeSeconds, agent.Id, heavy));
            ForceProne(simulation, agent);
        }
        else if (agent.IsSuppressed && heavy && !agent.IsHeavilySuppressed)
        {
            agent.IsHeavilySuppressed = true;
            simulation.Log(new SuppressionStarted(simulation.TimeSeconds, agent.Id, Heavy: true));
        }
    }

    /// <summary>True while the agent is suppressed below the light factor times its threshold: in the drill it may crawl.</summary>
    public static bool IsLightlySuppressed(Simulation simulation, Unit agent) =>
        agent.IsSuppressed && !agent.IsHeavilySuppressed && agent.Combatant is { } combatant &&
        agent.SuppressionPressure < simulation.Config.Combat.Suppression.LightFactor *
            simulation.Config.Combat.Suppression.For(combatant.Experience).SuppressionThreshold;

    /// <summary>
    /// Sets what the unit is doing for its order. While a combat state shows instead, the activity is remembered and
    /// shown when the combat state ends.
    /// </summary>
    public static void SetActivity(Unit unit, UnitActivity activity)
    {
        if (CombatActivities.Contains(unit.Activity))
        {
            unit.ActivityBeforeCombat = activity;
        }
        else
        {
            unit.Activity = activity;
        }
    }

    /// <summary>
    /// Ends the unit's current order: it stops (zero velocity) and is idle, or returns to idle once a combat state
    /// (suppressed, pinned, changing posture) ends.
    /// </summary>
    public static void EndOrder(Unit unit)
    {
        unit.CurrentOrder = null;
        unit.Velocity = Vec3.Zero;
        if (CombatActivities.Contains(unit.Activity))
        {
            unit.ActivityBeforeCombat = UnitActivity.Idle;
        }
        else
        {
            unit.Activity = UnitActivity.Idle;
        }
    }

    /// <summary>
    /// Makes <paramref name="posture"/> the unit's goal; <see cref="CombatStatusSystem"/> carries out the change. A change
    /// in progress restarts toward the new posture.
    /// </summary>
    public static void WantPosture(Unit unit, Posture posture)
    {
        if (unit.DesiredPosture != posture)
        {
            unit.DesiredPosture = posture;
            unit.PostureChangeUntil = null;
        }
    }

    /// <summary>Drops the unit prone at once, cancelling any posture change.</summary>
    public static void ForceProne(Simulation simulation, Unit unit)
    {
        unit.PostureChangeUntil = null;
        if (unit.Posture != Posture.Prone)
        {
            unit.Posture = Posture.Prone;
            simulation.Log(new PostureChanged(simulation.TimeSeconds, unit.Id, Posture.Prone));
        }
    }

    /// <summary>Shows the strongest combat state as the activity, and restores the earlier activity when none is left.</summary>
    public static void UpdateActivity(Unit unit)
    {
        UnitActivity? combat = unit.Health switch
        {
            Health.OutOfAction => UnitActivity.OutOfAction,
            Health.Pinned => UnitActivity.Pinned,
            _ when unit.IsSuppressed => UnitActivity.Suppressed,
            _ when unit.PostureChangeUntil is not null => UnitActivity.ChangingPosture,
            Health.Unhurt or Health.Wounded => null,
            _ => null,
        };

        var inCombatActivity = CombatActivities.Contains(unit.Activity);
        if (combat is { } activity)
        {
            if (!inCombatActivity)
            {
                unit.ActivityBeforeCombat = unit.Activity;
            }

            unit.Activity = activity;
            unit.Velocity = Vec3.Zero;
        }
        else if (inCombatActivity)
        {
            unit.Activity = unit.ActivityBeforeCombat;
        }
    }
}
