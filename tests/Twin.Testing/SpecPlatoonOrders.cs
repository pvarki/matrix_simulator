using Twin.Sim.Squads;

namespace Twin.Testing;

/// <summary>
/// The starting values of backlog 0025, a platoon leader's orders. Tests pass <see cref="Doctrine"/> explicitly, so
/// calibrating the simulation's default later changes only this file.
/// </summary>
public static class SpecPlatoonOrders
{
    /// <summary>
    /// How long an order may wait at its squad for a drill under fire, from its arrival: 120 s [PROPOSAL]. It must be clearly
    /// longer than an ordinary move into cover: in <c>PlatoonOrderWaitTests</c> a pinned fighter returns fire about 25 s
    /// after the fire on it ends.
    /// </summary>
    public static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(120);

    /// <summary><see cref="SpecSquad.Doctrine"/> with the wait's time limit.</summary>
    public static SquadDoctrine Doctrine { get; } = WithWaitLimit(WaitLimit);

    /// <summary><see cref="SpecSquad.Doctrine"/> with another time limit for the wait.</summary>
    public static SquadDoctrine WithWaitLimit(TimeSpan limit) =>
        SpecSquad.Doctrine with { PlatoonOrderWaitSeconds = limit.TotalSeconds };
}
