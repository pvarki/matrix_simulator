namespace Twin.Sim.Decisions.Planning;

/// <summary>
/// What a planner assumes while it plans: a set of facts (backlog 0023; ADR 0020 section 2). Read in a fixed order,
/// the order of the facts' text, so a search never depends on insertion or hash order (ADR 0005). Only the planner
/// changes a state, and only its own copy: the state a caller gives is left as it was.
/// </summary>
public sealed class PlanningState
{
    private readonly SortedSet<PlanFact> _facts = new(FactOrder.Instance);
    private PlanFact[]? _ordered;

    /// <summary>A state that holds these facts; a fact given twice is held once.</summary>
    public PlanningState(IEnumerable<PlanFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        foreach (var fact in facts)
        {
            _facts.Add(fact);
        }
    }

    /// <summary>The facts, ordered by their text.</summary>
    public IReadOnlyList<PlanFact> Facts => _ordered ??= [.. _facts];

    /// <summary>True if the state holds the fact.</summary>
    public bool Has(PlanFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        return _facts.Contains(fact);
    }

    /// <summary>Adds a fact; false if the state already held it.</summary>
    internal bool Add(PlanFact fact)
    {
        if (!_facts.Add(fact))
        {
            return false;
        }

        _ordered = null;
        return true;
    }

    /// <summary>Removes a fact; false if the state did not hold it.</summary>
    internal bool Remove(PlanFact fact)
    {
        if (!_facts.Remove(fact))
        {
            return false;
        }

        _ordered = null;
        return true;
    }

    /// <summary>Facts by their text, then by their key, so two facts with the same text keep a fixed order.</summary>
    private sealed class FactOrder : IComparer<PlanFact>
    {
        public static readonly FactOrder Instance = new();

        public int Compare(PlanFact? x, PlanFact? y)
        {
            if (x is null || y is null)
            {
                return (x is null ? 0 : 1) - (y is null ? 0 : 1);
            }

            var byText = string.CompareOrdinal(x.ToString(), y.ToString());
            return byText != 0 ? byText : string.CompareOrdinal(x.Key, y.Key);
        }
    }
}
