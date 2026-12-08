using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Moving off on a later order (backlog 0004 S2e, SM1): the leader waits for two thirds of the squad to be in place on
/// every order, not only on the first. Found in review of the S2e implementation.
/// </summary>
public class MoveOffTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);

    // Open flat ground, 500 × 200 m. The squad stands in a row on y = 101 from x = 80 eastward and goes east in file to
    // A = (260, 101). There three members are sent 14 m south of the file, and once they stand there they rejoin as
    // the leader is ordered on east to B: they lag 14 m, under the straggler distance, so only the share holds it.
    private static readonly Vec2 Start = new(80, 101);
    private static readonly Vec2 A = new(260, 101);
    private static readonly Vec2 B = new(460, 101);
    private const double AsideMeters = 14;
    private static readonly string[] SentAside = ["j1", "j2", "pj"];

    private static Corridor Leg(Vec2 from, Vec2 to) =>
        new([from, to], Width: 80, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: []);

    [Fact]
    public void SM1_on_a_second_order_the_leader_moves_off_only_once_two_thirds_are_in_place()
    {
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 500, heightMeters: 200).Build())
            .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.File }, Start)
            .Build();
        sim.Order("rj", new MoveThroughCorridor(Leg(Start, A))).RunUntilSquadSettled("r1", TenMinutes);
        foreach (var id in SentAside)
        {
            var at = sim.Unit(id).Position.Xy;
            sim.Order(id, new MoveTo(new Vec2(at.X, at.Y - AsideMeters)));
        }

        sim.RunUntil(s => SentAside.All(id => s.Unit(id).IsIdle), TenMinutes, "the three stand aside");
        Assert.True(SpecSquad.MoveOffShare * 8 > 8 - SentAside.Length, "premise: the three keep the share from being met");

        foreach (var id in SentAside)
        {
            sim.Order(id, new Rejoin());
        }

        sim.Order("rj", new MoveThroughCorridor(Leg(A, B)))
            .RunUntil(s => s.Unit("rj").Activity == UnitActivity.Moving, TenMinutes, "rj moving off again");

        // The leader has taken one step (at most 0.8 × 1.3 m/s × 0.5 s) since it checked, moving the slots with it.
        var followers = sim.AbleFollowers("r1");
        var inPlace = followers.Count(id => sim.LagOf(id) <= SpecSquad.RegroupMeters + 1);
        Assert.True(inPlace >= SpecSquad.MoveOffShare * followers.Count,
            $"only {inPlace} of {followers.Count} members are in place when the leader moves off on the second order");
    }
}
