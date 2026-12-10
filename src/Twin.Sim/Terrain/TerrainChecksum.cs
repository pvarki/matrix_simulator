using System.Globalization;
using Twin.Sim.World;

namespace Twin.Sim.Terrain;

/// <summary>
/// A checksum of the terrain a simulation uses (backlog 0022), logged in <see cref="Events.RunStarted"/>. It is computed
/// from the grid and its values, not from the files the terrain came from, so the same terrain always gives the same
/// checksum, on every machine and in every process, and changing any of it gives another. FNV-1a 64 over the values in
/// a fixed order, little-endian; never <see cref="object.GetHashCode"/>.
/// </summary>
public static class TerrainChecksum
{
    private const ulong OffsetBasis = 14695981039346656037UL;
    private const ulong Prime = 1099511628211UL;

    /// <summary>
    /// The checksum as 16 lowercase hex digits. Covers a heightmap's grid size, cell size and heights, and a raster
    /// world's grid size, cell size, heights, terrain classes and cliffs.
    /// </summary>
    /// <exception cref="NotSupportedException">
    /// The terrain is of another kind: a new kind needs its own case here, so its checksum covers all its values.
    /// </exception>
    public static string Of(ITerrain terrain)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        var hash = new Fnv1a64();
        switch (terrain)
        {
            case HeightmapTerrain heightmap:
                hash.Add("heightmap");
                hash.Add(heightmap.NodesX);
                hash.Add(heightmap.NodesY);
                hash.Add(heightmap.CellSizeMeters);
                for (var j = 0; j < heightmap.NodesY; j++)
                {
                    for (var i = 0; i < heightmap.NodesX; i++)
                    {
                        hash.Add(heightmap.NodeHeight(i, j));
                    }
                }

                break;
            case RasterWorld raster:
                hash.Add("raster");
                hash.Add(raster.Columns);
                hash.Add(raster.Rows);
                hash.Add(raster.CellSize);
                for (var row = 0; row < raster.Rows; row++)
                {
                    for (var column = 0; column < raster.Columns; column++)
                    {
                        hash.Add((float)raster.HeightOfCell(column, row));
                        hash.Add((int)raster.ClassOfCell(column, row));
                    }
                }

                hash.Add(raster.Cliffs.Count);
                foreach (var cliff in raster.Cliffs)
                {
                    hash.Add(cliff.Count);
                    foreach (var point in cliff)
                    {
                        hash.Add(point.X);
                        hash.Add(point.Y);
                    }
                }

                break;
            default:
                throw new NotSupportedException($"No terrain checksum for {terrain.GetType().Name}; add a case to TerrainChecksum.Of.");
        }

        return hash.Value.ToString("x16", CultureInfo.InvariantCulture);
    }

    /// <summary>FNV-1a 64-bit over bytes; numbers are fed little-endian so the result does not depend on the machine.</summary>
    private struct Fnv1a64
    {
        private ulong _value;

        public Fnv1a64() => _value = OffsetBasis;

        public readonly ulong Value => _value;

        public void Add(string text)
        {
            Add(text.Length);
            foreach (var c in text)
            {
                AddBytes(c, 2);
            }
        }

        public void Add(int value) => AddBytes((uint)value, 4);

        public void Add(float value) => AddBytes((uint)BitConverter.SingleToInt32Bits(value), 4);

        public void Add(double value) => AddBytes((ulong)BitConverter.DoubleToInt64Bits(value), 8);

        private void AddBytes(ulong value, int count)
        {
            for (var i = 0; i < count; i++)
            {
                _value = (_value ^ (byte)(value >> (8 * i))) * Prime;
            }
        }
    }
}
