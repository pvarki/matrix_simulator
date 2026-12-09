using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Squad movement (backlog 0004, S2a: SM1, SM2, SM8, SM9; pacing as changed in S2e). Only the squad leader is ordered;
/// the members follow it in their slots. The leader moves off once two thirds of the squad is in place and nobody lags
/// more than 20 m; it walks at 0.8 × its speed, slowing evenly as the largest lag grows from 5 m to 20 m, and halts
/// beyond. Nobody is left behind: a pinned or out-of-action member halts the squad, a wounded one is paced to. A member
/// ordered directly is detached until it is ordered <see cref="Rejoin"/>.
/// </summary>
public class SquadMovementTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly Vec2 East = new(1, 0);

    // Open flat ground, 500 × 200 m. The squad stands in a row on the corridor's centerline (y = 101, a row of cell
    // centers), the leader rj at its west end (x = 80), the others 3 m apart eastward. The corridor runs east to
    // B = (420, 101); 80 m wide, so even the wedge (21.2 m left and 35.4 m right of rj) and the open line (24 m left and
    // 40 m right, backlog 0011) fit without compression.
    private static readonly Vec2 Start = new(80, 101);
    private static readonly Vec2 B = new(420, 101);

    private static Corridor Straight(double width = 80) =>
        new([Start, B], width, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: []);

    private static ScenarioRun SquadOnOpenGround(
        SquadFormation formation = SquadFormation.File, Func<TestMap, TestMap>? terrain = null,
        Func<RasterWorld, RasterWorld>? world = null, Func<Scenario, Scenario>? more = null)
    {
        var map = (terrain ?? (m => m))(TestMap.Create(widthMeters: 500, heightMeters: 200));
        var scenario = Scenario.ForSquad()
            .WithTerrain((world ?? (w => w))(map.Build()))
            .WithSquad(SpecSquad.Reference() with { Formation = formation }, Start);
        return (more ?? (s => s))(scenario).Build();
    }

    private static FormationSlot SlotOf(SquadFormation formation, string unitId) =>
        FormationSlots.For(formation, SpecSquad.Reference().Definition, SpecSquad.IntervalOf(formation)).Single(s => s.UnitId == unitId);

    private static double DistanceToSlot(ScenarioRun sim, string unitId) =>
        sim.Unit(unitId).Position.Xy.DistanceTo(sim.Simulation.SlotOf(unitId) ?? throw new InvalidOperationException($"{unitId} has no slot"));

    private static IEnumerable<string> MembersOtherThanTheLeader => SpecSquad.Reference().Members.Select(m => m.UnitId).Where(id => id != "rj");

    [Theory]
    [InlineData(SquadFormation.File)]
    [InlineData(SquadFormation.Wedge)]
    [InlineData(SquadFormation.OpenLine)]
    public void SM1_ordering_only_the_leader_moves_the_whole_squad_to_the_destination(SquadFormation formation)
    {
        var sim = SquadOnOpenGround(formation);

        sim.Order("rj", new MoveThroughCorridor(Straight())).RunUntilSquadSettled("r1", TenMinutes);

        sim.Unit("rj").Should().BeAt(B).BeIdle().HaveNoOrder();
        foreach (var id in MembersOtherThanTheLeader)
        {
            var expected = SquadMovementAssertions.OnStraightRoute(B, East, SlotOf(formation, id));
            Assert.True(sim.Simulation.SlotOf(id) is { } slot && slot.DistanceTo(expected) < 0.01,
                $"{id}'s slot should be {expected} around the destination, but is {sim.Simulation.SlotOf(id)}");
            sim.ShouldBeInSlot(id, toleranceMeters: 1);
            sim.Unit(id).Should().BeIdle();
        }
    }

    [Fact]
    public void SM1_a_move_to_order_to_the_leader_moves_the_squad_too()
    {
        var sim = SquadOnOpenGround();

        sim.Order("rj", new MoveTo(B)).RunUntilSquadSettled("r1", TenMinutes);

        sim.Unit("rj").Should().BeAt(B).BeIdle();
        sim.ShouldAllBeInSlots("r1", toleranceMeters: 1);
    }

    [Fact]
    public void SM1_before_the_leaders_first_movement_order_no_member_has_a_slot_or_moves()
    {
        var sim = SquadOnOpenGround();

        sim.RunFor(TimeSpan.FromSeconds(30));

        var members = SpecSquad.Reference().Members;
        for (var i = 0; i < members.Count; i++)
        {
            Assert.Null(sim.Simulation.SlotOf(members[i].UnitId));
            sim.Unit(members[i].UnitId).Should().BeAt(Start + new Vec2(i * Scenario.SquadSpacingMeters, 0)).BeIdle();
        }
    }

    [Fact]
    public void SM1_the_leader_does_not_move_off_while_a_member_lags_more_than_the_straggler_distance()
    {
        // S2e. In wedge, k2's slot is 35.4 m right of the route and k2 stands on the route: it lags 35 m sideways.
        var sim = SquadOnOpenGround(SquadFormation.Wedge);

        sim.Order("rj", new MoveThroughCorridor(Straight())).Step(2);

        var (straggler, lag) = sim.LargestLag("r1");
        Assert.True(lag > SpecSquad.StragglerMeters, $"{straggler} lags only {lag:0.##} m");
        sim.Unit("rj").Should().HaveActivity(UnitActivity.WaitingForSquad).BeAt(Start);
    }

    [Theory]
    [InlineData(SquadFormation.File)]
    [InlineData(SquadFormation.Wedge)]
    public void SM1_the_leader_moves_off_once_two_thirds_are_in_place_and_nobody_lags_more_than_the_straggler_distance(
        SquadFormation formation)
    {
        // S2e: the formation is good enough to move off; the others take their places on the move.
        var sim = SquadOnOpenGround(formation);

        sim.Order("rj", new MoveThroughCorridor(Straight()))
            .RunUntil(s => s.Unit("rj").Activity == UnitActivity.Moving, FiveMinutes, "rj moving");

        // The leader has taken one step (at most 0.8 × 1.3 m/s × 0.5 s) since it checked, moving the slots with it.
        var followers = sim.AbleFollowers("r1");
        var inPlace = followers.Count(id => sim.LagOf(id) <= SpecSquad.RegroupMeters + 1);
        Assert.True(inPlace >= SpecSquad.MoveOffShare * followers.Count,
            $"only {inPlace} of {followers.Count} members are in place when the leader moves off");
        var (straggler, lag) = sim.LargestLag("r1");
        Assert.True(lag <= SpecSquad.StragglerMeters + 1, $"{straggler} lags {lag:0.##} m when the leader moves off");
    }

    [Fact]
    public void SM1_once_formed_up_the_leader_moves_at_its_speed_factor()
    {
        var sim = SquadOnOpenGround();

        sim.Order("rj", new MoveThroughCorridor(Straight()))
            .RunUntil(s => s.Unit("rj").Position.X > 150, TenMinutes, "rj past x = 150");

        sim.Unit("rj").Should().HaveGroundSpeed(SpecSquad.LeaderSpeedFactor * SpecV01.Infantry.OpenMps);
    }

    [Fact]
    public void SM2_no_member_leaves_the_corridors_outer_limit_round_a_bend()
    {
        // An L-shaped corridor 30 m wide with a 10 m soft margin (outer limit 25 m): the wedge is compressed to fit, and
        // round the bend slots that would fall outside are moved in.
        IReadOnlyList<Vec2> centerline = [new(41, 41), new(261, 41), new(261, 261)];
        var corridor = new Corridor(centerline, Width: 30, SoftMargin: 10, SpecV01.SoftPenalty, HardBoundaries: []);
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 300, heightMeters: 300).Build())
            .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.Wedge }, centerline[0])
            .Build();

        sim.Order("rj", new MoveThroughCorridor(corridor)).RunUntilSquadSettled("r1", TenMinutes);

        foreach (var member in SpecSquad.Reference().Members)
        {
            var farthest = sim.Trail(member.UnitId).Max(p => TestGeometry.DistanceToPolyline(p, centerline));
            Assert.True(farthest <= corridor.OuterLimit + 1e-6,
                $"{member.UnitId} went {farthest:0.##} m from the centerline (outer limit {corridor.OuterLimit} m)");
        }
    }

    [Fact]
    public void SM2_no_member_crosses_a_cliff_on_its_way()
    {
        // A cliff line slants across the right arm's tracks (j2, pj, k1 and k2 walk 14–35 m right of the route): they must
        // go round its north end, which stops 13 m short of the route.
        IReadOnlyList<Vec2> cliff = [new(200, 88), new(215, 60)];
        var sim = SquadOnOpenGround(SquadFormation.Wedge, world: w => w.WithCliffs([cliff]));

        sim.Order("rj", new MoveThroughCorridor(Straight())).RunUntilSquadSettled("r1", TenMinutes);

        foreach (var member in SpecSquad.Reference().Members)
        {
            Assert.Empty(TestGeometry.Crossings(sim.Trail(member.UnitId), cliff));
        }

        sim.ShouldAllBeInSlots("r1", toleranceMeters: 1);
    }

    // A bog (0.6 m/s) under the wedge's right arm for 60 m, while the leader walks open ground at 0.8 × 1.3 m/s.
    private static ScenarioRun WedgeWithABogUnderItsRightArm() =>
        SquadOnOpenGround(SquadFormation.Wedge, terrain: m => m.Fill(TerrainClass.Bog, 200, 60, 260, 92));

    private static bool InBog(ScenarioRun sim, string unitId) =>
        ((IWorldQuery)sim.Terrain).ClassAt(sim.Unit(unitId).Position.X, sim.Unit(unitId).Position.Y) == TerrainClass.Bog;

    [Fact]
    public void SM8_the_leader_slows_to_the_pace_of_a_member_slowed_by_a_bog()
    {
        // S2e: the leader slows evenly as the largest lag grows from 5 m to 20 m, instead of halting at 20 m.
        var sim = WedgeWithABogUnderItsRightArm();
        sim.Order("rj", new MoveThroughCorridor(Straight()))
            .RunUntil(s => s.Unit("rj").Activity == UnitActivity.Moving, FiveMinutes, "rj moving off")
            .RunUntil(s => s.LargestLag("r1") is var (id, lag) && lag > SpecSquad.RegroupMeters + 2 && InBog(s, id),
                FiveMinutes, "a member in the bog lagging");

        // The lag changes by a fraction of a metre between the leader's check and this one: 0.1 m/s covers it.
        var (_, lag) = sim.LargestLag("r1");
        var full = SpecSquad.LeaderSpeedFactor * SpecV01.Infantry.OpenMps;
        sim.Unit("rj").Should().HaveGroundSpeed(SquadMovementAssertions.PacedLeaderSpeed(full, lag), toleranceMps: 0.1);
        Assert.True(sim.Unit("rj").Velocity.Xy.Length < full - 0.1, "the leader should walk slower than its full speed");
    }

    [Fact]
    public void SM8_the_leader_does_not_halt_for_a_member_crossing_a_bog_and_nobody_falls_behind()
    {
        // S2e: slowing down is enough to keep the squad together, so there is no stop and start.
        var sim = WedgeWithABogUnderItsRightArm();
        sim.Order("rj", new MoveThroughCorridor(Straight()))
            .RunUntil(s => s.Unit("rj").Activity == UnitActivity.Moving, FiveMinutes, "rj moving off");
        var movedOff = sim.TimeSeconds;
        var largest = 0.0;

        sim.RunUntil(s =>
        {
            largest = Math.Max(largest, s.LargestLag("r1").Lag);
            return s.SquadSettled("r1");
        }, TenMinutes, "squad r1 settled");

        Assert.DoesNotContain(sim.Events.OfType<Twin.Sim.Events.ActivityChanged>(),
            e => e.AgentId == "rj" && e.Activity == UnitActivity.WaitingForSquad && e.Time > movedOff);
        Assert.True(largest <= SpecSquad.StragglerMeters, $"a member lagged {largest:0.##} m");
        sim.Unit("rj").Should().BeAt(B);
    }

    [Fact]
    public void SM8_the_leader_moves_on_slowly_once_a_straggler_lags_less_than_the_straggler_distance()
    {
        // S2e. k1 was sent 70 m off the route and rejoins: the leader halts for it, then moves on at a crawl as soon as
        // k1 is within 20 m, and speeds up as it closes in.
        var (sim, _) = SquadWithK1SentAway();
        sim.RunFor(TimeSpan.FromSeconds(60));
        sim.Order("k1", new Rejoin())
            .RunUntil(s => s.Unit("rj").Activity == UnitActivity.WaitingForSquad, FiveMinutes, "rj waiting for k1");

        sim.RunUntil(s => s.Unit("rj").Activity == UnitActivity.Moving, FiveMinutes, "rj moving on");

        var lag = sim.LagOf("k1");
        Assert.True(lag is > SpecSquad.RegroupMeters and <= SpecSquad.StragglerMeters + 1, $"k1 lags {lag:0.##} m");
        var full = SpecSquad.LeaderSpeedFactor * SpecV01.Infantry.OpenMps;
        Assert.True(sim.Unit("rj").Velocity.Xy.Length < full / 2, "the leader should move on slowly");
        sim.RunUntilSquadSettled("r1", TenMinutes);
        sim.Unit("rj").Should().BeAt(B);
    }

    // A squad of four: rj and j1 (command team), pj and k2 (point team), all regulars, standing 3 m apart from x = 80
    // (k2 at x = 89). In file: pj 20 m and k2 10 m ahead of rj, j1 10 m behind. red stands 5 m south of k2 and holds
    // fire until ordered.
    private static ScenarioRun SmallSquadWithAnEnemyNextToK2() => Scenario.ForSquad()
        .WithTerrain(TestMap.Create(widthMeters: 500, heightMeters: 200).Build())
        .WithSquad(new SquadSpec("r2", [SpecSquad.CommandTeam, SpecSquad.PointTeam],
        [
            SpecSquad.Member("rj", SquadRole.SquadLeader, SpecSquad.CommandTeam, SpecSquad.Experienced),
            SpecSquad.Member("j1", SquadRole.Rifleman, SpecSquad.CommandTeam, SpecSquad.Experienced),
            SpecSquad.Member("pj", SquadRole.TeamLeader, SpecSquad.PointTeam, SpecSquad.Experienced),
            SpecSquad.Member("k2", SquadRole.Rifleman, SpecSquad.PointTeam, SpecSquad.Experienced),
        ]), Start)
        .WithFighter("red", new Vec2(89, 96), Side.Red, RulesOfEngagement.HoldFire)
        .Build();

    // SM9: nobody is left behind. A squad does not move on normally under fire: while a member is pinned the whole squad
    // halts (breaking contact, where return fire frees the pinned member to move, comes with S6b). A wounded member is
    // waited for like any straggler. Until casualty care tells the dead (left) from the badly wounded (carried), an
    // out-of-action member halts the squad too (provisional, see backlog 0004).
    private static (ScenarioRun Sim, double HitAt) SmallSquadWithK2Pinned()
    {
        var sim = SmallSquadWithAnEnemyNextToK2();
        var hit = sim.Order("red", new FireAt("k2")).RunUntilHit("k2", FiveMinutes);
        sim.Order("red", new CeaseFire());
        return (sim, hit.Time);
    }

    [Fact]
    public void SM9_a_pinned_member_halts_the_whole_squad()
    {
        var (sim, hitAt) = SmallSquadWithK2Pinned();

        sim.Order("rj", new MoveThroughCorridor(Straight()))
            .RunFor(TimeSpan.FromSeconds(hitAt + 50 - sim.TimeSeconds)); // 10 s before the 60 s pin ends

        sim.Unit("k2").Should().HaveHealth(Health.Pinned);
        sim.Unit("rj").Should().HaveActivity(UnitActivity.WaitingForSquad).BeAt(Start);
    }

    [Fact]
    public void SM9_a_wounded_member_is_not_left_behind()
    {
        var (sim, _) = SmallSquadWithK2Pinned();
        var orderedAt = sim.TimeSeconds;

        // On the way, the slower wounded k2 (half speed) falls behind and rj slows to its pace like for any straggler
        // (S2e). Away from Start, so this is not the wait while k2 is still pinned.
        sim.Order("rj", new MoveThroughCorridor(Straight()))
            .RunUntil(s => s.Unit("k2").Health == Health.Wounded && s.Unit("rj").Position.Xy.DistanceTo(Start) > 1 &&
                    s.LagOf("k2") > SpecSquad.RegroupMeters + 2,
                TenMinutes, "wounded k2 lagging mid-route");
        var full = SpecSquad.LeaderSpeedFactor * SpecV01.Infantry.OpenMps;
        sim.Unit("rj").Should().HaveGroundSpeed(SquadMovementAssertions.PacedLeaderSpeed(full, sim.LargestLag("r2").Lag), toleranceMps: 0.1);

        // The squad still has to settle within ten minutes of the order, as before.
        sim.RunUntilSquadSettled("r2", TenMinutes - TimeSpan.FromSeconds(sim.TimeSeconds - orderedAt));

        sim.Unit("rj").Should().BeAt(B);
        sim.Unit("k2").Should().HaveHealth(Health.Wounded);
        sim.ShouldBeInSlot("k2", toleranceMeters: 1);
    }

    [Fact]
    public void SM9_an_out_of_action_member_halts_the_squad_until_casualty_care_exists()
    {
        var sim = SmallSquadWithAnEnemyNextToK2();
        sim.RunUntilOutOfAction("k2", "red", FiveMinutes);

        sim.Order("rj", new MoveThroughCorridor(Straight())).RunFor(TimeSpan.FromMinutes(2));

        sim.Unit("rj").Should().HaveActivity(UnitActivity.WaitingForSquad).BeAt(Start);
    }

    // The squad is on its way in file; k1 is ordered 70 m north, off the squad's route. Returns where k1 was sent.
    private static (ScenarioRun Sim, Vec2 SentTo) SquadWithK1SentAway()
    {
        var sim = SquadOnOpenGround();
        sim.Order("rj", new MoveThroughCorridor(Straight()))
            .RunUntil(s => s.Unit("rj").Position.X > 150, TenMinutes, "rj past x = 150");
        var sentTo = new Vec2(sim.Unit("k1").Position.X, 171);
        sim.Order("k1", new MoveTo(sentTo)).Step();
        return (sim, sentTo);
    }

    [Fact]
    public void A_member_ordered_directly_leaves_the_squads_movement()
    {
        var (sim, _) = SquadWithK1SentAway();

        Assert.False(sim.Squad("r1").IsFollowing("k1"));
        Assert.Null(sim.Simulation.SlotOf("k1"));
    }

    [Fact]
    public void The_squad_does_not_wait_for_a_detached_member()
    {
        var (sim, sentTo) = SquadWithK1SentAway();

        sim.RunFor(TimeSpan.FromSeconds(60));

        sim.Unit("k1").Should().BeAt(sentTo);
        sim.Unit("rj").Should().HaveActivity(UnitActivity.Moving);
        foreach (var id in MembersOtherThanTheLeader.Where(id => id != "k1"))
        {
            sim.ShouldBeInSlot(id, toleranceMeters: 1); // the rest of the squad goes on with the leader
        }
    }

    [Fact]
    public void Rejoin_brings_a_detached_member_back_and_the_squad_waits_for_it()
    {
        var (sim, _) = SquadWithK1SentAway();
        sim.RunFor(TimeSpan.FromSeconds(60));

        sim.Order("k1", new Rejoin()).Step();

        Assert.True(sim.Squad("r1").IsFollowing("k1"));
        sim.Unit("rj").Should().HaveActivity(UnitActivity.WaitingForSquad);
        sim.RunUntilSquadSettled("r1", TenMinutes);
        sim.ShouldBeInSlot("k1", toleranceMeters: 1);
    }

    [Fact]
    public void Rejoin_to_a_member_that_is_following_changes_nothing()
    {
        var sim = SquadOnOpenGround();

        sim.Order("k1", new Rejoin()).Step();

        Assert.True(sim.Squad("r1").IsFollowing("k1"));
        sim.Unit("k1").Should().BeIdle();
    }

    [Fact]
    public void Rejoin_is_rejected_for_the_leader_and_for_an_agent_outside_a_squad()
    {
        var sim = SmallSquadWithAnEnemyNextToK2();

        Assert.Throws<OrderRejectedException>(() => sim.Order("rj", new Rejoin()));
        Assert.Throws<OrderRejectedException>(() => sim.Order("red", new Rejoin()));
    }

    [Fact]
    public void A_formation_order_to_anyone_but_the_squad_leader_is_rejected()
    {
        var sim = SmallSquadWithAnEnemyNextToK2();

        Assert.Throws<OrderRejectedException>(() => sim.Order("k2", new SetSquadFormation(SquadFormation.Wedge)));
        Assert.Throws<OrderRejectedException>(() => sim.Order("red", new SetSquadFormation(SquadFormation.Wedge)));
    }
}
