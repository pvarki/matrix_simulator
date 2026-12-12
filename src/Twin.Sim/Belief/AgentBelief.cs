using System.Collections.ObjectModel;
using Twin.Sim.Geometry;

namespace Twin.Sim.Belief;

/// <summary>
/// One agent's belief about the world: its contacts, one per enemy, ordered by enemy id
/// (docs/adr/0019-agents-decide-on-belief.md). Its public surface only reads. Only perception code
/// (<c>Twin.Sim.Perception</c>) writes it, through its internal members; the architecture tests enforce it.
/// </summary>
public sealed class AgentBelief
{
    private readonly SortedDictionary<string, Contact> _contacts = new(StringComparer.Ordinal);
    private IReadOnlyList<Contact>? _list;

    /// <summary>Creates an empty belief.</summary>
    public AgentBelief() => ByEnemy = new ReadOnlyDictionary<string, Contact>(_contacts);

    /// <summary>The agent's contacts by enemy id, ordered by it; a read-only view that follows the belief.</summary>
    public IReadOnlyDictionary<string, Contact> ByEnemy { get; }

    /// <summary>The agent's contacts, ordered by enemy id.</summary>
    public IReadOnlyList<Contact> Contacts => _list ??= _contacts.Values.ToList().AsReadOnly();

    /// <summary>How many enemies the agent has a contact of.</summary>
    public int Count => _contacts.Count;

    /// <summary>The ids of the enemies the agent has a contact of, ordered.</summary>
    public IEnumerable<string> EnemyIds => _contacts.Keys;

    /// <summary>The believed positions of the agent's contacts, ordered by enemy id.</summary>
    public IEnumerable<Vec2> Positions => _contacts.Values.Select(c => c.Position);

    /// <summary>Sets the contact of its enemy, replacing any it had. Perception only.</summary>
    internal void Set(Contact contact)
    {
        _contacts[contact.EnemyId] = contact;
        _list = null;
    }

    /// <summary>Forgets the contact of <paramref name="enemyId"/>, if any. Perception only.</summary>
    internal void Forget(string enemyId)
    {
        if (_contacts.Remove(enemyId))
        {
            _list = null;
        }
    }
}
