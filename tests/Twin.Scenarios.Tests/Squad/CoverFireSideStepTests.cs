using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// The machine gunner's step aside (backlog 0016, CF5b) is a move like any other to a spot: it does not cross a cliff
/// (ADR 0010), a slope too steep, a drawn hard boundary or the corridor's edge (backlog 0006 AB2). Found in the review of
/// PR #99 (2026-12-15).
/// <para>
/// The layout of <see cref="CoverFireTests"/>' test of own troops blocking the whole group: open flat ground 240 m ×
/// 320 m, the reference squad in a row facing north from rj at (100, 41), kk at (121, 41); red-a at (170, 281) and red-b
/// at (180, 281) holding fire; a blue fighter 30 m out at (127.5, 70.3), in the middle of kk's line of fire to the zone.
/// Without a cliff kk steps about 5 m east, away from the bounding point team. The blue fighter is not of the squad, so
/// kk's team comes level after the bound (backlog 0006 A2g, CL4).
/// </para>
/// </summary>
public class CoverFireSideStepTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Advance = TimeSpan.FromMinutes(25);
    private static readonly Vec2 Leader = new(100, 41);
    private static readonly Vec2 Gunner = new(121, 41);
    private static readonly Vec2 Objective = new(100, 141);

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    /// <summary>The layout with <paramref name="cliffs"/>, run until rj and kk know of both red fighters.</summary>
    private static ScenarioRun Squad(IReadOnlyList<IReadOnlyList<Vec2>> cliffs)
    {
        var sim = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecCoverFire.Doctrine)
            // Exact reports: cover fire is specified for them so far (backlog 0015 B4, open question).
            .WithCombatRules(SpecCoverFire.NarrowFireSector(SpecBelief.ExactReports))
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build().WithCliffs(cliffs))
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: NeverHits)
            .WithFighter("red-a", new Vec2(170, 281), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("red-b", new Vec2(180, 281), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("blue-ahead", new Vec2(127.5, 70.3), Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .Order("rj", new Defend(Leader));
        sim.RunUntil(s => s.Simulation.KnowsOf("rj", "red-a") && s.Simulation.KnowsOf("kk", "red-a") &&
            s.Simulation.KnowsOf("rj", "red-b") && s.Simulation.KnowsOf("kk", "red-b"), TwoMinutes, "rj and kk know of both red fighters");
        return sim;
    }

    /// <summary>Orders the objective and runs until the second bound; the first is the point team's.</summary>
    private static (SpecAdvance.Bound First, SpecAdvance.Bound Second) FirstBound(ScenarioRun sim)
    {
        var ordered = sim.Order("rj", new TakeObjective(Objective)).TimeSeconds;
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count(b => b.Time >= ordered) >= 2, Advance, "rj has ordered two bounds");
        var bounds = SpecAdvance.Bounds(sim).Where(b => b.Time >= ordered).ToList();
        Assert.Equal(SpecSquad.PointTeam, bounds[0].Team);
        return (bounds[0], bounds[1]);
    }

    /// <summary>
    /// When the first bound is over: the leader's next order after it, a team coming level (backlog 0006 A2g) or the second
    /// bound. Coming level moves kk, so where kk stood while it covered the first bound is read at this time.
    /// </summary>
    private static double FirstBoundOver(ScenarioRun sim, SpecAdvance.Bound first, SpecAdvance.Bound second) =>
        SpecComingLevel.Levels(sim).Where(l => l.Time > first.Time).Select(l => l.Time).Append(second.Time).Min();

    /// <summary>
    /// True if kk's team came level between the two bounds (backlog 0006 A2g, CL4): its member was kept from firing by a
    /// fighter outside the squad, so coming level takes the place of 0016 CF5b's next bound (developer, 2026-12-16).
    /// </summary>
    private static bool SupportTeamCameLevel(ScenarioRun sim, SpecAdvance.Bound first, SpecAdvance.Bound second) =>
        SpecComingLevel.Levels(sim).Any(l => l.Team == SpecSquad.SupportTeam && l.Time > first.Time && l.Time <= second.Time);

    [Fact]
    public void With_a_cliff_on_its_side_away_from_the_bounding_team_the_machine_gunner_steps_aside_to_the_other_side()
    {
        // A short cliff 0.6 m east of kk, running north–south from y 38 to y 44, on the side it would step to.
        var sim = Squad([[new Vec2(121.6, 38), new Vec2(121.6, 44)]]);

        var (first, second) = FirstBound(sim);

        var aside = sim.PositionAt("kk", FirstBoundOver(sim, first, second));
        Assert.True(aside.X < Gunner.X, $"kk stepped east to {aside}, across the cliff");
        Assert.InRange(aside.DistanceTo(Gunner), 1, SpecCoverFire.SidestepMeters);
        Assert.Contains(SpecCoverFire.Bursts(sim, "kk"), b => b.Time > first.Time && b.Time < second.Time);
        Assert.True(SupportTeamCameLevel(sim, first, second), "kk's team did not come level");
    }

    [Fact]
    public void The_machine_gunner_does_not_step_aside_across_a_cliff()
    {
        // Two short cliffs 0.6 m to either side of kk, running north–south from y 38 to y 44: every place aside crosses one.
        var sim = Squad([[new Vec2(121.6, 38), new Vec2(121.6, 44)], [new Vec2(120.4, 38), new Vec2(120.4, 44)]]);

        var (first, second) = FirstBound(sim);

        var kk = sim.PositionAt("kk", FirstBoundOver(sim, first, second));
        Assert.True(kk.DistanceTo(Gunner) < 0.6, $"kk crossed a cliff to {kk}");
        Assert.True(SupportTeamCameLevel(sim, first, second), "kk's team did not come level"); // a place found or not
    }
}
