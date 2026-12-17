using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Sim.Systems;
using Twin.Testing;

namespace Twin.Sim.Tests.Squads;

/// <summary>
/// The leader's choice of sectors when its teams differ in strength (backlog 0023, decided 2026-12-17 after the
/// implementation review): the switch penalty is charged per team, by the team's full strength, so a team that lost a
/// member is no cheaper to move than the others. Between assignments whose cost and penalty are level, the team nearest
/// the sector takes it.
/// </summary>
public class DefenceSectorChoiceTests
{
    private static DefenceFightRules Rules => SpecDefenceFight.Rules;

    private static DefenceFighting.KnownEnemy Enemy(DefenceSector sector) =>
        new("red", Vec2.Zero, sector, DistanceMeters: 150, AttackPoints: 1.6);

    /// <summary>
    /// Teams of 3, 2 and 3 in action (a member of the middle team is out of action), all of full strength 3, all on the
    /// front; one enemy in front and one on the right. The right team takes the right flank: the middle team is not sent
    /// there because it has fewer members left to move.
    /// </summary>
    [Fact]
    public void A_weakened_middle_team_is_not_sent_to_the_flank_in_place_of_the_team_nearest_it()
    {
        var chosen = DefenceFighting.Choose(
            Rules,
            [Enemy(DefenceSector.Front), Enemy(DefenceSector.Right)],
            members: [3, 2, 3],
            strength: [3, 3, 3],
            current: [DefenceSector.Front, DefenceSector.Front, DefenceSector.Front]);

        Assert.Equal([DefenceSector.Front, DefenceSector.Front, DefenceSector.Right], chosen);
    }
}
