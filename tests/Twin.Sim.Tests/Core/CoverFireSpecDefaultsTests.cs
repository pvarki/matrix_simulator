using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The cover fire rules' defaults equal backlog 0016's values (see <see cref="SpecDefaultsTests"/> for why): the scenario
/// tests pass <see cref="SpecCoverFire.Rules"/>, while a demo that turns cover fire on takes
/// <see cref="CoverFireRules.Default"/>.
/// </summary>
public class CoverFireSpecDefaultsTests
{
    [Fact]
    public void CoverFireRules_defaults_equal_backlog_spec() =>
        Assert.Equal(SpecCoverFire.Rules, CoverFireRules.Default);
}
