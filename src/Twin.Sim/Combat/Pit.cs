using Twin.Sim.Geometry;

namespace Twin.Sim.Combat;

/// <summary>
/// A pit dug into the ground (backlog 0014). It stays on the map: whoever stands within
/// <see cref="DiggingRules.PitRadiusMeters"/> of its centre is in it, is protected by it and deepens it by digging.
/// </summary>
public sealed class Pit
{
    // Whom the stock is for: the first soldier in the pit once it is dug in. Null until then.
    private (Side Side, WeaponClass Weapon)? _stockFor;

    internal Pit(string id, Vec2 centre, double dugSeconds, DiggingRules rules)
    {
        Id = id;
        Centre = centre;
        Dig(dugSeconds, rules);
    }

    /// <summary>The pit's id: <c>pit-1</c>, <c>pit-2</c>, ... in the order the pits were made.</summary>
    public string Id { get; }

    /// <summary>The point the pit was dug at.</summary>
    public Vec2 Centre { get; }

    /// <summary>How long soldiers have dug into it, in seconds; two digging at once count once.</summary>
    public double DugSeconds { get; private set; }

    /// <summary>The share by which the pit cuts the hit chance of a target in it (<see cref="DiggingRules.Protection"/>).</summary>
    public double Protection { get; private set; }

    /// <summary>
    /// The rounds stocked in the pit (backlog 0029, AM1). The stock is there from when a soldier is first in the pit dug in,
    /// for its side and class of weapon; 0 before that.
    /// </summary>
    public int StockRounds { get; private set; }

    /// <summary>True if the pit is dug in: its protection has reached <see cref="DiggingRules.MarkerProtection"/>.</summary>
    internal bool IsDugIn(DiggingRules rules) => Protection >= rules.MarkerProtection;

    /// <summary>
    /// Takes up to <paramref name="wanted"/> rounds from the stock for <paramref name="soldier"/>, in the pit, and returns how
    /// many it got: none from a pit that is not dug in or whose stock is for another side or class of weapon.
    /// </summary>
    internal int TakeRounds(Combatant soldier, int wanted, DiggingRules rules)
    {
        if (!IsDugIn(rules))
        {
            return 0;
        }

        var self = (soldier.Side, soldier.Weapon.Class);
        if (_stockFor is null)
        {
            _stockFor = self;
            StockRounds = (int)Math.Min((long)rules.StockLoads * soldier.Weapon.Rounds, int.MaxValue);
        }

        if (_stockFor != self)
        {
            return 0;
        }

        var taken = Math.Min(wanted, StockRounds);
        StockRounds -= taken;
        return taken;
    }

    /// <summary>Digs <paramref name="seconds"/> more into the pit.</summary>
    internal void Dig(double seconds, DiggingRules rules)
    {
        DugSeconds += seconds;
        Protection = rules.Protection(DugSeconds);
    }

    /// <summary>Adds every field to the state hash.</summary>
    internal void AddTo(StateHasher hash)
    {
        hash.Add(Id);
        hash.Add(Centre);
        hash.Add(DugSeconds);
        hash.Add(Protection);
        hash.Add(StockRounds);
        hash.Add(_stockFor is { } side ? (long)side.Side : null);
        hash.Add(_stockFor is { } weapon ? (long)weapon.Weapon : null);
    }
}
