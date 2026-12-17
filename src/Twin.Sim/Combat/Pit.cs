using Twin.Sim.Geometry;

namespace Twin.Sim.Combat;

/// <summary>
/// A pit dug into the ground (backlog 0014). It stays on the map: whoever stands within
/// <see cref="DiggingRules.PitRadiusMeters"/> of its centre is in it, is protected by it and deepens it by digging.
/// </summary>
public sealed class Pit
{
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
    }
}
