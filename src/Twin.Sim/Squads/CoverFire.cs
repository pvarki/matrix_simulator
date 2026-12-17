using System.Globalization;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;

namespace Twin.Sim.Squads;

/// <summary>
/// The machine gunner's cover fire during another team's bound, and its two rates (backlog 0016, parts D0 and D1). All
/// values are **[PROPOSAL]** starting values; the zone and the rates were decided by the developer, 2026-12-14.
/// </summary>
/// <param name="CoverSecondsPerBurst">Without an order a squad's machine gunner fires a burst at most this often while
/// another team of its squad bounds, in seconds (CF8).</param>
/// <param name="SustainedSecondsPerBurst">...and at most this often otherwise, in seconds (CF8).</param>
/// <param name="ZoneReachMeters">The cover zone takes in the known enemies within this distance of its anchor; the rest of
/// the group is linked by steps no longer than this (CF3, CF3b).</param>
/// <param name="ZoneMarginMeters">The zone reaches this far beyond its outermost enemies on each side; an enemy within this
/// distance of the strip being covered is in it (CF3, CF11).</param>
/// <param name="BurstSpacingMeters">The strip is cut into equal parts no longer than this; a burst goes to the middle of
/// one (CF3).</param>
/// <param name="HitRadiusMeters">A direction burst may hit an enemy the gunner sees within this distance of its aim point
/// (CF6).</param>
/// <param name="HitFactor">...with the snap hit chance times this factor (CF6).</param>
/// <param name="AimedShare">With an enemy in sight in the strip, this share of the bursts are aimed at it: 0.5 is every
/// other burst, starting with a direction burst (CF11).</param>
/// <param name="SidestepMeters">When own troops block fire at the whole enemy group, the gunner looks this far to either
/// side for a place to fire from (CF5b).</param>
public sealed record CoverFireRules(
    double CoverSecondsPerBurst = 2,
    double SustainedSecondsPerBurst = 5,
    double ZoneReachMeters = 25,
    double ZoneMarginMeters = 5,
    double BurstSpacingMeters = 5,
    double HitRadiusMeters = 5,
    double HitFactor = 0.1,
    double AimedShare = 0.5,
    double SidestepMeters = 10)
{
    /// <summary>The starting values: 2 s and 5 s, 25 m reach, 5 m margin and spacing, hits within 5 m at 0.1, half aimed, 10 m aside.</summary>
    public static CoverFireRules Default { get; } = new();
}

/// <summary>
/// A cover zone (backlog 0016, CF3, CF3b): the strip across the enemy that a machine gunner walks its bursts over while
/// another team bounds, and the rest of the enemy group beyond it.
/// </summary>
/// <param name="Anchor">The known enemy nearest both the bounding team and the gunner.</param>
/// <param name="From">The zone's end nearer the bounding team, where the walk starts.</param>
/// <param name="To">The zone's other end.</param>
/// <param name="AimPoints">The middles of the equal parts the zone is cut into, from <paramref name="From"/>.</param>
/// <param name="RestAimPoints">The rest of the group's aim points, from the end nearer the zone; empty if there is none.</param>
/// <param name="RestFrom">The rest's end nearer the zone; null if there is no rest.</param>
/// <param name="RestTo">The rest's other end; null if there is no rest.</param>
internal sealed record CoverZone(
    Vec2 Anchor, Vec2 From, Vec2 To, IReadOnlyList<Vec2> AimPoints, IReadOnlyList<Vec2> RestAimPoints, Vec2? RestFrom, Vec2? RestTo)
{
    private const double Epsilon = 1e-9;

    /// <summary>
    /// The zone a gunner at <paramref name="gunner"/> covers for a team whose members stand at <paramref name="movers"/>,
    /// against the known enemy positions <paramref name="enemies"/> (CF3, CF3b). The anchor is the enemy with the least sum
    /// of its distance to the nearest mover and its distance to the gunner (the first of equals). The zone lies across the
    /// line from the gunner to the anchor, at the anchor: it takes in the enemies within the reach of the anchor and reaches
    /// the margin beyond the outermost of them on each side, measured along the strip. Its end on the movers' side of the
    /// line of fire comes first. The rest of the group is the enemies beyond the zone's far end linked to its enemies by
    /// steps within the reach; its strip lies along the zone's, from the margin short of the nearest to the margin beyond
    /// the farthest. Null without a known enemy.
    /// </summary>
    internal static CoverZone? Choose(Vec2 gunner, IReadOnlyList<Vec2> movers, IReadOnlyList<Vec2> enemies, CoverFireRules rules)
    {
        ArgumentNullException.ThrowIfNull(movers);
        ArgumentNullException.ThrowIfNull(enemies);
        ArgumentNullException.ThrowIfNull(rules);
        if (enemies.Count == 0)
        {
            return null;
        }

        var anchor = enemies[0];
        var best = double.PositiveInfinity;
        foreach (var enemy in enemies)
        {
            var score = (movers.Count == 0 ? 0 : movers.Min(m => m.DistanceTo(enemy))) + enemy.DistanceTo(gunner);
            if (score < best - Epsilon)
            {
                best = score;
                anchor = enemy;
            }
        }

        // Across the line of fire, pointing to the movers' side (to the right of it when they stand on the line).
        var line = anchor - gunner;
        var forward = line.Length > Epsilon ? line.Normalized() : new Vec2(0, 1);
        var across = new Vec2(forward.Y, -forward.X);
        if (movers.Count > 0 && (Mean(movers) - gunner).Dot(across) < 0)
        {
            across *= -1;
        }

        double Along(Vec2 enemy) => (enemy - anchor).Dot(across);
        var inZone = enemies.Where(e => e.DistanceTo(anchor) <= rules.ZoneReachMeters + Epsilon).ToList();
        var from = anchor + (across * (inZone.Max(Along) + rules.ZoneMarginMeters));
        var to = anchor + (across * (inZone.Min(Along) - rules.ZoneMarginMeters));
        var rest = RestOf(from, to, enemies, rules);
        return new CoverZone(anchor, from, to, Cut(from, to, rules.BurstSpacingMeters), rest.AimPoints, rest.From, rest.To);
    }

    /// <summary>
    /// The rest of the group beyond the zone from <paramref name="from"/> to <paramref name="to"/> (CF3b): the enemies
    /// beyond its far end, linked to its enemies by steps within the reach. The zone's enemies are those whose place along
    /// the strip lies within it, short of the margin at each end, and that lie within the reach of its line. The rest's
    /// strip lies along the zone's, from the margin short of the nearest to the margin beyond the farthest, cut the same
    /// way, from the end nearer the zone. No aim points and null ends if there is none.
    /// </summary>
    internal static (IReadOnlyList<Vec2> AimPoints, Vec2? From, Vec2? To) RestOf(
        Vec2 from, Vec2 to, IReadOnlyList<Vec2> enemies, CoverFireRules rules)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        ArgumentNullException.ThrowIfNull(rules);
        var length = from.DistanceTo(to);
        if (length <= Epsilon)
        {
            return ([], null, null);
        }

        // Along the strip from its far end toward the end nearer the team.
        var toward = (from - to) * (1 / length);
        double Along(Vec2 enemy) => (enemy - to).Dot(toward);
        double Off(Vec2 enemy) => Math.Abs((enemy - to).Dot(new Vec2(toward.Y, -toward.X)));
        var linked = enemies.Where(e => Along(e) >= rules.ZoneMarginMeters - Epsilon && Along(e) <= length - rules.ZoneMarginMeters + Epsilon &&
            Off(e) <= rules.ZoneReachMeters + Epsilon).ToList();
        var candidates = enemies.Where(e => Along(e) < rules.ZoneMarginMeters - Epsilon).ToList();
        var rest = new List<Vec2>();
        var added = true;
        while (added && linked.Count > 0)
        {
            added = false;
            foreach (var candidate in candidates.ToList())
            {
                if (linked.Any(l => l.DistanceTo(candidate) <= rules.ZoneReachMeters + Epsilon))
                {
                    linked.Add(candidate);
                    rest.Add(candidate);
                    candidates.Remove(candidate);
                    added = true;
                }
            }
        }

        if (rest.Count == 0)
        {
            return ([], null, null);
        }

        var restFrom = to + (toward * (rest.Max(Along) + rules.ZoneMarginMeters));
        var restTo = to + (toward * (rest.Min(Along) - rules.ZoneMarginMeters));
        return (Cut(restFrom, restTo, rules.BurstSpacingMeters), restFrom, restTo);
    }

    /// <summary>
    /// The aim points of the strip from <paramref name="from"/> to <paramref name="to"/>: the middles of the equal parts no
    /// longer than <paramref name="spacing"/> it is cut into, starting at <paramref name="from"/>.
    /// </summary>
    internal static IReadOnlyList<Vec2> Cut(Vec2 from, Vec2 to, double spacing)
    {
        var parts = Math.Max(1, (int)Math.Ceiling((from.DistanceTo(to) / spacing) - Epsilon));
        return [.. Enumerable.Range(0, parts).Select(i => from + ((to - from) * ((i + 0.5) / parts)))];
    }

    private static Vec2 Mean(IReadOnlyList<Vec2> points) =>
        points.Aggregate(Vec2.Zero, (sum, p) => sum + p) * (1.0 / points.Count);
}

/// <summary>
/// The squad leader's cover command (backlog 0016, CF4): machine gunner <paramref name="Gunner"/> covers the bound of
/// <paramref name="Team"/> with direction fire across the zone from <paramref name="From"/> (the end nearer the team) to
/// <paramref name="To"/>. A squad command, delivered with the squad's delays; logged as <see cref="Events.CommandIssued"/>
/// with the text <c>CoverBound &lt;gunner&gt; &lt;team&gt; (&lt;x&gt;, &lt;y&gt;) (&lt;x&gt;, &lt;y&gt;)</c>.
/// </summary>
internal sealed record CoverBound(string Gunner, string Team, Vec2 From, Vec2 To) : Order
{
    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"CoverBound {Gunner} {Team} ({From.X:0.###}, {From.Y:0.###}) ({To.X:0.###}, {To.Y:0.###})");

    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(CoverBound));
        hash.Add(Gunner);
        hash.Add(Team);
        hash.Add(From);
        hash.Add(To);
    }
}

/// <summary>
/// A machine gunner's cover of one bound (backlog 0016, CF1–CF5b, CF11): the zone it walks, where the walk has got to,
/// its aimed bursts, and whether own troops blocked it. Set when the bound is ordered; it lapses with the bound.
/// </summary>
internal sealed class CoverTask
{
    /// <summary>Starts the cover of <paramref name="bound"/> with the gunner's own zone; <paramref name="command"/> is the leader's.</summary>
    public CoverTask(BoundToPosition bound, CoverZone? own, CoverBound? command)
    {
        Bound = bound;
        Own = own;
        Command = command;
        From = own?.From;
        To = own?.To;
        AimPoints = own?.AimPoints ?? [];
    }

    /// <summary>The bound covered: the cover lasts while it is the squad's bound under way.</summary>
    public BoundToPosition Bound { get; }

    /// <summary>The zone the gunner worked out itself when the bound began, covered until the leader's command arrives (CF4).</summary>
    public CoverZone? Own { get; }

    /// <summary>The leader's command for this cover, on its way to the gunner; null if the leader knew of no enemy.</summary>
    public CoverBound? Command { get; }

    /// <summary>True once the gunner has the leader's command and walks its zone (CF4).</summary>
    public bool Commanded { get; private set; }

    /// <summary>The zone's end nearer the bounding team; null with no zone.</summary>
    public Vec2? From { get; private set; }

    /// <summary>The zone's other end; null with no zone.</summary>
    public Vec2? To { get; private set; }

    /// <summary>The zone's aim points, from <see cref="From"/>.</summary>
    public IReadOnlyList<Vec2> AimPoints { get; private set; }

    /// <summary>Index of the zone's next aim point.</summary>
    public int Next { get; set; }

    /// <summary>Index of the next aim point of the rest of the group, which the gunner works out as it fires (CF3b).</summary>
    public int RestNext { get; set; }

    /// <summary>Bursts fired with an enemy in sight in the strip, direction and aimed alike (CF11).</summary>
    public int Bursts { get; set; }

    /// <summary>Of those, the aimed ones (CF11).</summary>
    public int Aimed { get; set; }

    /// <summary>True once own troops have blocked fire at the whole group (CF5b): its team bounds next.</summary>
    public bool Blocked { get; set; }

    /// <summary>The place to the side it stepped to (CF5b); null if it has not.</summary>
    public Vec2? Aside { get; set; }

    /// <summary>The leader's command has reached the gunner: it walks the commanded zone from its first aim point (CF4).</summary>
    public void Take(CoverBound command, double spacing)
    {
        ArgumentNullException.ThrowIfNull(command);
        Commanded = true;
        From = command.From;
        To = command.To;
        AimPoints = CoverZone.Cut(command.From, command.To, spacing);
        Next = 0;
    }

    /// <summary>Adds every field to the state hash.</summary>
    public void AddTo(StateHasher hash)
    {
        hash.Add(Bound);
        hash.Add(Command);
        hash.Add(Own is not null);
        if (Own is { } own)
        {
            hash.Add(own.Anchor);
            hash.Add(own.From);
            hash.Add(own.To);
        }

        hash.Add(Commanded);
        hash.Add(From);
        hash.Add(To);
        hash.AddAll(AimPoints, hash.Add);
        hash.Add(Next);
        hash.Add(RestNext);
        hash.Add(Bursts);
        hash.Add(Aimed);
        hash.Add(Blocked);
        hash.Add(Aside);
    }
}
