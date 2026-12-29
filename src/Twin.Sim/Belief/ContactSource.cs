namespace Twin.Sim.Belief;

/// <summary>Where a <see cref="Contact"/> came from (docs/adr/0019-agents-decide-on-belief.md, "Belief in v1").</summary>
public enum ContactSource
{
    /// <summary>
    /// The agent has spotted the enemy and sees it now. The position follows the enemy once the enemy has moved more
    /// than <c>ObservationRules.TrackStepMeters</c> from it.
    /// </summary>
    Observed,

    /// <summary>The agent has lost sight of an observed enemy. The position stays where it was last seen.</summary>
    LastSeen,

    /// <summary>The agent is shot at by an enemy it does not observe. The position is the shooter's, with error.</summary>
    FiredUpon,

    /// <summary>
    /// Another agent reported the enemy. The position is what the reporter said: its belief, with the report error if it
    /// saw the enemy itself.
    /// </summary>
    Reported,
}
