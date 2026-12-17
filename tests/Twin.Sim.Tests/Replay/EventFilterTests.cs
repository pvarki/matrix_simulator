using Twin.Headless;
using Twin.Sim.Events;
using Twin.Sim.Geometry;

namespace Twin.Sim.Tests.Replay;

/// <summary>
/// Listing events of a log by type, agent and enemy (backlog 0015, "Replay tools", RT8), instead of counting in the log
/// by hand. An event "carries an enemy" when it has an <c>EnemyId</c>, as <see cref="EnemySpotted"/> and
/// <see cref="FiredUpon"/> do; a <see cref="ShotFired"/> does not.
/// </summary>
public class EventFilterTests
{
    private static readonly SimEvent[] Log =
    [
        new EnemySpotted(1, "a", "red-1", new Vec2(0, 0)),
        new ShotFired(2, "red-1", "a", Hit: false),
        new EnemySpotted(3, "b", "red-1", new Vec2(0, 0)),
        new EnemySpotted(4, "a", "red-2", new Vec2(0, 0)),
        new FiredUpon(5, "a", "red-1", new Vec2(1, 1), Radius: 10),
    ];

    private static double[] Times(IEnumerable<SimEvent> events) => [.. events.Select(e => e.Time)];

    [Fact]
    public void RT8_no_filter_lists_every_event()
    {
        Assert.Equal(Times(Log), Times(EventFilter.Select(Log, type: null, agentId: null, enemyId: null)));
    }

    [Fact]
    public void RT8_a_type_name_matches_whatever_the_case()
    {
        Assert.Equal([1.0, 3.0, 4.0], Times(EventFilter.Select(Log, "enemyspotted", agentId: null, enemyId: null)));
        Assert.Equal([5.0], Times(EventFilter.Select(Log, "FiredUpon", agentId: null, enemyId: null)));
    }

    [Fact]
    public void RT8_an_agent_filter_keeps_the_events_of_that_agent_in_log_order()
    {
        Assert.Equal([1.0, 4.0, 5.0], Times(EventFilter.Select(Log, type: null, agentId: "a", enemyId: null)));
    }

    [Fact]
    public void RT8_an_enemy_filter_keeps_only_events_that_carry_that_enemy()
    {
        Assert.Equal([1.0, 3.0, 5.0], Times(EventFilter.Select(Log, type: null, agentId: null, enemyId: "red-1")));
    }

    [Fact]
    public void RT8_filters_given_together_all_have_to_hold()
    {
        Assert.Equal([1.0], Times(EventFilter.Select(Log, "EnemySpotted", "a", "red-1")));
    }

    [Theory]
    [InlineData("FiredUpon")]
    [InlineData("firedupon")]
    [InlineData("EnemySpotted")]
    public void RT11_the_name_of_an_event_type_is_known_whatever_the_case(string name)
    {
        Assert.True(EventFilter.IsEventType(name));
    }

    [Theory]
    [InlineData("FireUpon")]
    [InlineData("")]
    [InlineData("all")]
    public void RT11_any_other_name_is_not_an_event_type(string name)
    {
        // A mistyped name must not read as "no such event in the run" (review of #106).
        Assert.False(EventFilter.IsEventType(name));
    }
}
