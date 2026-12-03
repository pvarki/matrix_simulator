using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// <see cref="FiringPositionRules.Default"/> equals the values of backlog 0005 the tests use (PR 24 review).
/// <see cref="SpecDefaultsTests.SquadDoctrine_defaults_equal_backlog_spec"/> cannot catch a changed default, because
/// <see cref="SpecSquad.Doctrine"/> carries <see cref="FiringPositionRules.Default"/> itself. Here the expected side is built
/// from the <see cref="SpecFiringPositions"/> constants, so the comparison has two independent sides.
/// </summary>
public class FiringPositionSpecDefaultsTests
{
    [Fact]
    public void FiringPositionRules_defaults_equal_backlog_spec() =>
        Assert.Equal(
            new FiringPositionRules(
                FighterSearchMeters: SpecFiringPositions.FighterSearchMeters,
                TeamLeaderSearchMeters: SpecFiringPositions.TeamLeaderSearchMeters,
                SquadLeaderSearchMeters: SpecFiringPositions.SquadLeaderSearchMeters,
                CoverWeight: SpecFiringPositions.CoverWeight,
                ConcealmentWeight: SpecFiringPositions.ConcealmentWeight,
                HeightWeightPerMeter: SpecFiringPositions.HeightWeightPerMeter,
                DistanceWeightPerMeter: SpecFiringPositions.DistanceWeightPerMeter,
                OpenGroundWeightPerMeter: SpecFiringPositions.OpenGroundWeightPerMeter,
                TeamStillFiring: SpecFiringPositions.TeamStillFiring,
                RetrySeconds: SpecFiringPositions.RetrySeconds,
                SuperiorityWindowSeconds: SpecFiringPositions.SuperiorityWindowSeconds,
                SuperiorityFactor: SpecFiringPositions.SuperiorityFactor),
            FiringPositionRules.Default);
}
