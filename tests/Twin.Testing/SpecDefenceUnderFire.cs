using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Testing;

/// <summary>
/// The ground of backlog 0023's tests of a prepared defending squad whose members are in the contact drill (backlog 0003)
/// when the leader commands a withdrawal or a sector move, or whose member a direct order has detached (gaps found in the
/// review of 0023's implementation).
/// <para>
/// The field: <c>SquadWithdrawalTests</c>' open, flat field, made 480 m wide (760 m deep). The area is a 50 m circle around
/// (200, 300), the threat to the north, 60° wide; "left" is west. The reference squad stands in a row along x from
/// (188, 300). It runs with <see cref="SpecDefenceFight.FightingDoctrine"/>, returns fire, and prepares its exchange and
/// backup positions (backlog 0013) before anything else happens. Its primary spots lie at most 80 m north of the centre
/// (the radius and 0008's free margin).
/// </para>
/// <para>
/// The reds that may be on the field, all holding fire, all lying prone while the squad prepares:
/// <list type="bullet">
/// <item><see cref="Shooters"/>: one for each member, in a line 1.5 m apart centred on (120, 560), some 270 m ahead of
/// the area's centre and 17° left of the threat, so in front. A 0.8 m mound at y 550 to 552 m hides them prone but not
/// standing. Nine of them are far too few for a withdrawal at any distance (they never pass 1.5 : 1), and being in front
/// they make no sector move.</item>
/// <item><see cref="Walkers"/>: 30 more behind a mound at y 720 to 722 m, centred on (200, 730), well away from the line of
/// the squad's return fire at the shooters. Walked in close, they outnumber the squad (as in
/// <c>SquadWithdrawalTests</c>).</item>
/// <item><see cref="RightGroup"/>: three in a square ring of 0.8 m mounds 250 m from the centre, 60° right of the threat:
/// in the right flank from anywhere in the area. Three at 250 m are far too few for a withdrawal. Seen from the shooters,
/// they lie more than 30° off every member, so they never block the shooters' fire (0003's fire sector).</item>
/// </list>
/// Every weapon on the field never hits (<see cref="SpecSuppression.NeverHits"/>): fire suppresses and starts the drill,
/// and nobody falls.
/// </para>
/// </summary>
public static class SpecDefenceUnderFire
{
    /// <summary>The area's radius, in metres.</summary>
    public const double RadiusMeters = 50;

    /// <summary>The walkers halt this far north of the frontmost remembered primary spot (as in <c>SquadWithdrawalTests</c>).</summary>
    public const double HaltAheadMeters = 50;

    /// <summary>The squad leader of the reference squad, who is given the orders.</summary>
    public const string Leader = "rj";

    private const double ThreatWidthDegrees = 60;
    private const double LineSpacingMeters = 1.5;
    private const int WalkerCount = 30;
    private const int RightGroupCount = 3;
    private const double RightGroupDistanceMeters = 250;
    private const double RightGroupBearingDegrees = 60;
    private const double RightGroupSpacingMeters = 3;

    private static readonly Vec2 North = new(0, 1);
    private static readonly Vec2 South = new(0, -1);
    private static readonly Vec2 SquadAt = new(188, 300);
    private static readonly Vec2 ShooterLineCentre = new(120, 560);
    private static readonly Vec2 WalkerLineCentre = new(200, 730);

    /// <summary>The area's centre.</summary>
    public static Vec2 Centre { get; } = new(200, 300);

    /// <summary>Where <see cref="RightGroup"/> lies: 150 m from <see cref="Centre"/>, 75° right of the threat.</summary>
    public static Vec2 RightGroupAt { get; } = Centre + (new Vec2(
        Math.Sin(RightGroupBearingDegrees * Math.PI / 180), Math.Cos(RightGroupBearingDegrees * Math.PI / 180)) * RightGroupDistanceMeters);

    /// <summary>The reference squad (<see cref="SpecSquad.Reference"/>).</summary>
    public static SquadSpec Squad { get; } = SpecSquad.Reference();

    /// <summary>The reference squad's members, in squad order.</summary>
    public static IReadOnlyList<string> Members { get; } = [.. Squad.Members.Select(m => m.UnitId)];

    /// <summary>One red shooter for each member: <c>shooter-1</c> fires on the first member, and so on.</summary>
    public static IReadOnlyList<string> Shooters { get; } = [.. Enumerable.Range(1, Members.Count).Select(i => $"shooter-{i}")];

    /// <summary>The 30 reds that walk in to outnumber the squad.</summary>
    public static IReadOnlyList<string> Walkers { get; } = [.. Enumerable.Range(1, WalkerCount).Select(i => $"red-{i:000}")];

    /// <summary>The three reds on the right flank.</summary>
    public static IReadOnlyList<string> RightGroup { get; } = [.. Enumerable.Range(1, RightGroupCount).Select(i => $"rt{i}")];

    /// <summary>The weapon of everyone on the field: a rifle that never hits.</summary>
    public static WeaponProfile Blank { get; } = SpecSuppression.NeverHits(SpecShooting.Rifle);

    /// <summary>The longest a squad on this field may take to prepare its defence.</summary>
    public static TimeSpan PreparationTimeout { get; } = TimeSpan.FromMinutes(30);

    /// <summary>The leader learns of reds within this of their standing up (they are in plain sight).</summary>
    public static TimeSpan Spotting { get; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The shooters make out their crouching members, some 270 m off, within this of standing up. Spotting at that range
    /// takes a while; this only bounds the run.
    /// </summary>
    public static TimeSpan ShootersSpotting { get; } = TimeSpan.FromMinutes(5);

    /// <summary>Every member fired on goes into the drill within this: a rifle fires every 2 s.</summary>
    public static TimeSpan IntoTheDrill { get; } = TimeSpan.FromMinutes(1);

    /// <summary>A platoon leader's order takes effect on the next tick; the leader decides on it at once.</summary>
    public static TimeSpan OrderTakesEffect { get; } = TimeSpan.FromSeconds(10);

    /// <summary>The walkers' longest walk in to their halt line, at the open walking speed, plus a minute.</summary>
    public static TimeSpan WalkingIn { get; } = TimeSpan.FromSeconds(
        ((WalkerLineCentre.Y - (Centre.Y - RadiusMeters - SpecDefence.FreeMarginMeters + HaltAheadMeters)) / SpecV01.Infantry.OpenMps) + 60);

    /// <summary>
    /// How long the squad is given to reach its backup spots: <see cref="SpecWithdrawal.ToBackupTimeout"/>, plus a minute
    /// for the suppression of the fire to wear off before a member may move.
    /// </summary>
    public static TimeSpan ToBackup { get; } = SpecWithdrawal.ToBackupTimeout(RadiusMeters) + TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long the squad is given to reach its exchange spots: the farthest walk between two spots in the area (some
    /// 160 m with the free margin) at a crouched walk, plus the command delays and a minute for the suppression to wear off.
    /// </summary>
    public static TimeSpan ToExchange { get; } = TimeSpan.FromSeconds(
        (2 * (RadiusMeters + SpecDefence.FreeMarginMeters) / (SpecV01.Infantry.OpenMps * SpecShooting.Crouching.SpeedFactor)) + 120);

    /// <summary>
    /// The reference squad, returning fire, with the reds asked for lying prone; its leader ordered to defend the area.
    /// Runs until the leader logs that the squad is prepared, and checks the ground: the leader knows of no red, and no
    /// member is in the contact drill.
    /// </summary>
    public static ScenarioRun Prepared(bool shooters = false, bool walkers = false, bool rightGroup = false)
    {
        var map = TestMap.Create(widthMeters: 480, heightMeters: 760)
            .WithMound(fromX: 90, fromY: 550, toX: 150, toY: 552, height: 0.8)
            .WithMound(fromX: 150, fromY: 720, toX: 250, toY: 722, height: 0.8)
            .WithMoundRing(RightGroupAt, innerHalfSizeMeters: 11, thicknessMeters: 4, heightMeters: 0.8);
        var scenario = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefenceFight.FightingDoctrine)
            .WithTerrain(map.Build())
            .WithSquad(Squad, SquadAt, rules: RulesOfEngagement.ReturnFire, weapon: Blank);
        var reds = new List<string>();
        if (shooters)
        {
            AddLine(scenario, Shooters, ShooterLineCentre, "shooters");
            reds.AddRange(Shooters);
        }

        if (walkers)
        {
            AddLine(scenario, Walkers, WalkerLineCentre, "walkers");
            reds.AddRange(Walkers);
        }

        if (rightGroup)
        {
            var at = SpecDefenceSectors.PointsAcross(RightGroupAt, Centre, RightGroup.Count, RightGroupSpacingMeters);
            for (var i = 0; i < RightGroup.Count; i++)
            {
                scenario.WithFighter(RightGroup[i], at[i], Side.Red, RulesOfEngagement.HoldFire, Blank, "right");
            }

            reds.AddRange(RightGroup);
        }

        var sim = scenario.Build();
        foreach (var id in reds)
        {
            sim.Order(id, new SetPosture(Posture.Prone));
        }

        sim.Order(Leader, new DefendArea(DefenceArea.Circle(Centre, RadiusMeters), new ObservationSector(North, ThreatWidthDegrees)));
        sim.RunUntilLogged<SquadDefencePrepared>(PreparationTimeout, "the squad prepared");
        var known = reds.Where(id => sim.Simulation.KnowsOf(Leader, id)).ToList();
        if (known.Count > 0)
        {
            throw new ScenarioAssertionException($"The ground: the leader knew of {string.Join(", ", known)} when the squad was prepared.");
        }

        var inDrill = Members.Where(id => InDrill(sim, id)).ToList();
        if (inDrill.Count > 0)
        {
            throw new ScenarioAssertionException($"The ground: {string.Join(", ", inDrill)} in the contact drill when the squad was prepared.");
        }

        return sim;
    }

    /// <summary>Every one of <paramref name="reds"/> stands up; runs until the leader knows of all of them (at most <see cref="Spotting"/>).</summary>
    public static ScenarioRun StandUp(ScenarioRun sim, IReadOnlyCollection<string> reds)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(reds);
        foreach (var id in reds)
        {
            sim.Order(id, new SetPosture(Posture.Standing));
        }

        return sim.RunUntil(s => reds.All(id => s.Simulation.KnowsOf(Leader, id)), Spotting, "the leader knows of every red fighter");
    }

    /// <summary>
    /// Runs until each shooter knows of its member (at most <see cref="ShootersSpotting"/>), then each fires on it
    /// (<c>shooter-1</c> on the first, and so on); runs until every member is in the contact drill (at most
    /// <see cref="IntoTheDrill"/>). The shooters must stand.
    /// </summary>
    public static ScenarioRun OpenFire(ScenarioRun sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        sim.RunUntil(
            s => Enumerable.Range(0, Members.Count).All(i => s.Simulation.KnowsOf(Shooters[i], Members[i])),
            ShootersSpotting, "every shooter knows of its member");
        for (var i = 0; i < Members.Count; i++)
        {
            sim.Order(Shooters[i], new FireAt(Members[i]));
        }

        return sim.RunUntil(s => Members.All(id => InDrill(s, id)), IntoTheDrill, "every member fired on is in the contact drill");
    }

    /// <summary>Every shooter ceases fire.</summary>
    public static ScenarioRun CeaseFire(ScenarioRun sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        foreach (var id in Shooters)
        {
            sim.Order(id, new CeaseFire());
        }

        return sim;
    }

    /// <summary>
    /// Sends every walker straight south to a halt line <see cref="HaltAheadMeters"/> north of the frontmost remembered
    /// primary spot.
    /// </summary>
    public static ScenarioRun WalkIn(ScenarioRun sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var haltY = Members.Max(id => sim.Unit(id).RememberedPositions[PositionKind.Primary].Spot.Y) + HaltAheadMeters;
        foreach (var id in Walkers)
        {
            sim.Order(id, new MoveTo(new Vec2(sim.Unit(id).Position.Xy.X, haltY)));
        }

        return sim;
    }

    /// <summary>True if <paramref name="unitId"/> is in any stage of the contact drill.</summary>
    public static bool InDrill(ScenarioRun sim, string unitId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Unit(unitId).DrillStage != ContactDrillStage.None;
    }

    /// <summary>The members of the reference squad in <paramref name="team"/>, in squad order.</summary>
    public static IReadOnlyList<string> TeamMembers(string team) => [.. Squad.Members.Where(m => m.Team == team).Select(m => m.UnitId)];

    /// <summary>Red fighters holding fire with blank rifles, in a line across the field facing south, as <c>WithFireLine</c> places them.</summary>
    private static void AddLine(Scenario scenario, IReadOnlyList<string> ids, Vec2 centre, string unitId)
    {
        var left = new Vec2(-South.Y, South.X);
        for (var i = 0; i < ids.Count; i++)
        {
            var offset = (((ids.Count - 1) / 2.0) - i) * LineSpacingMeters;
            scenario.WithFighter(ids[i], centre + (left * offset), Side.Red, RulesOfEngagement.HoldFire, Blank, unitId);
        }
    }
}
