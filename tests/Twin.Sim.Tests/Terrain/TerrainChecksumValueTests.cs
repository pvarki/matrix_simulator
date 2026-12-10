using Twin.Sim.Geometry;
using Twin.Sim.Terrain;
using Twin.Sim.World;

namespace Twin.Sim.Tests.Terrain;

/// <summary>
/// Pins the terrain checksum's actual values (backlog 0022), so logs from different code versions and machines stay
/// comparable: a change to how the checksum is computed (value types, order, encoding) fails here instead of making every
/// rerun look like a terrain change. The expected values were computed independently of the simulation's code (FNV-1a 64,
/// little-endian, in the order <see cref="TerrainChecksum"/> documents). Change them only on purpose.
/// </summary>
public class TerrainChecksumValueTests
{
    [Fact]
    public void A_fixed_heightmap_has_a_fixed_checksum()
    {
        var terrain = new HeightmapTerrain(3, 3, 5, [0, 1, 2, 3, 4, 5, 6, 7, 8]);

        Assert.Equal("8e868488f9b90d7a", TerrainChecksum.Of(terrain));
    }

    [Fact]
    public void A_fixed_raster_world_has_a_fixed_checksum()
    {
        var world = new RasterWorld(2, 2, 2, [0, 1, 2, 3], [TerrainClass.Open, TerrainClass.Open, TerrainClass.Forest, TerrainClass.Open], []);

        Assert.Equal("119ae2e7c987c3b6", TerrainChecksum.Of(world));
    }

    [Fact]
    public void A_fixed_raster_world_with_a_cliff_has_a_fixed_checksum()
    {
        var world = new RasterWorld(
            2, 2, 2, [0, 1, 2, 3], [TerrainClass.Open, TerrainClass.Open, TerrainClass.Forest, TerrainClass.Open],
            [[new Vec2(0.5, 0.5), new Vec2(3.5, 0.5)]]);

        Assert.Equal("af27df9b4fd81da4", TerrainChecksum.Of(world));
    }
}
