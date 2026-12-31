using System.Diagnostics.CodeAnalysis;
using Twin.Sim.Geometry;
using Twin.Sim.World;

namespace Twin.Sim.Combat;

/// <summary>
/// Remembers whether a fighter on the ground is in sight of a watcher's eye, per square of ground: a squad leader judging
/// how much of a way lies in the enemy's sight (backlog 0006 A2g) asks about the same squares again and again, from the
/// same known enemy positions, and a sight line costs far more than a lookup.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>The ground is cut into world-aligned squares of <see cref="CellMeters"/>; the answer for a square is the one for
/// its centre, so it does not depend on which point of the square was asked about first. A square whose centre lies
/// outside the map is not remembered: the answer there is the one for the point itself.</item>
/// <item>The world and the <see cref="CombatRules"/> are fixed for the run, as for <see cref="SightCache"/>.</item>
/// <item>It is a memo, not simulation state, so it is not part of the state hash. It forgets everything when it grows past
/// <see cref="MaxEntries"/>, which changes only the time it takes.</item>
/// </list>
/// </remarks>
[SuppressMessage("ApiDesign", "RS0030:Do not use banned APIs",
    Justification = "A memo looked up by key, never iterated (ADR 0005).")]
internal sealed class GroundSightCache
{
    /// <summary>The side of a square of ground, in metres.</summary>
    public const double CellMeters = 2;

    private const int MaxEntries = 1_000_000;

    // Looked up, never iterated.
    private readonly Dictionary<(Vec3 Eye, double AimHeight), Eye> _eyes = [];
    private int _entries;

    /// <summary>
    /// The squares in sight of <paramref name="eye"/> for a point <paramref name="aimHeight"/> above the ground, as for
    /// spotting (<see cref="SightLine.IsVisible"/>).
    /// </summary>
    public Eye From(Vec3 eye, double aimHeight)
    {
        if (!_eyes.TryGetValue((eye, aimHeight), out var sight))
        {
            sight = new Eye(this, eye, aimHeight);
            _eyes[(eye, aimHeight)] = sight;
        }

        return sight;
    }

    private void Added()
    {
        if (++_entries > MaxEntries)
        {
            _eyes.Clear(); // eyes handed out keep their squares; new ones start afresh
            _entries = 0;
        }
    }

    /// <summary>The squares of ground one eye sees a point above, remembered as they are asked about.</summary>
    internal sealed class Eye
    {
        private readonly GroundSightCache _owner;
        private readonly Vec3 _eye;
        private readonly double _aimHeight;

        // Looked up, never iterated.
        private readonly Dictionary<long, bool> _seen = [];

        internal Eye(GroundSightCache owner, Vec3 eye, double aimHeight) => (_owner, _eye, _aimHeight) = (owner, eye, aimHeight);

        /// <summary>
        /// True if a point the aim height above the ground at the centre of <paramref name="point"/>'s square is visible
        /// from the eye.
        /// </summary>
        public bool Seen(IWorldQuery world, Vec2 point, CombatRules rules)
        {
            var x = (long)Math.Floor(point.X / CellMeters);
            var y = (long)Math.Floor(point.Y / CellMeters);
            var key = (x << 32) ^ (y & 0xFFFFFFFFL);
            if (_seen.TryGetValue(key, out var seen))
            {
                return seen;
            }

            var centre = new Vec2((x + 0.5) * CellMeters, (y + 0.5) * CellMeters);
            if (!world.IsInside(centre.X, centre.Y))
            {
                return Visible(world, point, rules); // a square cut by the map's edge: the point itself, not remembered
            }

            seen = Visible(world, centre, rules);
            _seen[key] = seen;
            _owner.Added();
            return seen;
        }

        private bool Visible(IWorldQuery world, Vec2 point, CombatRules rules) =>
            LineOfSight.Between(world, _eye, point.WithZ(world.GroundHeight(point.X, point.Y) + _aimHeight), rules).IsVisible(rules);
    }
}
