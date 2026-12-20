using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;
using Field = Twin.Testing.SpecDefenceAfterWithdrawal;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// In contact a defending squad moves faster than a walk (backlog 0023, criteria 11 and 18): to its exchange positions, and
/// when it withdraws to its backup positions. The ticket's starting value (<b>[PROPOSAL]</b>) is
/// <see cref="SpecDefenceFight.HurrySpeedFactor"/> times walking speed on the ground crossed, crouched.
/// <para>
/// The ground is <see cref="SpecDefenceAfterWithdrawal"/>'s open field with a red fighter on the right flank. The squad
/// prepares its defence (backlog 0013); then red stands up and the leader knows of it, so the teams it puts on the right
/// take their right exchange positions (the whole squad, by criterion 5). Once they hold them, the platoon leader orders a
/// withdrawal (<see cref="Withdraw"/>), and the squad goes to its backup positions with red still in sight. Both sides
/// hold fire, so nobody is under fire and nobody rushes.
/// </para>
/// <para>
/// The measure: a member's speed in each tick it moved, as a multiple of its walking speed on the ground it crossed
/// (<see cref="SpecDefenceAfterWithdrawal.SpeedsOverWalking"/>), and the median over the move, so a short tick at a corner
/// or on arrival does not decide. As for a rush (0006 A4, BF2), the median must lie within 10 % of the hurry factor.
/// Out of contact (the preparation, before red stands up) the members only walk.
/// </para>
/// </summary>
public class SquadDefenceHurryTests
{
    /// <summary>The median may differ this much, as a share, from <see cref="SpecDefenceFight.HurrySpeedFactor"/> (as BF2's rush).</summary>
    private const double SpeedTolerance = 0.1;

    /// <summary>A member whose move is shorter than this has too few ticks to measure.</summary>
    private const double MoveMeters = 10;

    private static readonly TimeSpan ToTheSpots = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ToTheBackup = TimeSpan.FromMinutes(10);

    /// <summary>One measured move: who moved, from when (in seconds) to when it reached its spot, and how far in a straight line.</summary>
    private sealed record Move(string UnitId, double From, double To, double Meters);

    /// <summary>
    /// The squad in contact on the right flank: the sectors the leader assigned, the moves of the members it put on the right
    /// to their right exchange spots, the withdrawal and every member's move to its backup spot. Shared by every fact that
    /// only reads it.
    /// </summary>
    private static readonly Lazy<(ScenarioRun Sim, SquadSectorsAssigned Sectors, List<Move> ToExchange, List<Move> ToBackup)> InContact = new(() =>
    {
        var sim = Field.Prepared(Field.Ordered(redOnTheRight: true));
        var stoodAt = sim.TimeSeconds;
        Field.StandUp(sim, Field.RightRed);

        // The first assignment after red stood up that covers the right flank. An assignment the leader may log before
        // contact (all on the front, when the defence is prepared) is not the one in contact.
        var sectors = sim.RunUntilLogged<SquadSectorsAssigned>(
            e => e.Time >= stoodAt && e.Teams.Any(t => t.Sector == DefenceSector.Right),
            TimeSpan.FromSeconds(30),
            "the leader puts a team on the right");
        var onTheRight = sectors.Teams.Where(t => t.Sector == DefenceSector.Right).Select(t => t.Team).ToList();
        var movers = Field.Squad.Members.Where(m => onTheRight.Contains(m.Team)).Select(m => m.UnitId).ToList();
        var exchangeFrom = Field.Members.ToDictionary(id => id, id => sim.PositionAt(id, sectors.Time), StringComparer.Ordinal);
        sim.RunUntil(s => movers.All(id => Field.Holds(s, id, PositionKind.RightExchange)), ToTheSpots, "the members on the right hold their right exchange spots");
        var toExchange = Moves(sim, movers, PositionKind.RightExchange, sectors.Time, exchangeFrom);

        sim.Order(Field.Leader, new Withdraw());
        var withdrawal = sim.RunUntilLogged<SquadWithdrawalDecided>(TimeSpan.FromSeconds(10), "the leader decides to withdraw");
        var backupFrom = Field.Members.ToDictionary(id => id, id => sim.PositionAt(id, withdrawal.Time), StringComparer.Ordinal);
        sim.RunUntil(
            s => Field.Members.All(id => Field.ReachedAt(s, id, s.Unit(id).RememberedPositions[PositionKind.Backup].Spot, withdrawal.Time) is not null),
            ToTheBackup, "every member reaches its backup spot");
        var toBackup = Moves(sim, Field.Members, PositionKind.Backup, withdrawal.Time, backupFrom);
        return (sim, sectors, toExchange, toBackup);
    });

    /// <summary>
    /// The move of each of <paramref name="members"/> from where it stood at <paramref name="start"/> to its remembered
    /// <paramref name="kind"/> spot, if long enough to measure.
    /// </summary>
    private static List<Move> Moves(ScenarioRun sim, IEnumerable<string> members, PositionKind kind, double start, Dictionary<string, Vec2> from) =>
        [.. members
            .Select(id =>
            {
                var spot = sim.Unit(id).RememberedPositions[kind].Spot;
                var reached = Field.ReachedAt(sim, id, spot, start) ?? sim.TimeSeconds;
                return new Move(id, start, reached, from[id].DistanceTo(spot));
            })
            .Where(m => m.Meters > MoveMeters)];

    private static void AssertHurried(ScenarioRun sim, IReadOnlyList<Move> moves, string where)
    {
        Assert.NotEmpty(moves);
        var expected = SpecDefenceFight.HurrySpeedFactor;
        Assert.All(moves, m =>
        {
            var median = Field.Median(Field.SpeedsOverWalking(sim, m.UnitId, m.From, m.To));
            Assert.True(median > 1,
                $"{m.UnitId} moved {m.Meters:0} m to its {where} at {median:0.00} times its walking speed: no faster than a walk");
            Assert.True(Math.Abs(median - expected) <= SpeedTolerance * expected,
                $"{m.UnitId} moved {m.Meters:0} m to its {where} at {median:0.00} times its walking speed, expected {expected} (±{SpeedTolerance:P0})");
        });
    }

    /// <summary>
    /// 0023 criterion 11: in contact, each member moving to its right exchange spot moves faster than it walks on that
    /// ground: at <see cref="SpecDefenceFight.HurrySpeedFactor"/> times its walking speed, within 10 %.
    /// </summary>
    [Fact]
    public void HU1_in_contact_members_move_to_their_exchange_positions_faster_than_they_walk()
    {
        var (sim, sectors, toExchange, _) = InContact.Value;

        Assert.Contains(sectors.Teams, t => t.Sector == DefenceSector.Right); // red is on the right flank (criterion 9)
        AssertHurried(sim, toExchange, "right exchange spot");
    }

    /// <summary>
    /// 0023 criterion 18: in contact, each member withdrawing to its backup spot moves faster than it walks on that ground:
    /// at <see cref="SpecDefenceFight.HurrySpeedFactor"/> times its walking speed, within 10 %.
    /// </summary>
    [Fact]
    public void HU2_a_withdrawal_to_the_backup_positions_moves_faster_than_a_walk()
    {
        var (sim, _, _, toBackup) = InContact.Value;

        AssertHurried(sim, toBackup, "backup spot");
    }

    /// <summary>
    /// 0023 criteria 11 and 18, out of contact: the hurry is for contact only. In the same run, before red stood up, the
    /// leader knew of no enemy while the members walked back from their backup spots to their primary spots (backlog 0013).
    /// Each of them moved no faster than a walk: its median speed is at most its walking speed plus 10 %, not the hurry
    /// factor.
    /// </summary>
    [Fact]
    public void HU3_out_of_contact_members_walk_back_from_their_backup_positions_no_faster_than_a_walk()
    {
        var (sim, _, _, _) = InContact.Value;

        var prepared = sim.Events.OfType<SquadDefencePrepared>().First();
        var backup = sim.Events.OfType<SquadPositionsRemembered>().Last(e => e.Kind == PositionKind.Backup && e.Time <= prepared.Time);
        var primary = sim.Events.OfType<SquadPositionsRemembered>().Last(e => e.Kind == PositionKind.Primary && e.Time <= backup.Time);
        var walks = backup.Members
            .Select(b => (b.AgentId, From: b.Spot, To: primary.Members.Single(p => p.AgentId == b.AgentId).Spot))
            .Where(w => w.From.DistanceTo(w.To) > MoveMeters)
            .ToList();

        Assert.NotEmpty(walks); // the ground: the backup spots lie 100 m or more behind the primary spots
        Assert.All(walks, w =>
        {
            var arrived = Field.ReachedAt(sim, w.AgentId, w.To, backup.Time) ?? prepared.Time;
            var median = Field.Median(Field.SpeedsOverWalking(sim, w.AgentId, backup.Time, arrived));
            Assert.True(median <= 1 + SpeedTolerance,
                $"{w.AgentId} walked {w.From.DistanceTo(w.To):0} m back to its primary spot, out of contact, at {median:0.00} times its walking speed: faster than a walk");
        });
    }
}
