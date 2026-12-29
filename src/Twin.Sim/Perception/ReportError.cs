using Twin.Sim.Belief;
using Twin.Sim.Geometry;
using Twin.Sim.Units;

namespace Twin.Sim.Perception;

/// <summary>
/// What a report says (backlog 0015 B4, ADR 0019; values in <see cref="Combat.ObservationRules"/>). An error is drawn only
/// where something seen is put into words for the first time; everything else is passed on as the speaker believes it, so
/// errors do not add up along the chain, and a report is never more precise than the speaker's belief.
/// </summary>
internal static class ReportError
{
    /// <summary>
    /// What <paramref name="speaker"/> says of the enemy of <paramref name="contact"/>, its own contact, now. If it sees or
    /// has seen the enemy (<see cref="ContactSource.Observed"/>, <see cref="ContactSource.LastSeen"/>), the position is
    /// where it believes the enemy, turned by a bearing error and stretched by a range error, both uniform and drawn once
    /// from its <see cref="RandomPurpose.ReportError"/> stream; the radius is at least the largest error
    /// (<see cref="Combat.ObservationRules.ReportRadius"/>). The draw is once per sighting (B4.11): while the speaker's
    /// belief is within <see cref="Squads.SquadDoctrine.TrackReportMeters"/> of where it believed the enemy when it last
    /// drew, it says the position it said then (<see cref="Unit.SaidAt"/>). Otherwise, it passes on its belief as it is,
    /// with its radius now (<see cref="Combat.ObservationRules.RadiusAt"/>: a guess from fire has grown, a reported
    /// contact has not).
    /// </summary>
    /// <remarks>
    /// Not a pure query: a draw is remembered in <see cref="Unit.SaidAt"/>. Call it only when the words are spoken.
    /// </remarks>
    public static (Vec2 Position, double Radius) Say(Simulation simulation, Unit speaker, Contact contact)
    {
        var rules = simulation.Config.Combat.Observation;
        var radius = rules.RadiusAt(contact, simulation.TimeSeconds);
        if (contact.Source is not (ContactSource.Observed or ContactSource.LastSeen))
        {
            return (contact.Position, radius);
        }

        var here = speaker.Position.Xy;
        var offset = contact.Position - here;
        radius = Math.Max(radius, rules.ReportRadius(offset.Length));
        if (rules.ReportBearingErrorDegrees <= 0 && rules.ReportRangeErrorFraction <= 0)
        {
            return (contact.Position, radius);
        }

        if (speaker.SaidAt.TryGetValue(contact.EnemyId, out var already) &&
            already.Around.DistanceTo(contact.Position) <= simulation.Config.SquadDoctrine.TrackReportMeters)
        {
            return (already.Said, radius); // the same sighting: the same words (B4.11)
        }

        var random = simulation.RandomFor(speaker.Id, RandomPurpose.ReportError);
        var turn = ((2 * random.NextDouble()) - 1) * rules.ReportBearingErrorDegrees * Math.PI / 180;
        var stretch = 1 + (((2 * random.NextDouble()) - 1) * rules.ReportRangeErrorFraction);
        var (sin, cos) = Math.SinCos(turn);
        var said = OnTheMap(simulation, here + (new Vec2((offset.X * cos) - (offset.Y * sin), (offset.X * sin) + (offset.Y * cos)) * stretch));
        speaker.SaidAt[contact.EnemyId] = (contact.Position, said);
        return (said, radius);
    }

    /// <summary>
    /// <paramref name="point"/>, moved onto the map if the error put it off: nobody reports an enemy off the map, and the
    /// decisions that read the contact look up the terrain there.
    /// </summary>
    private static Vec2 OnTheMap(Simulation simulation, Vec2 point)
    {
        if (simulation.Terrain is not World.IWorldQuery world)
        {
            return point;
        }

        var bounds = world.Bounds;
        return new Vec2(Math.Clamp(point.X, bounds.MinX, bounds.MaxX), Math.Clamp(point.Y, bounds.MinY, bounds.MaxY));
    }
}
