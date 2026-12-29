namespace Twin.Sim.Systems;

/// <summary>
/// The platoon's radio nets (backlog 0027). Last in the tick, so it sees who went out of action in it: a message on the
/// air whose sender fell is cut, and the net is free at once. Then it ends what has had its time on the air, delivering
/// it to every other working radio on the net, and puts the next waiting message on each free net on the air.
/// </summary>
internal sealed class RadioNetSystem : ISimSystem
{
    /// <inheritdoc />
    public void Update(Simulation simulation, double dtSeconds) => simulation.Radio.Update(simulation);
}
