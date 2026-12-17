using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The advance rules' defaults equal backlog 0006's values (see <see cref="SpecDefaultsTests"/> for why). The scenario
/// tests pass <see cref="SpecAdvance.Rules"/>, which leaves several values at the simulation's defaults, so this states
/// every value itself. Kept apart from <see cref="SpecDefaultsTests"/>, whose file was locked when 0006 met it.
/// </summary>
public class AdvanceSpecDefaultsTests
{
    /// <summary>
    /// Backlog 0006's values table gives <c>SearchGridMeters</c> 4 m and <c>RetrySeconds</c> 5 s; no test uses them, so
    /// the Spec holders do not state them, and they are written here.
    /// </summary>
    [Fact]
    public void AdvanceRules_defaults_equal_backlog_spec() =>
        Assert.Equal(
            new AdvanceRules(
                BoundMinAheadMeters: SpecAdvance.BoundMinAheadMeters,
                BoundMaxMeters: SpecAdvance.BoundMaxMeters,
                InLineDepthMeters: SpecAdvance.InLineDepthMeters,
                ObjectiveRadiusMeters: SpecAdvance.ObjectiveRadiusMeters,
                AssaultDistanceMeters: SpecAdvance.AssaultDistanceMeters,
                SearchGridMeters: 4,
                RetrySeconds: 5,
                NearRouteFraction: SpecAdvance.NearRouteFraction,
                NearRouteMaxMeters: SpecAdvance.NearRouteMaxMeters,
                OutOfContactSeconds: SpecBreakContact.OutOfContactSeconds,
                SameEnemyDegrees: SpecBreakContact.SameEnemyDegrees,
                ExposedShare: SpecAdvance.ExposedShare,
                ExposedWayWeightPerMeter: SpecAdvance.ExposedWayWeightPerMeter,
                OpenWayWeightPerMeter: SpecAdvance.OpenWayWeightPerMeter,
                DetourMaxMeters: SpecAdvance.DetourMaxMeters,
                RushMinSeconds: SpecAdvance.RushMinSeconds,
                RushMaxSeconds: SpecAdvance.RushMaxSeconds,
                RushSpeedFactor: SpecAdvance.RushSpeedFactor),
            AdvanceRules.Default);
}
