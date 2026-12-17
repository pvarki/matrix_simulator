using Twin.Sim.Systems;

namespace Twin.Sim.Tests.Squads;

/// <summary>
/// The squad's sight of the threat sector (backlog 0009, stage D3b): each sample point counts
/// <c>min(1, weight of the members who see it / 2)</c>, and the coverage is the mean over the points. A rifleman weighs
/// 1, the machine gunner 3: one rifleman covers a point half, two riflemen or the machine gunner alone cover it fully.
/// </summary>
public class SquadCoverageTests
{
    [Fact]
    public void A_point_one_rifleman_sees_counts_half()
    {
        Assert.Equal(0.5, SquadDefending.Coverage([(1.0, [true]), (1.0, [false])]), precision: 9);
    }

    [Fact]
    public void A_point_two_riflemen_see_counts_fully()
    {
        Assert.Equal(1, SquadDefending.Coverage([(1.0, [true]), (1.0, [true]), (1.0, [false])]), precision: 9);
    }

    [Fact]
    public void A_point_the_machine_gunner_alone_sees_counts_fully()
    {
        Assert.Equal(1, SquadDefending.Coverage([(3.0, [true]), (1.0, [false])]), precision: 9);
    }

    [Fact]
    public void The_coverage_is_the_mean_over_the_points()
    {
        // Point 1: two riflemen (1); point 2: one rifleman (0.5); point 3: nobody (0); point 4: the machine gunner (1).
        var coverage = SquadDefending.Coverage(
        [
            (1.0, [true, true, false, false]),
            (1.0, [true, false, false, false]),
            (3.0, [false, false, false, true]),
        ]);

        Assert.Equal(2.5 / 4, coverage, precision: 9);
    }

    [Fact]
    public void A_squad_that_sees_nothing_covers_nothing()
    {
        Assert.Equal(0, SquadDefending.Coverage([(1.0, [false, false]), (3.0, [false, false])]), precision: 9);
    }
}
