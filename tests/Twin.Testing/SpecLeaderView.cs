using Twin.Sim.Belief;
using Twin.Sim.Decisions;
using Twin.Sim.Geometry;
using Twin.Sim.World;

namespace Twin.Testing;

/// <summary>
/// A hand-built <see cref="ILeaderView"/> for testing the platoon leader's decision code without a simulation (backlog
/// 0026): a <see cref="SpecAgentView"/> that also has the squads' reports.
/// </summary>
/// <param name="Map">The issued map.</param>
/// <param name="At">Where the platoon leader stands.</param>
/// <param name="Contacts">The enemies the platoon leader knows of.</param>
/// <param name="Squads">The squads' latest reports, ordered by squad id.</param>
public sealed record SpecLeaderView(
    IWorldQuery Map, Vec2 At, IReadOnlyList<Contact> Contacts, IReadOnlyList<SquadReport> Squads)
    : SpecAgentView(Map, At, Contacts), ILeaderView;
