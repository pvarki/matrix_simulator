using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// FP2's third guard (backlog 0005; PR 24 review): a member in the drill under fire (0003) does not move to a firing
/// position; the drill decides where it goes. The layout is <see cref="FiringPositionTests"/>' (FP1): t1's rifle reaches
/// only 100 m, so it can engage neither red fighter where it stands. Here red-left fires at the squad with a weapon that
/// never hits, which puts members into the drill.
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
        var sim = Scenario.ForSquadSpotting()
            .WithTerrain(TestMap.Create(widthMeters: 200, heightMeters: 200).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 61), rules: RulesOfEngagement.ReturnFire, weapons: T1ShortOfRange)
            .WithFighter("red-left", new Vec2(60, 161), Side.Red, RulesOfEngagement.FreeFire,
                weapon: SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("red-right", new Vec2(140, 161), Side.Red, RulesOfEngagement.HoldFire)
            .Build()
            .Order("rj", new Defend(new Vec2(100, 61))); // the squad holds, as in FP1, instead of striking (0006 AW9)

        var inDrill = new SortedSet<string>(StringComparer.Ordinal);
        var violations = new List<string>();
        var end = sim.Simulation.TimeSeconds + TwoMinutes.TotalSeconds;
        while (sim.Simulation.TimeSeconds < end)
        {
            sim.Step();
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

        Assert.Contains("t1", inDrill); // precondition: the member that cannot fire is in the drill at some point
        Assert.True(violations.Count == 0,
            "no member should move to a firing position while in the drill: " + string.Join("; ", violations.Take(5)));
    }
}
