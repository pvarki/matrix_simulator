namespace Twin.Architecture.Tests;

/// <summary>
/// Backlog 0015 B3.7: the drill's decisions and its cover search are decision code (ADR 0019, "Where the code goes"), so
/// they live in <c>Twin.Sim.Decisions</c>, where <c>BeliefBoundaryTests</c> keeps them from reading the truth.
/// </summary>
public class DecisionPlacementTests
{
    [Theory]
    [InlineData("CoverSearch")]
    [InlineData("DrillDecisions")]
    public void The_drills_decision_code_lives_in_the_decisions_namespace(string name)
    {
        var assembly = typeof(Twin.Sim.Simulation).Assembly;

        Assert.True(assembly.GetType("Twin.Sim.Decisions." + name) is not null,
            $"Twin.Sim.Decisions.{name} should exist (backlog 0015 B3.7)");
        Assert.Null(assembly.GetType("Twin.Sim.Systems." + name));
    }
}
