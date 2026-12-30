namespace Twin.Sim.Decisions;

/// <summary>
/// What a platoon leader may read about the world (backlog 0024, "The leader view"): its own view as a fighter, and the
/// state of its squads as their leaders reported it. <see cref="IAgentView.Contacts"/> holds the enemies it was told of
/// (source <see cref="Belief.ContactSource.Reported"/>) and those it knows of itself.
/// </summary>
public interface ILeaderView : IAgentView
{
    /// <summary>
    /// The latest reported state of every squad of the platoon, ordered by squad id. A squad that has not reported is
    /// here too, with the stage <see cref="SquadStage.NoReport"/>. A squad that goes silent keeps its last state; how old
    /// it is, is in its times.
    /// </summary>
    IReadOnlyList<SquadReport> Squads { get; }
}
