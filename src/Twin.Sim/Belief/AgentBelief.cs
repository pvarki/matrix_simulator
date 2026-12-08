namespace Twin.Sim.Belief;

/// <summary>
/// One agent's belief about the world: its contacts, one per enemy, ordered by enemy id
/// (docs/adr/0019-agents-decide-on-belief.md). Its public surface only reads. Only perception code
/// (<c>Twin.Sim.Perception</c>) will write it, through internal members that backlog 0015 B2 adds when it replaces
/// <c>Unit.KnownEnemies</c>; until then it has no contacts.
/// </summary>
public sealed class AgentBelief
{
    private readonly SortedDictionary<string, Contact> _contacts = new(StringComparer.Ordinal);

    /// <summary>The agent's contacts, ordered by enemy id.</summary>
    public IReadOnlyList<Contact> Contacts => [.. _contacts.Values];
}
