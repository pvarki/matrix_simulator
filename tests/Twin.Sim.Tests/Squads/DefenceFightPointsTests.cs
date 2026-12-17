using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Squads;

/// <summary>
/// The point arithmetic of a defending squad's fight (backlog 0023, criteria 1-4).
/// <para>
/// The retreat limit (attack to defence points) runs linearly through the decided points 1.5, 3, 5 and 10 at 50, 100,
/// 200 and 300 m, stays 1.5 below 50 m and is infinite beyond 300 m. An enemy's attack points grow with closeness, forest
/// and height; a defender's defence points grow with forest, height and a remembered position. The squad withdraws when
/// the attack points of the enemies within some distance pass the defence points times that distance's limit.
/// </para>
/// </summary>
public class DefenceFightPointsTests
{
    private const double Tolerance = 1e-9;

    private static DefenceFightRules Rules => SpecDefenceFight.Rules;

    /// <summary>The attack points of one enemy in the open, level with the defenders.</summary>
    private static double OpenLevelAttack(double distanceMeters) =>
        DefenceFightPoints.AttackPoints(Rules, distanceMeters, inForest: false, heightAboveDefendersMeters: 0);

    /// <summary>The defence points of one defender in the open, level with the enemies, not in a remembered position.</summary>
    private static double PlainDefence() =>
        DefenceFightPoints.DefencePoints(Rules, inForest: false, heightAboveEnemiesMeters: 0, inRememberedPosition: false);

    private static EnemyPoints[] Many(int count, double distanceMeters, double attackPoints) =>
        Enumerable.Repeat(new EnemyPoints(distanceMeters, attackPoints), count).ToArray();

    // ---- Criterion 1: the retreat limit ----

    /// <summary>0023 criterion 1: the limit passes exactly through the four points the developer decided.</summary>
    [Theory]
    [InlineData(50, 1.5)]
    [InlineData(100, 3)]
    [InlineData(200, 5)]
    [InlineData(300, 10)]
    public void Retreat_limit_is_the_decided_ratio_at_each_decided_distance(double distanceMeters, double expected)
    {
        Assert.Equal(expected, DefenceFightPoints.RetreatLimit(Rules, distanceMeters), Tolerance);
    }

    /// <summary>0023 criterion 1: between 50 and 100 m the limit is linear, not stepped: 75 m lies half way.</summary>
    [Fact]
    public void Retreat_limit_at_75_meters_lies_half_way_between_its_neighbours()
    {
        Assert.Equal(2.25, DefenceFightPoints.RetreatLimit(Rules, 75), Tolerance);
    }

    /// <summary>0023 criterion 1: between 100 and 200 m the limit is linear, not stepped: 150 m lies half way.</summary>
    [Fact]
    public void Retreat_limit_at_150_meters_lies_half_way_between_its_neighbours()
    {
        Assert.Equal(4, DefenceFightPoints.RetreatLimit(Rules, 150), Tolerance);
    }

    /// <summary>0023 criterion 1: between 200 and 300 m the limit is linear, not stepped: 250 m lies half way.</summary>
    [Fact]
    public void Retreat_limit_at_250_meters_lies_half_way_between_its_neighbours()
    {
        Assert.Equal(7.5, DefenceFightPoints.RetreatLimit(Rules, 250), Tolerance);
    }

    /// <summary>
    /// 0023 criterion 1: the limit is smooth, not a staircase: from 50 to 300 m every metre further raises it, and no
    /// decided point is a jump.
    /// </summary>
    [Fact]
    public void Retreat_limit_rises_with_every_metre_from_50_to_300_meters_without_jumps()
    {
        for (var d = 50; d < 300; d++)
        {
            var here = DefenceFightPoints.RetreatLimit(Rules, d);
            var next = DefenceFightPoints.RetreatLimit(Rules, d + 1);
            Assert.True(next > here, $"limit at {d + 1} m ({next}) is not above the limit at {d} m ({here})");
        }

        foreach (var point in SpecDefenceFight.RetreatLimits)
        {
            var below = DefenceFightPoints.RetreatLimit(Rules, point.DistanceMeters - 0.001);
            var above = DefenceFightPoints.RetreatLimit(Rules, Math.Min(point.DistanceMeters + 0.001, 300));
            Assert.True(Math.Abs(above - below) < 0.01, $"limit jumps at {point.DistanceMeters} m: {below} to {above}");
        }
    }

    /// <summary>0023 criterion 1: closer than 50 m the limit stays at the first decided ratio, 1.5.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(49)]
    public void Retreat_limit_below_50_meters_is_the_first_ratio(double distanceMeters)
    {
        Assert.Equal(1.5, DefenceFightPoints.RetreatLimit(Rules, distanceMeters), Tolerance);
    }

    /// <summary>0023 criterion 1: beyond 300 m there is no limit: the squad never withdraws on its own.</summary>
    [Theory]
    [InlineData(300.5)]
    [InlineData(301)]
    [InlineData(1000)]
    public void Retreat_limit_beyond_300_meters_is_infinite(double distanceMeters)
    {
        Assert.Equal(double.PositiveInfinity, DefenceFightPoints.RetreatLimit(Rules, distanceMeters));
    }

    // ---- Criterion 2: attack points ----

    /// <summary>0023 criterion 2: a closer enemy scores more attack points than a farther one.</summary>
    [Fact]
    public void A_closer_enemy_scores_more_attack_points()
    {
        Assert.True(OpenLevelAttack(50) > OpenLevelAttack(250));
    }

    /// <summary>
    /// 0023 criterion 2: the closeness factor is <see cref="SpecDefenceFight.CloseFactorAtZero"/> at 0 m and falls
    /// linearly to 1 at <see cref="SpecDefenceFight.CloseRangeMeters"/>.
    /// </summary>
    [Fact]
    public void Closeness_falls_linearly_from_its_factor_at_zero_to_one_at_close_range()
    {
        var halfWay = Rules.CloseRangeMeters / 2;

        Assert.Equal(Rules.CloseFactorAtZero * Rules.OpenFactor, OpenLevelAttack(0), Tolerance);
        Assert.Equal((Rules.CloseFactorAtZero + 1) / 2 * Rules.OpenFactor, OpenLevelAttack(halfWay), Tolerance);
        Assert.Equal(Rules.OpenFactor, OpenLevelAttack(Rules.CloseRangeMeters), Tolerance);
    }

    /// <summary>0023 criterion 2: beyond close range an enemy scores the same as at close range: closeness adds nothing.</summary>
    [Fact]
    public void Beyond_close_range_closeness_adds_nothing()
    {
        Assert.Equal(OpenLevelAttack(Rules.CloseRangeMeters), OpenLevelAttack(Rules.CloseRangeMeters * 3), Tolerance);
    }

    /// <summary>0023 criterion 2: an enemy in forest scores the forest factor over the open factor times one in the open.</summary>
    [Fact]
    public void An_enemy_in_forest_scores_more_attack_points_than_one_in_the_open()
    {
        var open = DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: 0);
        var forest = DefenceFightPoints.AttackPoints(Rules, 100, inForest: true, heightAboveDefendersMeters: 0);

        Assert.True(forest > open);
        Assert.Equal(open * Rules.ForestFactor / Rules.OpenFactor, forest, Tolerance);
    }

    /// <summary>0023 criterion 2: an enemy 10 m above the defenders scores the height bonus more than one level with them.</summary>
    [Fact]
    public void An_enemy_higher_than_the_defenders_scores_more_attack_points()
    {
        var level = DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: 0);
        var higher = DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: 10);

        Assert.True(higher > level);
        Assert.Equal(level * (1 + Rules.HeightBonusPer10Meters), higher, Tolerance);
    }

    /// <summary>0023 criterion 2: an enemy below the defenders scores fewer attack points than one level with them.</summary>
    [Fact]
    public void An_enemy_lower_than_the_defenders_scores_fewer_attack_points()
    {
        var level = DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: 0);
        var lower = DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: -10);

        Assert.Equal(level * (1 - Rules.HeightBonusPer10Meters), lower, Tolerance);
    }

    /// <summary>
    /// 0023 criterion 2: height counts continuously, not in 10 m steps: an enemy 5 m above the defenders scores half the
    /// height bonus more than one level with them.
    /// </summary>
    [Fact]
    public void An_enemy_5_meters_higher_scores_half_the_height_bonus_more()
    {
        var level = DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: 0);
        var higher = DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: 5);

        Assert.Equal(level * (1 + (Rules.HeightBonusPer10Meters / 2)), higher, Tolerance);
    }

    /// <summary>
    /// 0023 criterion 2: height counts continuously below the defenders too: an enemy 5 m below them scores half the height
    /// bonus less than one level with them, not a full step less and not the same.
    /// </summary>
    [Fact]
    public void An_enemy_5_meters_lower_scores_half_the_height_bonus_less()
    {
        var level = DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: 0);
        var lower = DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: -5);

        Assert.Equal(level * (1 - (Rules.HeightBonusPer10Meters / 2)), lower, Tolerance);
    }

    /// <summary>0023 criterion 2: the height factor is clamped: far above or far below, more height changes nothing.</summary>
    [Fact]
    public void The_attack_height_factor_is_clamped_at_both_ends()
    {
        var level = DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: 0);

        Assert.Equal(level * Rules.HeightFactorMax,
            DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: 200), Tolerance);
        Assert.Equal(level * Rules.HeightFactorMax,
            DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: 400), Tolerance);
        Assert.Equal(level * Rules.HeightFactorMin,
            DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: -200), Tolerance);
        Assert.Equal(level * Rules.HeightFactorMin,
            DefenceFightPoints.AttackPoints(Rules, 100, inForest: false, heightAboveDefendersMeters: -400), Tolerance);
    }

    /// <summary>
    /// 0023 criterion 2: enemies' points add up: two enemies at the same distance, each alone below the limit, make the
    /// squad withdraw together, and the check carries the sum of both.
    /// </summary>
    [Fact]
    public void Two_enemies_together_pass_the_limit_that_each_alone_does_not()
    {
        const double defence = 1;
        var limit = DefenceFightPoints.RetreatLimit(Rules, 100);
        var each = limit * defence * 0.6;

        Assert.Null(DefenceFightPoints.Withdraws(Rules, [new EnemyPoints(100, each)], defence));

        var check = DefenceFightPoints.Withdraws(Rules, Many(2, 100, each), defence);

        Assert.NotNull(check);
        Assert.Equal(2 * each, check.AttackPoints, Tolerance);
    }

    // ---- Criterion 3: defence points ----

    /// <summary>0023 criterion 3: a defender in forest scores the forest factor over the open factor times one in the open.</summary>
    [Fact]
    public void A_defender_in_forest_scores_more_defence_points_than_one_in_the_open()
    {
        var forest = DefenceFightPoints.DefencePoints(Rules, inForest: true, heightAboveEnemiesMeters: 0, inRememberedPosition: false);

        Assert.True(forest > PlainDefence());
        Assert.Equal(PlainDefence() * Rules.ForestFactor / Rules.OpenFactor, forest, Tolerance);
    }

    /// <summary>0023 criterion 3: a defender 10 m above the enemies scores the height bonus more than one level with them.</summary>
    [Fact]
    public void A_defender_higher_than_the_enemies_scores_more_defence_points()
    {
        var higher = DefenceFightPoints.DefencePoints(Rules, inForest: false, heightAboveEnemiesMeters: 10, inRememberedPosition: false);

        Assert.True(higher > PlainDefence());
        Assert.Equal(PlainDefence() * (1 + Rules.HeightBonusPer10Meters), higher, Tolerance);
    }

    /// <summary>
    /// 0023 criterion 3: the defender's height counts continuously: 5 m above the enemies scores half the height bonus
    /// more than level with them.
    /// </summary>
    [Fact]
    public void A_defender_5_meters_higher_scores_half_the_height_bonus_more()
    {
        var higher = DefenceFightPoints.DefencePoints(Rules, inForest: false, heightAboveEnemiesMeters: 5, inRememberedPosition: false);

        Assert.Equal(PlainDefence() * (1 + (Rules.HeightBonusPer10Meters / 2)), higher, Tolerance);
    }

    /// <summary>
    /// 0023 criterion 3: the defender's height counts continuously below the enemies too: 5 m below them scores half the
    /// height bonus less than level with them.
    /// </summary>
    [Fact]
    public void A_defender_5_meters_lower_scores_half_the_height_bonus_less()
    {
        var lower = DefenceFightPoints.DefencePoints(Rules, inForest: false, heightAboveEnemiesMeters: -5, inRememberedPosition: false);

        Assert.Equal(PlainDefence() * (1 - (Rules.HeightBonusPer10Meters / 2)), lower, Tolerance);
    }

    /// <summary>0023 criterion 3: the defender's height factor is clamped like the enemy's.</summary>
    [Fact]
    public void The_defence_height_factor_is_clamped_at_both_ends()
    {
        Assert.Equal(PlainDefence() * Rules.HeightFactorMax,
            DefenceFightPoints.DefencePoints(Rules, inForest: false, heightAboveEnemiesMeters: 400, inRememberedPosition: false), Tolerance);
        Assert.Equal(PlainDefence() * Rules.HeightFactorMin,
            DefenceFightPoints.DefencePoints(Rules, inForest: false, heightAboveEnemiesMeters: -400, inRememberedPosition: false), Tolerance);
    }

    /// <summary>0023 criterion 3: a defender in a remembered position it holds scores the remembered-position factor more.</summary>
    [Fact]
    public void A_defender_in_a_remembered_position_scores_more_defence_points()
    {
        var remembered = DefenceFightPoints.DefencePoints(Rules, inForest: false, heightAboveEnemiesMeters: 0, inRememberedPosition: true);

        Assert.True(remembered > PlainDefence());
        Assert.Equal(PlainDefence() * Rules.RememberedPositionFactor, remembered, Tolerance);
    }

    /// <summary>0023 criterion 3: the terms multiply: forest, height and a remembered position together.</summary>
    [Fact]
    public void Defence_terms_multiply()
    {
        var all = DefenceFightPoints.DefencePoints(Rules, inForest: true, heightAboveEnemiesMeters: 10, inRememberedPosition: true);

        Assert.Equal(
            PlainDefence() * Rules.ForestFactor / Rules.OpenFactor * (1 + Rules.HeightBonusPer10Meters) * Rules.RememberedPositionFactor,
            all,
            Tolerance);
    }

    // ---- Criterion 4: the withdrawal check ----

    /// <summary>0023 criterion 4: no enemies, no withdrawal.</summary>
    [Fact]
    public void No_enemies_never_make_the_squad_withdraw()
    {
        Assert.Null(DefenceFightPoints.Withdraws(Rules, [], defencePoints: 1));
    }

    /// <summary>0023 criterion 4: attack points just under the defence points times the limit: no withdrawal.</summary>
    [Fact]
    public void Attack_points_below_the_limit_give_no_withdrawal()
    {
        const double defence = 4;
        var limit = DefenceFightPoints.RetreatLimit(Rules, 100);

        Assert.Null(DefenceFightPoints.Withdraws(Rules, [new EnemyPoints(100, defence * limit * 0.99)], defence));
    }

    /// <summary>0023 criterion 4: the limit must be passed, not just reached: equal points give no withdrawal.</summary>
    [Fact]
    public void Attack_points_exactly_at_the_limit_give_no_withdrawal()
    {
        // 3 : 1 at 100 m; two enemies of 1.5 make exactly 3 against 1.
        Assert.Null(DefenceFightPoints.Withdraws(Rules, Many(2, 100, 1.5), defencePoints: 1));
    }

    /// <summary>0023 criterion 4: attack points just over the defence points times the limit: the squad withdraws.</summary>
    [Fact]
    public void Attack_points_above_the_limit_make_the_squad_withdraw()
    {
        const double defence = 4;
        var limit = DefenceFightPoints.RetreatLimit(Rules, 100);

        Assert.NotNull(DefenceFightPoints.Withdraws(Rules, [new EnemyPoints(100, defence * limit * 1.01)], defence));
    }

    /// <summary>0023 criterion 4: enemies beyond 300 m never make the squad withdraw, however many and strong.</summary>
    [Fact]
    public void Enemies_beyond_300_meters_never_make_the_squad_withdraw()
    {
        Assert.Null(DefenceFightPoints.Withdraws(Rules, Many(1000, 301, 100), defencePoints: 0.01));
    }

    /// <summary>
    /// 0023 criterion 4: an enemy at exactly 300 m still counts, against the limit 10 : 1: 10.5 points against 1 make the
    /// squad withdraw, and the check carries the distance 300 m and the limit 10.
    /// </summary>
    [Fact]
    public void An_enemy_at_exactly_300_meters_passing_10_to_1_makes_the_squad_withdraw()
    {
        var check = DefenceFightPoints.Withdraws(Rules, [new EnemyPoints(300, 10.5)], defencePoints: 1);

        Assert.NotNull(check);
        Assert.Equal(300, check.DistanceMeters, Tolerance);
        Assert.Equal(10, check.Limit, Tolerance);
    }

    /// <summary>0023 criterion 4: an enemy at exactly 300 m under 10 : 1 does not make the squad withdraw.</summary>
    [Fact]
    public void An_enemy_at_exactly_300_meters_under_10_to_1_does_not_make_the_squad_withdraw()
    {
        Assert.Null(DefenceFightPoints.Withdraws(Rules, [new EnemyPoints(300, 9.9)], defencePoints: 1));
    }

    /// <summary>
    /// 0023 criterion 4: a few enemies close is enough: one enemy at 50 m with a little more than 1.5 times the defence
    /// points makes the squad withdraw.
    /// </summary>
    [Fact]
    public void A_few_enemies_close_make_the_squad_withdraw()
    {
        var check = DefenceFightPoints.Withdraws(Rules, [new EnemyPoints(50, 1.6)], defencePoints: 1);

        Assert.NotNull(check);
        Assert.Equal(50, check.DistanceMeters, Tolerance);
    }

    /// <summary>
    /// 0023 criterion 4: the same attack points far away are not enough: one enemy with 1.6 points at 250 m stays under
    /// 7.5 : 1.
    /// </summary>
    [Fact]
    public void The_same_few_enemies_far_away_do_not_make_the_squad_withdraw()
    {
        Assert.Null(DefenceFightPoints.Withdraws(Rules, [new EnemyPoints(250, 1.6)], defencePoints: 1));
    }

    /// <summary>
    /// 0023 criterion 4: many enemies far away make the squad withdraw by their sum: ten enemies at 250 m, each far below
    /// 7.5 : 1, together pass it.
    /// </summary>
    [Fact]
    public void Many_enemies_far_away_make_the_squad_withdraw_by_their_sum()
    {
        Assert.Null(DefenceFightPoints.Withdraws(Rules, [new EnemyPoints(250, 0.8)], defencePoints: 1));

        var check = DefenceFightPoints.Withdraws(Rules, Many(10, 250, 0.8), defencePoints: 1);

        Assert.NotNull(check);
        Assert.Equal(8, check.AttackPoints, Tolerance);
    }

    /// <summary>
    /// 0023 criterion 4: the sum within a distance counts the nearer enemies too. One enemy at 50 m (1.4, under 1.5 : 1)
    /// and two at 100 m (0.9 each, 1.8 under 3 : 1) each stay under their own limit, but within 100 m they make 3.2 against
    /// 3 : 1.
    /// </summary>
    [Fact]
    public void Nearer_enemies_count_in_the_sum_at_every_farther_distance()
    {
        EnemyPoints[] enemies = [new(50, 1.4), new(100, 0.9), new(100, 0.9)];

        var check = DefenceFightPoints.Withdraws(Rules, enemies, defencePoints: 1);

        Assert.NotNull(check);
        Assert.Equal(100, check.DistanceMeters, Tolerance);
        Assert.Equal(3.2, check.AttackPoints, Tolerance);
    }

    /// <summary>
    /// 0023 criterion 4: an enemy beyond 300 m is not counted in a nearer sum: only enemies within the distance are.
    /// </summary>
    [Fact]
    public void Enemies_beyond_a_distance_are_not_counted_in_its_sum()
    {
        // At 100 m: 2.5 against 3 : 1 is under the limit. The 400 m enemy, strong as it is, must not be added.
        EnemyPoints[] enemies = [new(100, 2.5), new(400, 1000)];

        Assert.Null(DefenceFightPoints.Withdraws(Rules, enemies, defencePoints: 1));
    }

    /// <summary>
    /// 0023 criterion 4: the check carries what decided it: the attack points within the distance, the defence points,
    /// the distance and the limit at that distance.
    /// </summary>
    [Fact]
    public void The_check_carries_the_points_the_distance_and_the_limit_used()
    {
        EnemyPoints[] enemies = [new(150, 3), new(150, 3)];

        var check = DefenceFightPoints.Withdraws(Rules, enemies, defencePoints: 1.25);

        Assert.NotNull(check);
        Assert.Equal(6, check.AttackPoints, Tolerance);
        Assert.Equal(1.25, check.DefencePoints, Tolerance);
        Assert.Equal(150, check.DistanceMeters, Tolerance);
        Assert.Equal(4, check.Limit, Tolerance);
    }

    /// <summary>
    /// 0023 criterion 4: when more than one distance passes its limit, the check is the nearest one, whatever order the
    /// enemies come in.
    /// </summary>
    [Fact]
    public void The_check_is_the_nearest_distance_that_passes_its_limit()
    {
        // Within 50 m: 2 against 1.5 : 1. Within 200 m: 8 against 5 : 1. Both pass; the list is not sorted.
        EnemyPoints[] enemies = [new(200, 6), new(50, 2)];

        var check = DefenceFightPoints.Withdraws(Rules, enemies, defencePoints: 1);

        Assert.NotNull(check);
        Assert.Equal(50, check.DistanceMeters, Tolerance);
        Assert.Equal(1.5, check.Limit, Tolerance);
    }
}
