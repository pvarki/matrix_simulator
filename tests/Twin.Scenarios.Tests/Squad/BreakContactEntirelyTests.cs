using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Breaking contact with the platoon leader's intent *entirely* (backlog 0006 part A2e2, BC8; product owner, 2026-12-04):
/// at a rally point still in the enemy's sight the squad leader picks the next good point behind it from the map and terrain
/// and bounds on to it until out of contact, and that point is the squad's rally point from then on (BC3b); a new contact
/// after the contact was broken breaks contact again, with no strike (BC4b). The intent *to the point* is in
/// <see cref="BreakContactRefinedTests"/>, whose layout this is: a 3 m bank along y = 101, the squad north of it from rj at
/// (100, 161), red fighters holding fire on y = 321, the rally point (100, 116) in their sight and (100, 41) out of it.
/// </summary>
public class BreakContactEntirelyTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan BreakingContact = TimeSpan.FromMinutes(30);
    private static readonly Vec2 Leader = new(100, 161);
    private static readonly Vec2 RallyPointBehindTheBank = new(100, 41);
    private static readonly Vec2 RallyPointInSight = new(100, 116);
    private static readonly Vec2 South = new(0, -1);

    private static readonly (string Id, Vec2 At)[] StrongReds =
    [
        ("red-a", new Vec2(70, 321)), ("red-b", new Vec2(90, 321)), ("red-c", new Vec2(110, 321)), ("red-d", new Vec2(130, 321)),
    ];

    private static readonly (string Id, Vec2 At)[] WeakReds = [("red-a", new Vec2(90, 321)), ("red-b", new Vec2(110, 321))];

    private static double Bank(Vec2 p) => Math.Max(0, 3 - (0.3 * Math.Abs(p.Y - 101)));

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static ScenarioRun Squad((string Id, Vec2 At)[] reds)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 400).WithHeights(Bank).Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: NeverHits);
        foreach (var (id, at) in reds)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        var sim = scenario.Build();
        sim.RunUntil(s => reds.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter");
        return sim;
    }

    private static bool ContactBroken(ScenarioRun sim, double after = 0) =>
        sim.Events.OfType<AdvanceEnded>().Any(e => e.Reason == AdvanceEndReason.ContactBroken && e.Time >= after);

    private static int StrikesBy(ScenarioRun sim, double after) => sim.Events.OfType<CommandIssued>()
        .Count(e => e.AgentId == "rj" && e.Time > after && e.Command.StartsWith(nameof(TakeObjective), StringComparison.Ordinal));

    /// <summary>How far past the rally point (100, 116) a point lies along the axis south from rj's starting place.</summary>
    private static double PastTheRallyPoint(Vec2 point) =>
        SpecAdvance.Along(point, Leader, South) - SpecAdvance.Along(RallyPointInSight, Leader, South);

    /// <summary>Orders the break entirely to the rally point in the enemy's sight; returns the bounds ordered before it.</summary>
    private static (ScenarioRun Sim, int BoundsBefore) BreakingEntirelyToAPointInSight()
    {
        var sim = Squad(StrongReds);
        var boundsBefore = SpecAdvance.Bounds(sim).Count;
        sim.Order("rj", new BreakContact(RallyPointInSight, BreakContactIntent.Entirely)).Step();
        return (sim, boundsBefore);
    }

    // ---- BC3b: at the rally point, still in contact (entirely) ----

    [Fact]
    public void BC3b_entirely_a_squad_at_its_rally_point_still_in_contact_bounds_on_past_it_until_out_of_contact()
    {
        var (sim, boundsBefore) = BreakingEntirelyToAPointInSight();

        sim.RunUntil(s => ContactBroken(s), BreakingContact, "the squad bounds on past the rally point and breaks contact");

        var bounds = SpecAdvance.Bounds(sim).Skip(boundsBefore).ToList();
        Assert.Contains(bounds, b => PastTheRallyPoint(b.Point) > SpecAdvance.ObjectiveRadiusMeters);
        var limit = SpecBreakContact.NextPointMaxMeters + SpecAdvance.ObjectiveRadiusMeters;
        foreach (var bound in bounds)
        {
            Assert.True(PastTheRallyPoint(bound.Point) <= limit + 1,
                $"t={bound.Time:0.##}: {bound.Team}'s bound to {bound.Point} ends {PastTheRallyPoint(bound.Point):0.#} m past the rally point");
        }
    }

    [Fact]
    public void BC3b_entirely_out_of_contact_the_squad_holds_at_its_next_point_out_of_the_enemy_s_sight()
    {
        var (sim, _) = BreakingEntirelyToAPointInSight();
        sim.RunUntil(s => ContactBroken(s), BreakingContact, "the squad breaks contact");
        var brokenAt = sim.TimeSeconds;
        sim.RunUntil(s => s.Events.OfType<Arrived>().Any(e => e.AgentId == "rj" && e.Time >= brokenAt), FiveMinutes,
            "rj arrives at its next point");
        var at = sim.Unit("rj").Position.Xy;

        sim.RunFor(FiveMinutes);

        sim.Unit("rj").Should().BeAt(at, toleranceMeters: 1);
        Assert.True(PastTheRallyPoint(at) > SpecAdvance.ObjectiveRadiusMeters,
            $"rj holds at {at}, not past the rally point {RallyPointInSight} in the enemy's sight");
        Assert.False(SpecBreakContact.InSightOfAnEnemy(sim), "the squad should hold out of the enemy's sight");
    }

    // ---- BC4b: a new contact after the contact was broken (entirely) ----

    [Fact]
    public void BC4b_entirely_a_new_contact_after_breaking_contact_breaks_contact_again_even_from_a_weak_enemy()
    {
        var sim = Squad(WeakReds);
        var orderedAt = sim.TimeSeconds;
        sim.Order("rj", new BreakContact(RallyPointBehindTheBank, BreakContactIntent.Entirely));
        sim.RunUntil(s => ContactBroken(s, orderedAt), BreakingContact, "the squad breaks contact");
        var brokenAt = sim.Events.OfType<AdvanceEnded>().First(e => e.Reason == AdvanceEndReason.ContactBroken).Time;
        sim.RunUntil(s => s.Events.OfType<Arrived>().Any(e => e.AgentId == "rj" && e.Time >= brokenAt), FiveMinutes,
            "rj arrives at the rally point");
        sim.RunFor(TwoMinutes);
        var followAt = sim.TimeSeconds;
        foreach (var (id, at) in WeakReds)
        {
            sim.Order(id, new MoveTo(new Vec2(at.X, 101)));
        }

        sim.RunUntil(s => WeakReds.Any(r => s.Simulation.KnowsOf("rj", r.Id)), FiveMinutes, "rj learns of a red fighter on the bank");
        var bounds = SpecAdvance.Bounds(sim).Count;

        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > bounds, TwoMinutes, "the squad bounds back again");
        Assert.Equal(0, StrikesBy(sim, followAt));
    }
}
