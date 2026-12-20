using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A prepared squad meets the enemy and its leader puts teams on the sectors the enemy comes from (backlog 0023,
/// criteria 5–10). The leader sorts the enemies it knows of into the left, front and right sectors. Enemies from one flank
/// only: the whole squad takes that flank's exchange positions. From a flank and the front: the team on that flank takes
/// it and the other two hold the front, or two teams go to the side with clearly more enemies. From all three: one team per
/// sector, the nearest to each. One enemy is enough for a team to cover its sector. A team that changes position costs a
/// penalty, so a small change in the counts does not make teams swap places.
/// <para>
/// The ground: an open, flat field 500 by 650 m. The reference squad stands in a row along x from (238, 400); the area is a
/// 50 m circle around (250, 400), the threat to the north, 60° wide (west is left). The squad runs with
/// <see cref="SpecDefenceFight.FightingDoctrine"/> and prepares its primary, left and right exchange and backup positions
/// first (backlog 0013).
/// </para>
/// <para>
/// The enemy: red fighters holding fire, in groups 150 m from the area's centre: in front (due north), on the right (75°
/// east of north) and on the left (75° west of north), the members of a group 3 m apart across the line to the centre.
/// Each group lies inside a square ring of 0.8 m mounds that hides it prone but not standing (as in backlog 0013's EX6).
/// Red lies down at once and stands up only after the leader has logged <see cref="SquadDefencePrepared"/>; the squad sees
/// it then. Seen from anywhere in the area, each group lies well inside its sector. The squad holds fire too, so the counts
/// stay as the test sets them.
/// </para>
/// <para>
/// The teams are named by where they stand in the primary positions: the slices of the last primary placement, from left
/// to right facing the threat (<see cref="SpecDefenceSectors.TeamsLeftToRight"/>).
/// </para>
/// </summary>
public class SquadDefenceSectorTests
{
    private const double RadiusMeters = 50;
    private const double ThreatWidthDegrees = 60;

    /// <summary>How far each group of red lies from the area's centre.</summary>
    private const double GroupDistanceMeters = 150;

    /// <summary>The flank groups lie this far from the threat's centre: deep in the flank, and inside the exchange positions' sector (60° ± 30°).</summary>
    private const double FlankBearingDegrees = 75;

    private const double RedSpacingMeters = 3;
    private const double RingInnerHalfSizeMeters = 11;
    private const double RingThicknessMeters = 4;
    private const double RingHeightMeters = 0.8;

    /// <summary>A member this close to a remembered spot stands in it (the walk to a remembered spot ends on it, backlog 0013).</summary>
    private const double AtSpotMeters = 1;

    /// <summary>A member whose two spots lie farther apart than this has a real walk between them.</summary>
    private const double WalkMeters = 5;

    private static readonly Vec2 North = new(0, 1);
    private static readonly Vec2 SquadAt = new(238, 400);
    private static readonly Vec2 Centre = new(250, 400);
    private static readonly DefenceArea Area = DefenceArea.Circle(Centre, RadiusMeters);
    private static readonly ObservationSector Threat = new(North, ThreatWidthDegrees);

    private static readonly Vec2 FrontAt = Centre + (Bearing(0) * GroupDistanceMeters);
    private static readonly Vec2 RightAt = Centre + (Bearing(FlankBearingDegrees) * GroupDistanceMeters);
    private static readonly Vec2 LeftAt = Centre + (Bearing(-FlankBearingDegrees) * GroupDistanceMeters);

    /// <summary>Where the leader may stand: the area's centre and its edge straight ahead, behind, left and right.</summary>
    private static readonly Vec2[] Lookouts =
        [Centre, Centre + new Vec2(RadiusMeters, 0), Centre - new Vec2(RadiusMeters, 0), Centre + new Vec2(0, RadiusMeters), Centre - new Vec2(0, RadiusMeters)];

    private static readonly TimeSpan Preparation = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Seeing = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long the squad gets after it sees red: the farthest walk between two spots in the area is 100 m, at least walking
    /// speed (backlog 0023 asks for faster), plus the command delays.
    /// </summary>
    private static readonly TimeSpan Fighting = TimeSpan.FromMinutes(3);

    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly IReadOnlyList<string> Members = Reference.Members.Select(m => m.UnitId).ToList();

    /// <summary>A red fighter, where it lies and the sector it lies in.</summary>
    private sealed record Red(string Id, Vec2 At, DefenceSector Sector);

    /// <summary>A run: red stood up at <paramref name="StoodAt"/> and the squad fought until <paramref name="SettledAt"/>.</summary>
    private sealed record Fight(ScenarioRun Sim, double StoodAt, double SettledAt);

    /// <summary>The unit vector <paramref name="degrees"/> clockwise from north (to the right, facing the threat).</summary>
    private static Vec2 Bearing(double degrees)
    {
        var radians = degrees * Math.PI / 180;
        return new Vec2(Math.Sin(radians), Math.Cos(radians));
    }

    private static List<Red> Group(string prefix, Vec2 centre, DefenceSector sector, int count) =>
        [.. SpecDefenceSectors.PointsAcross(centre, Centre, count, RedSpacingMeters).Select((at, i) => new Red($"{prefix}{i + 1}", at, sector))];

    private static List<Red> Front(int count) => Group("fr", FrontAt, DefenceSector.Front, count);

    private static List<Red> Right(int count) => Group("rt", RightAt, DefenceSector.Right, count);

    private static List<Red> Left(int count) => Group("lf", LeftAt, DefenceSector.Left, count);

    /// <summary>
    /// The squad, ordered to defend, with <paramref name="red"/> lying hidden, run until the leader has logged that the squad
    /// is prepared. Checks the ground: each red lies in its sector seen from anywhere in the area, and the leader knows of
    /// none of them.
    /// </summary>
    private static ScenarioRun Prepared(IReadOnlyList<Red> red)
    {
        Assert.All(red, r => Assert.All(Lookouts, lookout => Assert.Equal(r.Sector, SpecDefenceSectors.SectorOf(r.At, lookout, North))));

        var map = TestMap.Create(widthMeters: 500, heightMeters: 650)
            .WithMoundRing(FrontAt, RingInnerHalfSizeMeters, RingThicknessMeters, RingHeightMeters)
            .WithMoundRing(RightAt, RingInnerHalfSizeMeters, RingThicknessMeters, RingHeightMeters)
            .WithMoundRing(LeftAt, RingInnerHalfSizeMeters, RingThicknessMeters, RingHeightMeters);
        var scenario = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefenceFight.FightingDoctrine)
            .WithTerrain(map.Build())
            .WithSquad(Reference, SquadAt);
        foreach (var r in red)
        {
            scenario = scenario.WithFighter(r.Id, r.At, Side.Red, RulesOfEngagement.HoldFire);
        }

        var sim = scenario.Build().Order("rj", new DefendArea(Area, Threat));
        foreach (var r in red)
        {
            sim.Order(r.Id, new SetPosture(Posture.Prone));
        }

        sim.RunUntilLogged<SquadDefencePrepared>(Preparation, "the squad prepared");
        Assert.All(red, r => Assert.False(sim.Simulation.KnowsOf("rj", r.Id), $"the ground: the leader saw {r.Id} before it stood up"));
        return sim;
    }

    /// <summary><paramref name="red"/> stand up; runs until the leader knows of every one of them. Returns when they were told.</summary>
    private static double StandUp(ScenarioRun sim, IEnumerable<Red> red)
    {
        var standing = red.ToList();
        var at = sim.TimeSeconds;
        foreach (var r in standing)
        {
            sim.Order(r.Id, new SetPosture(Posture.Standing));
        }

        sim.RunUntil(s => standing.All(r => s.Simulation.KnowsOf("rj", r.Id)), Seeing, "the leader knows of every red standing");
        return at;
    }

    /// <summary>The squad prepared with <paramref name="red"/> hidden; all of them stand up, and the squad fights for <see cref="Fighting"/>.</summary>
    private static Fight Fought(IReadOnlyList<Red> red)
    {
        var sim = Prepared(red);
        var stoodAt = StandUp(sim, red);
        sim.RunFor(Fighting);
        return new Fight(sim, stoodAt, sim.TimeSeconds);
    }

    /// <summary>Three red on the right only.</summary>
    private static readonly Lazy<Fight> RightOnly = new(() => Fought(Right(3)));

    /// <summary>
    /// Three red in front and three on the right stand up; the squad fights until <see cref="Fight.SettledAt"/>. Then a
    /// fourth red on the right stands up, at <see cref="FrontAndRightRun.ExtraAt"/>, and the squad fights on for
    /// <see cref="Fighting"/>. Criterion 6 reads the run up to <see cref="Fight.SettledAt"/>, criterion 10 after it.
    /// </summary>
    private static readonly Lazy<FrontAndRightRun> FrontAndRight = new(() =>
    {
        var right = Right(4);
        var first = Front(3).Concat(right.Take(3)).ToList();
        var sim = Prepared([.. first, right[3]]);
        var stoodAt = StandUp(sim, first);
        sim.RunFor(Fighting);
        var settledAt = sim.TimeSeconds;
        var extraAt = StandUp(sim, [right[3]]);
        sim.RunFor(Fighting);
        return new FrontAndRightRun(new Fight(sim, stoodAt, settledAt), extraAt);
    });

    /// <summary>The run of <see cref="FrontAndRight"/>: the split, and when the extra red on the right stood up.</summary>
    private sealed record FrontAndRightRun(Fight Split, double ExtraAt);

    /// <summary>
    /// Three red in front stand up first, and the squad fights for <see cref="Fighting"/>. Then three red on the right
    /// stand up, at <see cref="Fight.StoodAt"/>, and the squad fights on until <see cref="Fight.SettledAt"/>. Ends in the
    /// counts of criterion 6, reached by a change after contact.
    /// </summary>
    private static readonly Lazy<Fight> FrontThenRight = new(() =>
    {
        var front = Front(3);
        var right = Right(3);
        var sim = Prepared([.. front, .. right]);
        StandUp(sim, front);
        sim.RunFor(Fighting);
        var stoodAt = StandUp(sim, right);
        sim.RunFor(Fighting);
        return new Fight(sim, stoodAt, sim.TimeSeconds);
    });

    /// <summary>One red in front, six on the right: clearly more on the right.</summary>
    private static readonly Lazy<Fight> MostlyRight = new(() => Fought([.. Front(1), .. Right(6)]));

    /// <summary>Two red in each sector.</summary>
    private static readonly Lazy<Fight> AllSides = new(() => Fought([.. Left(2), .. Front(2), .. Right(2)]));

    /// <summary>Four red in front and a single one on the left.</summary>
    private static readonly Lazy<Fight> OneOnTheLeft = new(() => Fought([.. Front(4), .. Left(1)]));

    /// <summary>The teams from left to right in the squad's primary positions: its last primary placement.</summary>
    private static (string Left, string Middle, string Right) Teams(ScenarioRun sim)
    {
        var primary = sim.Events.OfType<SquadDefenceAssigned>().Last(e => e.Kind == PositionKind.Primary);
        var teams = SpecDefenceSectors.TeamsLeftToRight(primary);
        Assert.Equal(3, teams.Count);
        return (teams[0], teams[1], teams[2]);
    }

    private static bool InAction(ScenarioRun sim, string unitId) => sim.Unit(unitId).Health != Health.OutOfAction;

    private static List<string> InActionOf(ScenarioRun sim, string team) =>
        [.. Reference.Members.Where(m => m.Team == team && InAction(sim, m.UnitId)).Select(m => m.UnitId)];

    /// <summary>Every member of <paramref name="team"/> in action stood at its remembered <paramref name="kind"/> spot at <paramref name="time"/>.</summary>
    private static void TeamShouldHaveStoodAt(ScenarioRun sim, string team, PositionKind kind, double time)
    {
        var members = InActionOf(sim, team);
        Assert.NotEmpty(members);
        Assert.All(members, id => sim.ShouldHaveStoodAtRemembered(id, kind, time, AtSpotMeters));
    }

    /// <summary>True if every member of <paramref name="team"/> in action stood at its remembered <paramref name="kind"/> spot at <paramref name="time"/>.</summary>
    private static bool TeamStoodAt(ScenarioRun sim, string team, PositionKind kind, double time) =>
        InActionOf(sim, team).All(id =>
            sim.Unit(id).RememberedPositions.TryGetValue(kind, out var spot) &&
            sim.PositionAt(id, time).DistanceTo(spot.Spot) <= AtSpotMeters);

    /// <summary>The ground: some member of <paramref name="team"/> has a real walk from its primary spot to its <paramref name="kind"/> spot.</summary>
    private static void TeamShouldHaveAWalkTo(ScenarioRun sim, string team, PositionKind kind) =>
        Assert.Contains(InActionOf(sim, team), id => Walks(sim, id, kind));

    /// <summary>True if <paramref name="unitId"/>'s remembered <paramref name="kind"/> spot lies a real walk from its primary spot.</summary>
    private static bool Walks(ScenarioRun sim, string unitId, PositionKind kind)
    {
        var spots = sim.Unit(unitId).RememberedPositions;
        return spots[kind].Spot.DistanceTo(spots[PositionKind.Primary].Spot) > WalkMeters;
    }

    /// <summary>The leader's last assignment of sectors after red stood up and up to <see cref="Fight.SettledAt"/>.</summary>
    private static SquadSectorsAssigned LastAssignment(Fight fight)
    {
        var assigned = fight.Sim.Events.OfType<SquadSectorsAssigned>()
            .Where(e => e.Time >= fight.StoodAt && e.Time <= fight.SettledAt).ToList();
        Assert.NotEmpty(assigned);
        return assigned[^1];
    }

    private static List<(string Team, DefenceSector Sector)> Expected(params (string Team, DefenceSector Sector)[] teams) =>
        [.. teams.OrderBy(t => t.Team, StringComparer.Ordinal)];

    // Criterion 5: enemies from the right only.

    /// <summary>0023 criterion 5: enemies from the right only send the whole squad to its right exchange positions.</summary>
    [Fact]
    public void Enemies_from_the_right_only_send_every_member_to_its_remembered_right_exchange_spot()
    {
        var fight = RightOnly.Value;
        var sim = fight.Sim;

        Assert.Contains(Members.Where(id => InAction(sim, id)), id => Walks(sim, id, PositionKind.RightExchange)); // the ground
        Assert.All(Members.Where(id => InAction(sim, id)),
            id => sim.ShouldHaveStoodAtRemembered(id, PositionKind.RightExchange, fight.SettledAt, AtSpotMeters));
    }

    /// <summary>0023 criterion 5: the leader logs every team on the right sector.</summary>
    [Fact]
    public void Enemies_from_the_right_only_put_every_team_on_the_right_sector()
    {
        var fight = RightOnly.Value;

        var assigned = LastAssignment(fight);
        var (left, middle, right) = Teams(fight.Sim);
        Assert.Equal(("rj", "r1"), (assigned.AgentId, assigned.SquadId));
        Assert.Equal(
            Expected((left, DefenceSector.Right), (middle, DefenceSector.Right), (right, DefenceSector.Right)),
            SpecDefenceSectors.SectorsByTeam(assigned));
    }

    // Criterion 6: enemies from the front and the right, about as many.

    /// <summary>
    /// 0023 criterion 6: about as many enemies in front as on the right: the right team takes its right exchange spots, the
    /// other two teams hold their primary spots.
    /// </summary>
    [Fact]
    public void Enemies_front_and_right_about_as_many_send_the_right_team_to_its_right_exchange_spots_and_keep_the_others_in_their_primary_spots()
    {
        var fight = FrontAndRight.Value.Split;
        var sim = fight.Sim;

        var (left, middle, right) = Teams(sim);
        TeamShouldHaveAWalkTo(sim, right, PositionKind.RightExchange);
        TeamShouldHaveStoodAt(sim, right, PositionKind.RightExchange, fight.SettledAt);
        TeamShouldHaveStoodAt(sim, middle, PositionKind.Primary, fight.SettledAt);
        TeamShouldHaveStoodAt(sim, left, PositionKind.Primary, fight.SettledAt);
    }

    /// <summary>0023 criterion 6: the leader logs the right team on the right sector and the other two on the front.</summary>
    [Fact]
    public void Enemies_front_and_right_about_as_many_put_the_right_team_on_the_right_sector_and_the_others_on_the_front()
    {
        var fight = FrontAndRight.Value.Split;

        var (left, middle, right) = Teams(fight.Sim);
        Assert.Equal(
            Expected((left, DefenceSector.Front), (middle, DefenceSector.Front), (right, DefenceSector.Right)),
            SpecDefenceSectors.SectorsByTeam(LastAssignment(fight)));
    }

    // Criterion 7: clearly more enemies on the right than in front.

    /// <summary>
    /// 0023 criterion 7: six enemies on the right and one in front: the right and middle teams take their right exchange
    /// spots, the left team holds its primary spots.
    /// </summary>
    [Fact]
    public void Clearly_more_enemies_on_the_right_send_the_right_and_middle_teams_to_their_right_exchange_spots()
    {
        var fight = MostlyRight.Value;
        var sim = fight.Sim;

        var (left, middle, right) = Teams(sim);
        TeamShouldHaveAWalkTo(sim, middle, PositionKind.RightExchange);
        TeamShouldHaveStoodAt(sim, right, PositionKind.RightExchange, fight.SettledAt);
        TeamShouldHaveStoodAt(sim, middle, PositionKind.RightExchange, fight.SettledAt);
        TeamShouldHaveStoodAt(sim, left, PositionKind.Primary, fight.SettledAt);
    }

    /// <summary>0023 criterion 7: the leader logs the right and middle teams on the right sector and the left team on the front.</summary>
    [Fact]
    public void Clearly_more_enemies_on_the_right_put_two_teams_on_the_right_sector_and_one_on_the_front()
    {
        var fight = MostlyRight.Value;

        var (left, middle, right) = Teams(fight.Sim);
        Assert.Equal(
            Expected((left, DefenceSector.Front), (middle, DefenceSector.Right), (right, DefenceSector.Right)),
            SpecDefenceSectors.SectorsByTeam(LastAssignment(fight)));
    }

    // Criterion 8: enemies from all three sectors.

    /// <summary>
    /// 0023 criterion 8: enemies in all three sectors: the left team takes its left exchange spots, the middle team holds
    /// its primary spots, the right team takes its right exchange spots.
    /// </summary>
    [Fact]
    public void Enemies_from_all_three_sectors_send_each_team_to_the_nearest_sector()
    {
        var fight = AllSides.Value;
        var sim = fight.Sim;

        var (left, middle, right) = Teams(sim);
        TeamShouldHaveAWalkTo(sim, left, PositionKind.LeftExchange);
        TeamShouldHaveAWalkTo(sim, right, PositionKind.RightExchange);
        TeamShouldHaveStoodAt(sim, left, PositionKind.LeftExchange, fight.SettledAt);
        TeamShouldHaveStoodAt(sim, middle, PositionKind.Primary, fight.SettledAt);
        TeamShouldHaveStoodAt(sim, right, PositionKind.RightExchange, fight.SettledAt);
    }

    /// <summary>0023 criterion 8: the leader logs the left team on the left sector, the middle on the front, the right on the right.</summary>
    [Fact]
    public void Enemies_from_all_three_sectors_put_one_team_on_each_sector()
    {
        var fight = AllSides.Value;

        var (left, middle, right) = Teams(fight.Sim);
        Assert.Equal(
            Expected((left, DefenceSector.Left), (middle, DefenceSector.Front), (right, DefenceSector.Right)),
            SpecDefenceSectors.SectorsByTeam(LastAssignment(fight)));
    }

    // Criterion 9: one enemy on a flank is enough.

    /// <summary>0023 criterion 9: a single enemy on the left while four hold the front: at least one team takes its left exchange spots.</summary>
    [Fact]
    public void A_single_enemy_on_the_left_flank_sends_a_team_to_its_left_exchange_spots()
    {
        var fight = OneOnTheLeft.Value;
        var sim = fight.Sim;

        var (left, middle, right) = Teams(sim);
        Assert.Contains(new[] { left, middle, right }, team => TeamStoodAt(sim, team, PositionKind.LeftExchange, fight.SettledAt));
    }

    /// <summary>0023 criterion 9: the leader logs at least one team on the left sector.</summary>
    [Fact]
    public void A_single_enemy_on_the_left_flank_puts_a_team_on_the_left_sector()
    {
        var fight = OneOnTheLeft.Value;

        Assert.Contains(SpecDefenceSectors.SectorsByTeam(LastAssignment(fight)), t => t.Sector == DefenceSector.Left);
    }

    // Criterion 10: a small change in the counts does not make teams swap places.

    /// <summary>
    /// 0023 criterion 10: after the split of criterion 6 (three in front, three on the right), a fourth enemy on the right
    /// stands up. That tips the counts toward the right, but only a little: the leader assigns no team another sector.
    /// </summary>
    [Fact]
    public void One_more_enemy_after_a_split_does_not_make_the_leader_move_a_team_to_another_sector()
    {
        var run = FrontAndRight.Value;
        var sim = run.Split.Sim;

        var before = SpecDefenceSectors.SectorsByTeam(LastAssignment(run.Split));
        Assert.All(
            sim.Events.OfType<SquadSectorsAssigned>().Where(e => e.Time > run.Split.SettledAt),
            later => Assert.Equal(before, SpecDefenceSectors.SectorsByTeam(later)));
    }

    /// <summary>0023 criterion 10: after that one more enemy, every member in action stays where it stood.</summary>
    [Fact]
    public void One_more_enemy_after_a_split_does_not_make_any_member_change_position()
    {
        var run = FrontAndRight.Value;
        var sim = run.Split.Sim;

        Assert.True(sim.TimeSeconds >= run.ExtraAt + Fighting.TotalSeconds - 1,
            $"the run ended {sim.TimeSeconds - run.ExtraAt:0.#} s after the extra red stood up");
        Assert.All(Members.Where(id => InAction(sim, id)), id =>
        {
            var before = sim.PositionAt(id, run.ExtraAt);
            var now = sim.Unit(id).Position.Xy;
            Assert.True(now.DistanceTo(before) <= AtSpotMeters,
                $"{id} stood at {before} when the extra red stood up, and is now at {now}, {now.DistanceTo(before):0.#} m away");
        });
    }

    /// <summary>
    /// 0023 criterion 10, the other way: the switch penalty does not freeze the first assignment. The squad fights three
    /// enemies in front; then three appear on the right. Every sector with an enemy gets a team (decided), so the leader
    /// changes its assignment to the split of criterion 6: the right team on the right sector, the other two on the front.
    /// </summary>
    [Fact]
    public void Enemies_appearing_on_the_right_after_the_front_make_the_leader_put_the_right_team_on_the_right_sector()
    {
        var fight = FrontThenRight.Value;

        var (left, middle, right) = Teams(fight.Sim);
        Assert.Equal(
            Expected((left, DefenceSector.Front), (middle, DefenceSector.Front), (right, DefenceSector.Right)),
            SpecDefenceSectors.SectorsByTeam(LastAssignment(fight)));
    }

    /// <summary>
    /// 0023 criterion 10, the other way: after three enemies in front, three appearing on the right send the right team to
    /// its right exchange spots; the other two teams hold their primary spots.
    /// </summary>
    [Fact]
    public void Enemies_appearing_on_the_right_after_the_front_send_the_right_team_to_its_right_exchange_spots()
    {
        var fight = FrontThenRight.Value;
        var sim = fight.Sim;

        var (left, middle, right) = Teams(sim);
        TeamShouldHaveAWalkTo(sim, right, PositionKind.RightExchange);
        TeamShouldHaveStoodAt(sim, right, PositionKind.RightExchange, fight.SettledAt);
        TeamShouldHaveStoodAt(sim, middle, PositionKind.Primary, fight.SettledAt);
        TeamShouldHaveStoodAt(sim, left, PositionKind.Primary, fight.SettledAt);
    }
}
