using System.Numerics;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public class HexClosestCenterTests
{
    [Theory]
    [InlineData(HexOrientation.PointyTop, 2)]
    [InlineData(HexOrientation.FlatTop, 2)]
    [InlineData(HexOrientation.PointyTop, 7)]
    [InlineData(HexOrientation.FlatTop, 7)]
    public void ClosestOnBoundedHexGridMatchesExactPhysicalCenters(HexOrientation orientation, long radiusRaw)
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(Fixed64.FromRaw(radiusRaw), Fixed64.One, orientation);
        Vector3d origin = new(-11, 0, 13);
        Vector3d max = origin + HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(6, 0, 8), metrics);
        using GridWorld world = new();
        Assert.True(world.TryAddGrid(new GridConfiguration(origin, max,
            topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics), out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        foreach (long x in new long[] { -99, -25, 0, 1, 9, 25, 39, 51, 83, 173 })
            foreach (long z in new long[] { -52, -13, 0, 3, 12, 27, 53, 79, 163 })
            {
                Vector3d point = origin + new Vector3d(Fixed64.FromRaw(x), Fixed64.Zero, Fixed64.FromRaw(z));
                Assert.True(grid.TryGetClosestVoxel(point, out Voxel actual));
                BigInteger best = DistanceSquared(point, actual.WorldPosition);
                for (int q = 0; q < grid.Width; q++)
                    for (int r = 0; r < grid.Length; r++)
                    {
                        Vector3d other = grid.GetWorldPosition(new VoxelIndex(q, 0, r));
                        Assert.True(best <= DistanceSquared(point, other),
                            $"Query offset ({x}, {z}) returned {actual.Index} with a closer center at ({q}, 0, {r}).");
                    }
            }
    }

    private static BigInteger DistanceSquared(Vector3d point, Vector3d center)
    {
        BigInteger dx = (BigInteger)point.X.m_rawValue - center.X.m_rawValue;
        BigInteger dz = (BigInteger)point.Z.m_rawValue - center.Z.m_rawValue;
        return dx * dx + dz * dz;
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop, 1)]
    [InlineData(HexOrientation.FlatTop, -1)]
    public void LongSlantedEdgeResolvesNearestCenterWithoutMaterializingTheGrid(HexOrientation orientation, int side)
    {
        const int lastRow = 2_000_000_000;
        const int middle = 1_250_000_000;
        const long normalOffset = 1_000_000_000_000_000_000;
        bool flat = orientation == HexOrientation.FlatTop;
        VoxelIndex Cell(int row) => flat ? new VoxelIndex(row, 0, 0) : new VoxelIndex(0, 0, row);
        Vector3d Point(long along, long across) => flat
            ? new Vector3d(Fixed64.FromRaw(across), Fixed64.Zero, Fixed64.FromRaw(along))
            : new Vector3d(Fixed64.FromRaw(along), Fixed64.Zero, Fixed64.FromRaw(across));

        // Width and row step both quantize to three raw units. On this edge
        // every four rows advance by exactly (6,12), including at the rounded odd rows.
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(Fixed64.FromRaw(2), Fixed64.One, orientation);
        GridConfiguration input = new(Vector3d.Zero, Point(3L * lastRow / 2, 3L * lastRow),
            topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics);
        Assert.True(input.TryNormalize(out NormalizedGridConfiguration grid));
        Assert.Equal(lastRow + 1, grid.AddressCount);
        Vector3d query = Point(3L * middle / 2 - side * 2 * normalOffset,
            3L * middle + side * normalOffset + 1);
        VoxelIndex actual = grid.Topology.GetClosestVoxelIndex(Vector3d.Zero, grid.Width, 1, grid.Length, query);
        BigInteger distance = DistanceSquared(query, grid.Topology.GetWorldPosition(Vector3d.Zero, actual));
        for (int residue = 0; residue < 4; residue++)
        {
            Vector3d first = grid.Topology.GetWorldPosition(Vector3d.Zero, Cell(residue));
            Vector3d step = Point(6, 12);
            BigInteger dot = ((BigInteger)query.X.m_rawValue - first.X.m_rawValue) * step.X.m_rawValue
                + ((BigInteger)query.Z.m_rawValue - first.Z.m_rawValue) * step.Z.m_rawValue;
            int wholeSteps = (int)(dot / 180);
            for (int i = wholeSteps; i <= wholeSteps + 1; i++)
            {
                VoxelIndex candidate = Cell(residue + 4 * i);
                Assert.True(distance <= DistanceSquared(query, grid.Topology.GetWorldPosition(Vector3d.Zero, candidate)));
            }
        }
    }
}
