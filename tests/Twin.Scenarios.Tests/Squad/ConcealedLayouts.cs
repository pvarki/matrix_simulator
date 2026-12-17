using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Ground for the tests of backlog 0006 part A2g (keeping out of the enemy's sight, EW1–EW6). Each layout hides the
/// reference squad, crouching, from the red fighters behind a low bank or wall 1.3 m high that a standing squad leader sees
/// over, so rj learns of the reds before the order. Beyond the bank the ground is open and in the reds' sight, except in
/// the hollows a layout cuts into it: there a crouching fighter is out of sight and cannot fire. The banks and the
/// hollows' sides are gentle enough to walk (slope at most 0.65).
/// </summary>
internal static class ConcealedLayouts
{
    public static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);

    /// <summary>Two red fighters holding fire, standing 240 m north of the squad's row at y = 41.</summary>
    public static readonly (string Id, Vec2 At)[] FarReds = [("red-a", new Vec2(80, 281)), ("red-b", new Vec2(120, 281))];

    /// <summary>Four red fighters holding fire (a strong enemy), standing 160 m north of a squad at y = 161.</summary>
    public static readonly (string Id, Vec2 At)[] StrongReds =
    [
        ("red-a", new Vec2(70, 321)), ("red-b", new Vec2(90, 321)), ("red-c", new Vec2(110, 321)), ("red-d", new Vec2(130, 321)),
    ];

    /// <summary>
    /// A hollow <paramref name="depth"/> deep over the rectangle (<paramref name="x0"/>..<paramref name="x1"/>,
    /// <paramref name="y0"/>..<paramref name="y1"/>): its floor is level, its sides and ends fall evenly over
    /// <paramref name="side"/> metres from the rectangle's edge.
    /// </summary>
    public static double Hollow(Vec2 p, double x0, double x1, double y0, double y1, double depth, double side)
    {
        var inside = Math.Min(Math.Min(p.X - x0, x1 - p.X), Math.Min(p.Y - y0, y1 - p.Y));
        return inside <= 0 ? 0 : -depth * Math.Min(1, inside / side);
    }

    /// <summary>
    /// The fold (EW1): a bank 1.3 m high and 2 m deep across the map at y 44–46, just in front of the squad's row; beyond
    /// it a sunken lane 2.5 m deep, x 92–132, y 48–120, with 4 m sides, running north toward the reds. Its floor
    /// (x 96–128, y 52–116) is out of the reds' sight; from its far end (y about 120) a team can fire. A member's straight
    /// way from the row up the lane to its far end is about 80 m, some 10 m of it in sight (over the bank and the lane's
    /// ends). Map 240 m × 320 m.
    /// </summary>
    public static double Fold(Vec2 p) => (p.Y is >= 44 and < 46 ? 1.3 : 0) + Hollow(p, 92, 132, 48, 120, 2.5, 4);

    /// <summary>
    /// The wall and the dip (EW2): a wall 1.3 m high across the map at y 44–50, with a cut at x <paramref name="cutWest"/>
    /// to <paramref name="cutWest"/> + 20; and an L-shaped hollow 2.5 m deep with 4 m sides: north through the cut
    /// (x <paramref name="cutWest"/> to +20, y 30–80), then east (y 64–80) to x <paramref name="eastEnd"/>. Behind the wall
    /// and on the hollow's floor a crouching fighter is out of sight; from the hollow's north rim (y about 82) it can fire.
    /// Every straight way north from the row crosses the wall and the open ground beyond it, in sight. Map 240 m × 320 m.
    /// </summary>
    public static Func<Vec2, double> WallAndDip(double cutWest = 28, double eastEnd = 120) => p =>
    {
        var north = Hollow(p, cutWest, cutWest + 20, 30, 80, 2.5, 4);
        var east = Hollow(p, cutWest, eastEnd, 64, 80, 2.5, 4);
        var wall = p.Y is >= 44 and <= 50 && !(p.X >= cutWest && p.X <= cutWest + 20) ? 1.3 : 0;
        return Math.Min(north, east) + wall;
    };

    /// <summary>
    /// The gully (EW6): a wall 1.3 m high across the map at y 164–166, just in front of a squad at y = 161; behind it the
    /// ground rises 0.05 per metre from y 158 to a crest 2.85 m high at y 101, and falls as gently beyond (to y 44). A
    /// gully 3 m deep, x 30–70, y 60–162, with 4 m sides, runs south from just behind the wall over the crest. From
    /// y 148 to the crest the slope faces the reds, in their sight; the gully's floor (x 34–66) and the ground behind the
    /// crest are out of it. Map 240 m × 400 m.
    /// </summary>
    public static double Gully(Vec2 p)
    {
        var rise = p.Y >= 158 ? 0 : p.Y >= 101 ? 0.05 * (158 - p.Y) : Math.Max(0, 2.85 - (0.05 * (101 - p.Y)));
        return (p.Y is >= 164 and < 166 ? 1.3 : 0) + rise + Hollow(p, 30, 70, 60, 162, 3, 4);
    }

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    /// <summary>
    /// The reference squad in a row facing north from rj at <paramref name="leader"/>, 3 m apart (command, point, support
    /// team from the west), its weapons never hitting, on <paramref name="heights"/>; red fighters holding fire at
    /// <paramref name="reds"/>; a platoon leader who answers a request to bound into the enemy's sight (EW5) with
    /// <paramref name="answer"/> after 20 s. Returns once rj knows of every red fighter.
    /// </summary>
    public static ScenarioRun Squad(
        Func<Vec2, double> heights, Vec2 leader, (string Id, Vec2 At)[] reds, LeaderAnswer answer,
        double widthMeters = 240, double heightMeters = 320, Func<Scenario, Scenario>? configure = null)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters, heightMeters).WithHeights(heights).Build())
            .WithSquad(SpecSquad.Reference(), leader, rules: RulesOfEngagement.ReturnFire, weapons: NeverHits)
            .WithExposedBoundAnswer(answer, after: TimeSpan.FromSeconds(20));
        foreach (var (id, at) in reds)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        var sim = (configure?.Invoke(scenario) ?? scenario).Build();
        sim.RunUntil(s => reds.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter");
        return sim;
    }

    /// <summary>Where the red fighters stand now.</summary>
    public static IReadOnlyList<Vec2> Places(ScenarioRun sim, (string Id, Vec2 At)[] reds) =>
        [.. reds.Select(r => sim.Unit(r.Id).Position.Xy)];
}
