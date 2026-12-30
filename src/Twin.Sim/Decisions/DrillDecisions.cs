using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;

namespace Twin.Sim.Decisions;

/// <summary>
/// The choices of the drill under fire (backlog 0003), made on what the agent believes (backlog 0015 B3.4): its attackers
/// are where its contacts of them place them. The drill's stages and moves stay in <c>ContactDrillSystem</c>.
/// </summary>
internal static class DrillDecisions
{
    /// <summary>A firing-position choice: a route to follow, and whether the place it leads to (or the agent's own) is covered.</summary>
    /// <param name="Route">The route, or null to stay.</param>
    /// <param name="Covered">True if the agent ends at a covered firing position.</param>
    internal readonly record struct FiringChoice(List<Vec2>? Route, bool Covered);

    /// <summary>The agent's contacts of its attackers, in the order of the enemies' ids.</summary>
    public static IReadOnlyList<Contact> Attackers(IAgentView view) =>
        [.. view.Contacts.Where(c => view.AttackerIds.Contains(c.EnemyId, StringComparer.Ordinal))];

    /// <summary>The attacker the agent reports: the one it believes nearest, the first by id on a tie; null if it places none.</summary>
    public static Contact? AttackerToReport(IAgentView view)
    {
        var here = view.OwnPosition.Xy;
        return Attackers(view).OrderBy(c => c.Position.DistanceTo(here)).FirstOrDefault();
    }

    /// <summary>
    /// Stage 2: the route to cover if an attacker, where the agent believes it, can see the agent; null to go on to a firing
    /// position. An agent that stays in its dug-in pit needs no other cover (<see cref="StaysInItsPit"/>).
    /// </summary>
    public static List<Vec2>? CoverRoute(IAgentView view)
    {
        var attackers = Attackers(view);
        if (StaysInItsPit(view, attackers))
        {
            return null;
        }

        var rules = view.Rules;
        var aim = view.OwnPosition + new Vec3(0, 0, rules.For(view.Posture).AimHeight);
        return attackers.Any(a => LineOfSight.Between(view.Map, CoverSearch.EyeOf(view, a), aim, rules).IsVisible(rules)) &&
            CoverSearch.Cover(view, attackers) is { } route && Leads(route)
                ? route
                : null;
    }

    /// <summary>
    /// Stage 3: the agent's dug-in pit, if it stays there; else a covered firing position; or, if the agent's own block
    /// its sector toward every attacker and there is no covered firing position, the nearest point with a clear sector; or
    /// nowhere.
    /// </summary>
    public static FiringChoice FiringPosition(IAgentView view)
    {
        var attackers = Attackers(view);
        if (StaysInItsPit(view, attackers))
        {
            return new FiringChoice(null, Covered: true);
        }

        if (CoverSearch.FiringPosition(view, attackers) is { } covered)
        {
            return new FiringChoice(Leads(covered) ? covered : null, Covered: true);
        }

        var here = view.OwnPosition.Xy;
        return !attackers.Any(a => CoverSearch.SectorClear(view, here, a.Position)) &&
            CoverSearch.ClearSectorPosition(view, attackers) is { } clear && Leads(clear)
                ? new FiringChoice(clear, Covered: false)
                : new FiringChoice(null, Covered: false);
    }

    /// <summary>
    /// True if the agent is in a dug-in pit from which it can fire at an attacker (backlog 0029, SP1), or in which no attacker
    /// in its sight can see it (SP4): it stays there, as the pit protects it better than the way to another position.
    /// </summary>
    private static bool StaysInItsPit(IAgentView view, IReadOnlyList<Contact> attackers) =>
        view.InDugInPit && (CoverSearch.CanFireFromHere(view, attackers) || CoverSearch.UnseenHere(view, attackers));

    private static bool Leads(List<Vec2> route) => route.Count > 1;
}
