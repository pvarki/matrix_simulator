using Twin.Sim.Geometry;
using Twin.Sim.Terrain;
using Twin.Sim.World;

namespace Twin.Sim.Tests.Terrain;

/// <summary>
/// The terrain checksum that <see cref="Events.RunStarted"/> carries (backlog 0022): computed from the terrain the
/// simulation actually uses (its grid and values, not the files it came from), so the same terrain always gives the
/// same checksum and any change to it gives another. 16 lowercase hex digits (a 64-bit stable hash, never
/// <c>GetHashCode</c>, which differs between processes).
/// </summary>
public class TerrainChecksumTests
{
    private static HeightmapTerrain Heightmap(double cellSize = 5, double cornerHeight = 0) =>
        new(3, 3, cellSize, [cornerHeight, 1, 2, 3, 4, 5, 6, 7, 8]);

    private static RasterWorld Raster(
        float cornerHeight = 0, TerrainClass cornerClass = TerrainClass.Open, IReadOnlyList<IReadOnlyList<Vec2>>? cliffs = null) =>
        new(2, 2, 2, [cornerHeight, 1, 2, 3], [cornerClass, TerrainClass.Open, TerrainClass.Forest, TerrainClass.Open], cliffs ?? []);

    [Fact]
    public void The_checksum_is_16_lowercase_hex_digits()
    {
        Assert.Matches("^[0-9a-f]{16}$", TerrainChecksum.Of(Heightmap()));
        Assert.Matches("^[0-9a-f]{16}$", TerrainChecksum.Of(Raster()));
    }

    [Fact]
    public void Two_terrains_built_alike_have_the_same_checksum()
    {
        Assert.Equal(TerrainChecksum.Of(Heightmap()), TerrainChecksum.Of(Heightmap()));
        Assert.Equal(TerrainChecksum.Of(Raster()), TerrainChecksum.Of(Raster()));
    }

    [Fact]
    public void Changing_one_height_changes_the_checksum()
    {
        Assert.NotEqual(TerrainChecksum.Of(Heightmap()), TerrainChecksum.Of(Heightmap(cornerHeight: 0.5)));
        Assert.NotEqual(TerrainChecksum.Of(Raster()), TerrainChecksum.Of(Raster(cornerHeight: 0.5f)));
    }

    [Fact]
    public void Changing_the_cell_size_changes_the_checksum()
    {
        Assert.NotEqual(TerrainChecksum.Of(Heightmap()), TerrainChecksum.Of(Heightmap(cellSize: 2)));
    }

    [Fact]
    public void Changing_one_terrain_class_changes_the_checksum()
    {
        Assert.NotEqual(TerrainChecksum.Of(Raster()), TerrainChecksum.Of(Raster(cornerClass: TerrainClass.Water)));
    }

    [Fact]
    public void Adding_a_cliff_changes_the_checksum()
    {
        IReadOnlyList<IReadOnlyList<Vec2>> cliff = [[new Vec2(0.5, 0.5), new Vec2(3.5, 0.5)]];

        Assert.NotEqual(TerrainChecksum.Of(Raster()), TerrainChecksum.Of(Raster(cliffs: cliff)));
    }
}
