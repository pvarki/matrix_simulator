using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Platoon;

/// <summary>
/// The platoon wedge (joukkuekiila) on the move (backlog 0025 P1: PW1–PW4). Offsets are <c>(along, across)</c> from the
/// platoon leader (JJ), along its route and across it (positive to the left). The JJ walks the route. The 1st squad
/// leads in a squad wedge, its leader 50 m ahead of the JJ on the route (+50, 0). The 2nd and 3rd squads follow in squad
/// file on lines parallel to the route, 50 m to the left and right, their leaders level with the JJ: (0, +50) and
/// (0, −50). The forward observer, the messengers and the deputy stay within 10 m of the JJ. Read from figure 32 and
/// decided by the developer on 2026-12-17; provisional until the product owner confirms.
/// </summary>
public class PlatoonWedgeTests
{
    private static readonly TimeSpan TwentyMinutes = TimeSpan.FromMinutes(20);
    private static readonly Vec2 East = new(1, 0);
    private static readonly double Tolerance = SpecPlatoon.PlaceToleranceMeters;

    // Open flat ground, 1400 × 400 m. The platoon starts as a close file on y = 201, its head at x = 400, and the JJ is
    // ordered east to (1300, 201). Left of the route is north. By x = 800 the platoon has had 400 m to form up.
    private static readonly Vec2 Head = new(400, 201);
    private static readonly Vec2 Destination = new(1300, 201);
    private const double FormedUpX = 800;

    private static readonly string[] LeaderGroupButJj =
        [SpecPlatoon.Deputy, SpecPlatoon.ForwardObserver, SpecPlatoon.Messenger1, SpecPlatoon.Messenger2];

    private static ScenarioRun Platoon() =>
        Scenario.ForPlatoon()
            .WithTerrain(TestMap.Create(widthMeters: 1400, heightMeters: 400).Build())
            .WithPlatoon(SpecPlatoon.Reference(Twin.Sim.Platoons.PlatoonFormation.Wedge), Head)
            .Build();

    private static ScenarioRun FormedUp() =>
        Platoon()
            .Order(SpecPlatoon.Leader, new MoveTo(Destination))
            .RunUntil(s => s.Unit(SpecPlatoon.Leader).Position.X > FormedUpX, TwentyMinutes, $"jj past x = {FormedUpX}");

    private static (double Along, double Across) FromJj(ScenarioRun sim, string unitId) =>
        SpecPlatoon.Offset(sim.Unit(SpecPlatoon.Leader).Position.Xy, East, sim.Unit(unitId).Position.Xy);

    private static IEnumerable<string> MembersOf(int squad) => SpecPlatoon.Squad(squad).Members.Select(m => m.UnitId);

    [Fact]
    public void PW1_in_the_platoon_wedge_the_1st_squad_moves_in_a_squad_wedge_and_the_others_in_squad_file()
    {
        var sim = FormedUp();

        Assert.Equal(Twin.Sim.Platoons.PlatoonFormation.Wedge, sim.Platoon(SpecPlatoon.PlatoonId).Formation);
        Assert.Equal(SquadFormation.Wedge, sim.Squad("r1").Formation);
        Assert.Equal(SquadFormation.File, sim.Squad("r2").Formation);
        Assert.Equal(SquadFormation.File, sim.Squad("r3").Formation);
        foreach (var squad in new[] { "r1", "r2", "r3" })
        {
            sim.ShouldAllBeInSlots(squad, Tolerance);
        }
    }

    [Theory]
    [InlineData(1, SpecPlatoon.WedgeLeadMeters, 0)]
    [InlineData(2, 0, SpecPlatoon.SideSquadMeters)]
    [InlineData(3, 0, -SpecPlatoon.SideSquadMeters)]
    public void PW2_once_formed_up_on_a_straight_route_the_squad_leaders_stand_at_their_offsets_from_the_jj(
        int squad, double along, double across)
    {
        var sim = FormedUp();

        var leader = SpecPlatoon.SquadLeaderOf(squad);
        var (actualAlong, actualAcross) = FromJj(sim, leader);
        Assert.True(
            Math.Abs(actualAlong - along) <= Tolerance && Math.Abs(actualAcross - across) <= Tolerance,
            $"{leader} is at ({actualAlong:0.#}, {actualAcross:0.#}) from jj, expected ({along}, {across}) ± {Tolerance} m");
    }

    [Theory]
    [InlineData(2, SpecPlatoon.SideSquadMeters)]
    [InlineData(3, -SpecPlatoon.SideSquadMeters)]
    public void PW3_the_2nd_and_3rd_squads_members_walk_on_lines_parallel_to_the_route_50_m_out(int squad, double across)
    {
        var sim = FormedUp();

        // Measured from the route itself (y = 201), not from the JJ, so the JJ's own sway does not count.
        foreach (var id in MembersOf(squad))
        {
            var (_, actual) = SpecPlatoon.Offset(Head, East, sim.Unit(id).Position.Xy);
            Assert.True(Math.Abs(actual - across) <= Tolerance,
                $"{id} is {actual:0.#} m across the route, expected {across} ± {Tolerance} m");
        }
    }

    [Fact]
    public void PW4_the_leader_group_and_the_deputy_stay_within_10_m_of_the_jj_on_the_move()
    {
        var sim = FormedUp();

        var samples = sim.Sample(TimeSpan.FromSeconds(60), s => LeaderGroupButJj
            .Select(member => (Id: member, Distance: s.Unit(member).Position.Xy.DistanceTo(s.Unit(SpecPlatoon.Leader).Position.Xy)))
            .MaxBy(d => d.Distance));

        var (time, (id, distance)) = samples.MaxBy(s => s.Value.Distance);
        Assert.True(distance <= SpecPlatoon.LeaderGroupMeters,
            $"{id} was {distance:0.#} m from jj at t = {time:0.#} s, expected at most {SpecPlatoon.LeaderGroupMeters} m");
    }

    [Fact]
    public void PW5_the_platoon_arrives_when_the_first_squad_reaches_the_destination_and_nobody_goes_past_it()
    {
        var platoon = SpecPlatoon.Reference(Twin.Sim.Platoons.PlatoonFormation.Wedge);
        var arrival = new Vec2(1000, Head.Y);
        var sim = Platoon().Order(SpecPlatoon.Leader, new MoveTo(arrival));

        sim.RunUntilPlatoonSettled(platoon, TimeSpan.FromMinutes(30));

        sim.ShouldHaveArrivedWithTheFirstSquad(platoon, arrival, East, Tolerance);
        sim.ShouldStayStill(platoon, TimeSpan.FromSeconds(10));
    }
}
