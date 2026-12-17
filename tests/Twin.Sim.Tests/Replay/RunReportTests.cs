using System.Globalization;
using Twin.Headless;
using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Sim.Tests.Replay;

/// <summary>
/// The run summary of the replay tools (backlog 0015, "Replay tools", RT1–RT10): counts and belief error taken from an
/// event log alone. The logs below are written by hand, so every expected number can be read off them. Blue stands at
/// (0, 0), red at (100, 0) unless a log moves it.
/// </summary>
public class RunReportTests
{
    private static readonly Vec3 BlueAt = new(0, 0, 0);
    private static readonly Vec3 RedAt = new(100, 0, 0);

    private static SimEvent[] Placed() =>
    [
        new AgentPlaced(0, "blue-1", BlueAt, Side.Blue),
        new AgentPlaced(0, "red-1", RedAt, Side.Red),
    ];

    private static IReadOnlyList<SimEvent> Log(params SimEvent[] after) => [.. Placed(), .. after];

    private static BeliefError Only(RunReport report) => Assert.Single(report.BeliefErrors);

    // ---- RT1, RT2: the end of the run, shots, who is out of action ----

    [Fact]
    public void RT1_the_run_ends_at_the_last_event_and_every_shot_is_counted()
    {
        var report = RunReport.From(Log(
            new ShotFired(2, "red-1", "blue-1", Hit: false),
            new ShotFired(3, "blue-1", "red-1", Hit: true),
            new ShotFired(7.5, "red-1", "blue-1", Hit: false)));

        Assert.Equal(7.5, report.EndSeconds, 1e-9);
        Assert.Equal(3, report.Shots);
    }

    [Fact]
    public void RT2_out_of_action_is_counted_per_side_at_the_end_of_the_run()
    {
        var report = RunReport.From(Log(
            new AgentPlaced(0, "red-2", new Vec3(110, 0, 0), Side.Red),
            new HealthChanged(4, "red-1", Health.OutOfAction),
            new HealthChanged(5, "red-2", Health.Wounded),
            new HealthChanged(6, "red-2", Health.OutOfAction),
            new HealthChanged(7, "blue-1", Health.Wounded)));

        Assert.Equal(2, report.OutOfAction(Side.Red));
        Assert.Equal(0, report.OutOfAction(Side.Blue));
    }

    // ---- RT3, RT4: moves to cover and to a firing position, time in a drill stage ----

    [Fact]
    public void RT3_a_move_to_cover_is_a_change_into_that_stage_and_a_stage_entered_again_counts_again()
    {
        var report = RunReport.From(Log(
            new AgentPlaced(0, "blue-2", new Vec3(10, 0, 0), Side.Blue),
            new ContactDrillStageChanged(1, "blue-1", ContactDrillStage.SnapShots),
            new ContactDrillStageChanged(2, "blue-1", ContactDrillStage.MovingToCover),
            new ContactDrillStageChanged(3, "blue-1", ContactDrillStage.SnapShots),
            new ContactDrillStageChanged(4, "blue-1", ContactDrillStage.MovingToCover),
            new ContactDrillStageChanged(5, "blue-1", ContactDrillStage.MovingToFiringPosition),
            new ContactDrillStageChanged(2, "blue-2", ContactDrillStage.MovingToCover)));

        Assert.Equal(3, report.Moves(ContactDrillStage.MovingToCover));
        Assert.Equal(2, report.Moves("blue-1", ContactDrillStage.MovingToCover));
        Assert.Equal(1, report.Moves("blue-2", ContactDrillStage.MovingToCover));
        Assert.Equal(1, report.Moves(ContactDrillStage.MovingToFiringPosition));
        Assert.Equal(0, report.Moves("blue-2", ContactDrillStage.MovingToFiringPosition));
    }

    [Fact]
    public void RT4_time_in_a_stage_runs_to_the_agents_next_change_or_to_the_end_of_the_run()
    {
        // In cover from 2 s to 5 s (3 s), and again from 7 s to the end of the run at 10 s (3 s).
        var report = RunReport.From(Log(
            new ContactDrillStageChanged(2, "blue-1", ContactDrillStage.MovingToCover),
            new ContactDrillStageChanged(5, "blue-1", ContactDrillStage.SnapShots),
            new ContactDrillStageChanged(7, "blue-1", ContactDrillStage.MovingToCover),
            new ShotFired(10, "red-1", "blue-1", Hit: false)));

        Assert.Equal(6, report.SecondsIn("blue-1", ContactDrillStage.MovingToCover), 1e-9);
        Assert.Equal(2, report.SecondsIn("blue-1", ContactDrillStage.SnapShots), 1e-9);
        Assert.Equal(0, report.SecondsIn("red-1", ContactDrillStage.MovingToCover), 1e-9);
    }

    // ---- RT5, RT6, RT7: belief against the truth ----

    [Fact]
    public void RT5_belief_error_is_the_distance_from_the_believed_to_the_true_position_sampled_every_step()
    {
        // Blue believes red at (90, 0) from 2 s, 10 m off. Red steps to (130, 0) at 3 s: 40 m off at 3 s and 4 s.
        var report = RunReport.From(Log(
            new FiredUpon(2, "blue-1", "red-1", new Vec2(90, 0), Radius: 20),
            new AgentMoved(3, "red-1", new Vec3(130, 0, 0)),
            new ShotFired(4, "red-1", "blue-1", Hit: false)));

        var error = Only(report);

        Assert.Equal("blue-1", error.AgentId);
        Assert.Equal("red-1", error.EnemyId);
        Assert.Equal(ContactSource.FiredUpon, error.Source);
        Assert.Equal(3, error.Samples);
        Assert.Equal(30, error.MeanMeters, 1e-9);
        Assert.Equal(40, error.MaxMeters, 1e-9);
    }

    [Fact]
    public void RT5_a_contact_that_changes_source_gets_an_entry_for_each_source()
    {
        // Observed from 1 s to 3 s (red is where blue sees it), last seen from 3 s; red walks on to (120, 0) at 4 s.
        var report = RunReport.From(Log(
            new EnemySpotted(1, "blue-1", "red-1", new Vec2(100, 0)),
            new ContactLost(3, "blue-1", "red-1"),
            new AgentMoved(4, "red-1", new Vec3(120, 0, 0)),
            new ShotFired(5, "red-1", "blue-1", Hit: false)));

        Assert.Equal([ContactSource.Observed, ContactSource.LastSeen], report.BeliefErrors.Select(e => e.Source));
        var lastSeen = report.BeliefErrors.Single(e => e.Source == ContactSource.LastSeen);
        Assert.Equal(3, lastSeen.Samples); // 3 s, 4 s and 5 s
        Assert.Equal(40.0 / 3, lastSeen.MeanMeters, 1e-9); // 0 m at 3 s, then 20 m at 4 s and 5 s
        Assert.Equal(20, lastSeen.MaxMeters, 1e-9);
    }

    [Fact]
    public void RT6_the_share_inside_the_radius_counts_the_samples_where_the_truth_lies_within_it()
    {
        // The belief is 10 m off with a radius of 20 m at 2 s (inside), then 40 m off at 3 s and 4 s (outside).
        var report = RunReport.From(Log(
            new FiredUpon(2, "blue-1", "red-1", new Vec2(90, 0), Radius: 20),
            new AgentMoved(3, "red-1", new Vec3(130, 0, 0)),
            new ShotFired(4, "red-1", "blue-1", Hit: false)));

        Assert.Equal(1.0 / 3, Only(report).InsideRadiusShare!.Value, 1e-9);
    }

    [Fact]
    public void RT6_a_contact_without_a_radius_has_no_share_inside_it()
    {
        var report = RunReport.From(Log(
            new EnemySpotted(1, "blue-1", "red-1", new Vec2(100, 0)),
            new ShotFired(3, "red-1", "blue-1", Hit: false)));

        Assert.Null(Only(report).InsideRadiusShare);
    }

    [Fact]
    public void RT7_a_sample_is_skipped_while_the_enemy_is_out_of_action()
    {
        // The belief is 10 m off at 2 s; red is out of action from 3 s, so 3 s and 4 s are not samples.
        var report = RunReport.From(Log(
            new FiredUpon(2, "blue-1", "red-1", new Vec2(90, 0), Radius: 20),
            new HealthChanged(3, "red-1", Health.OutOfAction),
            new ShotFired(4, "blue-1", "red-1", Hit: false)));

        var error = Only(report);
        Assert.Equal(1, error.Samples);
        Assert.Equal(10, error.MeanMeters, 1e-9);
    }

    [Fact]
    public void RT7_a_sample_is_skipped_while_the_believing_agent_is_out_of_action()
    {
        // Blue's belief is 10 m off at 2 s; blue is out of action from 3 s and believes nothing more, so 3 s and 4 s are
        // not samples (its contact stays in the snapshot, review of #106).
        var report = RunReport.From(Log(
            new FiredUpon(2, "blue-1", "red-1", new Vec2(90, 0), Radius: 20),
            new HealthChanged(3, "blue-1", Health.OutOfAction),
            new ShotFired(4, "red-1", "blue-1", Hit: false)));

        var error = Only(report);
        Assert.Equal(1, error.Samples);
        Assert.Equal(10, error.MeanMeters, 1e-9);
    }

    [Fact]
    public void RT5_the_step_sets_how_often_the_error_is_sampled()
    {
        // Belief 10 m off from 0 s to 4 s: samples at 0, 2 and 4 s with a step of 2 s.
        var report = RunReport.From(
            Log(new FiredUpon(0, "blue-1", "red-1", new Vec2(90, 0), Radius: 20), new ShotFired(4, "red-1", "blue-1", Hit: false)),
            stepSeconds: 2);

        Assert.Equal(3, Only(report).Samples);
    }

    // ---- RT9: the text ----

    [Fact]
    public void RT9_the_same_log_gives_the_same_text_whatever_the_culture_and_the_text_has_the_numbers()
    {
        var log = Log(
            new FiredUpon(2, "blue-1", "red-1", new Vec2(90, 0), Radius: 20),
            new AgentMoved(3, "red-1", new Vec3(130, 0, 0)),
            new ShotFired(4, "red-1", "blue-1", Hit: false));
        var invariant = RunReport.From(log).ToText();

        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fi-FI");
            Assert.Equal(invariant, RunReport.From(log).ToText());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }

        Assert.Equal(invariant, RunReport.From(log).ToText());
        Assert.Contains("blue-1", invariant, StringComparison.Ordinal);
        Assert.Contains("red-1", invariant, StringComparison.Ordinal);
        Assert.Contains("30", invariant, StringComparison.Ordinal); // mean metres of error
        Assert.Contains("40", invariant, StringComparison.Ordinal); // maximum metres of error
    }

    [Fact]
    public void RT9_the_text_has_every_number_of_the_report()
    {
        // Last event at 7 s, two shots; blue-2 out of action (1 of 2 blue); blue-1 in cover 2 s to 5 s (3 s) and in snap
        // shots 5 s to the end (2 s). Blue-1's belief is 10 m off at 2 s, then 40 m off at 3 s to 7 s: 6 samples, mean 35,
        // max 40, and the truth is inside the radius of 20 m in 1 of them (17 %).
        var report = RunReport.From(
        [
            new AgentPlaced(0, "blue-1", BlueAt, Side.Blue),
            new AgentPlaced(0, "blue-2", new Vec3(10, 0, 0), Side.Blue),
            new AgentPlaced(0, "red-1", RedAt, Side.Red),
            new FiredUpon(2, "blue-1", "red-1", new Vec2(90, 0), Radius: 20),
            new ContactDrillStageChanged(2, "blue-1", ContactDrillStage.MovingToCover),
            new AgentMoved(3, "red-1", new Vec3(130, 0, 0)),
            new ShotFired(4, "red-1", "blue-1", Hit: false),
            new ContactDrillStageChanged(5, "blue-1", ContactDrillStage.SnapShots),
            new HealthChanged(6, "blue-2", Health.OutOfAction),
            new ShotFired(7, "red-1", "blue-1", Hit: false),
        ]);

        var text = report.ToText();

        Assert.Contains("Last event at 7.0 s, 2 shots", text, StringComparison.Ordinal);
        Assert.Contains("Out of action, Blue: 1 of 2", text, StringComparison.Ordinal);
        Assert.Contains("Changes into MovingToCover: 1", text, StringComparison.Ordinal);
        Assert.Contains("Changes into MovingToFiringPosition: 0", text, StringComparison.Ordinal);
        Assert.Matches(@"blue-1\s+MovingToCover\s+3\.0", text);
        Assert.Matches(@"blue-1\s+SnapShots\s+2\.0", text);
        Assert.Contains("6 samples, mean 35.0 m off, max 40.0 m, 17 % inside the radius", text, StringComparison.Ordinal);
    }

    // ---- RT10: from the log file alone ----

    [Fact]
    public void RT10_a_report_of_a_real_run_is_the_same_after_the_log_is_written_and_read_back()
    {
        var sim = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 140, heightMeters: 40).Build())
            .WithFighter("blue", new Vec2(21, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", new Vec2(121, 21), Side.Red, RulesOfEngagement.HoldFire)
            .Build()
            .Order("blue", new FireAt("red"));
        sim.RunFor(TimeSpan.FromSeconds(10));
        var shots = sim.Events.OfType<ShotFired>().Count();
        Assert.True(shots > 0, "the duel should have shots in it");

        var live = RunReport.From(sim.Events);
        var fromFile = RunReport.From(EventLog.FromJsonLines(EventLog.ToJsonLines(sim.Events)));

        Assert.Equal(shots, live.Shots);
        Assert.Equal(live.EndSeconds, fromFile.EndSeconds, 1e-9);
        Assert.Equal(live.Shots, fromFile.Shots);
        Assert.Equal(live.ToText(), fromFile.ToText());
    }
}
