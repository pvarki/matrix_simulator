using Twin.Sim.Decisions.Planning;

namespace Twin.Sim.Decisions;

/// <summary>
/// The platoon leader's situation estimate (backlog 0026; ADR 0020 section 2): turns what its squads reported into the
/// facts that the planner's methods and the execution monitor read. What the platoon leader does not know gives no fact,
/// so a method can tell a weak enemy from one nobody has estimated.
/// </summary>
/// <remarks>
/// The facts: <c>squad(s1)</c> for every squad, <c>stage(s1, halted)</c>, <c>ammo(s1, red)</c>, and <c>strong(E1)</c> or
/// <c>weak(E1)</c> for an enemy a squad leader has estimated. Weak means not too strong for the squad that said so.
/// </remarks>
public static class SituationEstimate
{
    /// <summary>The facts that follow from the platoon leader's view.</summary>
    /// <param name="view">What the platoon leader knows.</param>
    /// <returns>A new planning state that holds the facts.</returns>
    public static PlanningState From(ILeaderView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return new PlanningState([.. view.Squads.SelectMany(SquadFacts), .. EnemyFacts(view.Squads)]);
    }

    private static IEnumerable<PlanFact> SquadFacts(SquadReport squad)
    {
        yield return PlanFact.Of("squad", squad.SquadId);

        if (NameOf(squad.Stage) is { } stage)
        {
            yield return PlanFact.Of("stage", squad.SquadId, stage);
        }

        if (squad.Ammunition is { } ammunition)
        {
            yield return PlanFact.Of("ammo", squad.SquadId, NameOf(ammunition));
        }
    }

    /// <summary>Squads can disagree about an enemy: the latest estimate counts, and of two said at the same time, strong.</summary>
    private static IEnumerable<PlanFact> EnemyFacts(IReadOnlyList<SquadReport> squads)
    {
        var estimates = new SortedDictionary<string, (double At, bool Strong)>(StringComparer.Ordinal);
        foreach (var squad in squads)
        {
            if (squad is not { Enemy: { } enemy, EnemyAt: { } at })
            {
                continue;
            }

            foreach (var id in enemy.ContactIds)
            {
                if (!estimates.TryGetValue(id, out var known) || at > known.At || (at == known.At && enemy.Strong))
                {
                    estimates[id] = (at, enemy.Strong);
                }
            }
        }

        return estimates.Select(e => PlanFact.Of(e.Value.Strong ? "strong" : "weak", e.Key));
    }

    private static string? NameOf(SquadStage stage) => stage switch
    {
        SquadStage.NoReport => null,
        SquadStage.Starting => "starting",
        SquadStage.Underway => "underway",
        SquadStage.Done => "done",
        SquadStage.Interrupted => "interrupted",
        SquadStage.Halted => "halted",
        SquadStage.HoldsLevel => "holds-level",
        SquadStage.CannotMove => "cannot-move",
        _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "A stage with no fact."),
    };

    private static string NameOf(AmmunitionColour colour) => colour switch
    {
        AmmunitionColour.Green => "green",
        AmmunitionColour.Yellow => "yellow",
        AmmunitionColour.Red => "red",
        AmmunitionColour.Black => "black",
        _ => throw new ArgumentOutOfRangeException(nameof(colour), colour, "A colour with no fact."),
    };
}
