using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Edge cases of backlog 0006 A1b found in review: the corridor kept when the objective is taken before contact. The
/// layout is <see cref="CaterpillarAdvanceDecisionTests"/>'s: open flat ground, the reference squad in a row from rj at
/// (100, 41), two red fighters holding fire 240 m north, a corridor north along x = 100 with a 15 m outer limit.
/// </summary>
public class CaterpillarAdvanceDecisionEdgeCaseTests
{
    private static readonly TimeSpan Advance = TimeSpan.FromMinutes(25);
    private static readonly Vec2 Leader = new(100, 41);

    private static readonly Corridor North =
        new([Leader, new Vec2(100, 301)], Width: 20, SoftMargin: 5, SoftPenalty: 1, HardBoundaries: []);

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    [Fact]
    public void AB2_an_objective_inside_the_corridor_taken_before_contact_still_keeps_the_corridor_once_the_bounds_start()
    {
        // rj sets off along the corridor and takes the objective one tick later, before it knows of the red fighters 240 m
        // off: the squad moves in formation (AD1) until it learns of them, and then bounds, inside the corridor.
        var sim = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: NeverHits)
            .WithFighter("red-a", new Vec2(80, 281), Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("red-b", new Vec2(120, 281), Side.Red, RulesOfEngagement.HoldFire)
            .Build();
        sim.Order("rj", new MoveThroughCorridor(North)).Step();
        Assert.False(sim.Simulation.KnowsOf("rj", "red-a") || sim.Simulation.KnowsOf("rj", "red-b"),
            "rj should not know of the red fighters yet when it takes the objective");

        sim.Order("rj", new TakeObjective(new Vec2(100, 141)));
        var checkedBounds = 0;
        var violations = new List<string>();
        sim.RunUntil(s =>
        {
            var bounds = SpecAdvance.Bounds(s);
            for (; checkedBounds < bounds.Count; checkedBounds++)
            {
                var bound = bounds[checkedBounds];
                var halfLine = (SpecAdvance.TeamMembers(s, bound.Team).Count - 1) / 2.0 * SpecSquad.IntervalMeters;
                var off = Math.Abs(bound.Point.X - 100) + halfLine;
                if (off > North.OuterLimit + 1)
                {
                    violations.Add($"t={bound.Time:0.##}: {bound.Team}'s line at {bound.Point} reaches {off:0.#} m off the centerline");
                }
            }

            return s.Events.OfType<AdvanceEnded>().Any();
        }, Advance, "the advance ends");

        Assert.NotEmpty(SpecAdvance.Bounds(sim));
        Assert.True(violations.Count == 0, string.Join("\n", violations));
    }
}
