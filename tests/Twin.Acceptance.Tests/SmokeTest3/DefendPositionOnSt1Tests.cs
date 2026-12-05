using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;
using Twin.Sim.Scenarios;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;
using Xunit.Abstractions;

namespace Twin.Acceptance.Tests.SmokeTest3;

/// <summary>
/// Backlog 0007, criterion 7: a hand-checked case on the real MML area <c>scenarios/st1</c>, with a real enemy at a
/// stated distance. The ticket's lesson: the spec tests judge cover against the model's own assumed threat points, so
/// they check the convention, not the world; a real enemy caught the first cover model out. Here red stands about
/// 175 m off across the K2 field and both hold fire. Blue starts 60 m behind its K2 point and is ordered to defend a
/// circle of 40 m radius centred 30 m beyond that point toward red, with a 60° threat sector centred on red: the setup
/// of the <c>st3-defend</c> demo (<c>src/Twin.Headless/St3DefendDemo.cs</c>), with the scenario's own rules.
/// </summary>
public class DefendPositionOnSt1Tests(ITestOutputHelper output)
{
    private static readonly ScenarioDefinition St1 = ScenarioOnDisk.Load("st1").Definition;
    private static readonly LoadedWorld World = St1.World;
    private static readonly CombatRules Rules = CombatRules.Default with { Doctrine = St1.Doctrine };
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    // The two fire team leaders of EngagementOnSt1Tests K2, in ETRS-TM35FIN meters.
    private static readonly Vec2 BlueK2 = Etrs(403871, 6687191);
    private static readonly Vec2 Red = Etrs(404009, 6687083);
    private static readonly Vec2 TowardRed = (Red - BlueK2).Normalized();
    private static readonly DefenceArea Area = DefenceArea.Circle(BlueK2 + (TowardRed * 30), radiusMeters: 40);

    private static Vec2 Etrs(double easting, double northing) => World.Origin.ToLocal(new EtrsPoint(easting, northing));

    private static IWorldQuery Query => (IWorldQuery)World.World;

    private static Vec3 Ground(Vec2 p, double above) => p.WithZ(Query.GroundHeight(p.X, p.Y) + above);

    private static ScenarioRun Defend(ObservationSector threat)
    {
        var sim = Scenario.ForCombat().WithCombatRules(Rules).WithTickRate(St1.TickRateHz).WithSeed(St1.Seed)
            .WithTerrain(World.World)
            .WithUnit("blue", BlueK2 - (TowardRed * 60), MovementProfile.Infantry,
                new Combatant(Side.Blue, RulesOfEngagement.HoldFire, WeaponProfile.Rifle, UnitId: "blue"))
            .WithUnit("red", Red, MovementProfile.Infantry,
                new Combatant(Side.Red, RulesOfEngagement.HoldFire, WeaponProfile.Rifle, UnitId: "red"))
            .Build();
        sim.Order("red", new Watch(BlueK2 - Red));
        sim.Order("blue", new DefendPosition(Area, threat));
        sim.RunUntil(
            s => s.Events.OfType<PositionChosen>().Any() && s.Unit("blue") is { IsIdle: true, Posture: Posture.Crouching },
            Timeout, "blue occupies its position");
        return sim;
    }

    [Fact]
    public void C7_on_st1_the_fighter_ends_hidden_from_red_lying_prone_and_sees_red_crouching()
    {
        var sim = Defend(new ObservationSector(TowardRed, 60));
        var blue = sim.Unit("blue").Position.Xy;
        output.WriteLine($"blue ended at {blue}, {blue.DistanceTo(Red):0} m from red");

        Assert.True(Area.Contains(blue), $"{blue} is outside the area");
        Assert.InRange(blue.DistanceTo(Red), 150, 210);
        Assert.False(
            LineOfSight.Between(Query, Ground(Red, Rules.Standing.EyeHeight), Ground(blue, Rules.Prone.AimHeight), Rules).IsVisible(Rules),
            $"red, standing, sees blue lying prone at {blue}");
        Assert.True(
            LineOfSight.Between(Query, Ground(blue, Rules.Crouching.EyeHeight), Ground(Red, Rules.Standing.AimHeight), Rules).IsVisible(Rules),
            $"blue, crouching at {blue}, cannot see red");
    }

    [Fact]
    public void C2_on_st1_turning_the_threat_sector_turns_the_chosen_position()
    {
        var turned = new Vec2(-TowardRed.Y, TowardRed.X); // 90° to the left of red

        var towardRed = Defend(new ObservationSector(TowardRed, 60)).Events.OfType<PositionChosen>().Single().Position;
        var toTheSide = Defend(new ObservationSector(turned, 60)).Events.OfType<PositionChosen>().Single().Position;
        output.WriteLine($"toward red: {towardRed}; turned 90°: {toTheSide}");

        Assert.NotEqual(towardRed, toTheSide);
    }
}
