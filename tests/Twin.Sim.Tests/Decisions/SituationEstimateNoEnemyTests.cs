using Twin.Sim.Decisions;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Sim.Tests.Decisions;

/// <summary>
/// An edge case of the situation estimate found in review (backlog 0026): a squad that reports it has no enemy
/// (<see cref="SquadReport.Enemy"/> null, <see cref="SquadReport.EnemyAt"/> set) says nothing about another squad's enemy.
/// </summary>
public class SituationEstimateNoEnemyTests
{
    [Fact]
    public void A_later_report_of_no_enemy_leaves_another_squads_estimate_standing()
    {
        var hasEnemy = SquadReport.NoReport("s1", "s1-leader") with
        {
            Enemy = new SquadEnemyEstimate(1, false, true, ["E1"]),
            EnemyAt = 5,
        };
        var noEnemy = SquadReport.NoReport("s2", "s2-leader") with { Contact = SquadContact.None, EnemyAt = 8 };
        var map = TestMap.Create(widthMeters: 100, heightMeters: 100).Build();

        var facts = SituationEstimate.From(new SpecLeaderView(map, new Vec2(50, 10), [], [hasEnemy, noEnemy])).Facts;

        Assert.Equal(["squad(s1)", "squad(s2)", "strong(E1)"], facts.Select(f => f.ToString()));
    }
}
