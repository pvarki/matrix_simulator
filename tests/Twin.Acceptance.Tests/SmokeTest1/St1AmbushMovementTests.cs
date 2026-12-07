using Twin.Sim.Command;
using Twin.Sim.Events;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Acceptance.Tests.SmokeTest1;

/// <summary>
/// SM15 (backlog 0004, S2e): the squad in <c>scenarios/st1-ambush</c> gets going and moves naturally on the real map. In
/// the demo before S2e, the leader stood for half of its first 150 s (33 s of it waiting for an answer to a member's
/// request to leave the forest at the very start) and the point team walked 2–3 times the distance it advanced.
/// "Until first contact" is until anyone first spots an enemy, or 180 s, whichever comes first.
/// </summary>
public class St1AmbushMovementTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(180);

    private static ScenarioRun Ambush() => ScenarioOnDisk.Load("st1-ambush").Start(LeaderAnswer.Grant);

    private static bool Contact(ScenarioRun sim) => sim.Events.OfType<EnemySpotted>().Any() || sim.TimeSeconds >= Limit.TotalSeconds;

    [Fact]
    public void SM15_the_leader_moves_off_within_five_seconds_of_the_order_and_keeps_going()
    {
        // Moving off by 5 s and walking on at its pace in the forest (the slowest ground on the way), it has walked at least
        // 5 s × 0.8 × 0.9 m/s = 3.6 m after 10 s. (Before S2e it took one step and then stood for 42 s.)
        var sim = Ambush();

        sim.RunFor(TimeSpan.FromSeconds(10));

        var walked = TestGeometry.Length(sim.Trail("rj"));
        var expected = 5 * SpecSquad.LeaderSpeedFactor * SpecV01.Infantry.ForestMps;
        Assert.True(walked >= expected, $"rj walked {walked:0.##} m in the first 10 s, expected at least {expected:0.##} m");
    }

    [Fact]
    public void SM15_until_first_contact_no_member_asks_to_cross_the_forest_edge()
    {
        var sim = Ambush();

        sim.RunUntil(Contact, Limit + TimeSpan.FromSeconds(1), "first contact");

        Assert.Empty(sim.Events.OfType<PermissionRequested>());
    }

    [Fact]
    public void SM15_until_first_contact_the_leader_waits_for_the_squad_at_most_a_tenth_of_the_time()
    {
        var sim = Ambush();
        var ticks = 0;
        var waiting = 0;

        sim.RunUntil(s =>
        {
            ticks++;
            waiting += s.Unit("rj").Activity == UnitActivity.WaitingForSquad ? 1 : 0;
            return Contact(s);
        }, Limit + TimeSpan.FromSeconds(1), "first contact");

        Assert.True(waiting <= 0.1 * ticks, $"rj waited for the squad {waiting} of {ticks} ticks before first contact");
    }

    [Fact]
    public void SM15_until_first_contact_no_member_walks_more_than_one_and_a_half_times_the_leaders_distance()
    {
        var sim = Ambush();

        sim.RunUntil(Contact, Limit + TimeSpan.FromSeconds(1), "first contact");

        var leader = TestGeometry.Length(sim.Trail("rj"));
        foreach (var id in sim.AbleFollowers("blue"))
        {
            var walked = TestGeometry.Length(sim.Trail(id));
            Assert.True(walked <= 1.5 * leader, $"{id} walked {walked:0.#} m while rj walked {leader:0.#} m");
        }
    }
}
