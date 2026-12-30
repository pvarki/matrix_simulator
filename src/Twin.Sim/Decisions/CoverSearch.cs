using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.World;

namespace Twin.Sim.Decisions;

/// <summary>
/// Positions for the drill under fire (backlog 0003), judged against where the agent believes its attackers are (backlog
/// 0015 B3.4), each in the posture it believes it in; an unknown posture at its worst for the question (B3): standing
/// eyes for cover, a prone target for firing:
/// <list type="bullet">
/// <item>Cover: no attacker can see the agent there lying prone.</item>
/// <item>Firing position: cover, and from there the agent sees an attacker when crouching, in range, with a clear fire
/// sector.</item>
/// <item>Clear-sector position (fallback): the agent sees an attacker lying prone, in range, with a clear sector.</item>
/// </list>
/// The search walks a grid of the doctrine's spacing from the agent, within the search distance, through passable
/// ground it can walk (slope, cliffs) without crossing the hard boundaries of its corridor order or leaving forest
/// (ADR 0009), and takes the nearest point in a straight line, ties by grid order. Firing positions are looked for
/// forward first: points no farther from the nearest attacker than the agent is now. Each search returns the route to the
/// point, starting where the agent is. Deterministic: fixed grid and neighbour order, no hashing.
/// </summary>
internal static class CoverSearch
{
    // The attackers are given by the agent's contacts of them, in the order of the enemies' ids.

    /// <summary>The route to the nearest cover, or null if there is none within reach.</summary>
    public static List<Vec2>? Cover(IAgentView view, IReadOnlyList<Contact> attackers) =>
        Search(view, attackers, forward: false, (ctx, p) => ctx.Hidden(p));

    /// <summary>The route to the nearest firing position, forward first, or null if there is none within reach.</summary>
    public static List<Vec2>? FiringPosition(IAgentView view, IReadOnlyList<Contact> attackers) =>
        Search(view, attackers, forward: true, (ctx, p) => ctx.Hidden(p) && ctx.CanFireFrom(p, view.Rules.Crouching.EyeHeight));

    /// <summary>The route to the nearest point with a clear fire sector, cover or not, forward first; or null.</summary>
    public static List<Vec2>? ClearSectorPosition(IAgentView view, IReadOnlyList<Contact> attackers) =>
        Search(view, attackers, forward: true, (ctx, p) => ctx.CanFireFrom(p, view.Rules.Prone.EyeHeight));

    /// <summary>
    /// True if the agent can fire at an attacker from where it is, crouching: in sight, in range, and no living fighter of its
    /// side blocks the shot by the rule a shot is fired by (backlog 0024 D3), narrower than <see cref="SectorClear"/>.
    /// </summary>
    public static bool CanFireFromHere(IAgentView view, IReadOnlyList<Contact> attackers)
    {
        var here = view.OwnPosition.Xy;
        return view.Weapon is { } weapon &&
            new Context(view, attackers).CanFireFrom(here, view.Rules.Crouching.EyeHeight, target => LineClear(view, weapon, here, target));
    }

    /// <summary>
    /// True if no attacker in the agent's sight can see the agent crouching where it is (backlog 0029, SP4). One out of sight
    /// (its posture unknown) does not count: it must show itself to see the agent, which can then fire back. So false if the
    /// agent's own block its line of fire to every attacker (SP2).
    /// </summary>
    public static bool UnseenHere(IAgentView view, IReadOnlyList<Contact> attackers)
    {
        var here = view.OwnPosition.Xy;
        var aim = view.OwnPosition + new Vec3(0, 0, view.Rules.Crouching.AimHeight);
        return (attackers.Count == 0 || (view.Weapon is { } weapon && attackers.Any(a => LineClear(view, weapon, here, a.Position)))) &&
            attackers.All(a => a.Posture is null ||
                !LineOfSight.Between(view.Map, EyeOf(view, a), aim, view.Rules).IsVisible(view.Rules));
    }

    /// <summary>True if no living fighter of the agent's side blocks a shot at <paramref name="target"/> (backlog 0024 D3).</summary>
    private static bool LineClear(IAgentView view, WeaponProfile weapon, Vec2 from, Vec2 target)
    {
        var rules = view.Rules.Doctrine.Targeting;
        var aim = target - from;
        return aim.Length < rules.CloseEnemyMeters ||
            view.LivingFriendPositions.All(f => rules.Friendly(aim.Normalized(), f - from, weapon.MaxRangeMeters) > 0);
    }

    /// <summary>
    /// True if no other agent of the agent's side is in its fire sector from <paramref name="from"/> towards
    /// <paramref name="target"/>: within the doctrine's half angle of that direction, in front of it, within the weapon's
    /// range (backlog 0003). Exactly at the half angle counts as outside.
    /// </summary>
    public static bool SectorClear(IAgentView view, Vec2 from, Vec2 target)
    {
        var aim = target - from;
        if (aim.Length == 0 || view.Weapon is not { } weapon)
        {
            return true;
        }

        var direction = aim.Normalized();
        var limit = Math.Cos(view.Rules.Doctrine.Drill.FireSectorHalfAngleDegrees * Math.PI / 180);
        foreach (var friend in view.FriendPositions)
        {
            var toFriend = friend - from;
            var length = toFriend.Length;
            if (length > 0 && length <= weapon.MaxRangeMeters && direction.Dot(toFriend * (1 / length)) > limit)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Where an attacker believed as <paramref name="contact"/> has its eyes, on the ground there (or at the agent's own
    /// ground height off the map): at the height of the posture the agent believes it in, standing if unknown, as standing
    /// eyes see the most.
    /// </summary>
    public static Vec3 EyeOf(IAgentView view, Contact contact) =>
        At(view, contact.Position, view.Rules.For(contact.Posture ?? Posture.Standing).EyeHeight);

    /// <summary>
    /// Where the agent aims at an attacker believed as <paramref name="contact"/>: at the posture the agent believes it in,
    /// prone if unknown, as a prone target is the hardest to hit.
    /// </summary>
    public static Vec3 AimAt(IAgentView view, Contact contact) =>
        At(view, contact.Position, view.Rules.For(contact.Posture ?? Posture.Prone).AimHeight);

    private static Vec3 At(IAgentView view, Vec2 p, double above) =>
        p.WithZ((view.Map.IsInside(p.X, p.Y) ? view.Map.GroundHeight(p.X, p.Y) : view.OwnPosition.Z) + above);

    private static List<Vec2>? Search(IAgentView view, IReadOnlyList<Contact> attackers, bool forward, Func<Context, Vec2, bool> accept)
    {
        if (attackers.Count == 0 || view.Profile is not { } profile || view.Weapon is null)
        {
            return null;
        }

        var drill = view.Rules.Doctrine.Drill;
        var grid = new SearchGrid(view.Map, view.OwnPosition.Xy, profile, drill.SearchGridMeters, drill.CoverSearchMeters, view.HardBoundaries);
        grid.Explore();
        var context = new Context(view, attackers);
        var nearestAttacker = attackers.Select(a => a.Position).OrderBy(a => a.DistanceTo(grid.Start)).First(); // ties: the first given
        var here = grid.Start.DistanceTo(nearestAttacker);

        var candidates = grid.Reached().ToList();
        IEnumerable<int> order = forward
            ? candidates.Where(n => grid.Point(n).DistanceTo(nearestAttacker) <= here + Tolerance.Epsilon)
                .Concat(candidates.Where(n => grid.Point(n).DistanceTo(nearestAttacker) > here + Tolerance.Epsilon))
            : candidates;
        foreach (var node in order)
        {
            if (accept(context, grid.Point(node)))
            {
                return grid.RouteTo(node);
            }
        }

        return null;
    }

    /// <summary>What a candidate point is judged by.</summary>
    private sealed class Context(IAgentView view, IReadOnlyList<Contact> attackers)
    {
        private readonly CombatRules _rules = view.Rules;
        private readonly IWorldQuery _map = view.Map;

        /// <summary>No attacker sees the agent lying prone at the point.</summary>
        public bool Hidden(Vec2 p)
        {
            var aim = p.WithZ(_map.GroundHeight(p.X, p.Y) + _rules.Prone.AimHeight);
            return attackers.All(a => !LineOfSight.Between(_map, EyeOf(view, a), aim, _rules).IsVisible(_rules));
        }

        /// <summary>
        /// From the point, with its eyes at <paramref name="eyeHeight"/>, the agent may fire at an attacker, with a clear fire
        /// sector.
        /// </summary>
        public bool CanFireFrom(Vec2 p, double eyeHeight) => CanFireFrom(p, eyeHeight, target => SectorClear(view, p, target));

        /// <summary>As above, <paramref name="clear"/> telling whether its own side lets it fire at an attacker's place.</summary>
        public bool CanFireFrom(Vec2 p, double eyeHeight, Func<Vec2, bool> clear)
        {
            var eye = p.WithZ(_map.GroundHeight(p.X, p.Y) + eyeHeight);
            return attackers.Any(a =>
                eye.DistanceTo(AimAt(view, a)) <= view.Weapon!.MaxRangeMeters &&
                LineOfSight.Between(_map, eye, AimAt(view, a), _rules).IsVisible(_rules) &&
                clear(a.Position));
        }
    }
}
