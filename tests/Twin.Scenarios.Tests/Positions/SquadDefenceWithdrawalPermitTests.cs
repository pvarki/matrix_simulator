using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A squad prepared in a forest withdraws to backup spots in the open (backlog 0023, criteria 12, 15 and 17). A gap found
/// after the implementation of 0023: the preparation gives the squad's members a forest-edge crossing permit on their
/// way to the backup spots and back (backlog 0013, stage E2), but a withdrawal ends the preparation, so the members walk
/// to their backup spots without one. A member whose backup spot lies across the forest edge then cannot leave the
/// forest. The withdrawal must take the same permit.
/// <para>
/// The ground is <see cref="SquadDefenceBackupTests"/>'s forest, made deeper to the north: 400 m wide and 760 m deep,
/// forest from y = 390 to y = 640 and open land south and north of it. The squad defends a 40 m circle around (200, 440)
/// against a threat from the north, 60° wide. Blue fighters holding fire hold both flanks, so the squad prepares only its
/// backup positions after its primary ones, and those lie in the open south of the forest edge. The squad runs with
/// <see cref="SpecDefenceFight.FightingDoctrine"/> and holds fire.
/// </para>
/// <para>
/// For the leader's own decision: <see cref="RedCount"/> red fighters holding fire, in a line 1.5 m apart centred on
/// (200, 730), lie prone in the open north of the forest, behind a 0.8 m mound, while the squad prepares. Then they walk
/// in to <see cref="HaltAheadMeters"/> north of the frontmost primary spot, into the forest. In the forest and close, 30
/// of them pass every retreat limit many times over (as in <see cref="SquadWithdrawalTests"/>: both sides score the
/// forest's 1.5).
/// </para>
/// </summary>
public class SquadDefenceWithdrawalPermitTests
{
    private const double ForestEdgeY = 390;
    private const double ForestNorthY = 640;
    private const double RadiusMeters = 40;
    private const int RedCount = 30;
    private const double RedSpacingMeters = 1.5;

    /// <summary>The reds walk in to halt this far north of the frontmost remembered primary spot: close, in the forest.</summary>
    private const double HaltAheadMeters = 30;

    private static readonly Vec2 South = new(0, -1);
    private static readonly Vec2 SquadAt = new(190, 440);
    private static readonly Vec2 Centre = new(200, 440);
    private static readonly ObservationSector Threat = new(new Vec2(0, 1), 60);
    private static readonly Vec2 RedLineCentre = new(200, 730);

    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly List<string> Members = [.. Reference.Members.Select(m => m.UnitId)];
    private static readonly List<string> Reds = [.. Enumerable.Range(1, RedCount).Select(i => $"red-{i:000}")];

    private static readonly TimeSpan Preparation = TimeSpan.FromMinutes(30);

    /// <summary>A platoon leader's order takes effect on the next tick; the leader decides on it at once.</summary>
    private static readonly TimeSpan OrderTakesEffect = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The reds' walk in: from their line to the halt line, at most the map's depth, at the forest walking speed, plus two
    /// minutes for the leader to make them out among the trees.
    /// </summary>
    private static readonly TimeSpan WalkingIn = TimeSpan.FromSeconds((RedLineCentre.Y / SpecV01.Infantry.ForestMps) + 120);

    /// <summary>
    /// How long the squad is given to reach its backup spots: <see cref="SpecWithdrawal.ToBackupTimeout"/> at the forest's
    /// walking speed rather than the open's, since the way out starts among the trees.
    /// </summary>
    private static readonly TimeSpan ToBackup = SpecWithdrawal.ToBackupTimeout(RadiusMeters) * (SpecV01.Infantry.OpenMps / SpecV01.Infantry.ForestMps);

    /// <summary>
    /// The squad ordered to defend in the forest, with the reds lying prone behind the mound if <paramref name="reds"/>:
    /// run until its leader logs that the squad is prepared. Checks the ground: every primary spot in the forest, every
    /// backup spot in the open south of it, and no red known to the leader.
    /// </summary>
    private static ScenarioRun Prepared(bool reds)
    {
        var map = TestMap.Create(widthMeters: 400, heightMeters: 760)
            .Fill(TerrainClass.Forest, fromX: 0, fromY: ForestEdgeY, toX: 400, toY: ForestNorthY)
            .WithMound(fromX: 150, fromY: 720, toX: 250, toY: 722, height: 0.8);
        var scenario = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefenceFight.FightingDoctrine)
            .WithTerrain(map.Build())
            .WithSquad(Reference, SquadAt)
            .WithFighter("n1", Centre + new Vec2(-150, 0), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("n2", Centre + new Vec2(150, 0), Side.Blue, RulesOfEngagement.HoldFire);
        if (reds)
        {
            scenario.WithFireLine("red", RedLineCentre, South, RedCount, RedSpacingMeters, Side.Red, RulesOfEngagement.HoldFire);
        }

        var sim = scenario.Build();
        if (reds)
        {
            foreach (var id in Reds)
            {
                sim.Order(id, new SetPosture(Posture.Prone));
            }
        }

        sim.Order("rj", new DefendArea(DefenceArea.Circle(Centre, RadiusMeters), Threat));
        sim.RunUntilLogged<SquadDefencePrepared>(Preparation, "the squad prepared");

        var world = Assert.IsAssignableFrom<IWorldQuery>(sim.Terrain);
        Assert.All(Members, id =>
        {
            var primary = sim.Unit(id).RememberedPositions[PositionKind.Primary].Spot;
            var backup = sim.Unit(id).RememberedPositions[PositionKind.Backup].Spot;
            Assert.True(world.ClassAt(primary.X, primary.Y) == TerrainClass.Forest, $"the ground: {id}'s primary spot {primary} is not in the forest");
            Assert.True(backup.Y < ForestEdgeY, $"the ground: {id}'s backup spot {backup} is not south of the forest edge");
        });
        if (reds)
        {
            Assert.DoesNotContain(Reds, id => sim.Simulation.KnowsOf("rj", id));
        }

        return sim;
    }

    /// <summary>
    /// The prepared squad, no red force; the platoon leader orders the withdrawal. Run until every member stands in its
    /// backup spot or <see cref="ToBackup"/> has passed.
    /// </summary>
    private static readonly Lazy<(ScenarioRun Sim, SquadWithdrawalDecided Decided)> Ordered = new(() =>
    {
        var sim = Prepared(reds: false);
        var from = sim.TimeSeconds;
        sim.Order("rj", new Withdraw());
        var decided = sim.RunUntilLogged<SquadWithdrawalDecided>(e => e.Time >= from, OrderTakesEffect, "the leader decides to withdraw on the platoon leader's order");
        SpecWithdrawal.RunToRemembered(sim, Members, PositionKind.Backup, ToBackup);
        return (sim, decided);
    });

    /// <summary>
    /// The prepared squad; the reds stand up and walk in, into the forest, and the leader decides on its own that the
    /// squad is outnumbered. Run until every member stands in its backup spot or <see cref="ToBackup"/> has passed.
    /// </summary>
    private static readonly Lazy<(ScenarioRun Sim, SquadWithdrawalDecided Decided)> Outnumbered = new(() =>
    {
        var sim = Prepared(reds: true);
        var haltY = Members.Max(id => sim.Unit(id).RememberedPositions[PositionKind.Primary].Spot.Y) + HaltAheadMeters;
        foreach (var id in Reds)
        {
            sim.Order(id, new SetPosture(Posture.Standing));
            sim.Order(id, new MoveTo(new Vec2(sim.Unit(id).Position.Xy.X, haltY)));
        }

        var decided = sim.RunUntilLogged<SquadWithdrawalDecided>(WalkingIn, "the leader decides to withdraw from the reds walking in");
        SpecWithdrawal.RunToRemembered(sim, Members, PositionKind.Backup, ToBackup);
        return (sim, decided);
    });

    /// <summary>
    /// 0023 (criteria 15 and 17), gap found after the implementation: on a platoon leader's withdraw order, a squad
    /// prepared in a forest leaves it: every member in action reaches its remembered backup spot in the open, across the
    /// forest edge.
    /// </summary>
    [Fact]
    public void A_squad_prepared_in_a_forest_reaches_its_backup_spots_in_the_open_on_a_platoon_leaders_withdraw_order()
    {
        var (sim, decided) = Ordered.Value;

        Assert.Equal(WithdrawalReason.Ordered, decided.Reason);
        Assert.Empty(SpecWithdrawal.AwayFromRemembered(sim, Members, PositionKind.Backup));
    }

    /// <summary>
    /// 0023 (criteria 12 and 17), gap found after the implementation: when the leader decides on its own that the squad is
    /// outnumbered, a squad prepared in a forest leaves it: every member in action reaches its remembered backup spot in
    /// the open, across the forest edge.
    /// </summary>
    [Fact]
    public void A_squad_prepared_in_a_forest_reaches_its_backup_spots_in_the_open_when_the_leader_decides_it_is_outnumbered()
    {
        var (sim, decided) = Outnumbered.Value;

        Assert.Equal(WithdrawalReason.Outnumbered, decided.Reason);
        Assert.Empty(SpecWithdrawal.AwayFromRemembered(sim, Members, PositionKind.Backup));
    }
}
