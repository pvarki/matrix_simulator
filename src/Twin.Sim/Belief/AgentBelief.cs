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
    private Contact[]? _items;
    private IReadOnlyList<Contact>? _list;

    /// <summary>Creates an empty belief.</summary>
    public AgentBelief() => ByEnemy = new ReadOnlyDictionary<string, Contact>(_contacts);

    /// <summary>The agent's contacts by enemy id, ordered by it; a read-only view that follows the belief.</summary>
    public IReadOnlyDictionary<string, Contact> ByEnemy { get; }

    /// <summary>
    /// The agent's contacts, ordered by enemy id. Built again only when a contact is added or forgotten; replacing one
    /// (an observed contact is refreshed every tick) updates it in place. Read it within one moment: do not keep it
    /// across belief writes; copy it to keep it.
    /// </summary>
    public IReadOnlyList<Contact> Contacts
    {
        get
        {
            if (_list is null)
            {
                _items = [.. _contacts.Values];
                _list = Array.AsReadOnly(_items);
            }

            return _list;
        }
    }

    /// <summary>How many enemies the agent has a contact of.</summary>
    public int Count => _contacts.Count;

    /// <summary>The ids of the enemies the agent has a contact of, ordered.</summary>
    public IEnumerable<string> EnemyIds => _contacts.Keys;

    /// <summary>The believed positions of the agent's contacts, ordered by enemy id.</summary>
    public IEnumerable<Vec2> Positions => _contacts.Values.Select(c => c.Position);

    /// <summary>Sets the contact of its enemy, replacing any it had. Perception only.</summary>
    internal void SetContact(Contact contact)
    {
        var index = IndexOf(contact.EnemyId);
        _contacts[contact.EnemyId] = contact;
        if (index >= 0)
        {
            _items![index] = contact;
        }
        else
        {
            Invalidate();
        }
    }

    /// <summary>Forgets the contact of <paramref name="enemyId"/>, if any. Perception only.</summary>
    internal void ForgetContact(string enemyId)
    {
        if (_contacts.Remove(enemyId))
        {
            Invalidate();
        }
    }

    /// <summary>Where the cached list holds the contact of <paramref name="enemyId"/>; -1 if no list is cached or it has none.</summary>
    private int IndexOf(string enemyId)
    {
        if (_items is not null)
        {
            for (var i = 0; i < _items.Length; i++)
            {
                if (string.Equals(_items[i].EnemyId, enemyId, StringComparison.Ordinal))
                {
                    return i;
                }
            }
        }

        return -1;
    }

    private void Invalidate()
    {
        _items = null;
        _list = null;
    }
}
