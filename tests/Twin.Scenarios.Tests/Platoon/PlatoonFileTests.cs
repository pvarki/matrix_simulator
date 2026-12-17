using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Platoon;

/// <summary>
/// The platoon file (joukkuejono, backlog 0025: PF1–PF5), as decided on 2026-12-17. Only the platoon leader (JJ) is
/// ordered; it passes the order to its squads and walks the route itself. Front to back: the 1st squad in squad file;
/// the JJ's group (the JJ, then the forward observer and the two messengers), the JJ
/// <see cref="SpecPlatoon.SquadGapMeters"/> behind the 1st squad's last member; the 2nd squad, its first member
/// <see cref="SpecPlatoon.SquadGapMeters"/> behind the group's rearmost member; the 3rd squad the same gap behind the
/// 2nd; the deputy <see cref="SpecPlatoon.DeputyGapMeters"/> behind the 3rd squad's last member. Everyone walks the JJ's
/// route. The forward observer and the messengers keep within <see cref="SpecPlatoon.LeaderGroupMeters"/> of the JJ.
/// </summary>
public class PlatoonFileTests
{
    private static readonly TimeSpan TwentyMinutes = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan ThirtyMinutes = TimeSpan.FromMinutes(30);
    private static readonly Vec2 East = new(1, 0);
    private static readonly double Tolerance = SpecPlatoon.PlaceToleranceMeters;

    // Open flat ground, 1400 × 300 m. The platoon stands in a close 3 m file on y = 151 (a row of cell centers), its
    // head at x = 400 and its tail 93 m west; the JJ (10th in the file) at x = 373. Formed up, the file is about 330 m
    // long (three 80 m squad files, the leader group and four 20 m gaps), about 100 m of it ahead of the JJ.
    private static readonly Vec2 Head = new(400, 151);

    // For the formed-up checks the route runs on to x = 1300, so the squads ahead of the JJ (about 100 m) are not yet
    // closing up at the destination when the JJ passes FormedUpX. By then the JJ has walked over 500 m, time for the
    // 93 m compressed file to stretch to its full length.
    private static readonly Vec2 FarDestination = new(1300, 151);
    private const double FormedUpX = 900;

    // For the arrival test: 627 m for the JJ, leaving room on the map for the 1st squad ahead of it.
    private static readonly Vec2 Destination = new(1000, 151);

    private static readonly string[] Group =
        [SpecPlatoon.Leader, SpecPlatoon.ForwardObserver, SpecPlatoon.Messenger1, SpecPlatoon.Messenger2];

    private static readonly string[] CloseToTheLeader =
        [SpecPlatoon.ForwardObserver, SpecPlatoon.Messenger1, SpecPlatoon.Messenger2];

    private static IReadOnlyList<string> Everyone => SpecPlatoon.PlacementOrder(SpecPlatoon.Reference());

    private static IReadOnlyList<string> SquadMembers(int n) => SpecPlatoon.Squad(n).Members.Select(m => m.UnitId).ToList();

    /// <summary>The platoon's elements front to back, as the platoon file should hold them.</summary>
    private static IReadOnlyList<(string Name, IReadOnlyList<string> Ids)> Elements =>
    [
        ("squad 1", SquadMembers(1)),
        ("the JJ's group", Group),
        ("squad 2", SquadMembers(2)),
        ("squad 3", SquadMembers(3)),
        ("the deputy", [SpecPlatoon.Deputy]),
    ];

    private static ScenarioRun Platoon() =>
        Scenario.ForPlatoon()
            .WithTerrain(TestMap.Create(widthMeters: 1400, heightMeters: 300).Build())
            .WithPlatoon(SpecPlatoon.Reference(), Head)
            .Build();

    /// <summary>The platoon ordered far east and run until the JJ is well along the route, its file formed up.</summary>
    private static ScenarioRun FormedUp() =>
        Platoon()
            .Order(SpecPlatoon.Leader, new MoveTo(FarDestination))
            .RunUntil(s => s.Unit(SpecPlatoon.Leader).Position.X > FormedUpX, TwentyMinutes, $"jj past x = {FormedUpX}");

    /// <summary>How far ahead of the JJ (positive) or behind it (negative) <paramref name="unitId"/> is, along the route.</summary>
    private static double Along(ScenarioRun sim, string unitId) =>
        SpecPlatoon.Offset(sim.Unit(SpecPlatoon.Leader).Position.Xy, East, sim.Unit(unitId).Position.Xy).Along;

    private static double Front(ScenarioRun sim, IEnumerable<string> ids) => ids.Max(id => Along(sim, id));

    private static double Rear(ScenarioRun sim, IEnumerable<string> ids) => ids.Min(id => Along(sim, id));

    private static string Layout(ScenarioRun sim) =>
        string.Join("; ", Elements.Select(e => $"{e.Name} {Rear(sim, e.Ids):0.#}..{Front(sim, e.Ids):0.#} m"));

    private static void ShouldHoldFileOrder(ScenarioRun sim)
    {
        for (var i = 1; i < Elements.Count; i++)
        {
            var (aheadName, ahead) = Elements[i - 1];
            var (behindName, behind) = Elements[i];
            Assert.True(Rear(sim, ahead) > Front(sim, behind),
                $"{behindName} should follow {aheadName} along the JJ's route; along-offsets from the JJ: {Layout(sim)}");
        }
    }

    private static void ShouldBeGap(string between, double gap, double expected) =>
        Assert.True(Math.Abs(gap - expected) <= Tolerance,
            $"{between}: the gap is {gap:0.##} m, expected {expected} ± {Tolerance} m");

    [Fact]
    public void PF1_once_formed_up_the_squads_follow_one_another_with_the_leader_group_between_the_first_and_second()
    {
        var sim = FormedUp();

        ShouldHoldFileOrder(sim);
    }

    [Fact]
    public void PF2_once_formed_up_the_gaps_between_the_elements_of_the_file_are_twenty_meters()
    {
        var sim = FormedUp();

        // Last and first members by position, so the gap is measured between the elements as they actually walk.
        ShouldBeGap("squad 1's last member → jj",
            Rear(sim, SquadMembers(1)) - Along(sim, SpecPlatoon.Leader), SpecPlatoon.SquadGapMeters);
        ShouldBeGap("the JJ's group's rearmost member → squad 2's first member",
            Rear(sim, Group) - Front(sim, SquadMembers(2)), SpecPlatoon.SquadGapMeters);
        ShouldBeGap("squad 2's last member → squad 3's first member",
            Rear(sim, SquadMembers(2)) - Front(sim, SquadMembers(3)), SpecPlatoon.SquadGapMeters);
        ShouldBeGap("squad 3's last member → jvj",
            Rear(sim, SquadMembers(3)) - Along(sim, SpecPlatoon.Deputy), SpecPlatoon.DeputyGapMeters);
    }

    [Fact]
    public void PF3_once_formed_up_everyone_walks_on_the_leaders_route()
    {
        var sim = FormedUp();

        // The JJ walks the straight route east along y = 151.
        var route = sim.Unit(SpecPlatoon.Leader).Position.Xy;
        Assert.True(Math.Abs(route.Y - Head.Y) <= Tolerance, $"jj strayed off its route to {route}");
        foreach (var id in Everyone)
        {
            var across = SpecPlatoon.Offset(new Vec2(0, Head.Y), East, sim.Unit(id).Position.Xy).Across;
            Assert.True(Math.Abs(across) <= Tolerance,
                $"{id} is {across:0.##} m off the JJ's route (allowed {Tolerance} m) at {sim.Unit(id).Position.Xy}");
        }
    }

    [Fact]
    public void PF4_the_forward_observer_and_the_messengers_stay_close_to_the_leader_from_the_order_until_arrival()
    {
        var sim = Platoon().Order(SpecPlatoon.Leader, new MoveTo(Destination));

        // Checked after every tick until the JJ has arrived.
        var worst = (Id: string.Empty, Meters: 0.0, Time: 0.0);
        sim.RunUntil(
            s =>
            {
                var leader = s.Unit(SpecPlatoon.Leader).Position.Xy;
                foreach (var id in CloseToTheLeader)
                {
                    var distance = s.Unit(id).Position.Xy.DistanceTo(leader);
                    if (distance > worst.Meters)
                    {
                        worst = (id, distance, s.TimeSeconds);
                    }
                }

                // Arrived: the JJ's order is done and the whole platoon stands still (see PF5).
                return s.Unit(SpecPlatoon.Leader).CurrentOrder is null && Everyone.All(id => s.Unit(id).IsIdle);
            },
            ThirtyMinutes,
            "the platoon arrives");

        Assert.True(worst.Meters <= SpecPlatoon.LeaderGroupMeters,
            $"{worst.Id} was {worst.Meters:0.##} m from jj at t = {worst.Time:0.#} s (allowed {SpecPlatoon.LeaderGroupMeters} m)");
    }

    [Fact]
    public void PF5_the_platoon_arrives_when_the_first_squad_reaches_the_destination_and_nobody_goes_past_it()
    {
        var sim = Platoon().Order(SpecPlatoon.Leader, new MoveTo(Destination));

        sim.RunUntilPlatoonSettled(SpecPlatoon.Reference(), ThirtyMinutes);

        sim.ShouldHaveArrivedWithTheFirstSquad(SpecPlatoon.Reference(), Destination, East, Tolerance);
        sim.ShouldStayStill(SpecPlatoon.Reference(), TimeSpan.FromSeconds(10));
        ShouldHoldFileOrder(sim);
    }
}
