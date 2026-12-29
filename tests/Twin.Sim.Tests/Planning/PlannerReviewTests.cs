using Twin.Sim.Decisions.Planning;
using static Twin.Sim.Tests.Planning.SpecPlanning;

namespace Twin.Sim.Tests.Planning;

/// <summary>
/// Edge cases of the HTN engine's search that the review of the implementation found unpinned (backlog 0023,
/// criteria 3, 5, 7–9 and 11): what going back undoes, what the tree and the step numbers look like afterwards, and
/// that a limit ends the search even when an alternative is left.
/// </summary>
public class PlannerReviewTests
{
    private static Operator<string> OpRefusingUnless(string task, PlanFact needed, string reason) =>
        new(task, t => t.ToString()) { Refuses = (state, _) => state.Has(needed) ? null : reason };

    /// <summary>An operator that is always refused: nothing ever adds the fact it needs.</summary>
    private static Operator<string> OpBlocked(string task) => OpRefusingUnless(task, PlanFact.Of("never"), "blocked");

    // Picking the left plans, but the strike then needs the right: the search returns to "pick" and takes the right.
    private static PlanResult<string> PickThenStrike() => Plan(
        Domain(
            [OpAdding("take", "chosen"), OpRefusingUnless("strike", PlanFact.Of("chosen", "right"), "wrong side")],
            Always("attack", "pick-then-strike", Sub("pick", "s1"), Sub("strike", "s1")),
            Always("pick", "left", Sub("take", "left")),
            Always("pick", "right", Sub("take", "right"))),
        State(),
        Attack);

    // ---- 5: what going back undoes ---------------------------------------------------------------------------------

    [Fact]
    public void Going_back_keeps_a_fact_that_held_before_the_step_that_added_it_again()
    {
        // The first method supports, which adds a fact the state already holds, and then fails. Undoing that step
        // must not remove the fact: the second method needs it.
        var supporting = PlanFact.Of("supporting", "s1");
        var domain = Domain([OpAdding("support", "supporting"), OpBlocked("flank"), OpRefusingUnless("check", supporting, "support was lost")],
            Always("attack", "flank", Sub("support", "s1"), Sub("flank", "s2")),
            Always("attack", "other", Sub("check", "s1")));

        var result = Plan(domain, State(supporting), Attack);

        Assert.Equal(["check(s1)"], Actions(result));
    }

    [Fact]
    public void Going_back_restores_a_fact_that_a_step_removed()
    {
        var atStart = PlanFact.Of("at", "s1", "start");
        var leave = new Operator<string>("leave", t => t.ToString()) { Effects = _ => [Effect.Remove(atStart)] };
        var domain = Domain([leave, OpBlocked("flank"), OpRefusingUnless("hold", atStart, "not at the start")],
            Always("attack", "leave-and-flank", Sub("leave", "s1"), Sub("flank", "s1")),
            Always("attack", "hold", Sub("hold", "s1")));

        var result = Plan(domain, State(atStart), Attack);

        Assert.Equal(["hold(s1)"], Actions(result));
    }

    // ---- 11: the tree and the rejections after going back ----------------------------------------------------------

    [Fact]
    public void The_tree_holds_only_the_choices_of_the_final_plan()
    {
        var result = PickThenStrike();

        const string expected =
            "attack(E) [pick-then-strike]\n" +
            "  pick(s1) [right]\n" +
            "    take(right) #1\n" +
            "  strike(s1) #2";
        Assert.Equal(expected, Render(result.Tree!));
    }

    [Fact]
    public void A_step_that_was_planned_twice_is_in_the_tree_once()
    {
        // The mark comes between the pick and the strike, so it is planned after the left pick, dropped, and planned
        // again after the right pick.
        var domain = Domain(
            [OpAdding("take", "chosen"), Op("mark"), OpRefusingUnless("strike", PlanFact.Of("chosen", "right"), "wrong side")],
            Always("attack", "pick-mark-strike", Sub("pick", "s1"), Sub("mark", "s1"), Sub("strike", "s1")),
            Always("pick", "left", Sub("take", "left")),
            Always("pick", "right", Sub("take", "right")));

        var result = Plan(domain, State(), Attack);

        const string expected =
            "attack(E) [pick-mark-strike]\n" +
            "  pick(s1) [right]\n" +
            "    take(right) #1\n" +
            "  mark(s1) #2\n" +
            "  strike(s1) #3";
        Assert.Equal(expected, Render(result.Tree!));
    }

    [Fact]
    public void A_choice_that_planned_and_was_dropped_for_a_later_task_is_not_listed_as_rejected()
    {
        Assert.Empty(PickThenStrike().Rejections);
    }

    [Fact]
    public void A_method_that_gives_no_candidates_is_listed_as_rejected()
    {
        var domain = Domain([Op("go")], new Method("attack", "route", (_, _) => MethodOutcome.Candidates()));

        var result = Plan(domain, State(), Attack);

        Assert.Equal(PlanFailure.NoPlan, result.Failure);
        MethodRejection[] expected = [new(Attack, "route", "", "no candidates")];
        Assert.Equal(expected, result.Rejections);
    }

    // ---- 9 with 5: step numbers in conditions after going back -----------------------------------------------------

    [Fact]
    public void Conditions_name_the_steps_of_the_final_plan_after_the_search_went_back()
    {
        // By the left, "pick" is one step; by the right it is two. The strike waits for all of pick, the finish for
        // the strike:
        //   1. extra(s1)   2. take(right)   3. strike(s1) when done(1), done(2)   4. finish(s1) when done(3)
        var domain = Domain(
            [OpAdding("take", "chosen"), Op("extra"), Op("finish"), OpRefusingUnless("strike", PlanFact.Of("chosen", "right"), "wrong side")],
            Always("attack", "pick-strike-finish",
                Sub("pick", "s1"),
                Sub("strike", "s1").StartWhen(StartCondition.Done(0)),
                Sub("finish", "s1").StartWhen(StartCondition.Done(1))),
            Always("pick", "left", Sub("take", "left")),
            Always("pick", "right", Sub("extra", "s1"), Sub("take", "right")));

        var result = Plan(domain, State(), Attack);

        StepCondition[] strike = [StepCondition.Done(1), StepCondition.Done(2)];
        StepCondition[] finish = [StepCondition.Done(3)];
        Assert.Equal(["extra(s1)", "take(right)", "strike(s1)", "finish(s1)"], Actions(result));
        Assert.Equal(strike, result.Steps[2].StartWhen);
        Assert.Equal(finish, result.Steps[3].StartWhen);
    }

    // ---- 7, 8: a limit ends the search -----------------------------------------------------------------------------

    [Theory]
    [InlineData(1000, 3, PlanFailure.DepthLimit)]
    [InlineData(3, 1000, PlanFailure.NodeLimit)]
    public void A_limit_ends_the_search_even_when_a_later_method_would_plan(int maxNodes, int maxDepth, PlanFailure expected)
    {
        // "deep" recurses without end; "shallow" would plan at once, but a limit may never change the plan.
        var domain = Domain([Op("go")],
            Always("attack", "deep", Sub("attack", "E")),
            Always("attack", "shallow", Sub("go", "s1")));

        var result = Planner.Plan(domain, State(), Attack, new SearchLimits(maxNodes, maxDepth));

        Assert.Equal(expected, result.Failure);
        Assert.Empty(result.Steps);
        Assert.Equal(3, result.Nodes);
    }
}
