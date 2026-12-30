namespace Twin.Sim.Command;

/// <summary>A leader's answer to a request (<see cref="ILeader"/>).</summary>
public enum LeaderAnswer
{
    /// <summary>Permission granted.</summary>
    Grant,

    /// <summary>Permission denied.</summary>
    Deny,

    /// <summary>The leader never answers; the agent waits until its timeout.</summary>
    NoAnswer,
}

/// <summary>
/// A leader who answers every request the same way after a fixed delay (spec v0.1), except a request to bound into the
/// enemy's sight, which may have an answer of its own (<see cref="ExposedBound"/>).
/// </summary>
/// <param name="Answer">The answer, also to a squad leader's request to break off an attack (backlog 0029).</param>
/// <param name="DelaySeconds">Simulated seconds from the request to the answer.</param>
/// <param name="PermitRadiusMeters">A granted permit is valid within this distance of the requested point.</param>
public sealed record ScriptedLeader(LeaderAnswer Answer, double DelaySeconds, double PermitRadiusMeters) : ILeader
{
    /// <summary>
    /// How the leader answers a squad leader's request to bound into the enemy's sight, having no concealed bound (backlog
    /// 0006 A2g, EW5); null to answer it as every other request (<see cref="Answer"/> after <see cref="DelaySeconds"/>).
    /// </summary>
    public ScriptedAnswer? ExposedBound { get; init; }

    /// <summary>The answer to a request to bound into the enemy's sight (EW5), and its delay.</summary>
    public ScriptedAnswer ExposedBoundAnswer => ExposedBound ?? new ScriptedAnswer(Answer, DelaySeconds);

    /// <inheritdoc />
    /// <remarks>A request to bound into the enemy's sight gets <see cref="ExposedBoundAnswer"/>; every other request gets <see cref="Answer"/> after <see cref="DelaySeconds"/>.</remarks>
    public LeaderReply Reply(LeaderRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Kind == LeaderRequestKind.BoundIntoSight)
        {
            var exposed = ExposedBoundAnswer;
            return new LeaderReply(exposed.Answer, exposed.DelaySeconds, PermitRadiusMeters);
        }

        return new LeaderReply(Answer, DelaySeconds, PermitRadiusMeters);
    }
}

/// <summary>A scripted leader's answer to one kind of request, after a fixed delay.</summary>
/// <param name="Answer">The answer.</param>
/// <param name="DelaySeconds">Simulated seconds from the request to the answer.</param>
public sealed record ScriptedAnswer(LeaderAnswer Answer, double DelaySeconds);

/// <summary>When an agent asks for permission and how long it waits.</summary>
/// <param name="Threshold">Ask when the boundary-respecting route is missing or costs more than this times the reference route.</param>
/// <param name="TimeoutSeconds">Give up waiting for an answer after this many simulated seconds.</param>
public sealed record PermissionRules(double Threshold, double TimeoutSeconds)
{
    /// <summary>Spec v0.1 starting values: threshold 1.5, timeout 120 s.</summary>
    public static PermissionRules Default { get; } = new(Threshold: 1.5, TimeoutSeconds: 120);
}
