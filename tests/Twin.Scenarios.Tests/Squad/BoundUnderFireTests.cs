using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// A bound under fire (backlog 0006 part A4, BF1–BF4). A team that comes under fire on its bound goes on by short
/// rushes, one member at a time, the one with the longest way left first (BF1, BF2). A team none of whose members can
/// rush stops and reports `BoundImpossible`, and the squad leader gives the turn to the next team (BF3). When every team
/// has reported, the squad leader looks again after `RetrySeconds` and reports to its platoon leader (BF4).
/// <para>
/// The layout: open flat ground 320 m × 200 m. The reference squad stands in a row from rj at (240, 100) eastward, 3 m
/// apart: the command team (rj, j1, j2) at x 240–246, the point team (pj, k1, k2) at x 249–255, the support team
/// (vj, kk, t1) at x 258–264. Its weapons never hit. The objective is (140, 100), 100 m due west of rj, so the row is a
/// file along the axis and the point team's members stand one behind the other: k2 has the longest way. The red
/// fighters lie about 220 m west, watching east and holding fire until ordered; their weapons never hit either, so their
/// fire suppresses but hurts nobody. The squad holds (`Defend`) until rj knows of every red fighter, so it does not
/// strike on its own (AW9), and then takes the objective. The point team bounds first.
/// </para>
/// <para>
/// In that row the support team is more than 10 m behind and cannot fire, so it would come level before the bounds
/// (0006 A2g, CL1). For the point team's bound under fire it stands level with the command team instead, 15 m south of
/// it (vj, kk, t1 at x 240–246, y 85), so the point team bounds at once, while red-a can still fire.
/// </para>
/// </summary>
public class BoundUnderFireTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly Vec2 Leader = new(240, 100);
    private static readonly Vec2 Objective = new(140, 100);
    private static readonly string[] PointTeam = ["pj", "k1", "k2"];
    private static readonly string[] CommandTeam = ["rj", "j1", "j2"];
    private static readonly string[] SupportTeam = ["vj", "kk", "t1"];
    private static readonly WeaponProfile Rifle = SpecSuppression.NeverHits(SpecShooting.Rifle);
    private static readonly WeaponProfile MachineGun = SpecSuppression.NeverHits(SpecSuppression.MachineGun);

    /// <summary>The time a rush may be off by: a tick at each end.</summary>
    private const double TickSeconds = 0.5;

    /// <summary>A member within this of where it ended its bound had reached its spot, in metres.</summary>
    private const double AtSpotMeters = 1;

    /// <summary>A rush starts when the team is under fire: it may take the team this long to drop what it was doing.</summary>
    private const double DropSeconds = 1;

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    /// <summary>
    /// The layout with <paramref name="reds"/>: the squad holds until rj knows of every red fighter. Nobody fires yet.
    /// With <paramref name="supportLevel"/> the support team stands level with the command team, 15 m south of it.
    /// </summary>
    private static ScenarioRun Squad((string Id, Vec2 At, WeaponProfile Weapon)[] reds, bool supportLevel = false)
    {
        var row = SpecSquad.Reference().Members.Select(m => m.UnitId).ToList();
        Vec2 Place(SquadMemberSpec member) => supportLevel && SupportTeam.Contains(member.UnitId)
            ? Leader + new Vec2(Array.IndexOf(SupportTeam, member.UnitId) * Scenario.SquadSpacingMeters, -15)
            : Leader + new Vec2(row.IndexOf(member.UnitId) * Scenario.SquadSpacingMeters, 0);

        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 320, heightMeters: 200).Build())
            .WithSquadPlaced(SpecSquad.Reference(), Place, rules: RulesOfEngagement.ReturnFire, weapons: NeverHits);
        foreach (var (id, at, weapon) in reds)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire, weapon);
        }

        var sim = scenario.Build().Order("rj", new Defend(Leader));
        foreach (var (id, _, _) in reds)
        {
            sim.Order(id, new Watch(new Vec2(1, 0)));
        }

        return sim.RunUntil(s => reds.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter");
    }

    /// <summary>
    /// A machine gun for each of <paramref name="targets"/>, 220 m west, 10 m apart: each fires at its own target once
    /// rj knows of them all, and the squad takes the objective once every target is suppressed. A gun fires 100 bursts
    /// and is then empty, about four minutes after it opened fire.
    /// </summary>
    private static ScenarioRun Suppressed(string[] targets)
    {
        var guns = targets.Select((t, i) => ($"mg-{t}", new Vec2(20, 100 - ((targets.Length - 1) * 5) + (i * 10)), MachineGun)).ToArray();
        var sim = Squad(guns);
        foreach (var target in targets)
        {
            sim.Order($"mg-{target}", new FireAt(target));
        }

        return sim.RunUntil(s => targets.All(t => s.Unit(t).IsSuppressed), TwoMinutes, "every target is suppressed")
            .Order("rj", new TakeObjective(Objective));
    }

    /// <summary>
    /// The point team's bound under fire: once it sets out, red-a fires one round at k1, which puts the whole team under
    /// fire (a round passing within 10 m), and ceases fire. Records the team until rj orders another team's bound. The
    /// support team stands level with the command team, so no team comes level first (CL1).
    /// </summary>
    private static BoundRecord PointTeamUnderFire()
    {
        var sim = Squad([("red-a", new Vec2(20, 80), Rifle), ("red-b", new Vec2(20, 120), Rifle)], supportLevel: true)
            .Order("rj", new TakeObjective(Objective))
            .RunUntil(s => SpecAdvance.TeamsMoving(s).Contains(SpecSquad.PointTeam), TwoMinutes, "the point team sets out")
            .Order("red-a", new FireAt("k1"));
        double? shotAt = null;
        var record = SpecAdvance.Record(sim, PointTeam, s =>
        {
            if (shotAt is null && s.ShotsBy("red-a").Count > 0)
            {
                shotAt = s.TimeSeconds;
                s.Order("red-a", new CeaseFire());
            }

            return shotAt is not null && SpecAdvance.Bounds(s).Any(b => b.Team != SpecSquad.PointTeam);
        }, FiveMinutes, "red-a fires once, and rj then orders another team's bound");
        var bound = SpecAdvance.Bounds(sim).Last(b => b.Team == SpecSquad.PointTeam);
        return new BoundRecord(sim, record, shotAt!.Value, bound);
    }

    /// <summary>The point team's record of <see cref="PointTeamUnderFire"/> and what it needs to be read.</summary>
    private sealed record BoundRecord(
        ScenarioRun Sim, IReadOnlyDictionary<string, IReadOnlyList<SpecAdvance.Sample>> Samples, double ShotAt, SpecAdvance.Bound Bound)
    {
        /// <summary>Where each member ended its bound: its spot.</summary>
        public Vec2 Spot(string id) => Samples[id][^1].Position;

        /// <summary>Every member's rushes that began once the team was under fire, in the order they began.</summary>
        public IReadOnlyList<SpecAdvance.Rush> Rushes() =>
            [.. PointTeam.SelectMany(id => SpecAdvance.Rushes(Samples[id], id, ShotAt)).OrderBy(r => r.Start).ThenBy(r => r.UnitId, StringComparer.Ordinal)];

        /// <summary>True if the rush ends where the member ended its bound.</summary>
        public bool EndsAtSpot(SpecAdvance.Rush rush) => rush.To.DistanceTo(Spot(rush.UnitId)) <= AtSpotMeters;

        /// <summary>The member's position at <paramref name="time"/>.</summary>
        public Vec2 PositionAt(string id, double time) => Samples[id].Last(s => s.Time <= time + 1e-9).Position;
    }

    [Fact]
    public void BF1_a_team_under_fire_on_its_bound_moves_one_member_at_a_time_and_every_member_reaches_its_spot()
    {
        var run = PointTeamUnderFire();

        var samples = run.Samples[PointTeam[0]];
        for (var i = 1; i < samples.Count; i++)
        {
            if (samples[i].Time < run.ShotAt + DropSeconds)
            {
                continue;
            }

            var moving = SpecAdvance.MovingAt(run.Samples, i);
            Assert.True(moving.Count <= 1, $"at t = {samples[i].Time} s {string.Join(", ", moving)} moved together");
        }

        Assert.All(PointTeam, id => Assert.NotEmpty(SpecAdvance.Rushes(run.Samples[id], id, run.ShotAt)));
        Assert.Empty(SpecAdvance.NotReadyToFire(run.Sim, run.Bound));
    }

    [Fact]
    public void BF1_each_rush_is_made_by_the_member_with_the_longest_way_left_to_its_spot()
    {
        var run = PointTeamUnderFire();

        var rushes = run.Rushes();
        Assert.NotEmpty(rushes);
        Assert.Equal("k2", rushes[0].UnitId); // the last in the file
        foreach (var rush in rushes)
        {
            var left = rush.From.DistanceTo(run.Spot(rush.UnitId));
            foreach (var other in PointTeam.Where(id => id != rush.UnitId))
            {
                var otherLeft = run.PositionAt(other, rush.Start).DistanceTo(run.Spot(other));
                Assert.True(left >= otherLeft - 0.5,
                    $"{rush.UnitId} rushed at t = {rush.Start} s with {left:0.0} m left, {other} had {otherLeft:0.0} m left");
            }
        }
    }

    [Fact]
    public void BF1_the_next_member_rushes_only_when_the_last_lies_prone_at_its_place()
    {
        var run = PointTeamUnderFire();

        var rushes = run.Rushes();
        Assert.True(rushes.Count >= 3, $"only {rushes.Count} rushes");
        for (var i = 1; i < rushes.Count; i++)
        {
            var last = rushes[i - 1];
            var next = rushes[i];
            Assert.True(last.EndsProne, $"{last.UnitId} never lay prone again after its rush at t = {last.Start} s");
            Assert.True(next.Start >= last.End,
                $"{next.UnitId} set off at t = {next.Start} s while {last.UnitId} was still rushing (until {last.End} s)");
        }
    }

    [Fact]
    public void BF2_a_rush_lasts_three_to_five_seconds_from_getting_up_to_lying_prone_unless_it_ends_at_the_members_spot()
    {
        var run = PointTeamUnderFire();

        var rushes = run.Rushes().Where(r => !run.EndsAtSpot(r)).ToList();
        Assert.True(rushes.Count > 0, "every member went to its spot in one go: no rush stopped short of it");
        Assert.All(rushes, r => Assert.InRange(r.Seconds, SpecAdvance.RushMinSeconds - TickSeconds, SpecAdvance.RushMaxSeconds + TickSeconds));
    }

    [Fact]
    public void BF2_a_rush_runs_at_two_and_a_half_times_walking_speed()
    {
        var run = PointTeamUnderFire();

        var rushes = run.Rushes().Where(r => r.RunSeconds >= 1).ToList();
        Assert.NotEmpty(rushes);
        var expected = SpecAdvance.RushSpeedFactor * SpecV01.Infantry.OpenMps;
        Assert.All(rushes, r => Assert.InRange(r.TopMps, 0.9 * expected, 1.1 * expected));
    }

    [Fact]
    public void BF2_after_a_rush_the_member_lies_prone_at_once()
    {
        var run = PointTeamUnderFire();

        var rushes = run.Rushes().Where(r => !run.EndsAtSpot(r)).ToList();
        Assert.True(rushes.Count > 0, "every member went to its spot in one go: no rush stopped short of it");
        Assert.All(rushes, r =>
        {
            Assert.True(r.EndsProne, $"{r.UnitId} never lay prone again after its rush at t = {r.Start} s");
            Assert.InRange(r.End - r.RunEnd, 0, SpecShooting.Rules.PostureChangeSeconds + TickSeconds);
        });
    }

    [Fact]
    public void BF3_when_no_member_of_the_bounding_team_can_rush_it_stops_and_its_team_leader_reports_bound_impossible()
    {
        var sim = Suppressed(PointTeam);

        var report = sim.RunUntilLogged<BoundImpossible>(TwoMinutes, "the point team reports it cannot bound");
        Assert.Equal("pj", report.AgentId);
        Assert.Equal(SpecSquad.PointTeam, report.Team);

        var record = SpecAdvance.Record(sim, PointTeam, s => s.TimeSeconds >= report.Time + 30, TwoMinutes, "30 s pass");
        Assert.All(PointTeam, id => Assert.Empty(SpecAdvance.Rushes(record[id], id))); // crawling stays possible
    }

    [Fact]
    public void BF3_after_the_report_the_squad_leader_gives_the_next_bound_to_another_team()
    {
        var sim = Suppressed(PointTeam);
        var report = sim.RunUntilLogged<BoundImpossible>(TwoMinutes, "the point team reports it cannot bound");

        sim.RunUntil(s => SpecAdvance.Bounds(s).Any(b => b.Time > report.Time), TwoMinutes, "rj orders the next bound");

        Assert.NotEqual(SpecSquad.PointTeam, SpecAdvance.Bounds(sim).First(b => b.Time > report.Time).Team);
    }

    [Fact]
    public void BF3_the_team_gets_no_bound_while_none_of_its_members_can_rush_and_one_again_when_one_can()
    {
        var sim = Suppressed(PointTeam);
        var report = sim.RunUntilLogged<BoundImpossible>(TwoMinutes, "the point team reports it cannot bound");

        sim.RunFor(TimeSpan.FromSeconds(60));
        Assert.True(PointTeam.All(id => sim.Unit(id).IsSuppressed), "precondition: the point team is still suppressed");
        Assert.DoesNotContain(SpecAdvance.Bounds(sim), b => b.Time > report.Time && b.Team == SpecSquad.PointTeam);

        foreach (var id in PointTeam)
        {
            sim.Order($"mg-{id}", new CeaseFire());
        }

        var freed = sim.RunUntil(s => PointTeam.Any(id => !s.Unit(id).IsSuppressed), TwoMinutes, "a point team member is free").TimeSeconds;
        sim.RunUntil(s => SpecAdvance.Bounds(s).Any(b => b.Time >= freed && b.Team == SpecSquad.PointTeam), FiveMinutes,
            "rj orders the point team a bound again");
    }

    [Fact]
    public void BF4_when_every_team_has_reported_the_squad_leader_looks_again_after_retry_seconds_and_reports_to_its_platoon_leader()
    {
        string[] everyone = [.. CommandTeam, .. PointTeam, .. SupportTeam];
        var sim = Suppressed(everyone);

        var report = sim.RunUntilLogged<SquadCannotMoveReported>(FiveMinutes, "rj reports to its platoon leader");

        var impossible = sim.Events.OfType<BoundImpossible>().Where(e => e.Time <= report.Time).ToList();
        Assert.Equal(
            [SpecSquad.CommandTeam, SpecSquad.PointTeam, SpecSquad.SupportTeam],
            impossible.Select(e => e.Team).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        var lastTeamReported = SpecSquad.ReferenceTeams
            .Select(team => impossible.Where(e => e.Team == team).Min(e => e.Time))
            .Max();
        Assert.Equal("rj", report.AgentId);
        Assert.InRange(report.Time, lastTeamReported + SpecAdvance.RetrySeconds - TickSeconds, lastTeamReported + SpecAdvance.RetrySeconds + 1);
    }

    [Fact]
    public void BF4_the_squad_leader_reports_once_while_no_team_can_rush()
    {
        string[] everyone = [.. CommandTeam, .. PointTeam, .. SupportTeam];
        var sim = Suppressed(everyone);
        sim.RunUntilLogged<SquadCannotMoveReported>(FiveMinutes, "rj reports to its platoon leader");

        sim.RunFor(TimeSpan.FromSeconds(60));

        Assert.True(everyone.All(id => sim.Unit(id).IsSuppressed), "precondition: the whole squad is still suppressed");
        Assert.Single(sim.Events.OfType<SquadCannotMoveReported>());
    }

    /// <summary>
    /// Only the command and point teams are fired at. The support team cannot be kept free in this layout: it stands
    /// 3–24 m behind them on the line of fire, so the rounds that pass them suppress it too. What BF4 asks still shows:
    /// the support team gets the turn, and rj reports only once it has reported too and `RetrySeconds` have passed.
    /// </summary>
    [Fact]
    public void BF4_while_a_team_has_not_reported_the_squad_leader_does_not_report_to_its_platoon_leader()
    {
        string[] firedAt = [.. CommandTeam, .. PointTeam];
        var sim = Suppressed(firedAt);
        sim.RunUntil(
            s => s.Events.OfType<BoundImpossible>().Select(e => e.Team).Distinct(StringComparer.Ordinal).Count() == 2,
            FiveMinutes, "the command and point teams report they cannot bound");

        sim.RunFor(TimeSpan.FromSeconds(60));

        Assert.Contains(SpecAdvance.Bounds(sim), b => b.Team == SpecSquad.SupportTeam);
        var supportReported = sim.Events.OfType<BoundImpossible>().Where(e => e.Team == SpecSquad.SupportTeam)
            .Select(e => (double?)e.Time).FirstOrDefault();
        Assert.All(sim.Events.OfType<SquadCannotMoveReported>(), report => Assert.True(
            supportReported is { } at && report.Time >= at + SpecAdvance.RetrySeconds - TickSeconds,
            $"rj reported at t = {report.Time} s, before the support team had reported and {SpecAdvance.RetrySeconds} s had passed"));
    }
}
