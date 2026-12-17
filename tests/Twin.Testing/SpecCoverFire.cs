using System.Globalization;
using System.Text.RegularExpressions;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;

namespace Twin.Testing;

/// <summary>
/// Values and vocabulary of backlog 0016 (direction fire, and the machine gunner's cover fire during a bound) as the tests
/// use them. All values are **[PROPOSAL]** starting values (rates and zone decided by the developer, 2026-12-14), gathered
/// here so that calibrating them later does not change what a test checks.
/// </summary>
public static partial class SpecCoverFire
{
    /// <summary>Without an order the machine gunner fires a burst at most this often while another team bounds, in seconds (CF8).</summary>
    public const double CoverSecondsPerBurst = 2;

    /// <summary>...and at most this often otherwise, in seconds (CF8).</summary>
    public const double SustainedSecondsPerBurst = 5;

    /// <summary>The cover zone takes in the known enemies within this distance of its anchor, in metres (CF3).</summary>
    public const double ZoneReachMeters = 25;

    /// <summary>The cover zone reaches this far beyond its outermost enemies on each side, in metres (CF3).</summary>
    public const double ZoneMarginMeters = 5;

    /// <summary>The zone is cut into equal parts no longer than this; a burst goes to the middle of one, in metres (CF3).</summary>
    public const double BurstSpacingMeters = 5;

    /// <summary>A direction burst may hit an enemy within this distance of its aim point, in metres (CF6).</summary>
    public const double HitRadiusMeters = 5;

    /// <summary>...with the snap hit chance at that distance times this factor (CF6).</summary>
    public const double HitFactor = 0.1;

    /// <summary>
    /// With an enemy in sight in the strip it covers, this share of the machine gunner's bursts are aimed at it: every
    /// other burst, starting with a direction burst (CF11).
    /// </summary>
    public const double AimedShare = 0.5;

    /// <summary>When own troops block fire at the whole enemy group, the gunner looks this far to either side for a place to fire from, in metres (CF5).</summary>
    public const double SidestepMeters = 10;

    /// <summary>
    /// The name of the squad leader's cover command to its machine gunner, as it starts <see cref="CommandIssued.Command"/>
    /// (CF4).
    /// </summary>
    public const string CoverBoundCommand = "CoverBound";

    /// <summary>The cover fire rules with the values above.</summary>
    public static CoverFireRules Rules { get; } = new(
        CoverSecondsPerBurst: CoverSecondsPerBurst,
        SustainedSecondsPerBurst: SustainedSecondsPerBurst,
        ZoneReachMeters: ZoneReachMeters,
        ZoneMarginMeters: ZoneMarginMeters,
        BurstSpacingMeters: BurstSpacingMeters,
        HitRadiusMeters: HitRadiusMeters,
        HitFactor: HitFactor,
        AimedShare: AimedShare,
        SidestepMeters: SidestepMeters);

    /// <summary><see cref="SpecAdvance.Doctrine"/> (bounds, spotting) with the cover fire rules above.</summary>
    public static SquadDoctrine Doctrine { get; } = SpecAdvance.Doctrine with { CoverFire = Rules };

    /// <summary>
    /// <paramref name="rules"/> with 0003's fire sector (LF) narrowed to 10° either side, so that a test of the zone sees
    /// the cover fire itself and not a bounding team passing through the default 30° sector. The fire sector rule itself
    /// is tested with its default angle.
    /// </summary>
    public static CombatRules NarrowFireSector(CombatRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return rules with { Doctrine = rules.Doctrine with { Drill = rules.Doctrine.Drill with { FireSectorHalfAngleDegrees = 10 } } };
    }

    /// <summary>
    /// <paramref name="weapon"/> with rounds that neither hit nor suppress: an attacker that only puts its target under fire
    /// (the duty to return it), so the target stays free to answer.
    /// </summary>
    public static WeaponProfile Harmless(WeaponProfile weapon)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        return weapon with { HitProbabilityAtZero = 0, SuppressionPerRound = 0 };
    }

    /// <summary>Every direction burst <paramref name="unitId"/> has fired so far, in order.</summary>
    public static IReadOnlyList<DirectionFired> Bursts(ScenarioRun sim, string unitId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Events.OfType<DirectionFired>().Where(e => e.AgentId == unitId).ToList();
    }

    /// <summary>
    /// A cover command the squad leader gave: when, to which machine gunner, for which team's bound, and the zone's two
    /// ends (CF4).
    /// </summary>
    public sealed record Cover(double Time, string Gunner, string Team, Vec2 From, Vec2 To, CommandIssued Command)
    {
        /// <summary>
        /// The zone's aim points (CF3): the middles of the equal parts, no longer than <see cref="BurstSpacingMeters"/>,
        /// that the line from <see cref="From"/> to <see cref="To"/> is cut into, starting at <see cref="From"/>.
        /// </summary>
        public IReadOnlyList<Vec2> AimPoints
        {
            get
            {
                var length = From.DistanceTo(To);
                var parts = Math.Max(1, (int)Math.Ceiling((length / BurstSpacingMeters) - 1e-9));
                return Enumerable.Range(0, parts).Select(i => From + ((To - From) * ((i + 0.5) / parts))).ToList();
            }
        }
    }

    /// <summary>
    /// Every cover command given so far, in order. A cover command is logged as <see cref="CommandIssued"/> whose text is
    /// <c>CoverBound &lt;gunner&gt; &lt;team&gt; (&lt;x&gt;, &lt;y&gt;) (&lt;x&gt;, &lt;y&gt;)</c>, invariant culture, the
    /// zone's end nearer the bounding team first, for example <c>CoverBound kk point (165.1, 282) (184.5, 278.04)</c>.
    /// </summary>
    public static IReadOnlyList<Cover> Covers(ScenarioRun sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var covers = new List<Cover>();
        foreach (var command in sim.Events.OfType<CommandIssued>())
        {
            if (!command.Command.StartsWith(CoverBoundCommand + " ", StringComparison.Ordinal))
            {
                continue;
            }

            var match = CoverText().Match(command.Command);
            if (!match.Success)
            {
                throw new ScenarioAssertionException(
                    $"Cover command '{command.Command}' is not 'CoverBound <gunner> <team> (<x>, <y>) (<x>, <y>)'.");
            }

            double Number(string group) => double.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);
            covers.Add(new Cover(command.Time, match.Groups["gunner"].Value, match.Groups["team"].Value,
                new Vec2(Number("fx"), Number("fy")), new Vec2(Number("tx"), Number("ty")), command));
        }

        return covers;
    }

    /// <summary>The distance from <paramref name="point"/> to the line segment from <paramref name="a"/> to <paramref name="b"/>.</summary>
    public static double DistanceToSegment(Vec2 point, Vec2 a, Vec2 b)
    {
        var ab = b - a;
        var t = ab.Length <= 1e-12 ? 0 : Math.Clamp((point - a).Dot(ab) / ab.Dot(ab), 0, 1);
        return point.DistanceTo(a + (ab * t));
    }

    [GeneratedRegex(@"^CoverBound (?<gunner>\S+) (?<team>\S+) \((?<fx>-?[0-9.]+), (?<fy>-?[0-9.]+)\) \((?<tx>-?[0-9.]+), (?<ty>-?[0-9.]+)\)$")]
    private static partial Regex CoverText();
}
