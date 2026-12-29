using Twin.Sim.Decisions.Planning;
using static Twin.Sim.Tests.Planning.SpecPlanning;

namespace Twin.Sim.Tests.Planning;

/// <summary>
/// Facts, tasks and the planning state (backlog 0023, Model). Facts and tasks are values with a fixed text, and the
/// state gives its facts in the order of that text, so nothing in a search depends on insertion or hash order
/// (ADR 0005).
/// </summary>
public class PlanningStateTests
{
    [Fact]
    public void A_fact_is_a_predicate_and_its_arguments()
    {
        var fact = PlanFact.Of("at", "s2", "line");

        Assert.Equal("at", fact.Predicate);
        Assert.Equal(["s2", "line"], fact.Arguments.ToArray());
        Assert.Equal("at(s2, line)", fact.ToString());
    }

    [Fact]
    public void Facts_with_the_same_predicate_and_arguments_are_equal()
    {
        Assert.Equal(PlanFact.Of("at", "s2", "line"), PlanFact.Of("at", "s2", "line"));
        Assert.NotEqual(PlanFact.Of("at", "s2", "line"), PlanFact.Of("at", "line", "s2"));
    }

    [Fact]
    public void A_task_is_a_name_and_its_arguments()
    {
        var task = PlanTask.Of("flank", "s2", "right");

        Assert.Equal("flank", task.Name);
        Assert.Equal(["s2", "right"], task.Arguments.ToArray());
        Assert.Equal("flank(s2, right)", task.ToString());
    }

    [Fact]
    public void Tasks_with_the_same_name_and_arguments_are_equal()
    {
        Assert.Equal(PlanTask.Of("flank", "s2", "right"), PlanTask.Of("flank", "s2", "right"));
        Assert.NotEqual(PlanTask.Of("flank", "s2", "right"), PlanTask.Of("flank", "s2", "left"));
    }

    [Fact]
    public void A_state_has_the_facts_it_was_given_and_no_others()
    {
        var state = State(PlanFact.Of("at", "s2", "line"));

        Assert.True(state.Has(PlanFact.Of("at", "s2", "line")));
        Assert.False(state.Has(PlanFact.Of("at", "s1", "line")));
    }

    [Fact]
    public void A_state_gives_its_facts_in_the_order_of_their_text()
    {
        var state = State(PlanFact.Of("ready", "s1"), PlanFact.Of("at", "s2", "line"), PlanFact.Of("at", "s1", "a"));

        Assert.Equal(["at(s1, a)", "at(s2, line)", "ready(s1)"], state.Facts.Select(f => f.ToString()).ToArray());
    }

    [Fact]
    public void A_fact_given_twice_is_in_the_state_once()
    {
        var state = State(PlanFact.Of("ready", "s1"), PlanFact.Of("ready", "s1"));

        Assert.Single(state.Facts);
    }
}
