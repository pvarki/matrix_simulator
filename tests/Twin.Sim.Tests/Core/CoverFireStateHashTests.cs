using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees a machine gunner's cover of a bound (backlog 0016): the bound it covers, its own
/// zone and the leader's command, whether the command has reached it, where the walks over the zone and the rest of the
/// group have got to, its aimed bursts, and whether own troops blocked it and where it stepped aside. Follows
/// <see cref="FiringPositionStateHashTests"/>.
/// </summary>
public class CoverFireStateHashTests
{
    private static readonly Vec2 Start = new(20, 20);
    private static readonly Vec2 Enemy = new(40, 150);

    /// <summary>Each case: an arrangement applied before the first hash, then the mutation applied before the second.</summary>
    private static readonly SortedDictionary<string, (Action<ScenarioRun> Arrange, Action<ScenarioRun> Mutate)> Cases =
        new(StringComparer.Ordinal)
        {
            ["Unit.Cover null to set"] = (_ => { }, s => s.Unit("kk").Cover = Task("point", Enemy)),
            ["Cover: the bound covered"] = (s => s.Unit("kk").Cover = Task("point", Enemy), s => s.Unit("kk").Cover = Task("command", Enemy)),
            ["Cover: the leader's command"] = (
                s => s.Unit("kk").Cover = Task("point", Enemy),
                s => s.Unit("kk").Cover = Task("point", Enemy, new CoverBound("kk", "point", new Vec2(46, 150), new Vec2(35, 150)))),
            ["Cover: its own zone"] = (s => s.Unit("kk").Cover = Task("point", Enemy), s => s.Unit("kk").Cover = Task("point", new Vec2(45, 150))),
            ["Cover: the command taken"] = (s => s.Unit("kk").Cover = Task("point", Enemy), s => Kk(s).Take(Command(), 5)),
            ["Cover: the zone's next aim point"] = (s => s.Unit("kk").Cover = Task("point", Enemy), s => Kk(s).Next = 1),
            ["Cover: the rest's next aim point"] = (s => s.Unit("kk").Cover = Task("point", Enemy), s => Kk(s).RestNext = 1),
            ["Cover: bursts with an enemy in sight"] = (s => s.Unit("kk").Cover = Task("point", Enemy), s => Kk(s).Bursts = 1),
            ["Cover: aimed bursts"] = (s => s.Unit("kk").Cover = Task("point", Enemy), s => Kk(s).Aimed = 1),
            ["Cover: blocked by own troops"] = (s => s.Unit("kk").Cover = Task("point", Enemy), s => Kk(s).Blocked = true),
            ["Cover: the place aside"] = (s => s.Unit("kk").Cover = Task("point", Enemy), s => Kk(s).Aside = new Vec2(25, 20)),
        };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    private static CoverBound Command() => new("kk", "point", new Vec2(45, 150), new Vec2(35, 150));

    private static CoverTask Task(string team, Vec2 enemy, CoverBound? command = null) => new(
        new BoundToPosition(team, new Vec2(30, 40), new SortedDictionary<string, Vec2>(StringComparer.Ordinal) { ["pj"] = new(30, 40) }),
        CoverZone.Choose(Start, [new Vec2(30, 40)], [enemy], SpecCoverFire.Rules),
        command ?? Command());

    private static CoverTask Kk(ScenarioRun sim) => sim.Unit("kk").Cover!;

    private static ScenarioRun SquadSim() => Scenario.ForSquad()
        .WithTerrain(TestTerrain.Flat(200))
        .WithSquad(SpecSquad.Reference(), Start)
        .Build();

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_any_piece_of_cover_fire_state_changes_the_hash(string name)
    {
        var (arrange, mutate) = Cases[name];
        var sim = SquadSim();
        arrange(sim);
        var before = sim.Simulation.ComputeStateHash();

        mutate(sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }
}
