using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// FP2's third guard (backlog 0005; PR 24 review): a member in the drill under fire (0003) does not move to a firing
/// position; the drill decides where it goes. The layout is <see cref="FiringPositionTests"/>' (FP1): t1's rifle reaches
/// only 100 m, so it can engage neither red fighter where it stands. Here red-left watches t1 and, once it has spotted
/// it, is ordered to fire at it with a weapon that never hits, which puts t1 into the drill. (Until backlog 0024 red-left
/// fired at the squad on free fire; once the command team could fire at red-left outside its fire area, red-left answered
/// rj and its rounds no longer passed t1.)
/// </summary>
public class FiringPositionDrillTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static WeaponProfile T1ShortOfRange(SquadMemberSpec member) => member.UnitId == "t1"
        ? SpecFiringPositions.ShortRange(SpecSuppression.NeverHits(SpecShooting.Rifle), 100)
        : NeverHits(member);

    [Fact]
    public void FP2_a_member_in_the_drill_does_not_move_to_a_firing_position()
    {
        var redLeft = new Vec2(60, 161);
        var t1 = new Vec2(124, 61);
        var sim = Scenario.ForSquadSpotting()
            .WithTerrain(TestMap.Create(widthMeters: 200, heightMeters: 200).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 61), rules: RulesOfEngagement.ReturnFire, weapons: T1ShortOfRange)
            .WithFighter("red-left", redLeft, Side.Red, RulesOfEngagement.HoldFire,
                weapon: SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("red-right", new Vec2(140, 161), Side.Red, RulesOfEngagement.HoldFire)
            .Build()
            .Order("rj", new Defend(new Vec2(100, 61))) // the squad holds, as in FP1, instead of striking (0006 AW9)
            .Order("red-left", new Watch(t1 - redLeft)); // red-left looks for t1 ...

        var inDrill = new SortedSet<string>(StringComparer.Ordinal);
        var violations = new List<string>();
        var ordered = false;
        var end = sim.Simulation.TimeSeconds + TwoMinutes.TotalSeconds;
        while (sim.Simulation.TimeSeconds < end)
        {
            sim.Step();
            if (!ordered && sim.SpottedBy("red-left", "t1") is not null)
            {
                sim.Order("red-left", new FireAt("t1")); // ... and fires at it: an order keeps its target, whoever fires back
                ordered = true;
            }

            foreach (var member in SpecSquad.Reference().Members)
            {
                var unit = sim.Unit(member.UnitId);
                if (unit.DrillStage == ContactDrillStage.None)
                {
                    continue;
                }

                inDrill.Add(member.UnitId);
                if (unit.Activity == UnitActivity.MovingToFiringPosition)
                {
                    violations.Add($"{member.UnitId} at t = {sim.Simulation.TimeSeconds:0.0} s, drill {unit.DrillStage}");
                }
            }
        }

        Assert.True(ordered, "precondition: red-left spots t1");
        Assert.Contains("t1", inDrill); // precondition: the member that cannot fire is in the drill at some point
        Assert.True(violations.Count == 0,
            "no member should move to a firing position while in the drill: " + string.Join("; ", violations.Take(5)));
    }
}
