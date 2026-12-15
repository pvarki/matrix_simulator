using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Coming level (backlog 0006, part A2g, CL1 and CL2). When an advance by bounds starts in contact, every team behind the
/// front team that cannot affect the enemy comes level with it at once, before the turns of AD4 begin. The teams take the
/// open line's order: from the left, the support team, the command team, the point team. Each fighter chooses its own place
/// in its team's slice, one from which it can fire, so the line need not be straight.
/// <para>
/// The layout: open flat ground 240 m × 420 m. In the file the reference squad stands facing north as it walks (the point
/// team, the command team, the support team, 10 m apart): pj at (170, 130), k1 (170, 120), k2 (170, 110), rj (170, 100),
/// and so on to t1 at (170, 50). The point team's place is (170, 120). The squad's weapons never hit. Two red fighters
/// holding fire stand north: red-a at (170, 360), straight ahead, and red-b at (130, 380). The squad holds (`Defend`) until
/// rj knows of both, so it does not strike on its own (AW9), and then takes the objective (170, 220).
/// </para>
/// <para>
/// Facing north from the point team's place, the slices are 30 m wide and reach 10 m ahead of and behind y = 120: the point
/// team's at x 155–185, the command team's at x 125–155, the support team's at x 95–125.
/// </para>
/// </summary>
public class ComingLevelTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);
    private static readonly Vec2 North = new(0, 1);
    private static readonly Vec2 Leader = new(170, 100);
    private static readonly Vec2 Objective = new(170, 220);
    private static readonly (string Id, Vec2 At)[] Reds = [("red-a", new Vec2(170, 360)), ("red-b", new Vec2(130, 380))];
    private static readonly string[] PointTeam = ["pj", "k1", "k2"];
    private static readonly string[] CommandTeam = ["rj", "j1", "j2"];
    private static readonly string[] SupportTeam = ["vj", "kk", "t1"];

    /// <summary>A member within this of where a test expects it is there, in metres.</summary>
    private const double ToleranceMeters = 1;

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    /// <summary>The file, facing north, with the squad leader at (170, 100).</summary>
    private static readonly Func<SquadMemberSpec, Vec2> InFile = SpecComingLevel.InFile(Leader, North);

    /// <summary>The file with the command team in front: rj (170, 130), j1, j2, then pj, k1, k2, vj, kk, t1 down to (170, 50).</summary>
    private static Vec2 CommandInFront(SquadMemberSpec member)
    {
        string[] order = [.. CommandTeam, .. PointTeam, .. SupportTeam];
        return new Vec2(170, 130 - (Array.IndexOf(order, member.UnitId) * SpecSquad.IntervalMeters));
    }

    /// <summary>
    /// The point team in a row across the axis, pj (160, 130), k1 (170, 130), k2 (180, 130); the command team in file
    /// behind it, rj (170, 110), j1 (170, 100), j2 (170, 90); the support team 30 m back and off to the right, in a row,
    /// vj (215, 100), kk (225, 100), t1 (235, 100), where none of the others is in its fire sector.
    /// </summary>
    private static Vec2 Staggered(SquadMemberSpec member) => member.UnitId switch
    {
        "pj" => new Vec2(160, 130),
        "k1" => new Vec2(170, 130),
        "k2" => new Vec2(180, 130),
        "rj" => new Vec2(170, 110),
        "j1" => new Vec2(170, 100),
        "j2" => new Vec2(170, 90),
        "vj" => new Vec2(215, 100),
        "kk" => new Vec2(225, 100),
        "t1" => new Vec2(235, 100),
        _ => throw new ArgumentOutOfRangeException(nameof(member), member.UnitId, "not a member of the reference squad"),
    };

    /// <summary>A bank 2.5 m high across the command team's slice, at x 118–162, y 122–126: behind it no one sees the enemy.</summary>
    private static double Bank(Vec2 p) => p.X is >= 118 and <= 162 && p.Y is >= 122 and <= 126 ? 2.5 : 0;

    /// <summary>
    /// A wall 4 m high at x 86–132, y 132–136, just beyond the support team's slice: from nowhere in that slice can a fighter
    /// see the enemy, but west of x 82 it can see red-b past the wall's end.
    /// </summary>
    private static double Wall(Vec2 p) => p.X is >= 86 and <= 132 && p.Y is >= 132 and <= 136 ? 4 : 0;

    /// <summary>
    /// The squad placed by <paramref name="place"/> on ground of <paramref name="heights"/>: it holds until rj knows of every
    /// red fighter, then takes the objective.
    /// </summary>
    private static ScenarioRun Squad(Func<SquadMemberSpec, Vec2> place, Func<Vec2, double>? heights = null)
    {
        var map = TestMap.Create(widthMeters: 240, heightMeters: 420);
        if (heights is not null)
        {
            map.WithHeights(heights);
        }

        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(map.Build())
            .WithSquadPlaced(SpecSquad.Reference(), place, rules: RulesOfEngagement.ReturnFire, weapons: NeverHits);
        foreach (var (id, at) in Reds)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        var leader = place(SpecSquad.Reference().Members.Single(m => m.UnitId == "rj"));
        return scenario.Build()
            .Order("rj", new Defend(leader))
            .RunUntil(s => Reds.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter")
            .Order("rj", new TakeObjective(Objective));
    }

    /// <summary>Runs until rj orders a team level (CL1) and returns the orders so far.</summary>
    private static IReadOnlyList<SpecComingLevel.Level> RunUntilLevel(ScenarioRun sim)
    {
        sim.RunUntil(s => SpecComingLevel.Levels(s).Count > 0, TwoMinutes, "rj orders a team level");
        return SpecComingLevel.Levels(sim);
    }

    /// <summary>Runs until rj orders the first bound (AD4) and returns it.</summary>
    private static SpecAdvance.Bound RunUntilFirstBound(ScenarioRun sim)
    {
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, TenMinutes, "rj orders the first bound");
        return SpecAdvance.Bounds(sim)[0];
    }

    private static string Where(ScenarioRun sim, IEnumerable<string> ids) =>
        string.Join(", ", ids.Select(id => $"{id} ({sim.Unit(id).Position.X:0.#}, {sim.Unit(id).Position.Y:0.#})"));

    /// <summary>How far <paramref name="id"/> stands to the left of the file's line, facing north; negative to the right.</summary>
    private static double Across(ScenarioRun sim, string id) => SpecDefence.Across(sim.Unit(id).Position.Xy, new Vec2(170, 120), North);

    // ---- CL1: who comes level, and when ----

    [Fact]
    public void CL1_in_file_the_teams_behind_come_level_with_the_front_team_at_the_same_time()
    {
        var sim = Squad(InFile);

        RunUntilLevel(sim);
        sim.RunUntil(s => SpecComingLevel.Moving(s, SpecSquad.CommandTeam) && SpecComingLevel.Moving(s, SpecSquad.SupportTeam),
            TwoMinutes, "the command and support teams are on their way at the same time");

        var levels = SpecComingLevel.Levels(sim);
        Assert.Equal([SpecSquad.CommandTeam, SpecSquad.SupportTeam], levels.Select(l => l.Team).Order(StringComparer.Ordinal));
        Assert.Single(levels.Select(l => l.Time).Distinct());
        Assert.All(SpecAdvance.Bounds(sim), b => Assert.True(b.Time > levels[0].Time, $"rj ordered {b.Team}'s bound at t={b.Time} before the teams came level"));
    }

    [Fact]
    public void CL1_a_team_behind_whose_every_member_can_fire_does_not_come_level()
    {
        var sim = Squad(Staggered);
        Assert.All(SupportTeam, id => Assert.True(SpecComingLevel.CanFire(sim, id), $"{id} should be able to fire where it stands"));

        RunUntilLevel(sim);
        sim.RunFor(TimeSpan.FromSeconds(30));

        Assert.Equal([SpecSquad.CommandTeam], SpecComingLevel.Levels(sim).Select(l => l.Team));
    }

    [Fact]
    public void CL1_a_member_of_the_front_team_that_can_fire_stays_where_it_stands()
    {
        var sim = Squad(InFile);
        RunUntilLevel(sim);
        Assert.True(SpecComingLevel.CanFire(sim, "pj"), "pj, at the head of the file, should be able to fire");
        var start = sim.Unit("pj").Position.Xy;
        var moved = 0.0;

        sim.RunUntil(s =>
        {
            moved = Math.Max(moved, s.Unit("pj").Position.Xy.DistanceTo(start));
            return SpecAdvance.Bounds(s).Count > 0;
        }, TenMinutes, "rj orders the first bound");

        Assert.True(moved <= ToleranceMeters, $"pj moved {moved:0.#} m from where it stood before the first bound");
    }

    [Fact]
    public void CL1_a_member_of_the_front_team_that_cannot_fire_finds_a_place_in_the_teams_slice_from_which_it_can()
    {
        var sim = Squad(InFile);
        RunUntilLevel(sim);
        string[] masked = ["k1", "k2"];
        Assert.All(masked, id => Assert.False(SpecComingLevel.CanFire(sim, id), $"{id}, behind pj in the file, should not be able to fire"));
        var slice = SpecComingLevel.SliceOf(SpecAdvance.Place(sim, SpecSquad.PointTeam), North, offset: 0);

        RunUntilFirstBound(sim);

        Assert.All(masked, id =>
        {
            Assert.True(slice.Contains(sim.Unit(id).Position.Xy, ToleranceMeters), $"{id} is out of the point team's slice: {Where(sim, [id])}");
            Assert.True(SpecComingLevel.CanFire(sim, id), $"{id} cannot fire from {Where(sim, [id])}");
        });
    }

    [Fact]
    public void CL1_the_turns_begin_once_the_teams_are_level_and_ready_to_fire()
    {
        var sim = Squad(InFile);
        RunUntilLevel(sim);
        var front = SpecAdvance.Place(sim, SpecSquad.PointTeam);
        var slices = new (string[] Members, SpecComingLevel.Slice Slice)[]
        {
            (CommandTeam, SpecComingLevel.SliceOf(front, North, offset: 1)),
            (SupportTeam, SpecComingLevel.SliceOf(front, North, offset: 2)),
        };

        var bound = RunUntilFirstBound(sim);

        Assert.Equal(SpecSquad.PointTeam, bound.Team);
        Assert.All(slices, s => Assert.All(s.Members, id =>
        {
            Assert.True(SpecComingLevel.Ready(sim, id), $"{id} is not ready to fire at t={bound.Time}: {sim.Unit(id).Activity}, {sim.Unit(id).Posture}");
            Assert.True(s.Slice.Contains(sim.Unit(id).Position.Xy, ToleranceMeters), $"{id} is out of its team's slice: {Where(sim, [id])}");
        }));
    }

    // ---- CL2: the open line ----

    [Fact]
    public void CL2_with_the_point_team_in_front_the_command_team_comes_level_on_its_left_and_the_support_team_beyond()
    {
        var sim = Squad(InFile);
        RunUntilLevel(sim);

        RunUntilFirstBound(sim);

        var where = Where(sim, [.. SupportTeam, .. CommandTeam, .. PointTeam]);
        Assert.True(SupportTeam.Min(id => Across(sim, id)) > CommandTeam.Max(id => Across(sim, id)), $"support is not left of command: {where}");
        Assert.True(CommandTeam.Min(id => Across(sim, id)) > PointTeam.Max(id => Across(sim, id)), $"command is not left of point: {where}");
    }

    [Fact]
    public void CL2_with_the_command_team_in_front_the_support_team_comes_level_on_its_left_and_the_point_team_on_its_right()
    {
        var sim = Squad(CommandInFront);
        RunUntilLevel(sim);

        RunUntilFirstBound(sim);

        Assert.Equal([SpecSquad.PointTeam, SpecSquad.SupportTeam], SpecComingLevel.Levels(sim).Select(l => l.Team).Order(StringComparer.Ordinal));
        var where = Where(sim, [.. SupportTeam, .. CommandTeam, .. PointTeam]);
        Assert.True(SupportTeam.Min(id => Across(sim, id)) > CommandTeam.Max(id => Across(sim, id)), $"support is not left of command: {where}");
        Assert.True(CommandTeam.Min(id => Across(sim, id)) > PointTeam.Max(id => Across(sim, id)), $"point is not right of command: {where}");
    }

    [Fact]
    public void CL2_once_level_every_member_can_fire_at_the_enemy()
    {
        var sim = Squad(InFile);
        RunUntilLevel(sim);

        RunUntilFirstBound(sim);

        string[] squad = [.. PointTeam, .. CommandTeam, .. SupportTeam];
        var cannot = squad.Where(id => !SpecComingLevel.CanFire(sim, id)).ToList();
        Assert.True(cannot.Count == 0, $"cannot fire at the first bound: {Where(sim, cannot)}");
    }

    [Fact]
    public void CL2_level_on_open_ground_the_squad_stands_in_an_open_line_no_two_members_nearer_than_half_the_interval()
    {
        var sim = Squad(InFile);
        RunUntilLevel(sim);

        RunUntilFirstBound(sim);

        string[] squad = [.. PointTeam, .. CommandTeam, .. SupportTeam];
        var pairs = squad.SelectMany((a, i) => squad.Skip(i + 1).Select(b => (a, b)))
            .Where(p => sim.Unit(p.a).Position.Xy.DistanceTo(sim.Unit(p.b).Position.Xy) < (SpecSquad.IntervalMeters / 2) - ToleranceMeters)
            .Select(p => $"{p.a}–{p.b}")
            .ToList();
        Assert.True(pairs.Count == 0, $"nearer than {SpecSquad.IntervalMeters / 2} m: {string.Join(", ", pairs)}; {Where(sim, squad)}");
    }

    [Fact]
    public void CL2_a_member_takes_a_place_from_which_it_can_fire_off_the_straight_line()
    {
        var sim = Squad(InFile, Bank);
        RunUntilLevel(sim);
        Assert.False(SpecComingLevel.CanFire(sim, "rj", from: new Vec2(140, 120), posture: Posture.Crouching), "the bank should hide the enemy from the line");
        Assert.True(SpecComingLevel.CanFire(sim, "rj", from: new Vec2(140, 128), posture: Posture.Crouching), "the enemy should be in sight in front of the bank");
        var slice = SpecComingLevel.SliceOf(SpecAdvance.Place(sim, SpecSquad.PointTeam), North, offset: 1);

        RunUntilFirstBound(sim);

        Assert.All(CommandTeam, id =>
        {
            Assert.True(slice.Contains(sim.Unit(id).Position.Xy, ToleranceMeters), $"{id} is out of the command team's slice: {Where(sim, [id])}");
            Assert.True(SpecComingLevel.CanFire(sim, id), $"{id} cannot fire from {Where(sim, [id])}");
        });
    }

    [Fact]
    public void CL2_a_member_with_no_place_in_its_slice_from_which_it_can_fire_looks_one_slice_farther_out()
    {
        var sim = Squad(InFile, Wall);
        RunUntilLevel(sim);
        Assert.False(SpecComingLevel.CanFire(sim, "vj", from: new Vec2(110, 130), posture: Posture.Crouching), "the wall should hide the enemy from the support team's slice");
        Assert.True(SpecComingLevel.CanFire(sim, "vj", from: new Vec2(75, 120), posture: Posture.Crouching), "red-b should be in sight past the wall's end");
        var front = SpecAdvance.Place(sim, SpecSquad.PointTeam);
        var slice = SpecComingLevel.SliceOf(front, North, offset: 2);
        var farther = SpecComingLevel.SliceOf(front, North, offset: 3);

        RunUntilFirstBound(sim);

        Assert.All(SupportTeam, id =>
        {
            Assert.True(farther.Contains(sim.Unit(id).Position.Xy, ToleranceMeters), $"{id} is not one slice farther out: {Where(sim, [id])}");
            Assert.False(slice.Contains(sim.Unit(id).Position.Xy, -ToleranceMeters), $"{id} stayed in its own slice: {Where(sim, [id])}");
            Assert.True(SpecComingLevel.CanFire(sim, id), $"{id} cannot fire from {Where(sim, [id])}");
        });
    }

    [Fact]
    public void CL2_each_member_that_comes_level_chooses_its_own_place_and_says_why()
    {
        var sim = Squad(InFile);
        var orderedAt = RunUntilLevel(sim)[0].Time;

        RunUntilFirstBound(sim);

        string[] comingLevel = [.. CommandTeam, .. SupportTeam];
        Assert.All(comingLevel, id =>
        {
            var chosen = sim.Events.OfType<PositionChosen>().LastOrDefault(e => e.AgentId == id && e.Time >= orderedAt)
                ?? throw new ScenarioAssertionException($"{id} logged no PositionChosen after the Level order");
            Assert.True(sim.Unit(id).Position.Xy.DistanceTo(chosen.Position) <= ToleranceMeters,
                $"{id} stands at {Where(sim, [id])}, not at the place it chose, ({chosen.Position.X:0.#}, {chosen.Position.Y:0.#})");
        });
    }
}
