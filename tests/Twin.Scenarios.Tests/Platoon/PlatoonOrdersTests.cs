using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Platoon;

/// <summary>
/// Edge cases of the platoon's move (backlog 0025), found in review after P1: another order to the platoon leader, an
/// order straight to a follower, the leader-group spacing setting, and a leader-group member put into a squad.
/// </summary>
public class PlatoonOrdersTests
{
    private static readonly Vec2 Head = new(400, 151);
    private static readonly Vec2 Destination = new(1000, 151);

    // A point well off the platoon's route, west and north of where the platoon stands.
    private static readonly Vec2 Elsewhere = new(200, 250);

    private static ScenarioRun Platoon(Twin.Sim.Platoons.PlatoonDoctrine? doctrine = null)
    {
        var scenario = Scenario.ForPlatoon()
            .WithTerrain(TestMap.Create(widthMeters: 1400, heightMeters: 300).Build())
            .WithPlatoon(SpecPlatoon.Reference(), Head);
        if (doctrine is not null)
        {
            scenario.WithPlatoonDoctrine(doctrine);
        }

        return scenario.Build();
    }

    [Fact]
    public void A_stop_to_the_platoon_leader_halts_the_whole_platoon()
    {
        var sim = Platoon()
            .Order(SpecPlatoon.Leader, new MoveTo(Destination))
            .RunFor(TimeSpan.FromMinutes(2))
            .Order(SpecPlatoon.Leader, new Stop())
            .RunUntilPlatoonSettled(SpecPlatoon.Reference(), TimeSpan.FromMinutes(1));

        sim.ShouldStayStill(SpecPlatoon.Reference(), TimeSpan.FromMinutes(1));
        Assert.True(sim.Unit(SpecPlatoon.SquadLeaderOf(1)).Position.X < Destination.X - 100,
            $"Expected the 1st squad's leader to halt well short of the destination.{Environment.NewLine}{sim.Describe()}");
    }

    [Fact]
    public void An_order_straight_to_a_squad_leader_before_the_command_reaches_it_stands()
    {
        var sim = Platoon().Order(SpecPlatoon.Leader, new MoveTo(Destination)).Step();
        sim.Order(SpecPlatoon.SquadLeaderOf(2), new MoveTo(Elsewhere))
            .RunUntilPlatoonSettled(SpecPlatoon.Reference(), TimeSpan.FromMinutes(20));

        Assert.True(sim.Unit(SpecPlatoon.SquadLeaderOf(2)).Position.Xy.DistanceTo(Elsewhere) < 1,
            $"Expected r2.rj at {Elsewhere}.{Environment.NewLine}{sim.Describe()}");
        Assert.True(sim.Unit(SpecPlatoon.SquadLeaderOf(1)).Position.X > Destination.X - 100,
            $"Expected the rest of the platoon to go on without the 2nd squad.{Environment.NewLine}{sim.Describe()}");
    }

    [Fact]
    public void An_order_straight_to_a_messenger_on_the_move_takes_it_out_of_the_platoons_move()
    {
        var sim = Platoon()
            .Order(SpecPlatoon.Leader, new MoveTo(Destination))
            .RunFor(TimeSpan.FromMinutes(1))
            .Order(SpecPlatoon.Messenger1, new MoveTo(Elsewhere))
            .RunUntilPlatoonSettled(SpecPlatoon.Reference(), TimeSpan.FromMinutes(20));

        Assert.True(sim.Unit(SpecPlatoon.Messenger1).Position.Xy.DistanceTo(Elsewhere) < 1,
            $"Expected l1 at {Elsewhere}.{Environment.NewLine}{sim.Describe()}");
    }

    [Fact]
    public void A_smaller_leader_group_distance_draws_the_leader_group_in()
    {
        const double Meters = 4;
        var sim = Platoon(SpecPlatoon.Doctrine with { LeaderGroupMeters = Meters })
            .Order(SpecPlatoon.Leader, new MoveTo(Destination))
            .RunUntilPlatoonSettled(SpecPlatoon.Reference(), TimeSpan.FromMinutes(20));

        var leader = sim.Unit(SpecPlatoon.Leader).Position.Xy;
        foreach (var id in new[] { SpecPlatoon.ForwardObserver, SpecPlatoon.Messenger1, SpecPlatoon.Messenger2 })
        {
            var distance = sim.Unit(id).Position.Xy.DistanceTo(leader);
            Assert.True(distance <= Meters,
                $"Expected {id} within {Meters} m of the JJ once settled, but it is {distance:0.##} m away.{Environment.NewLine}{sim.Describe()}");
        }
    }

    [Fact]
    public void A_member_of_a_platoons_leader_group_cannot_be_put_into_a_squad()
    {
        var sim = Platoon();
        var squad = new SquadDefinition("x", ["a"], [new SquadMember(SpecPlatoon.Messenger1, SquadRole.SquadLeader, "a")]);

        var error = Assert.Throws<ArgumentException>(() => sim.Simulation.AddSquad(squad));
        Assert.Contains("platoon", error.Message, StringComparison.Ordinal);
    }
}
