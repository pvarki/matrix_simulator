using Twin.Sim.Belief;
using Twin.Sim.Decisions;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Sim.Tests.Decisions;

/// <summary>
/// The platoon leader's situation estimate (backlog 0026, part 2): the facts the planner and the execution monitor read,
/// built from a hand-made <see cref="ILeaderView"/>. What the platoon leader does not know gives no fact, so a method can
/// tell "weak" from "not known". Each test compares the whole list of facts, so an extra fact fails it too.
/// </summary>
public class SituationEstimateTests
{
    private static SquadReport Report(string squadId) => SquadReport.NoReport(squadId, squadId + "-leader");

    private static SquadReport Estimates(string squadId, bool strong, double at, params string[] enemies) =>
        Report(squadId) with { Enemy = new SquadEnemyEstimate(enemies.Length, false, strong, enemies), EnemyAt = at };

    private static string[] Facts(Contact[] contacts, params SquadReport[] squads)
    {
        var view = new SpecLeaderView(TestMap.Create(widthMeters: 100, heightMeters: 100).Build(), new Vec2(50, 10), contacts, squads);
        return [.. SituationEstimate.From(view).Facts.Select(f => f.ToString())];
    }

    [Fact]
    public void A_squad_that_has_not_reported_is_known_only_by_its_id()
    {
        Assert.Equal(["squad(s1)"], Facts([], Report("s1")));
    }

    [Theory]
    [InlineData(SquadStage.Starting, "starting")]
    [InlineData(SquadStage.Underway, "underway")]
    [InlineData(SquadStage.Done, "done")]
    [InlineData(SquadStage.Interrupted, "interrupted")]
    [InlineData(SquadStage.Halted, "halted")]
    [InlineData(SquadStage.HoldsLevel, "holds-level")]
    [InlineData(SquadStage.CannotMove, "cannot-move")]
    public void A_reported_stage_is_one_fact(SquadStage stage, string name)
    {
        Assert.Equal(["squad(s1)", $"stage(s1, {name})"], Facts([], Report("s1") with { Stage = stage, StageAt = 5 }));
    }

    [Theory]
    [InlineData(AmmunitionColour.Green, "green")]
    [InlineData(AmmunitionColour.Yellow, "yellow")]
    [InlineData(AmmunitionColour.Red, "red")]
    [InlineData(AmmunitionColour.Black, "black")]
    public void A_reported_ammunition_colour_is_one_fact(AmmunitionColour colour, string name)
    {
        Assert.Equal([$"ammo(s1, {name})", "squad(s1)"], Facts([], Report("s1") with { Ammunition = colour, AmmunitionAt = 5 }));
    }

    [Theory]
    [InlineData(true, "strong")]
    [InlineData(false, "weak")]
    public void Every_enemy_an_estimate_names_is_strong_or_weak(bool strong, string name)
    {
        Assert.Equal(["squad(s1)", $"{name}(E1)", $"{name}(E2)"], Facts([], Estimates("s1", strong, 5, "E1", "E2")));
    }

    [Fact]
    public void An_enemy_no_squad_has_estimated_is_neither_strong_nor_weak()
    {
        var seenByThePlatoonLeader = new Contact("E1", new Vec2(50, 90), 5, ContactSource.Observed, 0);

        Assert.Equal(["squad(s1)"], Facts([seenByThePlatoonLeader], Report("s1")));
    }

    /// <summary>Squad 1 and squad 2 disagree about E1. The later estimate counts; said at the same time, strong counts.</summary>
    [Theory]
    [InlineData(true, 5, false, 8, "weak")]
    [InlineData(true, 8, false, 5, "strong")]
    [InlineData(false, 5, true, 8, "strong")]
    [InlineData(true, 5, false, 5, "strong")]
    [InlineData(false, 5, true, 5, "strong")]
    public void When_squads_disagree_the_latest_estimate_counts_and_strong_wins_a_tie(
        bool strong1, double at1, bool strong2, double at2, string expected)
    {
        Assert.Equal(
            ["squad(s1)", "squad(s2)", $"{expected}(E1)"],
            Facts([], Estimates("s1", strong1, at1, "E1"), Estimates("s2", strong2, at2, "E1")));
    }
}
