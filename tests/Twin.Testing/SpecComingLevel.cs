using System.Globalization;
using System.Text.RegularExpressions;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Testing;

/// <summary>
/// Backlog 0006 part A2g, CL1–CL5 (coming level), as the tests use it: the squad leader's <c>Level</c> orders, when they
/// reached a team, the slices of the line, and whether a fighter can fire at the enemy.
/// </summary>
public static partial class SpecComingLevel
{
    /// <summary>
    /// The text a coming-level order starts with. The order is logged as <see cref="CommandIssued"/> with the text
    /// <c>Level &lt;team&gt; (&lt;x&gt;, &lt;y&gt;)</c>, invariant culture, where the point is the middle of the team's slice.
    /// </summary>
    public const string LevelCommand = "Level";

    /// <summary>
    /// A coming-level order (CL1): when, by whom, to which team, the middle of the team's slice, and the logged command.
    /// </summary>
    public sealed record Level(double Time, string LeaderId, string Team, Vec2 Point, CommandIssued Command);

    /// <summary>
    /// A slice of the line (CL2): its middle, the direction the squad faces, and its width across that direction. It
    /// reaches <see cref="SpecAdvance.InLineDepthMeters"/> ahead of and behind its middle.
    /// </summary>
    public sealed record Slice(Vec2 Middle, Vec2 Facing, double WidthMeters)
    {
        /// <summary>How far <paramref name="point"/> lies to the left of the middle, facing the enemy; negative to the right.</summary>
        public double Across(Vec2 point) => SpecDefence.Across(point, Middle, Facing);

        /// <summary>How far <paramref name="point"/> lies ahead of the middle, toward the enemy; negative behind.</summary>
        public double Along(Vec2 point) => SpecDefence.Along(point, Middle, Facing);

        /// <summary>True if <paramref name="point"/> lies in the slice, give or take <paramref name="toleranceMeters"/>.</summary>
        public bool Contains(Vec2 point, double toleranceMeters) =>
            Math.Abs(Across(point)) <= (WidthMeters / 2) + toleranceMeters &&
            Math.Abs(Along(point)) <= SpecAdvance.InLineDepthMeters + toleranceMeters;
    }

    /// <summary>Every coming-level order so far, in order.</summary>
    public static IReadOnlyList<Level> Levels(ScenarioRun sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var levels = new List<Level>();
        foreach (var command in sim.Events.OfType<CommandIssued>())
        {
            if (!command.Command.StartsWith(LevelCommand + " ", StringComparison.Ordinal))
            {
                continue;
            }

            var match = LevelText().Match(command.Command);
            if (!match.Success)
            {
                throw new ScenarioAssertionException($"Level command '{command.Command}' is not 'Level <team> (<x>, <y>)'.");
            }

            var point = new Vec2(
                double.Parse(match.Groups["x"].Value, CultureInfo.InvariantCulture),
                double.Parse(match.Groups["y"].Value, CultureInfo.InvariantCulture));
            levels.Add(new Level(command.Time, command.AgentId, match.Groups["team"].Value, point, command));
        }

        return levels;
    }

    /// <summary>
    /// When <paramref name="level"/> had reached every member of its team in action (CL5: a team's first rush waits for
    /// that): the last <see cref="CommandReceived"/> for it among them. The member that issued it, the squad leader, has it
    /// at once. Null while it has not reached them all.
    /// </summary>
    public static double? ReachedTeamAt(ScenarioRun sim, Level level, string squadId = "r1")
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(level);
        var reached = level.Time;
        foreach (var id in SpecAdvance.TeamMembers(sim, level.Team, squadId))
        {
            if (id == level.LeaderId || sim.Unit(id).Health == Health.OutOfAction)
            {
                continue;
            }

            var received = sim.Events.OfType<CommandReceived>()
                .FirstOrDefault(e => e.AgentId == id && e.CommandId == level.Command.CommandId);
            if (received is null)
            {
                return null;
            }

            reached = Math.Max(reached, received.Time);
        }

        return reached;
    }

    /// <summary>
    /// Where each member of <see cref="SpecSquad.Reference"/> stands in the file it walks in (0004's formation order: the
    /// point team, the command team, the support team, one squad interval apart), with the squad leader at
    /// <paramref name="leader"/> and the file facing <paramref name="forward"/>. For <see cref="Scenario.WithSquadPlaced"/>.
    /// </summary>
    public static Func<SquadMemberSpec, Vec2> InFile(Vec2 leader, Vec2 forward)
    {
        var along = FormationSlots.For(SquadFormation.File, SpecSquad.Reference().Definition, SpecSquad.IntervalMeters)
            .ToDictionary(s => s.UnitId, s => s.Along, StringComparer.Ordinal);
        var ahead = forward.Normalized();
        return member => leader + (ahead * along[member.UnitId]);
    }

    /// <summary>The width of a team's slice (CL2): its members in action times the squad interval.</summary>
    public static double WidthMeters(int members) => members * SpecSquad.IntervalMeters;

    /// <summary>
    /// The slice <paramref name="offset"/> slices to the left of the front team's (negative: to the right), for teams of
    /// <paramref name="members"/> (CL2). The front team's slice is centred on its place, <paramref name="frontPlace"/>, and the
    /// line runs across <paramref name="facing"/> through it.
    /// </summary>
    public static Slice SliceOf(Vec2 frontPlace, Vec2 facing, int offset, int members = 3)
    {
        var width = WidthMeters(members);
        return new Slice(frontPlace + (SpecDefence.Left(facing) * (offset * width)), facing, width);
    }

    /// <summary>
    /// True if <paramref name="unitId"/> can fire at an enemy (CL1, "can fire"): from <paramref name="from"/> (default:
    /// where it stands) in <paramref name="posture"/> (default: the posture it is in), an enemy fighter in action lies within
    /// its weapon's range and in sight, from its eye to the enemy's aim point (terrain and forest, as for spotting), and no
    /// one else of its side stands within its fire sector (<c>ContactDrillRules.FireSectorHalfAngleDegrees</c> to either
    /// side, out to its weapon's range), as 0005's firing positions count it.
    /// </summary>
    public static bool CanFire(ScenarioRun sim, string unitId, Vec2? from = null, Posture? posture = null)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Terrain is not IWorldQuery world)
        {
            throw new ScenarioAssertionException("Checking who can fire needs a world with ground heights.");
        }

        var unit = sim.Unit(unitId);
        if (unit.Combatant is not { } combatant)
        {
            return false;
        }

        var rules = sim.Simulation.Config.Combat;
        var at = from ?? unit.Position.Xy;
        var eye = at.WithZ(world.GroundHeight(at.X, at.Y) + rules.For(posture ?? unit.Posture).EyeHeight);
        var range = combatant.Weapon.MaxRangeMeters;
        var limit = Math.Cos(rules.Doctrine.Drill.FireSectorHalfAngleDegrees * Math.PI / 180);
        var friends = sim.Simulation.Units
            .Where(u => u.Id != unit.Id && u.Combatant?.Side == combatant.Side)
            .Select(u => u.Position.Xy)
            .ToList();
        var enemies = sim.Simulation.Units
            .Where(u => u.Combatant is { } c && c.Side != combatant.Side && u.Health != Health.OutOfAction);
        foreach (var enemy in enemies)
        {
            var target = enemy.Position.Xy;
            var aim = target.WithZ(world.GroundHeight(target.X, target.Y) + rules.For(enemy.Posture).AimHeight);
            if (eye.DistanceTo(aim) > range)
            {
                continue;
            }

            var direction = (target - at).Normalized();
            var sectorClear = friends.All(f =>
            {
                var toFriend = f - at;
                var length = toFriend.Length;
                return length == 0 || length > range || direction.Dot(toFriend * (1 / length)) <= limit;
            });
            if (sectorClear && LineOfSight.Between(world, eye, aim, rules).IsVisible(rules))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True if <paramref name="unitId"/> is ready to fire where it is (AD2): it has stopped, is not changing posture and is
    /// not standing. A member out of action or pinned counts as ready: it does not hold the turns up.
    /// </summary>
    public static bool Ready(ScenarioRun sim, string unitId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var unit = sim.Unit(unitId);
        if (unit.Health is Health.OutOfAction or Health.Pinned)
        {
            return true;
        }

        return unit.Activity is not (UnitActivity.Moving or UnitActivity.MovingToFiringPosition or UnitActivity.ChangingPosture) &&
            unit.Posture != Posture.Standing;
    }

    /// <summary>True if a member of <paramref name="team"/> in squad <paramref name="squadId"/> is on its way somewhere this tick.</summary>
    public static bool Moving(ScenarioRun sim, string team, string squadId = "r1")
    {
        ArgumentNullException.ThrowIfNull(sim);
        return SpecAdvance.TeamMembers(sim, team, squadId)
            .Any(id => sim.Unit(id).Activity is UnitActivity.Moving or UnitActivity.MovingToFiringPosition);
    }

    [GeneratedRegex(@"^Level (?<team>\S+) \((?<x>-?[0-9.]+), (?<y>-?[0-9.]+)\)$", RegexOptions.CultureInvariant)]
    private static partial Regex LevelText();
}
