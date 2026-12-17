using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Natural squad movement (backlog 0004, S2e: SM11–SM14). The squad does not form up before it moves off: the leader goes
/// once the formation is good enough, and the members take their places on the move. A member ahead of its slot waits
/// for it instead of walking back; in file the rear stands until its turn. The leader slows to a lagging member's pace
/// instead of stopping and starting. The formation's direction is smoothed, so a route that zigzags through cell centers
/// does not swing the far slots back and forth.
/// </summary>
public class NaturalSquadMovementTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);

    // Open flat ground, 500 × 200 m. The squad stands in a row on the corridor's centerline (y = 101), the leader rj at its
    // west end (x = 80), the others 3 m apart eastward in squad order. The corridor runs east to B = (420, 101), 80 m wide.
    // In file the point team (pj, k1, k2) belongs 30, 20 and 10 m ahead of rj; the rest 10–50 m behind it. So pj and k1
    // stand behind their slots, and k2, j1, j2, vj, kk and t1 stand ahead of theirs. In the open line (backlog 0011)
    // everyone belongs level with rj, so all eight stand ahead of their slots.
    private static readonly Vec2 Start = new(80, 101);
    private static readonly Vec2 B = new(420, 101);

    private static Corridor Straight() =>
        new([Start, B], Width: 80, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: []);

    private static ScenarioRun SquadInARow(SquadFormation formation) => Scenario.ForSquad()
        .WithTerrain(TestMap.Create(widthMeters: 500, heightMeters: 200).Build())
        .WithSquad(SpecSquad.Reference() with { Formation = formation }, Start)
        .Build();

    /// <summary>Where a member of the reference squad stood when the run was built: its place in the row.</summary>
    private static Vec2 StartOf(string unitId)
    {
        var index = SpecSquad.Reference().Members.Select(m => m.UnitId).ToList().IndexOf(unitId);
        return Start + new Vec2(index * Scenario.SquadSpacingMeters, 0);
    }

    private static double DistanceToSlot(ScenarioRun sim, string unitId) =>
        sim.Unit(unitId).Position.Xy.DistanceTo(sim.Simulation.SlotOf(unitId) ?? throw new InvalidOperationException($"{unitId} has no slot"));

    private static bool LeaderWaitedSince(ScenarioRun sim, double time) =>
        sim.Events.OfType<ActivityChanged>().Any(e => e.AgentId == "rj" && e.Activity == UnitActivity.WaitingForSquad && e.Time > time);

    [Fact]
    public void SM11_the_leader_moves_off_before_the_whole_squad_is_in_its_slots()
    {
        var sim = SquadInARow(SquadFormation.File);

        sim.Order("rj", new MoveThroughCorridor(Straight()))
            .RunUntil(s => s.Unit("rj").Activity == UnitActivity.Moving, FiveMinutes, "rj moving");

        // t1 stands 74 m ahead of its slot 50 m behind rj: it is in place (it waits for its slot), but far from it.
        var notThere = sim.AbleFollowers("r1").Where(id => DistanceToSlot(sim, id) > SpecSquad.RegroupMeters).ToList();
        Assert.Contains("t1", notThere);
    }

    [Fact]
    public void SM11_in_file_the_members_behind_their_slots_walk_off_at_once()
    {
        var sim = SquadInARow(SquadFormation.File);

        sim.Order("rj", new MoveThroughCorridor(Straight())).Step(2);

        foreach (var id in new[] { "pj", "k1" })
        {
            Assert.True(sim.Unit(id).Position.X > StartOf(id).X + 0.5, $"{id} should be walking toward its slot ahead");
        }
    }

    [Fact]
    public void SM11_in_file_the_rear_waits_in_place_until_its_slot_reaches_it()
    {
        var sim = SquadInARow(SquadFormation.File);
        var t1Slot = FormationSlots.For(SquadFormation.File, SpecSquad.Reference().Definition, SpecSquad.IntervalMeters)
            .Single(s => s.UnitId == "t1");

        // t1's slot is 50 m behind rj, so it reaches t1 when rj is 50 m past it. Until 5 m before that, t1 stands.
        sim.Order("rj", new MoveThroughCorridor(Straight()))
            .RunUntil(s => s.Unit("rj").Position.X >= StartOf("t1").X - t1Slot.Along - 5, FiveMinutes, "rj 45 m past t1");
        sim.Unit("t1").Should().BeAt(StartOf("t1")).BeIdle();

        sim.RunUntil(s => s.Unit("t1").Activity == UnitActivity.Moving, FiveMinutes, "t1 moving");

        // When it moves it walks with its slot, which has come up to it.
        Assert.True(DistanceToSlot(sim, "t1") <= 1, $"t1 is {DistanceToSlot(sim, "t1"):0.##} m from its slot when it moves");
    }

    [Theory]
    [InlineData(SquadFormation.File)]
    [InlineData(SquadFormation.Wedge)]
    [InlineData(SquadFormation.OpenLine)]
    public void SM12_a_member_ahead_of_its_slot_never_walks_back_toward_it(SquadFormation formation)
    {
        // The route runs straight east, so walking back is any step west. Checked while rj has its order: once it has
        // arrived, a member still ahead of its slot walks back to it (S2e).
        var sim = SquadInARow(formation);

        sim.Order("rj", new MoveThroughCorridor(Straight()))
            .RunUntil(s => s.Unit("rj").CurrentOrder is null, TenMinutes, "rj arrived");

        foreach (var id in sim.AbleFollowers("r1"))
        {
            var trail = sim.Trail(id);
            var back = Enumerable.Range(1, trail.Count - 1).FirstOrDefault(i => trail[i].X < trail[i - 1].X - 1e-6);
            Assert.True(back == 0, $"{id} walked back (west) from {(back > 0 ? trail[back - 1] : default)} to " +
                $"{(back > 0 ? trail[back] : default)} at t = {back / sim.Simulation.Config.TickRateHz:0.#} s");
        }

        sim.RunUntilSquadSettled("r1", TenMinutes).ShouldAllBeInSlots("r1", toleranceMeters: 1);
    }

    [Theory]
    [InlineData(SquadFormation.File)]
    [InlineData(SquadFormation.Wedge)]
    [InlineData(SquadFormation.OpenLine)]
    public void SM13_on_open_ground_the_leader_never_halts_once_it_has_moved_off(SquadFormation formation)
    {
        var sim = SquadInARow(formation);
        sim.Order("rj", new MoveThroughCorridor(Straight()))
            .RunUntil(s => s.Unit("rj").Activity == UnitActivity.Moving, FiveMinutes, "rj moving");
        var movedOff = sim.TimeSeconds;

        sim.RunUntilSquadSettled("r1", TenMinutes);

        Assert.False(LeaderWaitedSince(sim, movedOff), "rj waited for the squad after moving off");
        sim.Unit("rj").Should().BeAt(B);
    }

    // A corridor at about 22.5° (400 m east, 166 m north) on open ground, 80 m wide. Its route through cell centers
    // alternates 0° and 45° segments: the zigzag that swung the far slots of a wedge 20 m and more (S2e).
    private static readonly Vec2 DiagonalStart = new(61, 81);
    private static readonly Vec2 DiagonalEnd = new(461, 247);

    private static ScenarioRun WedgeOnADiagonal() => Scenario.ForSquad()
        .WithTerrain(TestMap.Create(widthMeters: 520, heightMeters: 300).Build())
        .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.Wedge }, DiagonalStart)
        .Build()
        .Order("rj", new MoveThroughCorridor(
            new Corridor([DiagonalStart, DiagonalEnd], Width: 80, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: [])));

    /// <summary>
    /// Runs the wedge on the diagonal from when rj has walked 60 m (the squad has had time to take its places) until it is
    /// 60 m from the end, and returns the tick indices of that stretch in the trails.
    /// </summary>
    private static (int From, int To) RunTheMiddleStretch(ScenarioRun sim)
    {
        sim.RunUntil(s => s.Unit("rj").Position.Xy.DistanceTo(DiagonalStart) >= 60, FiveMinutes, "rj 60 m on its way");
        var from = sim.Trail("rj").Count - 1;
        sim.RunUntil(s => s.Unit("rj").Position.Xy.DistanceTo(DiagonalEnd) <= 60, TenMinutes, "rj 60 m from the end");
        return (from, sim.Trail("rj").Count - 1);
    }

    private static List<Vec2> Stretch(ScenarioRun sim, string unitId, (int From, int To) ticks) =>
        sim.Trail(unitId).Skip(ticks.From).Take(ticks.To - ticks.From + 1).ToList();

    [Fact]
    public void SM14_the_route_on_the_diagonal_zigzags_through_cell_centers()
    {
        // The premise of the other SM14 tests: the leader's planned route has both 0° and 45° segments.
        var sim = WedgeOnADiagonal().Step();

        var route = sim.Events.OfType<PathPlanned>().First(e => e.AgentId == "rj").Waypoints;
        var headings = route.Zip(route.Skip(1), (a, b) => Math.Round(Math.Atan2(b.Y - a.Y, b.X - a.X) * 180 / Math.PI))
            .ToHashSet();
        Assert.Contains(0.0, headings);
        Assert.Contains(45.0, headings);
    }

    [Fact]
    public void SM14_on_a_zigzag_route_no_member_turns_back()
    {
        var sim = WedgeOnADiagonal();

        var ticks = RunTheMiddleStretch(sim);

        foreach (var id in sim.AbleFollowers("r1"))
        {
            var trail = Stretch(sim, id, ticks);
            var turns = TestGeometry.TurnsBack(trail);
            Assert.True(turns.Count == 0,
                $"{id} turned back {turns.Count} times, first at {(turns.Count > 0 ? trail[turns[0]] : trail[0])}");
        }
    }

    [Fact]
    public void SM14_on_a_zigzag_route_no_member_walks_much_farther_than_the_leader()
    {
        // In a wedge holding its shape on a straight corridor every member walks as far as the leader; 10 % allows for
        // the leader's own zigzag and small corrections.
        var sim = WedgeOnADiagonal();

        var ticks = RunTheMiddleStretch(sim);

        var leader = TestGeometry.Length(Stretch(sim, "rj", ticks));
        foreach (var id in sim.AbleFollowers("r1"))
        {
            var walked = TestGeometry.Length(Stretch(sim, id, ticks));
            Assert.True(walked <= 1.1 * leader, $"{id} walked {walked:0.#} m while rj walked {leader:0.#} m");
        }
    }

    [Fact]
    public void SM14_on_a_zigzag_route_the_leader_never_halts_once_it_has_moved_off()
    {
        var sim = WedgeOnADiagonal()
            .RunUntil(s => s.Unit("rj").Activity == UnitActivity.Moving, FiveMinutes, "rj moving");
        var movedOff = sim.TimeSeconds;

        sim.RunUntilSquadSettled("r1", TenMinutes);

        Assert.False(LeaderWaitedSince(sim, movedOff), "rj waited for the squad after moving off");
    }
}
