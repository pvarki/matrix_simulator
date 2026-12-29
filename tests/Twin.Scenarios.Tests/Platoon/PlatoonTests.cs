using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Platoon;

/// <summary>
/// Forming a platoon and passing orders down to its squads (backlog 0025: PM1, PM2, PM2b, PM7). A jäger platoon is a
/// leader group (platoon leader, deputy, forward observer, two messengers) and three squads already formed on the map.
/// <list type="bullet">
/// <item>PM1: a platoon is formed with its leader, formation and squads in order; invalid platoons are rejected.</item>
/// <item>PM2: an order to the platoon leader is passed on as a command; each squad leader acts on it after its own
/// reaction time (<see cref="SpecSquad.ExperiencedReactionSeconds"/>).</item>
/// <item>PM2b: an order given to a squad leader directly still moves only that squad.</item>
/// <item>PM7: the same seed gives the same event log.</item>
/// </list>
/// </summary>
public class PlatoonTests
{
    private static readonly Vec2 Head = new(400, 151);
    private static readonly Vec2 East = new(900, 151);
    private static readonly TimeSpan Plenty = TimeSpan.FromSeconds(10);
    private static readonly string[] ThreeSquads = ["r1", "r2", "r3"];

    private static RasterWorld Map => TestMap.Create(widthMeters: 1000, heightMeters: 300).Build();

    private static ScenarioRun ReferencePlatoon(Twin.Sim.Platoons.PlatoonFormation formation = Twin.Sim.Platoons.PlatoonFormation.File, ulong seed = 1) =>
        Scenario.ForPlatoon()
            .WithSeed(seed)
            .WithTerrain(Map)
            .WithPlatoon(SpecPlatoon.Reference(formation), Head)
            .Build();

    // Squads r1–r4 formed in rows from (100, 50 n), and two leader groups ("" and "2") of fighters standing free:
    // jj, jvj, tj, l1, l2 and jj2, jvj2, tj2, l12, l22. No platoon yet.
    private static ScenarioRun SquadsWithoutPlatoon()
    {
        var scenario = Scenario.ForPlatoon().WithTerrain(Map);
        for (var n = 1; n <= 4; n++)
        {
            scenario.WithSquad(SpecPlatoon.Squad(n), new Vec2(100, 50 * n));
        }

        var x = 500.0;
        foreach (var suffix in new[] { "", "2" })
        {
            foreach (var member in LeaderGroup(suffix))
            {
                scenario.WithFighter(member.UnitId, new Vec2(x, 250), Side.Blue, RulesOfEngagement.HoldFire,
                    experience: SpecSquad.Experienced);
                x += SpecPlatoon.PlacementSpacingMeters;
            }
        }

        return scenario.Build();
    }

    private static List<Twin.Sim.Platoons.PlatoonMember> LeaderGroup(string suffix = "") =>
    [
        new(SpecPlatoon.Leader + suffix, Twin.Sim.Platoons.PlatoonRole.PlatoonLeader),
        new(SpecPlatoon.Deputy + suffix, Twin.Sim.Platoons.PlatoonRole.Deputy),
        new(SpecPlatoon.ForwardObserver + suffix, Twin.Sim.Platoons.PlatoonRole.ForwardObserver),
        new(SpecPlatoon.Messenger1 + suffix, Twin.Sim.Platoons.PlatoonRole.Messenger),
        new(SpecPlatoon.Messenger2 + suffix, Twin.Sim.Platoons.PlatoonRole.Messenger),
    ];

    private static Twin.Sim.Platoons.PlatoonDefinition Valid(IReadOnlyList<Twin.Sim.Platoons.PlatoonMember>? leaderGroup = null, IReadOnlyList<string>? squads = null) =>
        new(SpecPlatoon.PlatoonId, leaderGroup ?? LeaderGroup(), squads ?? ThreeSquads);

    private static void FormingIsRejected(Twin.Sim.Platoons.PlatoonDefinition platoon)
    {
        var sim = SquadsWithoutPlatoon();
        Assert.Throws<ArgumentException>(() => sim.Simulation.AddPlatoon(platoon));
    }

    // ---- PM1: forming a platoon ----

    [Fact]
    public void PM1_a_platoon_is_formed_from_a_leader_group_and_squads_already_on_the_map()
    {
        var platoon = ReferencePlatoon().Platoon(SpecPlatoon.PlatoonId);

        Assert.Equal(SpecPlatoon.PlatoonId, platoon.Id);
        Assert.Equal(SpecPlatoon.Leader, platoon.LeaderId);
        Assert.Equal(ThreeSquads, platoon.Squads);
    }

    [Theory]
    [InlineData(Twin.Sim.Platoons.PlatoonFormation.File)]
    [InlineData(Twin.Sim.Platoons.PlatoonFormation.Wedge)]
    [InlineData(Twin.Sim.Platoons.PlatoonFormation.Line)]
    public void PM1_a_platoon_is_formed_in_the_formation_it_is_given(Twin.Sim.Platoons.PlatoonFormation formation)
    {
        var platoon = ReferencePlatoon(formation).Platoon(SpecPlatoon.PlatoonId);

        Assert.Equal(formation, platoon.Formation);
    }

    [Fact]
    public void PM1_a_platoon_without_a_platoon_leader_is_rejected() =>
        FormingIsRejected(Valid(LeaderGroup().Where(m => m.Role != Twin.Sim.Platoons.PlatoonRole.PlatoonLeader).ToList()));

    // Decided 2026-12-17: the reference platoon is the usual one, but a platoon may have more or fewer squads and
    // leader-group members; only its platoon leader is required. A squad may also stand alone, outside any platoon.

    [Fact]
    public void PM1_a_platoon_of_only_a_platoon_leader_and_two_squads_is_formed()
    {
        var sim = SquadsWithoutPlatoon();

        var platoon = sim.Simulation.AddPlatoon(Valid(
            LeaderGroup().Where(m => m.Role == Twin.Sim.Platoons.PlatoonRole.PlatoonLeader).ToList(), ["r1", "r2"]));

        Assert.Equal(SpecPlatoon.Leader, platoon.LeaderId);
        Assert.Equal(["r1", "r2"], platoon.Squads);
    }

    [Fact]
    public void PM1_a_platoon_of_four_squads_and_three_messengers_is_formed()
    {
        var sim = SquadsWithoutPlatoon();

        var platoon = sim.Simulation.AddPlatoon(Valid(
            [.. LeaderGroup(), new(SpecPlatoon.Messenger1 + "2", Twin.Sim.Platoons.PlatoonRole.Messenger)],
            ["r1", "r2", "r3", "r4"]));

        Assert.Equal(["r1", "r2", "r3", "r4"], platoon.Squads);
    }

    [Fact]
    public void PM1_a_squad_outside_the_platoon_stays_a_squad_of_its_own()
    {
        var sim = SquadsWithoutPlatoon();

        sim.Simulation.AddPlatoon(Valid());

        Assert.DoesNotContain("r4", sim.Platoon(SpecPlatoon.PlatoonId).Squads);
        sim.Order(SpecPlatoon.SquadLeaderOf(4), new MoveTo(new Vec2(300, 200))).RunFor(TimeSpan.FromSeconds(30));
        Assert.True(sim.Unit(SpecPlatoon.SquadLeaderOf(4)).Position.X > 110, "r4's leader should move on its own order");
        Assert.True(sim.Unit(SpecPlatoon.Leader).IsIdle, "the platoon leader should not move for a squad outside its platoon");
    }

    [Fact]
    public void PM1_a_platoon_with_two_platoon_leaders_is_rejected() =>
        FormingIsRejected(Valid(LeaderGroup()
            .Select(m => m.UnitId == SpecPlatoon.Messenger1 ? m with { Role = Twin.Sim.Platoons.PlatoonRole.PlatoonLeader } : m).ToList()));

    [Fact]
    public void PM1_a_platoon_with_an_unknown_squad_is_rejected() =>
        FormingIsRejected(Valid(squads: ["r1", "r2", "r9"]));

    [Fact]
    public void PM1_a_leader_group_member_who_is_not_on_the_map_is_rejected() =>
        FormingIsRejected(Valid([.. LeaderGroup(), new("ghost", Twin.Sim.Platoons.PlatoonRole.Messenger)]));

    [Fact]
    public void PM1_a_leader_group_member_who_is_in_a_squad_is_rejected() =>
        FormingIsRejected(Valid([.. LeaderGroup(), new(SpecPlatoon.MemberOf(4, "j2"), Twin.Sim.Platoons.PlatoonRole.Messenger)]));

    [Fact]
    public void PM1_the_same_unit_twice_in_the_leader_group_is_rejected() =>
        FormingIsRejected(Valid([.. LeaderGroup(), new(SpecPlatoon.Messenger1, Twin.Sim.Platoons.PlatoonRole.Messenger)]));

    [Fact]
    public void PM1_a_squad_already_in_another_platoon_is_rejected()
    {
        var sim = SquadsWithoutPlatoon();
        sim.Simulation.AddPlatoon(Valid());

        Assert.Throws<ArgumentException>(() => sim.Simulation.AddPlatoon(new Twin.Sim.Platoons.PlatoonDefinition("p2", LeaderGroup("2"), ["r4", "r1"])));
    }

    [Fact]
    public void PM1_a_second_platoon_with_the_same_id_is_rejected()
    {
        var sim = SquadsWithoutPlatoon();
        sim.Simulation.AddPlatoon(Valid());

        Assert.Throws<ArgumentException>(() =>
            sim.Simulation.AddPlatoon(new Twin.Sim.Platoons.PlatoonDefinition(SpecPlatoon.PlatoonId, LeaderGroup("2"), ["r4"])));
    }

    // ---- PM2: the platoon leader passes an order to its squads ----

    [Fact]
    public void PM2_an_order_to_the_platoon_leader_reaches_each_squad_leader_after_its_reaction_time()
    {
        var sim = ReferencePlatoon();

        var command = sim.Command(SpecPlatoon.Leader, new MoveTo(East));
        sim.RunFor(Plenty);

        for (var n = 1; n <= 3; n++)
        {
            sim.ShouldHaveActedOn(SpecPlatoon.SquadLeaderOf(n), command, SpecSquad.ExperiencedReactionSeconds);
        }
    }

    [Fact]
    public void PM2a_the_platoon_leaders_command_is_logged_with_the_platoons_id_and_no_squad()
    {
        var sim = ReferencePlatoon();

        var command = sim.Command(SpecPlatoon.Leader, new MoveTo(East));

        Assert.Equal(SpecPlatoon.PlatoonId, command.PlatoonId);
        Assert.Null(command.SquadId);
    }

    [Fact]
    public void PM2b_an_order_to_a_squad_leader_directly_moves_only_that_squad()
    {
        var sim = ReferencePlatoon();
        var start = Enumerable.Range(1, 3).ToDictionary(n => n, n => sim.Unit(SpecPlatoon.SquadLeaderOf(n)).Position.Xy);
        var leaderAt = sim.Unit(SpecPlatoon.Leader).Position.Xy;

        sim.Order(SpecPlatoon.SquadLeaderOf(2), new MoveTo(East)).RunFor(TimeSpan.FromSeconds(30));

        Assert.True(sim.Unit(SpecPlatoon.SquadLeaderOf(2)).Position.X > start[2].X + 10, "r2.rj should have moved east");
        sim.Unit(SpecPlatoon.SquadLeaderOf(1)).Should().BeAt(start[1], toleranceMeters: 0.01).BeIdle();
        sim.Unit(SpecPlatoon.SquadLeaderOf(3)).Should().BeAt(start[3], toleranceMeters: 0.01).BeIdle();
        sim.Unit(SpecPlatoon.Leader).Should().BeAt(leaderAt, toleranceMeters: 0.01).BeIdle();
    }

    // ---- PM7: determinism ----

    private static string PlatoonMovingEast(ulong seed)
    {
        var sim = ReferencePlatoon(seed: seed);
        sim.Order(SpecPlatoon.Leader, new MoveTo(East)).RunFor(TimeSpan.FromMinutes(2));
        return EventLog.ToJsonLines(sim.Events);
    }

    [Fact]
    public void PM7_a_platoon_moving_with_the_same_seed_gives_byte_identical_logs()
    {
        var first = PlatoonMovingEast(seed: 1);
        var second = PlatoonMovingEast(seed: 1);

        Assert.Contains("CommandReceived", first, StringComparison.Ordinal);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(first), System.Text.Encoding.UTF8.GetBytes(second));
    }
}
