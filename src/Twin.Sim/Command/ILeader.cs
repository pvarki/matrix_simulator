namespace Twin.Sim.Command;

/// <summary>
/// A leader above the units in play (the platoon leader): it replies to the requests its subordinates send up (ADR 0020).
/// The simulation asks it every tick while a request waits; a reply says what the answer is and when it comes.
/// </summary>
public interface ILeader
{
    /// <summary>
    /// The leader's reply to <paramref name="request"/>. The reply must stay the same while a request waits: the caller
    /// asks again each tick and compares the time waited with <see cref="LeaderReply.DelaySeconds"/>. The request carries
    /// only its kind and the asker for now; it gains fields when a leader needs them to answer.
    /// </summary>
    /// <param name="request">What is asked, and by whom.</param>
    /// <returns>The answer, the delay from the request to it, and the radius a granted permit covers.</returns>
    LeaderReply Reply(LeaderRequest request);
}

/// <summary>What a subordinate asks its leader for.</summary>
public enum LeaderRequestKind
{
    /// <summary>Permission to cross a boundary of the corridor (spec v0.1, backlog 0004 S2b).</summary>
    CrossBoundary,

    /// <summary>A squad leader's request to bound into the enemy's sight, having no concealed bound (backlog 0006 A2g, EW5).</summary>
    BoundIntoSight,

    /// <summary>A new squad leader's request to have the squad's movement order repeated (backlog 0004 S2b).</summary>
    RepeatOrder,

    /// <summary>A squad leader's request to break off its attack after heavy losses (backlog 0029, BO1).</summary>
    BreakOff,
}

/// <summary>A request sent up to the leader.</summary>
/// <param name="Kind">What is asked for.</param>
/// <param name="AgentId">The id of the unit that asks.</param>
public sealed record LeaderRequest(LeaderRequestKind Kind, string AgentId);

/// <summary>The leader's reply to a request.</summary>
/// <param name="Answer">The answer; <see cref="LeaderAnswer.NoAnswer"/> if the leader never answers.</param>
/// <param name="DelaySeconds">Simulated seconds from the request to the answer.</param>
/// <param name="PermitRadiusMeters">A granted crossing permit is valid within this distance of the requested point.</param>
public sealed record LeaderReply(LeaderAnswer Answer, double DelaySeconds, double PermitRadiusMeters);
