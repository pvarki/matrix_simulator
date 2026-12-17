using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Platoon;

/// <summary>
/// Squads in line (ryhmärivi) on the move (backlog 0025 P1: PL1–PL4). Offsets are <c>(along, across)</c> from the
/// platoon leader (JJ), along its route and across it (positive to the left). The JJ walks the route. Every squad moves
/// in squad file, side by side, left to right: the 2nd squad, the 1st squad, the JJ's group, the 3rd squad. The squad
/// leaders are level with the JJ: the 1st at (0, +25), the 2nd 50 m further left at (0, +75), the 3rd at (0, −25). The
/// forward observer, the messengers and the deputy stay within 10 m of the JJ. Read from figure 33, with squads 2 and 3
/// placed as in the ISKU drill (2 left, 3 right); decided by the developer on 2026-12-17, provisional until the product
/// owner confirms.
/// </summary>
public class PlatoonLineTests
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
            .WithPlatoon(SpecPlatoon.Reference(Twin.Sim.Platoons.PlatoonFormation.Line), Head)
            .Build();

    private static ScenarioRun FormedUp() =>
        Platoon()
            .Order(SpecPlatoon.Leader, new MoveTo(Destination))
            .RunUntil(s => s.Unit(SpecPlatoon.Leader).Position.X > FormedUpX, TwentyMinutes, $"jj past x = {FormedUpX}");

    private static (double Along, double Across) FromJj(ScenarioRun sim, string unitId) =>
        SpecPlatoon.Offset(sim.Unit(SpecPlatoon.Leader).Position.Xy, East, sim.Unit(unitId).Position.Xy);

    private static IEnumerable<string> MembersOf(int squad) => SpecPlatoon.Squad(squad).Members.Select(m => m.UnitId);

    private static IEnumerable<string> JjsGroup => LeaderGroupButJj.Prepend(SpecPlatoon.Leader);

    [Fact]
    public void PL1_in_line_every_squad_moves_in_squad_file()
    {
        var sim = FormedUp();

        Assert.Equal(Twin.Sim.Platoons.PlatoonFormation.Line, sim.Platoon(SpecPlatoon.PlatoonId).Formation);
        foreach (var squad in new[] { "r1", "r2", "r3" })
        {
            Assert.Equal(SquadFormation.File, sim.Squad(squad).Formation);
            sim.ShouldAllBeInSlots(squad, Tolerance);
        }
    }

    [Theory]
    [InlineData(1, SpecPlatoon.LineInnerMeters)]
    [InlineData(2, SpecPlatoon.LineInnerMeters + SpecPlatoon.LineOuterMeters)]
    [InlineData(3, -SpecPlatoon.LineInnerMeters)]
    public void PL2_once_formed_up_the_squad_leaders_stand_at_their_offsets_level_with_the_jj(int squad, double across)
    {
        var sim = FormedUp();

        var leader = SpecPlatoon.SquadLeaderOf(squad);
        var (actualAlong, actualAcross) = FromJj(sim, leader);
        Assert.True(
            Math.Abs(actualAlong) <= Tolerance && Math.Abs(actualAcross - across) <= Tolerance,
            $"{leader} is at ({actualAlong:0.#}, {actualAcross:0.#}) from jj, expected (0, {across}) ± {Tolerance} m");
    }

    [Fact]
    public void PL3_left_to_right_the_order_is_the_2nd_squad_the_1st_squad_the_jjs_group_the_3rd_squad()
    {
        var sim = FormedUp();

        // Every member of each element is further left than every member of the next one.
        (string Name, IEnumerable<string> Members)[] leftToRight =
        [
            ("the 2nd squad", MembersOf(2)),
            ("the 1st squad", MembersOf(1)),
            ("the jj's group", JjsGroup),
            ("the 3rd squad", MembersOf(3)),
        ];
        for (var i = 0; i + 1 < leftToRight.Length; i++)
        {
            var (left, leftMembers) = leftToRight[i];
            var (right, rightMembers) = leftToRight[i + 1];
            var leftmostOfRight = rightMembers.MaxBy(id => FromJj(sim, id).Across)!;
            var rightmostOfLeft = leftMembers.MinBy(id => FromJj(sim, id).Across)!;
            Assert.True(FromJj(sim, rightmostOfLeft).Across > FromJj(sim, leftmostOfRight).Across,
                $"{rightmostOfLeft} of {left} ({FromJj(sim, rightmostOfLeft).Across:0.#} m across) is not left of " +
                $"{leftmostOfRight} of {right} ({FromJj(sim, leftmostOfRight).Across:0.#} m across)");
        }
    }

    [Fact]
    public void PL4_the_leader_group_and_the_deputy_stay_within_10_m_of_the_jj_on_the_move()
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
    public void PL5_the_platoon_arrives_when_the_first_squad_reaches_the_destination_and_nobody_goes_past_it()
    {
        var platoon = SpecPlatoon.Reference(Twin.Sim.Platoons.PlatoonFormation.Line);
        var arrival = new Vec2(1000, Head.Y);
        var sim = Platoon().Order(SpecPlatoon.Leader, new MoveTo(arrival));

        sim.RunUntilPlatoonSettled(platoon, TimeSpan.FromMinutes(30));

        sim.ShouldHaveArrivedWithTheFirstSquad(platoon, arrival, East, Tolerance);
        sim.ShouldStayStill(platoon, TimeSpan.FromSeconds(10));
    }
}
