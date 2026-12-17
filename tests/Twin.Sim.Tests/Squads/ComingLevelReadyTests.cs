using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Sim.Systems;
using Twin.Testing;

namespace Twin.Sim.Tests.Squads;

/// <summary>
/// When the squad leader counts the teams coming level as ready (backlog 0006 A2g, CL5). A member that cannot rush does not
/// hold the turns up while its team comes level by rushes, as one that cannot move does not on foot: it would wait for a
/// turn it never gets. On foot a lightly suppressed member crawls on, so it does hold them up.
/// <para>
/// The layout: the reference squad on open flat ground. Every member coming level is at its place, crouching, but
/// <c>t1</c> of the support team, which still has 20 m to go.
/// </para>
/// </summary>
public class ComingLevelReadyTests
{
    private static readonly Vec2 Start = new(100, 20);

    private static (Simulation Simulation, Squad Squad) Levelling(params string[] teams)
    {
        var run = Scenario.ForSquad()
            .WithTerrain(TestTerrain.Flat(200))
            .WithSquad(SpecSquad.Reference(), Start)
            .Build();
        var squad = run.Squad("r1");
        var advance = squad.Advance = new SquadAdvance(new Vec2(100, 180), Start, [SpecSquad.PointTeam, SpecSquad.CommandTeam, SpecSquad.SupportTeam], corridor: null);
        foreach (var team in teams)
        {
            advance.Levels.Add(new ComeLevel(team, new Vec2(100, 50), new Vec2(0, 1), 30, 5, new Vec2(1, 0), Front: false));
        }

        foreach (var member in squad.Members.Where(m => teams.Contains(m.Team)))
        {
            advance.LevelTaken.Add(member.UnitId);
            var unit = run.Simulation.GetUnit(member.UnitId);
            unit.Posture = unit.DesiredPosture = Posture.Crouching;
        }

        var t1 = run.Simulation.GetUnit("t1");
        t1.FiringRoute = [t1.Position.Xy, t1.Position.Xy + new Vec2(0, 20)];
        return (run.Simulation, squad);
    }

    /// <summary>Lightly suppressed: under the light share of its suppression threshold, so on foot it would crawl.</summary>
    private static void LightlySuppressed(Simulation simulation, string unitId)
    {
        var unit = simulation.GetUnit(unitId);
        unit.IsSuppressed = true;
        unit.SuppressionPressure = 0.01;
        Assert.True(CombatQueries.IsLightlySuppressed(simulation, unit));
    }

    [Fact]
    public void By_rushes_a_lightly_suppressed_member_with_its_way_ahead_does_not_hold_the_turns_up()
    {
        var (simulation, squad) = Levelling(SpecSquad.CommandTeam, SpecSquad.SupportTeam);
        LightlySuppressed(simulation, "t1");

        Assert.True(SquadLevelling.Ready(simulation, squad, squad.Advance!));
    }

    [Fact]
    public void By_rushes_a_member_that_can_rush_with_its_way_ahead_holds_the_turns_up()
    {
        var (simulation, squad) = Levelling(SpecSquad.CommandTeam, SpecSquad.SupportTeam);

        Assert.False(SquadLevelling.Ready(simulation, squad, squad.Advance!));
    }

    [Fact]
    public void On_foot_a_lightly_suppressed_member_with_its_way_ahead_holds_the_turns_up()
    {
        var (simulation, squad) = Levelling(SpecSquad.SupportTeam);
        LightlySuppressed(simulation, "t1");

        Assert.False(SquadLevelling.Ready(simulation, squad, squad.Advance!));
    }
}
