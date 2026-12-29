using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;

namespace Twin.Testing;

/// <summary>
/// A member of a platoon's leader group as a test places it (backlog 0025): its role plus the experience the fighter is
/// placed with.
/// </summary>
/// <param name="UnitId">The agent.</param>
/// <param name="Role">Its role in the leader group.</param>
/// <param name="Experience">The fighter's experience.</param>
public sealed record PlatoonMemberSpec(string UnitId, Twin.Sim.Platoons.PlatoonRole Role, Experience Experience)
{
    /// <summary>The member as the simulation's platoon knows it.</summary>
    public Twin.Sim.Platoons.PlatoonMember ToMember() => new(UnitId, Role);
}

/// <summary>
/// A platoon as a test places it with <see cref="Scenario.WithPlatoon"/>: its leader group and its squads, in order
/// (1st, 2nd, 3rd).
/// </summary>
/// <param name="Id">The platoon's id.</param>
/// <param name="LeaderGroup">The leader group (johto-osa).</param>
/// <param name="Squads">The squads, 1st squad first.</param>
/// <param name="Formation">The formation the platoon starts in.</param>
public sealed record PlatoonSpec(
    string Id, IReadOnlyList<PlatoonMemberSpec> LeaderGroup, IReadOnlyList<SquadSpec> Squads,
    Twin.Sim.Platoons.PlatoonFormation Formation = Twin.Sim.Platoons.PlatoonFormation.File)
{
    /// <summary>The definition the simulation forms the platoon from (its squads must be formed first).</summary>
    public Twin.Sim.Platoons.PlatoonDefinition Definition =>
        new(Id, LeaderGroup.Select(m => m.ToMember()).ToList(), Squads.Select(s => s.Id).ToList(), Formation);
}

/// <summary>
/// The platoon used by platoon tests (backlog 0025) and the doctrine values they are written against. The layouts were
/// read from the manual's figures 30–33 and confirmed by the developer on 2026-12-17; all are provisional.
/// <para>
/// Offsets are <c>(along, across)</c> from the platoon leader, along its route and across it (positive to the left), as
/// squad slots are (<see cref="FormationSlots"/>).
/// </para>
/// </summary>
public static class SpecPlatoon
{
    /// <summary>The reference platoon's id.</summary>
    public const string PlatoonId = "p1";

    /// <summary>The platoon leader (joukkueenjohtaja, "10").</summary>
    public const string Leader = "jj";

    /// <summary>The deputy platoon leader (joukkueen varajohtaja, "15").</summary>
    public const string Deputy = "jvj";

    /// <summary>The forward observer (tulenjohtaja, "7"): moves with the platoon leader.</summary>
    public const string ForwardObserver = "tj";

    /// <summary>The first messenger (taistelulähetti).</summary>
    public const string Messenger1 = "l1";

    /// <summary>The second messenger.</summary>
    public const string Messenger2 = "l2";

    /// <summary>Platoon file: from the last member of one element to the first member of the next (squad 1 → the leader
    /// group → squad 2 → squad 3).</summary>
    public const double SquadGapMeters = 20;

    /// <summary>Platoon file: the deputy walks this far behind the last member of the 3rd squad.</summary>
    public const double DeputyGapMeters = 20;

    /// <summary>Platoon wedge: the 1st squad's leader walks this far ahead of the platoon leader, on its route.</summary>
    public const double WedgeLeadMeters = 50;

    /// <summary>Platoon wedge: the 2nd and 3rd squads walk in file this far to the left and right of the route, their
    /// leaders level with the platoon leader.</summary>
    public const double SideSquadMeters = 50;

    /// <summary>Joukkueavorivi: between the end men of neighbouring squads' open lines (one open-line interval, decided
    /// by the developer on 2026-12-19).</summary>
    public const double LineGapMeters = SpecSquad.OpenLineIntervalMeters;

    /// <summary>Joukkueavorivi: the platoon's line walks this far ahead of the platoon leader, whose group follows behind
    /// the middle of the 2nd squad (a developer's choice, 2026-12-19).</summary>
    public const double LineLeadMeters = 10;

    /// <summary>The forward observer and the messengers keep within this distance of the platoon leader at all times;
    /// in wedge and line the deputy does too.</summary>
    public const double LeaderGroupMeters = 10;

    /// <summary>Tolerance for a squad's or member's place once the platoon has formed up on the move: a member may lag
    /// this much behind its slot and still count as in place (<see cref="SpecSquad.RegroupMeters"/>).</summary>
    public const double PlaceToleranceMeters = SpecSquad.RegroupMeters;

    /// <summary>Distance between units placed by <see cref="Scenario.WithPlatoon"/>.</summary>
    public const double PlacementSpacingMeters = 3;

    /// <summary>The platoon doctrine with every value above; tests never rely on the simulation's defaults.</summary>
    public static Twin.Sim.Platoons.PlatoonDoctrine Doctrine { get; } = new(
        SquadGapMeters: SquadGapMeters,
        DeputyGapMeters: DeputyGapMeters,
        WedgeLeadMeters: WedgeLeadMeters,
        SideSquadMeters: SideSquadMeters,
        LineGapMeters: LineGapMeters,
        LineLeadMeters: LineLeadMeters,
        LeaderGroupMeters: LeaderGroupMeters);

    /// <summary>The <paramref name="n"/>-th squad (1–3): <see cref="SpecSquad.Reference"/> with id <c>r{n}</c> and every
    /// member id prefixed <c>r{n}.</c> (so the 2nd squad's leader is <c>r2.rj</c>).</summary>
    public static SquadSpec Squad(int n)
    {
        var id = $"r{n}";
        var reference = SpecSquad.Reference(id);
        return reference with { Members = reference.Members.Select(m => m with { UnitId = $"{id}.{m.UnitId}" }).ToList() };
    }

    /// <summary>The id of the <paramref name="n"/>-th squad's member whose reference id is <paramref name="member"/>
    /// (for example <c>MemberOf(2, "rj")</c> is <c>r2.rj</c>).</summary>
    public static string MemberOf(int n, string member) => $"r{n}.{member}";

    /// <summary>The <paramref name="n"/>-th squad's leader.</summary>
    public static string SquadLeaderOf(int n) => MemberOf(n, "rj");

    /// <summary>
    /// The reference platoon: the leader group (all experienced) and three reference squads (<see cref="Squad"/>).
    /// </summary>
    public static PlatoonSpec Reference(Twin.Sim.Platoons.PlatoonFormation formation = Twin.Sim.Platoons.PlatoonFormation.File) => new(
        PlatoonId,
        [
            new(Leader, Twin.Sim.Platoons.PlatoonRole.PlatoonLeader, SpecSquad.Experienced),
            new(Deputy, Twin.Sim.Platoons.PlatoonRole.Deputy, SpecSquad.Experienced),
            new(ForwardObserver, Twin.Sim.Platoons.PlatoonRole.ForwardObserver, SpecSquad.Experienced),
            new(Messenger1, Twin.Sim.Platoons.PlatoonRole.Messenger, SpecSquad.Experienced),
            new(Messenger2, Twin.Sim.Platoons.PlatoonRole.Messenger, SpecSquad.Experienced),
        ],
        [Squad(1), Squad(2), Squad(3)],
        formation);

    /// <summary>
    /// The order <see cref="Scenario.WithPlatoon"/> places the units in, front to back: the 1st squad, the platoon
    /// leader, the forward observer, the messengers, the 2nd squad, the 3rd squad, the deputy. Each squad in its file
    /// order: point team, command team, support team.
    /// </summary>
    public static IReadOnlyList<string> PlacementOrder(PlatoonSpec platoon)
    {
        ArgumentNullException.ThrowIfNull(platoon);
        string[] teamOrder = [SpecSquad.PointTeam, SpecSquad.CommandTeam, SpecSquad.SupportTeam];
        IEnumerable<string> InFile(SquadSpec squad) =>
            teamOrder.SelectMany(team => squad.Members.Where(m => m.Team == team).Select(m => m.UnitId));
        IEnumerable<string> Group(Twin.Sim.Platoons.PlatoonRole role) =>
            platoon.LeaderGroup.Where(m => m.Role == role).Select(m => m.UnitId);

        return InFile(platoon.Squads[0])
            .Concat(Group(Twin.Sim.Platoons.PlatoonRole.PlatoonLeader))
            .Concat(Group(Twin.Sim.Platoons.PlatoonRole.ForwardObserver))
            .Concat(Group(Twin.Sim.Platoons.PlatoonRole.Messenger))
            .Concat(platoon.Squads.Skip(1).SelectMany(InFile))
            .Concat(Group(Twin.Sim.Platoons.PlatoonRole.Deputy))
            .ToList();
    }

    /// <summary>
    /// <paramref name="point"/> as <c>(along, across)</c> from <paramref name="origin"/>: along
    /// <paramref name="forward"/> (any length) and across it, positive to the left.
    /// </summary>
    public static (double Along, double Across) Offset(Vec2 origin, Vec2 forward, Vec2 point)
    {
        var f = forward.Normalized();
        var left = new Vec2(-f.Y, f.X);
        var d = point - origin;
        return (d.Dot(f), d.Dot(left));
    }
}
