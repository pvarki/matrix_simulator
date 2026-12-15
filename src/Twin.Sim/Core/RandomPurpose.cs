namespace Twin.Sim;

/// <summary>
/// What a random draw is for: with the entity id, the key of a random stream (ADR 0018). The numbers are part of each
/// stream's seed and are never renumbered; new purposes are appended.
/// </summary>
public enum RandomPurpose
{
    /// <summary>Draws that belong to no entity; only the world stream uses it.</summary>
    World = 0,

    /// <summary>The hit roll of a shot, drawn from the shooter's stream.</summary>
    Fire = 1,

    /// <summary>The position error of a contact set by being fired upon, drawn from the agent's stream (ADR 0019).</summary>
    FiredUponError = 2,

    /// <summary>The position error of a report, drawn once from the reporter's stream (ADR 0019).</summary>
    ReportError = 3,
}
