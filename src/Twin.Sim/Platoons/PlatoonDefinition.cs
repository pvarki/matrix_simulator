namespace Twin.Sim.Platoons;

/// <summary>A role in a platoon's leader group (johto-osa, backlog 0025).</summary>
public enum PlatoonRole
{
    /// <summary>Joukkueenjohtaja ("10"): takes the platoon's orders and commands its squads.</summary>
    PlatoonLeader,

    /// <summary>Joukkueen varajohtaja ("15"): the platoon leader's deputy.</summary>
    Deputy,

    /// <summary>Tulenjohtaja ("7"): moves with the platoon leader.</summary>
    ForwardObserver,

    /// <summary>Taistelulähetti: for now a unit that stays close to the platoon leader at all times.</summary>
    Messenger,
}

/// <summary>How a platoon moves: where its squads and leader group walk relative to the platoon leader (backlog 0025).</summary>
public enum PlatoonFormation
{
    /// <summary>
    /// Joukkuejono: the squads one behind the other in squad file, the leader group behind the 1st squad, the deputy at
    /// the tail.
    /// </summary>
    File,

    /// <summary>
    /// Joukkuekiila: the 1st squad ahead in a squad wedge, the others in squad file to the left and right of the leader
    /// group.
    /// </summary>
    Wedge,

    /// <summary>
    /// Joukkueavorivi: every squad in squad open line, side by side so the platoon is one line, left to right 1, 2, 3;
    /// the leader group follows behind the line's middle.
    /// </summary>
    Line,
}

/// <summary>A member of a platoon's leader group.</summary>
/// <param name="UnitId">The agent, already on the map and in no squad.</param>
/// <param name="Role">Its role.</param>
public sealed record PlatoonMember(string UnitId, PlatoonRole Role);

/// <summary>
/// A platoon to form from a leader group and squads already formed (<see cref="Simulation.AddPlatoon"/>). It needs exactly
/// one <see cref="PlatoonRole.PlatoonLeader"/>; any number of other leader-group members and squads, each in one platoon
/// only. A leader-group member is on the map and in no squad.
/// </summary>
/// <param name="Id">The platoon's id, unique in the simulation.</param>
/// <param name="LeaderGroup">The leader group.</param>
/// <param name="Squads">The squads by id, the 1st squad first.</param>
/// <param name="Formation">The formation the platoon moves in.</param>
public sealed record PlatoonDefinition(
    string Id, IReadOnlyList<PlatoonMember> LeaderGroup, IReadOnlyList<string> Squads,
    PlatoonFormation Formation = PlatoonFormation.File);

/// <summary>
/// The spacings of the platoon formations (backlog 0025, read from the manual's figures 30–33). Provisional: confirmed by
/// the developer on 2026-12-17, not yet by the product owner.
/// </summary>
/// <param name="SquadGapMeters">Platoon file: from the last member of one element to the first of the next.</param>
/// <param name="DeputyGapMeters">Platoon file: the deputy walks this far behind the last squad.</param>
/// <param name="WedgeLeadMeters">Platoon wedge: the 1st squad's leader walks this far ahead of the platoon leader.</param>
/// <param name="SideSquadMeters">Platoon wedge: the other squads walk this far to the side of the route.</param>
/// <param name="LineGapMeters">Joukkueavorivi: between the end men of neighbouring squads' open lines.</param>
/// <param name="LineLeadMeters">Joukkueavorivi: the line walks this far ahead of the platoon leader.</param>
/// <param name="LeaderGroupMeters">The leader group keeps within this distance of the platoon leader.</param>
public sealed record PlatoonDoctrine(
    double SquadGapMeters = 20,
    double DeputyGapMeters = 20,
    double WedgeLeadMeters = 50,
    double SideSquadMeters = 50,
    double LineGapMeters = 8,
    double LineLeadMeters = 10,
    double LeaderGroupMeters = 10)
{
    /// <summary>The accepted starting values.</summary>
    public static PlatoonDoctrine Default { get; } = new();

    /// <summary>
    /// The platoon leader walks at this fraction of its speed, below a squad leader's (0.8), so the squads can keep up.
    /// ⚠ A developer's choice.
    /// </summary>
    public double LeaderSpeedFactor { get; init; } = 0.6;

    /// <summary>
    /// A squad leader or leader-group member heads for the point this far ahead of its place on its own line, so it
    /// closes in on the line as it walks. ⚠ A developer's choice.
    /// </summary>
    public double LookAheadMeters { get; init; } = 100;
}
