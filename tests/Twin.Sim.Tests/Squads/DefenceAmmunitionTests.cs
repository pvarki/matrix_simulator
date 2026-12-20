using Twin.Sim.Combat;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Squads;

/// <summary>
/// A defending squad's ammunition in its retreat check (backlog 0023, decided 2026-12-19). The squad's ammunition is the
/// share of its rounds left: the rounds its members in action have left over the rounds their weapons carry full.
/// <list type="bullet">
/// <item>Below half, the squad's defence points are multiplied by a factor falling linearly from 1 at half to 0 at a fifth.</item>
/// <item>At or below a fifth, a squad that knows of an enemy withdraws, at any distance.</item>
/// </list>
/// </summary>
public class DefenceAmmunitionTests
{
    private const double Tolerance = 1e-9;

    private static DefenceFightRules Rules => SpecDefenceFight.Rules;

    /// <summary>0023 ammunition: the decided shares, half and a fifth, are the default rules.</summary>
    [Fact]
    public void By_default_ammunition_counts_below_half_and_withdraws_at_a_fifth()
    {
        Assert.Equal(0.5, DefenceFightRules.Default.AmmunitionCountsBelow);
        Assert.Equal(0.2, DefenceFightRules.Default.AmmunitionWithdrawAt);
    }

    /// <summary>
    /// 0023 ammunition: the factor on the defence points is 1 from half the rounds up, falls linearly to 0 at a fifth and
    /// stays 0 below it.
    /// </summary>
    [Theory]
    [InlineData(1.0, 1.0)]
    [InlineData(0.8, 1.0)]
    [InlineData(0.5, 1.0)]
    [InlineData(0.45, 5.0 / 6)]
    [InlineData(0.35, 0.5)]
    [InlineData(0.3, 1.0 / 3)]
    [InlineData(0.2, 0.0)]
    [InlineData(0.1, 0.0)]
    [InlineData(0.0, 0.0)]
    public void Ammunition_factor_falls_linearly_from_1_at_half_to_0_at_a_fifth(double ammunition, double expected) =>
        Assert.Equal(expected, DefenceFightPoints.AmmunitionFactor(Rules, ammunition), Tolerance);

    /// <summary>0023 ammunition: a squad is out of ammunition at or below a fifth of its rounds, not above.</summary>
    [Theory]
    [InlineData(0.0, true)]
    [InlineData(0.1, true)]
    [InlineData(0.2, true)]
    [InlineData(0.21, false)]
    [InlineData(0.5, false)]
    [InlineData(1.0, false)]
    public void A_squad_is_out_of_ammunition_at_or_below_a_fifth_of_its_rounds(double ammunition, bool expected) =>
        Assert.Equal(expected, DefenceFightPoints.OutOfAmmunition(Rules, ammunition));

    /// <summary>
    /// 0023 ammunition: a full machine gun (500 rounds) and eight empty rifles (150 each) make 500 / 1700 of the squad's
    /// rounds, not the average of the shares (1/9). <c>SquadAmmunitionCountTests</c> checks the same in a squad.
    /// </summary>
    [Fact]
    public void The_squads_ammunition_adds_up_rounds_not_shares()
    {
        (int, int)[] members = [(500, 500), .. Enumerable.Repeat((0, 150), 8)];

        Assert.Equal(500.0 / 1700, DefenceFightPoints.SquadAmmunition(members), 1e-12);
    }

    /// <summary>0023 ammunition: a squad whose members carry no rounds at all counts as full: nothing to run out of.</summary>
    [Fact]
    public void A_squad_that_carries_no_rounds_counts_as_full()
    {
        Assert.Equal(1.0, DefenceFightPoints.SquadAmmunition([]));
        Assert.Equal(1.0, DefenceFightPoints.SquadAmmunition([(0, 0)]));
    }

    /// <summary>0023 ammunition (setup): a fighter can start with fewer rounds than its weapon carries full.</summary>
    [Fact]
    public void A_fighter_starts_with_the_rounds_it_carries()
    {
        var sim = Scenario.ForCombat()
            .WithFighter("a", new(100, 100), Side.Blue, RulesOfEngagement.HoldFire, rounds: 30)
            .WithFighter("b", new(110, 100), Side.Blue, RulesOfEngagement.HoldFire)
            .Build();

        Assert.Equal(30, sim.Simulation.GetUnit("a").RoundsLeft);
        Assert.Equal(SpecShooting.Rifle.Rounds, sim.Simulation.GetUnit("b").RoundsLeft);
    }

    /// <summary>0023 ammunition (setup): a fighter cannot carry more rounds than its weapon's full load, nor fewer than none.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(151)]
    public void A_fighter_cannot_carry_more_than_a_full_load_or_fewer_than_none(int rounds)
    {
        Assert.Equal(150, SpecShooting.Rifle.Rounds);

        Assert.ThrowsAny<ArgumentException>(() => Scenario.ForCombat()
            .WithFighter("a", new(100, 100), Side.Blue, RulesOfEngagement.HoldFire, rounds: rounds)
            .Build());
    }
}
