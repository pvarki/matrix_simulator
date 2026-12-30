namespace Twin.Sim.Systems;

/// <summary>
/// The platoon's radio nets (backlog 0027). Last in the tick, so it sees who went out of action in it. First the squad
/// leaders say what they have to report about the platoon leaders' orders (backlog 0024). Then the nets: a message on the
/// air whose sender fell is cut, and the net is free at once. Then it ends what has had its time on the air, delivering
/// it to every other working radio on the net, and puts the next waiting message on each free net on the air. Last, it
/// gives the squads the platoon leaders' orders their radios received in this tick, and those whose wait for a drill under
/// fire or a new leader is over (backlog 0025); a refusal or lapse they report then goes on the air on the next tick at the earliest.
/// </summary>
internal sealed class RadioNetSystem : ISimSystem
{
    /// <inheritdoc />
    public void Update(Simulation simulation, double dtSeconds)
    {
        simulation.OrderReports.Update(simulation);
        foreach (var (listener, message) in simulation.Radio.Update(simulation))
        {
            simulation.PlatoonOrders.Receive(simulation, listener, message);
        }

        simulation.PlatoonOrders.UpdateWaiting(simulation);
    }
}
