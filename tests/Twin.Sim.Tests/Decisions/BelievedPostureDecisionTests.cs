using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Decisions;
using Twin.Sim.Geometry;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Sim.Tests.Decisions;

/// <summary>
/// The drill's cover and firing-position choices judge an attacker by the posture the agent believes it in (backlog 0015
/// B3, review decision 2026-12-12): its eyes for cover, the point the agent aims at for a firing position. When the
/// posture is unknown (null), each is judged at its worst: cover against standing eyes, a firing position against a
/// prone target. Open flat ground 100 m × 60 m, 2 m cells; the agent's attacker is the only contact.
/// </summary>
public class BelievedPostureDecisionTests
{
    private static readonly CombatRules Rules = SpecShooting.Rules;

    private static Contact Attacker(Vec2 at, Posture? posture) =>
        new("red", at, 0, ContactSource.Observed, 0) { Posture = posture };

    private static bool Sees(RasterWorld world, Vec2 from, double eyeHeight, Vec2 to, double aimHeight) =>
        LineOfSight.Between(world, At(world, from, eyeHeight), At(world, to, aimHeight), Rules).IsVisible(Rules);

    private static Vec3 At(RasterWorld world, Vec2 p, double above) => p.WithZ(world.GroundHeight(p.X, p.Y) + above);

    // A rise 0.4 m high across the map at x 39–41, 20 m in front of the agent, which lies prone at (20, 30); its attacker
    // is believed at (80, 30). A prone attacker's eyes are below the rise and cannot see the agent; standing eyes can.
    private static readonly Vec2 Lying = new(20, 30);
    private static readonly Vec2 CoverAttacker = new(80, 30);

    private static RasterWorld LowRise() => TestMap.Create(widthMeters: 100, heightMeters: 60)
        .WithMound(fromX: 39, fromY: 0, toX: 41, toY: 60, height: 0.4).Build();

    [Theory]
    [InlineData(Posture.Standing, true)]
    [InlineData(Posture.Prone, false)]
    [InlineData(null, true)] // unknown: standing eyes, the worst case for cover
    public void The_drill_seeks_cover_from_an_attacker_whose_eyes_where_it_believes_them_see_it(Posture? believed, bool seeksCover)
    {
        var world = LowRise();
        Assert.True(Sees(world, CoverAttacker, Rules.Standing.EyeHeight, Lying, Rules.Prone.AimHeight), "the layout: standing eyes see over the rise");
        Assert.False(Sees(world, CoverAttacker, Rules.Prone.EyeHeight, Lying, Rules.Prone.AimHeight), "the layout: prone eyes do not");
        var view = new SpecAgentView(world, Lying, [Attacker(CoverAttacker, believed)]) { Posture = Posture.Prone };

        var route = DrillDecisions.CoverRoute(view);

        if (seeksCover)
        {
            Assert.NotNull(route);
            var cover = route[^1];
            Assert.False(Sees(world, CoverAttacker, Rules.Standing.EyeHeight, cover, Rules.Prone.AimHeight),
                $"the cover at {cover} should hide the agent from standing eyes at {CoverAttacker}");
        }
        else
        {
            Assert.Null(route); // hidden already: it stays
        }
    }

    // The agent stands in the open at (14, 30); its attacker is believed at (80, 40). A rise 0.6 m high at x 23–25,
    // y 36–44, gives firing positions behind it, such as (21, 40): lying there the agent is hidden from standing eyes,
    // crouching it sees over the rise. A rise 0.4 m high across the map at x 74–76, 5 m in front of the attacker, hides a
    // prone attacker from every point within the agent's search (more than 40 m away) but not a standing one.
    private static readonly Vec2 InTheOpen = new(14, 30);
    private static readonly Vec2 FiringAttacker = new(80, 40);
    private static readonly Vec2 BehindRise = new(21, 40);

    private static RasterWorld TwoRises() => TestMap.Create(widthMeters: 100, heightMeters: 60)
        .WithMound(fromX: 23, fromY: 36, toX: 25, toY: 44, height: 0.6)
        .WithMound(fromX: 74, fromY: 0, toX: 76, toY: 60, height: 0.4).Build();

    [Theory]
    [InlineData(Posture.Standing, true)]
    [InlineData(Posture.Prone, false)]
    [InlineData(null, false)] // unknown: a prone target, the worst case for a firing position
    public void The_drill_takes_a_firing_position_only_where_it_could_hit_the_attacker_in_the_posture_it_believes(
        Posture? believed, bool takesIt)
    {
        var world = TwoRises();
        Assert.False(Sees(world, FiringAttacker, Rules.Standing.EyeHeight, BehindRise, Rules.Prone.AimHeight), "the layout: behind the rise is cover");
        Assert.True(Sees(world, BehindRise, Rules.Crouching.EyeHeight, FiringAttacker, Rules.Standing.AimHeight), "the layout: from there a standing attacker can be hit");
        Assert.False(Sees(world, BehindRise, Rules.Crouching.EyeHeight, FiringAttacker, Rules.Prone.AimHeight), "the layout: a prone one cannot");
        var view = new SpecAgentView(world, InTheOpen, [Attacker(FiringAttacker, believed)]);

        var choice = DrillDecisions.FiringPosition(view);

        if (takesIt)
        {
            Assert.True(choice.Covered);
            Assert.NotNull(choice.Route);
            var position = choice.Route[^1];
            Assert.False(Sees(world, FiringAttacker, Rules.Standing.EyeHeight, position, Rules.Prone.AimHeight), $"the firing position {position} should be cover");
            Assert.True(Sees(world, position, Rules.Crouching.EyeHeight, FiringAttacker, Rules.Standing.AimHeight),
                $"from the firing position {position} the agent should be able to hit a standing attacker");
        }
        else
        {
            Assert.Null(choice.Route);
            Assert.False(choice.Covered);
        }
    }
}
