using System;
using System.Linq;
using FixedMathSharp;
using FixedMathSharp.Geometry;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using GridForge.Utility;
using SwiftCollections;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public class HexBoundsCoverageTests
{
    [Theory]
    [InlineData(HexOrientation.PointyTop, GridStorageKind.Dense)]
    [InlineData(HexOrientation.PointyTop, GridStorageKind.Sparse)]
    [InlineData(HexOrientation.FlatTop, GridStorageKind.Dense)]
    [InlineData(HexOrientation.FlatTop, GridStorageKind.Sparse)]
    public void Bounds_MatchPhysicalCentersInAddressOrder(HexOrientation orientation, GridStorageKind storage)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Fixed64 unit = Fixed64.MinIncrement;
        Vector3d origin = new Vector3d(-Fixed64.One + unit, -Fixed64.One, Fixed64.One + unit);
        // A width of five raw units puts the first and third half columns
        // on opposite half-even ties. The translated origin has odd parity.
        Fixed64 radius = Fixed64.FromRaw(3);
        var metrics = GridTopologyMetrics.Hex(radius, Fixed64.One, orientation);
        Vector3d end = origin + HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(4, 2, 5), metrics);
        var config = new GridConfiguration(origin, end, topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics,
            layout: new GridLayout(new GridDimensions(2), storage, sparseBlockSize: storage == GridStorageKind.Sparse ? 2 : null));
        var addresses = (from q in Enumerable.Range(0, 5)
                         from y in Enumerable.Range(0, 3)
                         from r in Enumerable.Range(0, 6)
                         where q != 2 && (q + y + r) % 3 != 0
                         select new VoxelIndex(q, y, r)).ToArray();
        ushort slot;
        if (storage == GridStorageKind.Dense)
            Assert.True(world.TryAddGrid(config, out slot));
        else
            Assert.True(world.TryAddGrid(config, addresses, out slot));

        VoxelGrid grid = world.ActiveGrids[slot];
        Voxel[] physical = grid.EnumerateVoxels().OrderBy(v => v.Index).ToArray();
        var results = new SwiftList<Voxel>();
        var scratch = new GridTraceScratch();
        void Check(Vector3d point)
        {
            // Inside this grid a non-integral layer coordinate selects both
            // neighboring centers. A query outside the vertical span is empty.
            var expected = physical.Where(v =>
                point.Y >= origin.Y && point.Y <= end.Y &&
                FixedMath.Abs(v.WorldPosition.Y - point.Y) < Fixed64.One &&
                FixedMath.Abs(v.WorldPosition.X - point.X) <= radius &&
                FixedMath.Abs(v.WorldPosition.Z - point.Z) <= radius).Select(v => v.WorldIndex).ToArray();
            GridTracer.Resident.GetCoveredVoxelsInto(world, point, point, results, scratch);
            Assert.Equal(expected, results.Select(v => v.WorldIndex));
            GridTracer.GetCoveredVoxelsInto(world, point, point, results, scratch);
            Assert.Equal(expected, results.Select(v => v.WorldIndex));
            bool found = GridTracer.Resident.TryGetDenseHexCoverage(grid, point, point, out var coverage);
            Assert.Equal(storage == GridStorageKind.Dense && expected.Length != 0, found);
            if (storage == GridStorageKind.Dense)
            {
                Assert.Equal(expected.Select(v => v.VoxelIndex), Enumerate(coverage));
                Assert.Equal(expected, physical.Where(v => coverage.Contains(v.Index)).Select(v => v.WorldIndex));
            }
        }

        foreach (Voxel voxel in physical)
        {
            foreach (Vector3d axis in new[] { Vector3d.Right, Vector3d.Forward })
            {
                Vector3d face = voxel.WorldPosition + axis * radius;
                Check(face);
                Check(face + axis * unit);
                Check(face - axis * unit);
            }
        }

        Check(origin - Vector3d.Up * unit);
        Check(end + Vector3d.Up * unit);
        Check(origin + Vector3d.Up * unit);
        Assert.Equal(physical, GridTracer.Resident.GetCoveredVoxels(world, end, origin).SelectMany(g => g.Voxels));
        Assert.Equal(physical, GridTracer.GetCoveredVoxels(world, end, origin).SelectMany(g => g.Voxels));
    }

    [Fact]
    public void DenseHexCoverage_FilterPreservesAlternatingRowsAndOutwardLayerSelection()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var metrics = GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, HexOrientation.FlatTop);
        Vector3d end = HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(4, 2, 4), metrics);
        var config = new GridConfiguration(Vector3d.Zero, end, topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics);
        Assert.True(world.TryAddGrid(config, out var slot));
        VoxelGrid grid = world.ActiveGrids[slot];

        // At half column 3 only Q=1 and Q=3 have a center. Y=1 is reached
        // by outward rounding even though the padded query lies below it.
        Vector3d first = HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(1, 1, 1), metrics);
        var clip = FixedBoundBox.FromMinMax(new Vector3d(Fixed64.Zero, Fixed64.One, first.Z), new Vector3d(end.X, Fixed64.One, first.Z));
        var min = new Vector3d(Fixed64.Zero, Fixed64.Zero, first.Z);
        var max = new Vector3d(end.X, Fixed64.Zero, first.Z);
        Assert.True(GridTracer.Resident.TryGetDenseHexCoverage(grid, min, max, out var range, Fixed64.Half, clip));
        Assert.Equal(new[] { new VoxelIndex(1, 1, 1), new VoxelIndex(3, 1, 0) }, Enumerate(range));
        Assert.False(range.TryGetRow(2, out int low, out int high));
        Assert.Equal((0, 0), (low, high));
        Assert.False(range.Contains(new VoxelIndex(-1, 1, 1)));
        Assert.False(range.Contains(new VoxelIndex(1, 0, 1)));
        Assert.False(range.Contains(new VoxelIndex(1, 2, 1)));
        Assert.False(range.Contains(new VoxelIndex(1, 1, 0)));
        Assert.False(range.Contains(new VoxelIndex(1, 1, 2)));

        var between = new Vector3d(first.X, Fixed64.Half, first.Z);
        AssertEmpty(Vector3d.Zero, end, between);
        AssertEmpty(Vector3d.Zero, end, first + Vector3d.Forward * Fixed64.MinIncrement);
        AssertEmpty(Vector3d.Zero, end, end + Vector3d.One);
        AssertEmpty(Vector3d.Zero, Vector3d.Zero, new Vector3d(end.X, Fixed64.Zero, Fixed64.Zero));
        AssertEmpty(Vector3d.Zero, Vector3d.Zero, new Vector3d(Fixed64.Zero, Fixed64.Zero, end.Z));

        void AssertEmpty(Vector3d from, Vector3d to, Vector3d center)
        {
            var filter = FixedBoundBox.FromMinMax(center, center);
            Assert.False(GridTracer.Resident.TryGetDenseHexCoverage(grid, from, to, out var empty, centerBounds: filter));
            Assert.Empty(Enumerate(empty));
            Assert.False(empty.Contains(default));
        }
    }

    private static System.Collections.Generic.IEnumerable<VoxelIndex> Enumerate(HexCoverageRange range)
    {
        for (int q = range.FirstQ; q <= range.LastQ; q++)
            if (range.TryGetRow(q, out int first, out int last))
                for (int layer = range.FirstLayer; layer <= range.LastLayer; layer++)
                    for (int r = first; r <= last; r++)
                        yield return new VoxelIndex(q, layer, r);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void SparseBounds_CrossMoreThanInt32HalfColumns(HexOrientation orientation)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var metrics = GridTopologyMetrics.Hex(Fixed64.FromRaw(3), Fixed64.One, orientation);
        VoxelIndex last = orientation == HexOrientation.PointyTop
            ? new VoxelIndex(1_200_000_000, 0, 0)
            : new VoxelIndex(0, 0, 1_200_000_000);
        Vector3d end = HexCoordinateUtility.AxialToWorldOffset(last, metrics);
        var config = new GridConfiguration(Vector3d.Zero, end, topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics,
            layout: new GridLayout(new GridDimensions(16), GridStorageKind.Sparse, sparseBlockSize: 16));
        Assert.True(world.TryAddGrid(config, new[] { last }, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        var results = new SwiftList<Voxel>();
        var scratch = new GridTraceScratch();
        GridTracer.Resident.GetCoveredVoxelsInto(world, end, end, results, scratch);
        Assert.Equal(last, Assert.Single(results).Index);
        GridTracer.Resident.GetCoveredVoxelsInto(world, Vector3d.Zero, end, results, scratch);
        Assert.Equal(last, Assert.Single(results).Index);
        Assert.True(grid.TryRemoveVoxel(last));
        GridTracer.Resident.GetCoveredVoxelsInto(world, Vector3d.Zero, end, results, scratch);
        Assert.Empty(results);
    }

    [Fact]
    public void ResidentBounds_ObserveSparseEditsAndStopAtGridReplacement()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var metrics = GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, HexOrientation.PointyTop);
        Vector3d end = HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(3, 2, 3), metrics);
        var config = new GridConfiguration(Vector3d.Zero, end, topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics,
            layout: new GridLayout(new GridDimensions(2), GridStorageKind.Sparse, sparseBlockSize: 2));
        var next = new VoxelIndex(0, 1, 0);
        var added = new VoxelIndex(0, 2, 1);
        var initial = new[] { new VoxelIndex(0, 0, 3), next, new VoxelIndex(3, 1, 1) };
        Assert.True(world.TryAddGrid(config, initial, out ushort slot));
        var results = new SwiftList<Voxel>();
        var scratch = new GridTraceScratch();
        GridTracer.Resident.GetCoveredVoxelsInto(world, Vector3d.Zero, end, results, scratch);
        Assert.Equal(initial, results.Select(v => v.Index));

        var edits = new EditingList(() =>
        {
            Assert.True(world.ActiveGrids[slot].TryRemoveVoxel(next));
            Assert.True(world.ActiveGrids[slot].TryAddVoxel(added, out _));
        });
        GridTracer.Resident.GetCoveredVoxelsInto(world, Vector3d.Zero, end, edits, scratch);
        Assert.Equal(new[] { initial[0], added, initial[2] }, edits.Select(v => v.Index));
        GridTracer.Resident.GetCoveredVoxelsInto(world, Vector3d.Zero, end, results, scratch);
        Assert.Equal(edits.ToArray(), results.ToArray());

        var replace = new EditingList(() =>
        {
            Assert.True(world.TryRemoveGrid(slot));
            Assert.True(world.TryAddGrid(config, initial, out _));
        });
        GridTracer.Resident.GetCoveredVoxelsInto(world, Vector3d.Zero, end, replace, scratch);
        Assert.Single(replace);
    }

    private sealed class EditingList(Action onFirst) : SwiftList<Voxel>
    {
        public override void Add(Voxel item)
        {
            base.Add(item);
            if (Count == 1)
                onFirst();
        }
    }
}
