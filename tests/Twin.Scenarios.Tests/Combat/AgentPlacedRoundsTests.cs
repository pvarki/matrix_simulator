using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// A fighter's <see cref="AgentPlaced"/> says how many rounds it carries (2026-12-20), for the replay's share of rounds
/// left; an agent that is no fighter carries none.
/// </summary>
public class AgentPlacedRoundsTests
{
    [Fact]
    public void A_fighter_is_placed_with_the_rounds_of_its_weapon()
    {
        var sim = Scenario.ForCombat()
            .WithFighter("blue", new Vec2(50, 50), Side.Blue, RulesOfEngagement.HoldFire)
            .WithUnit("walker", new Vec2(60, 50))
            .Build();

        var placed = sim.Events.OfType<AgentPlaced>().ToDictionary(e => e.AgentId);

        Assert.Equal(SpecShooting.Rifle.Rounds, placed["blue"].Rounds);
        Assert.Null(placed["walker"].Rounds);
    }
}
