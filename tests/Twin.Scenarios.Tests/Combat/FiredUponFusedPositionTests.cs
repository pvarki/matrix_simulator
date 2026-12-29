using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// The believed position of a fused fired-upon contact (backlog 0015, sprint task 2a, FC2 and FC4): the old belief and
/// the new guess are weighted by <c>1/radius²</c>, the old radius first grown by its age.
/// <see cref="FiredUponConvergenceTests"/> pins the fused radius; this pins the position.
/// <para>
/// A fused contact no longer shows the guess that went into it, so the guesses come from a second run with the same
/// seed in which blue forgets its contact at once (forget radius and memory time 0): there every shot is a first shot,
/// and its <see cref="FiredUpon"/> event carries the guess alone. Blue's draws are the same in both runs, two per shot
/// from its own stream, and red fires at the same times, as blue holds fire.
/// </para>
/// <para>
/// The layout of <see cref="FiredUponContactTests"/>: red at (91, 21) fires over a wall at blue at (41, 21), 50 m west,
/// which cannot see it; in the open-line variant there is no wall and blue watches away from red.
/// </para>
/// </summary>
public class FiredUponFusedPositionTests
{
    private static readonly Vec2 Blue = new(41, 21);
    private static readonly Vec2 Red = new(91, 21);
    private const int Shots = 5;

    /// <summary>Blue's <see cref="FiredUpon"/> events over the first <see cref="Shots"/> shots of red.</summary>
    private static List<FiredUpon> FiredUponEvents(CombatRules rules, bool openLine)
    {
        var map = TestMap.Create(widthMeters: 120, heightMeters: 100);
        var world = (openLine ? map : map.WithMound(fromX: 87, fromY: 10, toX: 89, toY: 80, height: 1.2)).Build();
        var sim = Scenario.ForCombat().WithCombatRules(rules).WithSeed(1).WithTerrain(world)
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Red, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .Build()
            .Order("red", new Watch(Blue - Red))
            .Order("blue", new Watch(Blue - Red));
        sim.RunUntil(s => s.Simulation.KnowsOf("red", "blue"), TimeSpan.FromMinutes(1), "red spots blue");
        sim.Order("red", new FireAt("blue"));
        for (var i = 0; i < Shots; i++)
        {
            sim.RunUntilNextShot("red");
        }

        return [.. sim.Events.OfType<FiredUpon>().Where(e => e.AgentId == "blue")];
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Each_later_shot_moves_the_believed_position_to_the_mean_of_the_old_belief_and_the_guess_weighted_by_one_over_radius_squared(bool openLine)
    {
        var forgetsAtOnce = SpecBelief.Rules with
        {
            Observation = SpecBelief.Rules.Observation with { ForgetRadiusMeters = 0, FiredUponMemorySeconds = 0 },
        };
        var guesses = FiredUponEvents(forgetsAtOnce, openLine);
        var fused = FiredUponEvents(SpecBelief.Rules, openLine);
        Assert.Equal(Shots, guesses.Count);
        Assert.Equal(Shots, fused.Count);
        var alone = SpecBelief.FiredUponRadius(Red.DistanceTo(Blue), openLine);

        Assert.Equal(guesses[0], fused[0]); // the first shot is the guess alone
        for (var n = 1; n < Shots; n++)
        {
            var guess = guesses[n];
            Assert.Equal(fused[n].Time, guess.Time);
            Assert.Equal(alone, guess.Radius, 6); // the layout: in the other run every shot is a first shot
            var before = fused[n - 1].Radius + (SpecBelief.RadiusGrowthMetersPerSecond * (fused[n].Time - fused[n - 1].Time));
            var weightBefore = 1 / (before * before);
            var weightShot = 1 / (alone * alone);
            var expected = ((fused[n - 1].Believed * weightBefore) + (guess.Believed * weightShot)) * (1 / (weightBefore + weightShot));

            Assert.True(fused[n].Believed.DistanceTo(expected) <= 1e-6,
                $"After shot {n + 1} blue should believe red at {expected}, not at {fused[n].Believed} (old belief {fused[n - 1].Believed}, guess {guess.Believed}).");
        }
    }
}
