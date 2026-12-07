using Twin.Sim.Geometry;
using Twin.Sim.Squads;

namespace Twin.Testing;

/// <summary>
/// Vocabulary of backlog 0009 (a squad takes a defensive position) as the tests use it: the geometry of a line across a
/// threat direction. "Left" and "right" are as seen by someone facing the threat. A point's place across the line is
/// measured in metres from the area's centre, positive to the left; its place along the threat direction, positive
/// toward the threat.
/// </summary>
public static class SpecDefence
{
    /// <summary>
    /// The text of the leader's squad command on <c>DefendArea</c>, as logged in
    /// <see cref="Twin.Sim.Events.CommandIssued.Command"/>.
    /// </summary>
    public const string DefendAreaCommand = "DefendArea";

    /// <summary>
    /// A fighter improving its position in calm time may stand this far outside its ordered area in the open without a
    /// penalty (backlog 0008).
    /// </summary>
    public const double FreeMarginMeters = 30;

    /// <summary>
    /// The text of the leader's squad command to remember the positions the squad holds (backlog 0011), as logged in
    /// <see cref="Twin.Sim.Events.CommandIssued.Command"/>.
    /// </summary>
    public const string RememberPositionsCommand = "RememberPositions";

    /// <summary>
    /// The text of the leader's squad command to go back to the remembered primary positions (backlog 0011), as logged in
    /// <see cref="Twin.Sim.Events.CommandIssued.Command"/>.
    /// </summary>
    public const string ReturnToPositionsCommand = "ReturnToPositions";

    /// <summary>
    /// The exchange positions face a threat turned this far toward their flank (backlog 0011, decided 2026-12-07).
    /// </summary>
    public const double ExchangeTurnDegrees = 60;

    /// <summary>The backup positions lie at least this far behind the primary line (backlog 0011).</summary>
    public const double BackupNearMeters = 100;

    /// <summary>The backup positions lie at most this far behind the primary line (backlog 0011).</summary>
    public const double BackupFarMeters = 200;

    /// <summary>
    /// A friendly unit holds a flank if it stands within this distance of the defence area's centre (backlog 0011,
    /// decided 2026-12-07).
    /// </summary>
    public const double FlankRadiusMeters = 300;

    /// <summary>
    /// ... and within this many degrees of the flank's direction, the threat taken as straight ahead (backlog 0011,
    /// decided 2026-12-07).
    /// </summary>
    public const double FlankHalfAngleDegrees = 45;

    /// <summary>
    /// The leader waits at most this long after its final report on a placement for the members to settle before it tells
    /// them to remember their positions (backlog 0011, <b>[PROPOSAL]</b>).
    /// </summary>
    public const double SettleWaitSeconds = 120;

    /// <summary>The preparation of a defence as backlog 0011 states it, switched on.</summary>
    public static DefencePreparationRules Preparation { get; } = new(
        Enabled: true,
        ExchangeTurnDegrees: ExchangeTurnDegrees,
        BackupNearMeters: BackupNearMeters,
        BackupFarMeters: BackupFarMeters,
        FlankRadiusMeters: FlankRadiusMeters,
        FlankHalfAngleDegrees: FlankHalfAngleDegrees,
        SettleWaitSeconds: SettleWaitSeconds);

    /// <summary>
    /// <see cref="SpecSquad.Doctrine"/> with the preparation of backlog 0011 switched on. The reference doctrine keeps it
    /// off, so the tests of backlog 0009 see a squad that only takes its primary positions.
    /// </summary>
    public static SquadDoctrine PreparingDoctrine => SpecSquad.Doctrine with { DefencePreparation = Preparation };

    /// <summary>The unit vector to the left of <paramref name="threat"/>, seen facing it.</summary>
    public static Vec2 Left(Vec2 threat)
    {
        var forward = threat.Normalized();
        return new Vec2(-forward.Y, forward.X);
    }

    /// <summary>How far <paramref name="point"/> lies to the left of <paramref name="centre"/>, facing <paramref name="threat"/>; negative to the right.</summary>
    public static double Across(Vec2 point, Vec2 centre, Vec2 threat) => (point - centre).Dot(Left(threat));

    /// <summary>How far <paramref name="point"/> lies ahead of <paramref name="centre"/>, toward <paramref name="threat"/>; negative behind.</summary>
    public static double Along(Vec2 point, Vec2 centre, Vec2 threat) => (point - centre).Dot(threat.Normalized());

    /// <summary>
    /// The primary line (backlog 0011): the mean position along <paramref name="threat"/>, measured from
    /// <paramref name="centre"/> (positive toward the threat), of the primary spots the leader listed when the squad
    /// remembered them. The backup positions lie <see cref="BackupNearMeters"/> to <see cref="BackupFarMeters"/> behind it.
    /// </summary>
    public static double PrimaryLine(IEnumerable<Vec2> primarySpots, Vec2 centre, Vec2 threat) =>
        primarySpots.Average(spot => Along(spot, centre, threat));

    /// <summary>
    /// The turn from <paramref name="from"/> to <paramref name="to"/> in degrees, between -180 and 180: positive to the
    /// left (counter-clockwise on the map), negative to the right.
    /// </summary>
    public static double TurnDegrees(Vec2 from, Vec2 to)
    {
        var a = from.Normalized();
        var b = to.Normalized();
        return Math.Atan2((a.X * b.Y) - (a.Y * b.X), a.Dot(b)) * 180 / Math.PI;
    }
}
