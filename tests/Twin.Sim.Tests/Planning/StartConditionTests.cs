using Twin.Sim.Decisions.Planning;
using static Twin.Sim.Tests.Planning.SpecPlanning;

namespace Twin.Sim.Tests.Planning;

/// <summary>
/// Start conditions on plan steps (backlog 0023, criterion 9; ADR 0020 section 2, "Output: a plan"). A method names its
/// own subtasks, counted from 0; the plan names steps, counted from 1. The engine only translates: it does not
/// evaluate a condition.
/// </summary>
public class StartConditionTests
{
    private static readonly PlanFact AtTheLine = PlanFact.Of("at", "s2", "line");

    // Support, then a flank in two moves while the support fires, then the assault when the flank is done and at the line:
    //   1. support(s1)
    //   2. move(s2, a)       when active(1)
    //   3. move(s2, line)    when active(1), done(2)
    //   4. assault(s3)       when done(2), done(3), at(s2, line)
    private static PlanResult<string> FlankPlan() => Plan(
        Domain([Op("support"), Op("move"), Op("assault")],
            Always("attack", "flank-right",
                Sub("support", "s1"),
                Sub("flank", "s2").StartWhen(StartCondition.Active(0)),
                Sub("assault", "s3").StartWhen(StartCondition.Done(1), StartCondition.Holds(AtTheLine))),
            Always("flank", "by-bounds",
                Sub("move", "s2", "a"),
                Sub("move", "s2", "line").StartWhen(StartCondition.Done(0)))),
        State(),
        Attack);

    [Fact]
    public void A_step_with_no_condition_may_start_at_once()
    {
        Assert.Empty(FlankPlan().Steps[0].StartWhen);
    }

    [Fact]
    public void A_condition_on_an_earlier_subtask_names_that_subtasks_step()
    {
        var domain = Domain([Op("support"), Op("move")],
            Always("attack", "flank", Sub("support", "s1"), Sub("move", "s2", "a").StartWhen(StartCondition.Active(0))));

        var result = Plan(domain, State(), Attack);

        StepCondition[] expected = [StepCondition.Active(1)];
        Assert.Equal(expected, result.Steps[1].StartWhen);
    }

    [Fact]
    public void A_condition_on_a_compound_subtask_goes_to_every_step_under_it_before_the_steps_own()
    {
        var steps = FlankPlan().Steps;

        StepCondition[] firstMove = [StepCondition.Active(1)];
        StepCondition[] secondMove = [StepCondition.Active(1), StepCondition.Done(2)]; // the method's subtask 0 is step 2
        Assert.Equal(["move(s2, a)", "move(s2, line)"], new[] { steps[1].Action, steps[2].Action });
        Assert.Equal(firstMove, steps[1].StartWhen);
        Assert.Equal(secondMove, steps[2].StartWhen);
    }

    [Fact]
    public void Done_for_a_compound_subtask_means_every_step_under_it_is_done()
    {
        var assault = FlankPlan().Steps[3];

        StepCondition[] expected = [StepCondition.Done(2), StepCondition.Done(3), StepCondition.Holds(AtTheLine)];
        Assert.Equal("assault(s3)", assault.Action);
        Assert.Equal(expected, assault.StartWhen);
    }

    [Fact]
    public void A_fact_condition_is_passed_on_and_not_evaluated()
    {
        // The state does not hold the fact, and the plan is still made: the condition is for whoever carries the plan out.
        var domain = Domain([Op("assault")],
            Always("attack", "wait-for-the-line", Sub("assault", "s3").StartWhen(StartCondition.Holds(AtTheLine))));

        var result = Plan(domain, State(), Attack);

        StepCondition[] expected = [StepCondition.Holds(AtTheLine)];
        Assert.True(result.Succeeded);
        Assert.Equal(expected, result.Steps[0].StartWhen);
    }

    [Theory]
    [InlineData(1)] // itself
    [InlineData(2)] // a later subtask
    [InlineData(-1)]
    public void A_condition_that_does_not_name_an_earlier_subtask_is_a_fault_in_the_library(int subtask)
    {
        var domain = Domain([Op("support"), Op("move"), Op("assault")],
            Always("attack", "flank",
                Sub("support", "s1"),
                Sub("move", "s2", "a").StartWhen(StartCondition.Done(subtask)),
                Sub("assault", "s3")));

        Assert.Throws<PlanningDomainException>(() => Plan(domain, State(), Attack));
    }

    [Fact]
    public void Active_for_a_compound_subtask_is_a_fault_in_the_library()
    {
        var domain = Domain([Op("move"), Op("assault")],
            Always("attack", "flank", Sub("flank", "s2"), Sub("assault", "s3").StartWhen(StartCondition.Active(0))),
            Always("flank", "by-bounds", Sub("move", "s2", "a"), Sub("move", "s2", "line")));

        Assert.Throws<PlanningDomainException>(() => Plan(domain, State(), Attack));
    }
}
