namespace Twin.Sim.Systems;

/// <summary>
/// The squad leader's advance by bounds, caterpillar style (backlog 0006, <see cref="SquadAdvancing"/>): each tick it
/// decides whether the bound under way is done, whether the advance ends, and the next bound. Runs after
/// <see cref="SquadSystem"/>, so a bound delivered this tick has set its members on their way, and before
/// <see cref="FiringPositionSystem"/>, which moves them and stands aside for a squad that advances (ADR 0013).
/// </summary>
internal sealed class SquadAdvanceSystem : ISimSystem
{
    /// <inheritdoc />
    public void Update(Simulation simulation, double dtSeconds)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        foreach (var squad in simulation.Squads)
        {
            SquadAdvancing.Decide(simulation, squad); // the leader's own strike at a weak enemy (backlog 0006 A2)
            SquadAdvancing.Update(simulation, squad);
        }
    }
}
