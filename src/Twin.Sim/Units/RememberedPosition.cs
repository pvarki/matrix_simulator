using Twin.Sim.Geometry;

namespace Twin.Sim.Units;

/// <summary>A position a squad member was told to remember (backlog 0011): where it stood and what it observed there.</summary>
/// <param name="Spot">Where it stood.</param>
/// <param name="Sector">The sector it observed there: its team's share of the threat sector.</param>
public sealed record RememberedPosition(Vec2 Spot, ObservationSector Sector);
