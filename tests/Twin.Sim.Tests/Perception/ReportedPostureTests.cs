using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Perception;
using Twin.Testing;

namespace Twin.Sim.Tests.Perception;

/// <summary>
/// A report tells no posture, but one about an enemy the agent observes leaves the contact observed, with the posture the
/// agent sees (backlog 0015 B3: a contact has a posture only while observed). The snapshot shows an observed contact with
/// the enemy's current posture anyway, so this is checked on the belief itself, which decisions read before the next
/// refresh. Written through <see cref="Perceive"/>, the writer of belief.
/// </summary>
public class ReportedPostureTests
{
    [Fact]
    public void A_report_about_an_enemy_the_agent_observes_keeps_the_posture_it_sees()
    {
        var sim = Scenario.ForSquad().WithTerrain(TestTerrain.Flat(200)).WithSquad(SpecSquad.Reference(), new Vec2(20, 20)).Build();
        var j1 = sim.Unit("j1");
        Perceive.Observed(j1, "red", new Vec2(100, 150), Posture.Prone, 5);

        Perceive.Reported(j1, "red", new Vec2(104, 150), 6);

        var contact = j1.Belief.ByEnemy["red"];
        Assert.Equal(ContactSource.Observed, contact.Source);
        Assert.Equal(new Vec2(104, 150), contact.Position);
        Assert.Equal(Posture.Prone, contact.Posture);
    }
}
