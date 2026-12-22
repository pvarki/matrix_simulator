namespace Twin.Sim.Combat;

/// <summary>
/// How fighters spot enemies (backlog 0004 S5a1). An observer spots an enemy after watching it continuously for
/// <c>t_spot = t_base(experience) · (1 + d / ReferenceDistanceMeters) · A(angle) / SizeFactor(target posture) / T</c>, where
/// <c>d</c> runs from the observer's eye to the enemy's aim point, <c>T</c> is the forest transmission of the sight line
/// (<see cref="SightLine"/>), and <c>A</c> is 1 within the focus cone around the watch direction,
/// <see cref="FieldOfViewFactor"/> elsewhere in the field of view, and nothing is spotted outside it (exactly on an edge
/// counts as outside the field of view and inside the focus cone). A muzzle flash in the field of view spots its shooter at
/// once. The values are data so night-vision devices and the like can change them.
/// </summary>
/// <param name="ConscriptSeconds">A conscript's base spotting time.</param>
/// <param name="RegularSeconds">A regular soldier's base spotting time.</param>
/// <param name="SpecialForcesSeconds">A special forces soldier's base spotting time.</param>
/// <param name="ReferenceDistanceMeters">At this distance the spotting time is twice the base time.</param>
/// <param name="FocusHalfAngleDegrees">Half the focus cone, in degrees from the watch direction.</param>
/// <param name="FieldOfViewHalfAngleDegrees">Half the field of view, in degrees from the watch direction.</param>
/// <param name="FieldOfViewFactor">The angle factor in the field of view outside the focus cone.</param>
public sealed record ObservationRules(
    double ConscriptSeconds,
    double RegularSeconds,
    double SpecialForcesSeconds,
    double ReferenceDistanceMeters,
    double FocusHalfAngleDegrees,
    double FieldOfViewHalfAngleDegrees,
    double FieldOfViewFactor)
{
    /// <summary>
    /// The starting values (backlog 0004, decision 19): base 1.5 / 1.25 / 1 s, doubled at 100 m, focus ±15°, field of
    /// view ±90°, three times as long outside the focus.
    /// </summary>
    public static ObservationRules Default { get; } = new(
        ConscriptSeconds: 1.5, RegularSeconds: 1.25, SpecialForcesSeconds: 1.0, ReferenceDistanceMeters: 100,
        FocusHalfAngleDegrees: 15, FieldOfViewHalfAngleDegrees: 90, FieldOfViewFactor: 3);

    /// <summary>
    /// No spotting model, as in backlogs 0002 and 0003: a fighter knows every enemy it can see, at once and all round,
    /// and nothing is spotted, reported or halted for. Belief is exact: no error when fired upon, and no contact ages or
    /// is forgotten (backlog 0015 B3.3).
    /// </summary>
    public static ObservationRules Off { get; } = Default with
    {
        IsOff = true,
        FiredUponBearingErrorDegrees = 0,
        FiredUponRangeErrorFraction = 0,
        ReportBearingErrorDegrees = 0,
        ReportRangeErrorFraction = 0,
        RadiusGrowthMetersPerSecond = 0,
        ForgetRadiusMeters = double.PositiveInfinity,
    };

    /// <summary>
    /// A fighter follows an enemy it has spotted while it sees it (backlog 0006 A2c, ET1): its known position is updated
    /// once the enemy is this many metres from it. **[PROPOSAL]**
    /// </summary>
    public double TrackStepMeters { get; init; } = 2;

    /// <summary>
    /// A fighter fired upon by an enemy it does not observe believes it within this many degrees either side of its true
    /// bearing, uniformly (ADR 0019 Q1). **[PROPOSAL]** 15.
    /// </summary>
    public double FiredUponBearingErrorDegrees { get; init; } = 15;

    /// <summary>
    /// ... and within this fraction of its true range either way, uniformly (ADR 0019 Q1). **[PROPOSAL]** 0.4.
    /// </summary>
    public double FiredUponRangeErrorFraction { get; init; } = 0.4;

    /// <summary>
    /// A first-hand report, of an enemy the speaker sees or has seen, places it within this many degrees either side of
    /// where the speaker believes it, uniformly (backlog 0015 B4, ADR 0019 Q1). **[PROPOSAL]** 10.
    /// </summary>
    public double ReportBearingErrorDegrees { get; init; } = 10;

    /// <summary>
    /// ... and within this fraction of the range from the speaker to where it believes the enemy, either way, uniformly
    /// (backlog 0015 B4, ADR 0019 Q1). **[PROPOSAL]** 0.2.
    /// </summary>
    public double ReportRangeErrorFraction { get; init; } = 0.2;

    /// <summary>
    /// How fast a contact's radius grows while nothing new arrives, in meters a second; one value for every enemy for now
    /// (ADR 0019 Q2). **[PROPOSAL]** 1.5.
    /// </summary>
    public double RadiusGrowthMetersPerSecond { get; init; } = 1.5;

    /// <summary>A contact whose radius grows past this many meters is forgotten (ADR 0019 Q2). **[PROPOSAL]** 250.</summary>
    public double ForgetRadiusMeters { get; init; } = 250;

    /// <summary>
    /// A fired-upon contact is remembered at least this many seconds after the last shot, however large its radius: fire
    /// is never ignored, however far it comes from (ADR 0019 Q2, decision 2026-12-10). **[PROPOSAL]** 60.
    /// </summary>
    public double FiredUponMemorySeconds { get; init; } = 60;

    /// <summary>
    /// Over an open line to the shooter, one along which the agent would see its muzzle flash, both fired-upon errors are
    /// this fraction of their bounds (ADR 0019 Q1, decision 2026-12-10). **[PROPOSAL]** 0.5.
    /// </summary>
    public double OpenLineErrorFactor { get; init; } = 0.5;

    /// <summary>True for <see cref="Off"/>: spotting is switched off.</summary>
    public bool IsOff { get; private init; }

    /// <summary>
    /// The farthest a bearing error of up to <paramref name="bearingErrorDegrees"/> and a range error of up to
    /// <paramref name="rangeErrorFraction"/> can together put a point from the true one, <paramref name="rangeMeters"/>
    /// away: both at their largest, <c>r · √(s² + 1 − 2s · cos θ)</c> with <c>s = 1 + range error</c> (ADR 0019 Q1).
    /// </summary>
    public static double ErrorBound(double rangeMeters, double bearingErrorDegrees, double rangeErrorFraction)
    {
        var stretch = 1 + rangeErrorFraction;
        var turn = bearingErrorDegrees * Math.PI / 180;
        return rangeMeters * Math.Sqrt((stretch * stretch) + 1 - (2 * stretch * Math.Cos(turn)));
    }

    /// <summary>
    /// The radius a fired-upon contact starts with at <paramref name="rangeMeters"/>: the farthest the guess can lie from
    /// the shooter (<see cref="ErrorBound"/>), with both errors scaled by <paramref name="errorFactor"/>. An upper bound
    /// (Hugo, 2026-12-19; ADR 0019 Q1).
    /// </summary>
    public double FiredUponRadius(double rangeMeters, double errorFactor = 1) =>
        ErrorBound(rangeMeters, errorFactor * FiredUponBearingErrorDegrees, errorFactor * FiredUponRangeErrorFraction);

    /// <summary>
    /// The radius a first-hand report gives its hearers, <paramref name="rangeMeters"/> from the speaker to where it believes
    /// the enemy: the farthest the report error can put the enemy from there (<see cref="ErrorBound"/>; backlog 0015 B4).
    /// </summary>
    public double ReportRadius(double rangeMeters) => ErrorBound(rangeMeters, ReportBearingErrorDegrees, ReportRangeErrorFraction);

    /// <summary>
    /// The radius of a fired-upon contact after a new shot from the same shooter is fused into it (backlog 0015 FC2):
    /// the old belief and the new guess are each weighted by <c>1/radius²</c>, so the result is
    /// <c>1/√(1/before² + 1/shot²)</c>, smaller than both. <paramref name="beforeMeters"/> is the old radius grown to the
    /// time of the shot (<see cref="RadiusAt"/>), <paramref name="shotMeters"/> the radius the shot alone gives
    /// (<see cref="FiredUponRadius"/>). A radius of 0 is exact and wins: if either is 0 the result is 0.
    /// </summary>
    public static double FusedRadius(double beforeMeters, double shotMeters) =>
        beforeMeters <= 0 || shotMeters <= 0
            ? 0
            : 1 / Math.Sqrt((1 / (beforeMeters * beforeMeters)) + (1 / (shotMeters * shotMeters)));

    /// <summary>
    /// True if <paramref name="contact"/> is forgotten at <paramref name="timeSeconds"/>: a fired-upon contact whose
    /// radius has grown past <see cref="ForgetRadiusMeters"/>, at least <see cref="FiredUponMemorySeconds"/> after it was set.
    /// </summary>
    public bool Forgets(Belief.Contact contact, double timeSeconds)
    {
        ArgumentNullException.ThrowIfNull(contact);
        return contact.Source == Belief.ContactSource.FiredUpon && RadiusAt(contact, timeSeconds) > ForgetRadiusMeters &&
            timeSeconds - contact.TimeSeconds >= FiredUponMemorySeconds - Tolerance.Epsilon;
    }

    /// <summary>
    /// The radius of <paramref name="contact"/> at <paramref name="timeSeconds"/>: its radius when last refreshed, grown at
    /// <see cref="RadiusGrowthMetersPerSecond"/> since. An observed contact does not age, and a reported contact's
    /// radius does not grow for now: its growth comes with forgetting (backlog 0015 B4.4; Hugo, 2026-12-19). A last-seen
    /// contact's radius is 0 in the belief, but this grows it by its age; only a first-hand report of it reads that.
    /// </summary>
    public double RadiusAt(Belief.Contact contact, double timeSeconds)
    {
        ArgumentNullException.ThrowIfNull(contact);
        return contact.Source is Belief.ContactSource.Observed or Belief.ContactSource.Reported
            ? contact.Radius
            : contact.Radius + (RadiusGrowthMetersPerSecond * Math.Max(0, timeSeconds - contact.TimeSeconds));
    }

    /// <summary>The base spotting time of an observer with the given experience.</summary>
    public double BaseSeconds(Experience experience) => experience switch
    {
        Experience.Conscript => ConscriptSeconds,
        Experience.Regular => RegularSeconds,
        Experience.SpecialForces => SpecialForcesSeconds,
        _ => throw new ArgumentOutOfRangeException(nameof(experience), experience, null),
    };
}
