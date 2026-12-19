using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Platoon;

/// <summary>
/// Joukkueavorivi on the move (backlog 0025 P1: PL1–PL4). Offsets are <c>(along, across)</c> from the platoon leader
/// (JJ), along its route and across it (positive to the left). The JJ walks the route. Every squad moves in squad open
/// line (avorivi), side by side, so the whole platoon is one line: left to right the 1st, 2nd and 3rd squad, the end men
/// of neighbouring squads 8 m apart. The line walks 10 m ahead of the JJ, the 2nd squad's middle on the JJ's route; the
/// JJ's group (forward observer, messengers, deputy) follows within 10 m of the JJ, behind the line. Decided by the
/// developer on 2026-12-19 after the squads-in-file version (three files side by side) was rejected; provisional until
/// the product owner confirms.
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

    private static readonly int[] AllSquads = [1, 2, 3];

    private static IEnumerable<string> EverySquadMember => AllSquads.SelectMany(MembersOf);

    private static double Along(ScenarioRun sim, IEnumerable<string> ids) => ids.Average(id => FromJj(sim, id).Along);

    private static double Middle(ScenarioRun sim, int squad) => MembersOf(squad).Average(id => FromJj(sim, id).Across);

    [Fact]
    public void PL1_in_joukkueavorivi_every_squad_moves_in_squad_open_line()
    {
        var sim = FormedUp();

        Assert.Equal(Twin.Sim.Platoons.PlatoonFormation.Line, sim.Platoon(SpecPlatoon.PlatoonId).Formation);
        foreach (var squad in new[] { "r1", "r2", "r3" })
        {
            Assert.Equal(SquadFormation.OpenLine, sim.Squad(squad).Formation);
            sim.ShouldAllBeInSlots(squad, Tolerance);
        }
    }

    [Fact]
    public void PL2_once_formed_up_the_whole_platoon_walks_level_in_one_line_ahead_of_the_jj()
    {
        var sim = FormedUp();

        foreach (var id in EverySquadMember)
        {
            var (along, _) = FromJj(sim, id);
            Assert.True(Math.Abs(along - SpecPlatoon.LineLeadMeters) <= Tolerance,
                $"{id} is {along:0.#} m ahead of jj, expected {SpecPlatoon.LineLeadMeters} ± {Tolerance} m (one line)");
        }
    }

    [Fact]
    public void PL2_the_middle_of_the_2nd_squad_is_on_the_jjs_route()
    {
        var sim = FormedUp();

        var middle = Middle(sim, 2);
        Assert.True(Math.Abs(middle) <= Tolerance,
            $"the 2nd squad's middle is {middle:0.#} m across from jj, expected 0 ± {Tolerance} m");
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    public void PL3_left_to_right_the_squads_are_1_2_3_with_8_m_between_their_end_men(int left, int right)
    {
        var sim = FormedUp();

        var rightEndOfLeft = MembersOf(left).Min(id => FromJj(sim, id).Across);
        var leftEndOfRight = MembersOf(right).Max(id => FromJj(sim, id).Across);
        var gap = rightEndOfLeft - leftEndOfRight;
        Assert.True(Math.Abs(gap - SpecPlatoon.LineGapMeters) <= Tolerance,
            $"between squad {left} and squad {right} (to its right) the end men are {gap:0.#} m apart, expected " +
            $"{SpecPlatoon.LineGapMeters} ± {Tolerance} m");
    }

    [Fact]
    public void PL3_the_jjs_group_walks_behind_the_line()
    {
        var sim = FormedUp();

        var line = Along(sim, EverySquadMember);
        foreach (var id in JjsGroup)
        {
            var (along, _) = FromJj(sim, id);
            Assert.True(along < line - Tolerance,
                $"{id} is {along:0.#} m along from jj, expected behind the line at {line:0.#} m");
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
