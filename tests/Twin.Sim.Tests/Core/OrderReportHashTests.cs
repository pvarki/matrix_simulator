using Twin.Sim.Combat;
using Twin.Sim.Decisions;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The platoon order a squad carries out, and what its leader has still to report about it (backlog 0024), are state: they
/// are in the state hash (ADR 0005).
/// </summary>
public class OrderReportHashTests
{
    private static readonly MoveTo Move = new(new Vec2(50, 90));

    private static ScenarioRun OneSquad() => Scenario.ForSquad()
        .WithTerrain(TestTerrain.Flat(100))
        .WithSquad(new SquadSpec("s1", ["command"],
            [SpecSquad.Member("rj", SquadRole.SquadLeader, "command", SpecSquad.Experienced)]), new Vec2(50, 50), rules: RulesOfEngagement.HoldFire)
        .Build();

    /// <summary>The state after s1 took up a platoon order with <paramref name="orderId"/>; its report has been said if <paramref name="said"/>.</summary>
    private static ulong HashWith(int orderId, bool said)
    {
        var simulation = OneSquad().Simulation;
        simulation.OrderReports.TookEffect(simulation.GetSquad("s1"), simulation.GetUnit("rj"), Move, new ReceivedOrder(orderId, Move, "rj", "p1"));
        if (said)
        {
            simulation.OrderReports.Update(simulation);
        }

        return simulation.ComputeStateHash();
    }

    [Fact]
    public void The_order_a_squad_carries_out_is_in_the_state_hash()
    {
        Assert.NotEqual(OneSquad().Simulation.ComputeStateHash(), HashWith(1, said: true));
        Assert.NotEqual(HashWith(1, said: true), HashWith(2, said: true));
    }

    [Fact]
    public void A_report_not_said_yet_is_in_the_state_hash() => Assert.NotEqual(HashWith(1, said: false), HashWith(1, said: true));

    [Fact]
    public void Every_part_of_a_report_is_in_its_hash()
    {
        var report = new OrderReport(1, "s1", "rj", nameof(MoveTo), SquadStage.Done, OrderEnd.Arrived, new Vec2(1, 2), 3);
        OrderReport[] others =
        [
            report with { OrderId = 2 }, report with { SquadId = "s2" }, report with { LeaderId = "vj" }, report with { Task = nameof(Defend) },
            report with { Stage = SquadStage.Interrupted }, report with { End = OrderEnd.NewOrder }, report with { End = null },
            report with { Position = new Vec2(1, 3) }, report with { SaidAt = 4 },
        ];

        Assert.All(others, other => Assert.NotEqual(HashOf(report), HashOf(other)));

        static ulong HashOf(OrderReport r)
        {
            var hash = new StateHasher();
            r.AddTo(hash);
            return hash.Value;
        }
    }
}
