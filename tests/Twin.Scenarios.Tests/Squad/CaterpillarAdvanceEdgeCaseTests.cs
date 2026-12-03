using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Edge cases of the caterpillar advance (backlog 0006, A1) found in review after the reviewed tests: an order given while
/// the squad moves on, another movement order, the objective as the far limit of every bound, and the gap to other teams.
/// The layout is <see cref="CaterpillarAdvanceTests"/>'s: the reference squad in a row from rj at (100, 41), two red
/// fighters holding fire at (80, 281) and (120, 281), the objective (100, 141), weapons that never hit.
/// </summary>
public class CaterpillarAdvanceEdgeCaseTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Advance = TimeSpan.FromMinutes(25);
    private static readonly Vec2 Leader = new(100, 41);
    private static readonly Vec2 Objective = new(100, 141);
    private static readonly Vec2 North = new(0, 1);
    private static readonly string[] Reds = ["red-a", "red-b"];

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static ScenarioRun Squad()
    {
        var sim = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: NeverHits)
            .WithFighter("red-a", new Vec2(80, 281), Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("red-b", new Vec2(120, 281), Side.Red, RulesOfEngagement.HoldFire)
            .Build();
        sim.RunUntil(s => Reds.All(r => s.Simulation.KnowsOf("rj", r)), TwoMinutes, "rj knows of every red fighter");
        return sim;
    }

    [Fact]
    public void While_a_team_bounds_the_others_stay_put_even_when_the_order_came_while_the_squad_moved_on()
    {
        // The squad moves on from its halt (a new movement order ends it) and reaches a point 15 m north; only then does
        // rj take the objective. Members that are not alerted would otherwise follow rj when the command team bounds.
        // Changed with AW16b (product owner, 2026-12-03): the move, ordered in contact, goes by bounds and holds at the
        // point (AW15b), so the test waits for that advance to end instead of rj's arrival, and looks only at the bounds
        // of the objective order.
        var sim = Squad().Order("rj", new MoveTo(new Vec2(100, 56)));
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(), Advance, "the move by bounds ends");
        var earlier = SpecAdvance.Bounds(sim).Count;
        sim.Order("rj", new TakeObjective(Objective));
        var atBound = new List<(SpecAdvance.Bound Bound, IReadOnlyDictionary<string, Vec2> Positions)>();

        sim.RunUntil(s =>
        {
            var bounds = SpecAdvance.Bounds(s);
            for (var i = earlier + atBound.Count; i < bounds.Count; i++)
            {
                atBound.Add((bounds[i], s.Squad("r1").Members.ToDictionary(m => m.UnitId, m => s.Unit(m.UnitId).Position.Xy)));
            }

            return bounds.Count >= earlier + 4;
        }, Advance, "four bounds ordered");

        for (var i = 0; i + 1 < atBound.Count; i++)
        {
            var (bound, before) = atBound[i];
            var after = atBound[i + 1].Positions;
            var team = SpecAdvance.TeamMembers(sim, bound.Team);
            foreach (var (member, at) in before.Where(p => !team.Contains(p.Key)))
            {
                Assert.True(at.DistanceTo(after[member]) <= 1,
                    $"{member} moved {at.DistanceTo(after[member]):0.#} m while the {bound.Team} team bounded");
            }
        }
    }

    [Fact]
    public void A_new_movement_order_to_the_squad_leader_ends_the_advance()
    {
        // Changed with Q13 (product owner, 2026-12-03): the move back is given in contact. On this open ground there is no
        // concealed way back, so it is carried out by bounds (AW16b; a concealed move back is part A2f), which is in effect
        // breaking contact (BC7): the advance toward the objective ends, and no team bounds toward the enemy (due north).
        var sim = Squad().Order("rj", new TakeObjective(Objective));
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count >= 1, Advance, "the first bound");

        sim.Order("rj", new MoveTo(new Vec2(100, 41))).Step();

        var end = Assert.Single(sim.Events.OfType<AdvanceEnded>());
        Assert.Equal(AdvanceEndReason.Order, end.Reason);
        var until = sim.TimeSeconds + TwoMinutes.TotalSeconds;
        var checkedBounds = 1;
        var violations = new List<string>();
        sim.RunUntil(s =>
        {
            var bounds = SpecAdvance.Bounds(s);
            for (; checkedBounds < bounds.Count; checkedBounds++)
            {
                var bound = bounds[checkedBounds];
                var place = SpecAdvance.Place(s, bound.Team);
                if (bound.Point.Y > place.Y + 1)
                {
                    violations.Add($"t={bound.Time:0.##}: {bound.Team} bounded from {place} to {bound.Point}, toward the enemy, on the move back");
                }
            }

            return s.TimeSeconds >= until;
        }, TwoMinutes + TimeSpan.FromSeconds(1), "two minutes after the move back");

        Assert.True(violations.Count == 0, string.Join("\n", violations));
    }

    [Fact]
    public void No_bound_goes_past_the_objective_and_every_bound_keeps_the_squad_interval_from_the_other_teams()
    {
        var sim = Squad().Order("rj", new TakeObjective(Objective));
        var objective = SpecAdvance.Along(Objective, Leader, North);
        var checkedBounds = 0;
        var violations = new List<string>();

        sim.RunUntil(s =>
        {
            var bounds = SpecAdvance.Bounds(s);
            for (; checkedBounds < bounds.Count; checkedBounds++)
            {
                var bound = bounds[checkedBounds];
                // Filling the objective (AD3, last sentence) may put a line's middle anywhere within its radius.
                if (SpecAdvance.Along(bound.Point, Leader, North) > objective + 1 &&
                    bound.Point.DistanceTo(Objective) > SpecAdvance.ObjectiveRadiusMeters + 1)
                {
                    violations.Add($"t={bound.Time:0.##}: {bound.Team} bounds past the objective, to {bound.Point}");
                }
            }

            // When a team is ready to fire after its bound, it keeps the squad interval from every member of another team.
            if (bounds.Count > 0 && SpecAdvance.NotReadyToFire(s, bounds[^1]).Count == 0)
            {
                var team = SpecAdvance.TeamMembers(s, bounds[^1].Team);
                foreach (var member in team)
                {
                    foreach (var other in s.Squad("r1").Members.Where(m => !team.Contains(m.UnitId)))
                    {
                        var gap = s.Unit(member).Position.Xy.DistanceTo(s.Unit(other.UnitId).Position.Xy);
                        if (gap < SpecSquad.IntervalMeters - 1)
                        {
                            violations.Add($"t={s.TimeSeconds:0.##}: {member} is {gap:0.#} m from {other.UnitId}");
                        }
                    }
                }
            }

            return s.Events.OfType<AdvanceEnded>().Any();
        }, Advance, "the advance ends");

        Assert.True(violations.Count == 0, string.Join("\n", violations.Distinct().Take(20)));
    }
}
