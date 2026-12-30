using Twin.Sim.Decisions.Planning;
using static Twin.Sim.Tests.Planning.SpecPlanning;

namespace Twin.Sim.Tests.Planning;

/// <summary>
/// The HTN engine's search (backlog 0023, criteria 1–8 and 10–12; ADR 0020 sections 2 and 3). No simulation: a
/// hand-built state, a small method library, and the plan that must come out. A step is the task's text.
/// </summary>
public class PlannerTests
{
    private static Operator<string> OpRefusingUnless(string task, PlanFact needed, string reason) =>
        new(task, t => t.ToString()) { Refuses = (state, _) => state.Has(needed) ? null : reason };

    private static Method Rejecting(string task, string name, string reason) =>
        new(task, name, (_, _) => MethodOutcome.Rejected(reason));

    // ---- 1, 2: tasks become steps ----------------------------------------------------------------------------------

    [Fact]
    public void A_primitive_task_becomes_one_step()
    {
        var result = Plan(Domain([Op("support")]), State(), PlanTask.Of("support", "s1"));

        Assert.True(result.Succeeded);
        var step = Assert.Single(result.Steps);
        Assert.Equal(1, step.Number);
        Assert.Equal(PlanTask.Of("support", "s1"), step.Task);
        Assert.Equal("support(s1)", step.Action);
        Assert.Empty(step.StartWhen);
    }

    [Fact]
    public void A_compound_task_is_decomposed_left_to_right_into_steps_numbered_from_one()
    {
        var domain = Domain([Op("support"), Op("assault")],
            Always("attack", "frontal", Sub("support", "s1"), Sub("assault", "s2")));

        var result = Plan(domain, State(), Attack);

        Assert.Equal(["support(s1)", "assault(s2)"], Actions(result));
        Assert.Equal([1, 2], result.Steps.Select(s => s.Number).ToArray());
    }

    [Fact]
    public void A_later_task_sees_the_fact_an_earlier_step_added()
    {
        var domain = Domain(
            [OpAdding("support", "supporting"), OpRefusingUnless("assault", PlanFact.Of("supporting", "s1"), "no supporting fire")],
            Always("attack", "frontal", Sub("support", "s1"), Sub("assault", "s2")));

        var result = Plan(domain, State(), Attack);

        Assert.Equal(["support(s1)", "assault(s2)"], Actions(result));
    }

    [Fact]
    public void A_primitive_task_that_its_operator_refuses_has_no_plan()
    {
        var domain = Domain([OpRefusingUnless("assault", PlanFact.Of("supporting", "s1"), "no supporting fire")]);

        var result = Plan(domain, State(), PlanTask.Of("assault", "s2"));

        Assert.False(result.Succeeded);
        Assert.Equal(PlanFailure.NoPlan, result.Failure);
    }

    [Fact]
    public void A_later_task_sees_that_an_earlier_step_removed_a_fact()
    {
        var atStart = PlanFact.Of("at", "s1", "start");
        var leave = new Operator<string>("leave", t => t.ToString()) { Effects = _ => [Effect.Remove(atStart)] };
        var domain = Domain([leave, OpRefusingUnless("hold", atStart, "not at the start")],
            Always("go", "leave-then-hold", Sub("leave", "s1"), Sub("hold", "s1")));
        Assert.True(Plan(domain, State(atStart), PlanTask.Of("hold", "s1")).Succeeded, "the layout: holding at the start is possible");

        var result = Plan(domain, State(atStart), PlanTask.Of("go", "s1"));

        Assert.Equal(PlanFailure.NoPlan, result.Failure);
    }

    // ---- 3: methods in written order -------------------------------------------------------------------------------

    [Fact]
    public void Methods_are_tried_in_the_order_they_are_written()
    {
        var domain = Domain([Op("support")],
            Always("attack", "first", Sub("support", "s1")),
            Always("attack", "second", Sub("support", "s2")));

        var result = Plan(domain, State(), Attack);

        Assert.Equal(["support(s1)"], Actions(result));
        Assert.Equal("first", result.Tree!.Method);
    }

    [Fact]
    public void A_method_that_rejects_is_skipped_and_listed_with_its_reason()
    {
        var domain = Domain([Op("support")],
            Rejecting("attack", "flank", "no covered route"),
            Always("attack", "frontal", Sub("support", "s1")));

        var result = Plan(domain, State(), Attack);

        Assert.Equal(["support(s1)"], Actions(result));
        MethodRejection[] expected = [new(Attack, "flank", "", "no covered route")];
        Assert.Equal(expected, result.Rejections);
    }

    // ---- 4: candidates by score, then id ---------------------------------------------------------------------------

    // One method that offers three places, given in the order b, c, a. c has the highest score; a and b tie.
    private static Method ThreePlaces() => new("advance", "route", (_, _) => MethodOutcome.Candidates(
        new Candidate("b", 1, [Sub("go", "b")]),
        new Candidate("c", 2, [Sub("go", "c")]),
        new Candidate("a", 1, [Sub("go", "a")])));

    [Fact]
    public void The_candidate_with_the_highest_score_is_taken_first()
    {
        var result = Plan(Domain([Op("go")], ThreePlaces()), State(), PlanTask.Of("advance", "s1"));

        Assert.Equal(["go(c)"], Actions(result));
        Assert.Equal("c", result.Tree!.Candidate);
    }

    [Fact]
    public void Candidates_with_the_same_score_are_tried_by_id()
    {
        var advance = PlanTask.Of("advance", "s1");
        var blocked = OpRefusingUnless("go", PlanFact.Of("open"), "blocked");

        var result = Plan(Domain([blocked], ThreePlaces()), State(), advance);

        Assert.Equal(PlanFailure.NoPlan, result.Failure);
        MethodRejection[] expected =
        [
            new(advance, "route", "c", "go(c): blocked"),
            new(advance, "route", "a", "go(a): blocked"),
            new(advance, "route", "b", "go(b): blocked"),
        ];
        Assert.Equal(expected, result.Rejections);
    }

    // ---- 5: backtracking -------------------------------------------------------------------------------------------

    [Fact]
    public void When_a_later_subtask_has_no_plan_the_earlier_effects_are_undone()
    {
        // The flank method supports first and then fails; the next method plans only if "supporting" is gone again.
        var notSupporting = new Operator<string>("check", t => t.ToString())
        {
            Refuses = (state, _) => state.Has(PlanFact.Of("supporting", "s1")) ? "support was not undone" : null,
        };
        var domain = Domain([OpAdding("support", "supporting"), notSupporting],
            Always("attack", "flank", Sub("support", "s1"), Sub("flank", "s2")),
            Always("attack", "other", Sub("check", "s1")),
            Rejecting("flank", "covered", "no covered route"));

        var result = Plan(domain, State(), Attack);

        Assert.Equal(["check(s1)"], Actions(result));
    }

    [Fact]
    public void The_search_goes_back_to_an_earlier_subtasks_next_method()
    {
        // Picking the left plans, but the strike then needs the right: the search returns to "pick" and takes the right.
        var domain = Domain(
            [OpAdding("take", "chosen"), OpRefusingUnless("strike", PlanFact.Of("chosen", "right"), "wrong side")],
            Always("attack", "pick-then-strike", Sub("pick", "s1"), Sub("strike", "s1")),
            Always("pick", "left", Sub("take", "left")),
            Always("pick", "right", Sub("take", "right")));

        var result = Plan(domain, State(), Attack);

        Assert.Equal(["take(right)", "strike(s1)"], Actions(result));
        Assert.Equal([1, 2], result.Steps.Select(s => s.Number).ToArray());
        Assert.Equal(3, result.Nodes); // attack, pick by the left, pick by the right
    }

    // ---- 6: no plan ------------------------------------------------------------------------------------------------

    [Fact]
    public void When_no_method_applies_the_result_is_a_failure_with_no_steps()
    {
        var domain = Domain([Op("support")],
            Rejecting("attack", "flank", "no covered route"),
            Rejecting("attack", "frontal", "enemy too strong"));

        var result = Plan(domain, State(), Attack);

        Assert.False(result.Succeeded);
        Assert.Equal(PlanFailure.NoPlan, result.Failure);
        Assert.Empty(result.Steps);
        Assert.Null(result.Tree);
        Assert.Equal(["no covered route", "enemy too strong"], result.Rejections.Select(r => r.Reason).ToArray());
    }

    [Fact]
    public void A_plan_reports_no_failure()
    {
        var result = Plan(AttackDomain(), CoveredRouteOnTheRight(), Attack);

        Assert.True(result.Succeeded);
        Assert.Equal(PlanFailure.None, result.Failure);
    }

    // ---- 7, 8: limits ----------------------------------------------------------------------------------------------

    private const string AttackTree =
        "attack(E) [flank-right]\n" +
        "  support(s1) #1\n" +
        "  flank(s2, right) [covered]\n" +
        "    move(s2, right) #2\n" +
        "  assault(s3) [fire-and-close]\n" +
        "    fire(s3) #3\n" +
        "    close(s3) #4";

    [Theory]
    [InlineData(4)] // exactly what the search needs
    [InlineData(10)]
    [InlineData(int.MaxValue)]
    public void A_node_limit_that_is_large_enough_never_changes_the_plan(int maxNodes)
    {
        var result = Planner.Plan(AttackDomain(), CoveredRouteOnTheRight(), Attack, new SearchLimits(maxNodes, MaxDepth: 32));

        Assert.Equal(["support(s1)", "move(s2, right)", "fire(s3)", "close(s3)"], Actions(result));
        Assert.Equal(AttackTree, Render(result.Tree!));
        Assert.Equal(4, result.Nodes);
    }

    [Fact]
    public void A_search_without_limits_gives_the_same_plan()
    {
        var result = Planner.Plan(AttackDomain(), CoveredRouteOnTheRight(), Attack, SearchLimits.Unlimited);

        Assert.Equal(AttackTree, Render(result.Tree!));
    }

    [Fact]
    public void A_search_that_needs_one_node_more_than_the_limit_fails()
    {
        var result = Planner.Plan(AttackDomain(), CoveredRouteOnTheRight(), Attack, new SearchLimits(MaxNodes: 3, MaxDepth: 32));

        Assert.False(result.Succeeded);
        Assert.Equal(PlanFailure.NodeLimit, result.Failure);
        Assert.Empty(result.Steps); // never a cheaper plan in its place
        Assert.Null(result.Tree);
        Assert.Equal(3, result.Nodes);
    }

    [Fact]
    public void A_method_that_recurses_without_end_fails_at_the_depth_limit()
    {
        var domain = Domain([], Always("dig", "deeper", Sub("dig", "s1")));

        var result = Planner.Plan(domain, State(), PlanTask.Of("dig", "s1"), new SearchLimits(MaxNodes: 1000, MaxDepth: 5));

        Assert.False(result.Succeeded);
        Assert.Equal(PlanFailure.DepthLimit, result.Failure);
        Assert.Equal(5, result.Nodes); // five nested methods were allowed, the sixth was not
    }

    // ---- 10: determinism -------------------------------------------------------------------------------------------

    [Fact]
    public void The_same_state_and_library_give_the_same_plan_twice()
    {
        var first = Plan(AttackDomain(), CoveredRouteOnTheRight(), Attack);
        var second = Plan(AttackDomain(), CoveredRouteOnTheRight(), Attack);

        Assert.Equal(Actions(first), Actions(second));
        Assert.Equal(Render(first.Tree!), Render(second.Tree!));
        Assert.Equal(first.Nodes, second.Nodes);
        Assert.Equal(first.Rejections, second.Rejections);
    }

    [Theory]
    [InlineData(int.MaxValue)] // a plan, found after undoing the left flank's support
    [InlineData(3)] // a failed search
    public void A_search_leaves_the_state_it_was_given_unchanged(int maxNodes)
    {
        var state = CoveredRouteOnTheRight();
        var before = state.Facts.ToArray();

        Planner.Plan(AttackDomain(), state, Attack, new SearchLimits(maxNodes, MaxDepth: 32));

        Assert.Equal(before, state.Facts);
    }

    // ---- 11: the result explains the plan --------------------------------------------------------------------------

    [Fact]
    public void The_result_holds_the_decomposition_tree()
    {
        var result = Plan(AttackDomain(), CoveredRouteOnTheRight(), Attack);

        Assert.Equal(AttackTree, Render(result.Tree!));
    }

    [Fact]
    public void A_method_whose_subtask_has_no_plan_is_listed_after_the_reason_below_it()
    {
        var result = Plan(AttackDomain(), CoveredRouteOnTheRight(), Attack);

        MethodRejection[] expected =
        [
            new(PlanTask.Of("flank", "s2", "left"), "covered", "", "no covered route on the left"),
            new(Attack, "flank-left", "", "no plan for flank(s2, left)"),
        ];
        Assert.Equal(expected, result.Rejections);
    }

    // ---- 12: faults in the library ---------------------------------------------------------------------------------

    [Fact]
    public void A_task_with_no_operator_and_no_method_is_a_fault_in_the_library()
    {
        var domain = Domain([Op("support")], Always("attack", "frontal", Sub("support", "s1"), Sub("assault", "s2")));

        Assert.Throws<PlanningDomainException>(() => Plan(domain, State(), Attack));
    }

    [Fact]
    public void A_task_with_both_an_operator_and_a_method_is_a_fault_in_the_library()
    {
        Assert.Throws<PlanningDomainException>(() => Domain([Op("attack"), Op("support")], Always("attack", "frontal", Sub("support", "s1"))));
    }

    [Fact]
    public void Two_operators_for_one_task_are_a_fault_in_the_library()
    {
        Assert.Throws<PlanningDomainException>(() => Domain([Op("support"), Op("support")]));
    }
}
