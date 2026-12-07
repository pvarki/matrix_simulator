using Twin.Sim.Geometry;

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
