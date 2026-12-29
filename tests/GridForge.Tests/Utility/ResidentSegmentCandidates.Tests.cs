using System;
using System.Linq;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using GridForge.Utility;
using SwiftCollections;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public sealed class ResidentSegmentCandidatesTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClosedDiagonal_IncludesAllCornerTouchesAndExcludesSeparatedCells(bool reverse)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        // Anisotropic cells force the three corner crossings to agree in world space.
        var metrics = GridTopologyMetrics.Rectangular(Fixed64.One, Fixed64.Two, (Fixed64)3);
        GridWorldTestFactory.AddGrid(world, new GridConfiguration(Vector3d.Zero, new Vector3d(2, 4, 6),
            topologyMetrics: metrics));
        Vector3d start = new(0, 4, 0);
        Vector3d end = new(2, 0, 6);
        var voxels = new SwiftList<Voxel>();

        GridTracer.Resident.GetSegmentCandidatesInto(world, reverse ? end : start, reverse ? start : end, voxels, new());

        // At each of two corners the segment touches eight cells. They share the center cell.
        Assert.Equal(15, voxels.Count);
        var addresses = voxels.Select(v => v.Index).ToHashSet();
        for (int x = 0; x < 3; x++)
            for (int y = 0; y < 3; y++)
                for (int z = 0; z < 3; z++)
                {
                    int flippedY = 2 - y;
                    bool touched = Math.Max(x, Math.Max(flippedY, z)) - Math.Min(x, Math.Min(flippedY, z)) <= 1;
                    Assert.Equal(touched, addresses.Contains(new VoxelIndex(x, y, z)));
                }
    }

    [Fact]
    public void ClosedFace_EmitsBothResidentLayersOnlyAtContactAndLeavesSampledLineAlone()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var lower = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        var upper = GridWorldTestFactory.AddGrid(world, Vector3d.Forward, Vector3d.Forward);
        var voxels = new SwiftList<Voxel>();
        var scratch = new GridTraceScratch();
        Vector3d face = Vector3d.Forward * Fixed64.Half;
        Vector3d start = face - Vector3d.Right;

        GridTracer.Resident.TraceLineInto(world, start, face, voxels, scratch);
        Assert.Empty(voxels);
        GridTracer.Resident.GetSegmentCandidatesInto(world, start, face, voxels, scratch);
        Assert.Equal(new[] { lower.GridIndex, upper.GridIndex }, voxels.Select(v => v.GridIndex).Order());
        GridTracer.Resident.GetSegmentCandidatesInto(world, face, face, voxels, scratch);
        Assert.Equal(2, voxels.Count);

        Vector3d below = face - Vector3d.Forward * Fixed64.MinIncrement;
        GridTracer.Resident.GetSegmentCandidatesInto(world, below, below, voxels, scratch);
        Assert.Equal(lower.GridIndex, Assert.Single(voxels).GridIndex);
        Vector3d above = face + Vector3d.Forward * Fixed64.MinIncrement;
        GridTracer.Resident.GetSegmentCandidatesInto(world, above, above, voxels, scratch);
        Assert.Equal(upper.GridIndex, Assert.Single(voxels).GridIndex);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void OddRawCellEdge_UsesOutwardRoundedFacesAndRejectsOneRawFarther(int sign)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var metrics = GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3));
        GridWorldTestFactory.AddGrid(world, new GridConfiguration(Vector3d.Zero, Vector3d.Zero,
            topologyMetrics: metrics));
        var results = new SwiftList<Voxel>();
        var scratch = new GridTraceScratch();
        Vector3d face = new(Fixed64.Zero, Fixed64.FromRaw(2 * sign), Fixed64.Zero);
        GridTracer.Resident.GetSegmentCandidatesInto(world, face, face, results, scratch);
        Assert.Single(results);
        Vector3d beyond = new(Fixed64.Zero, Fixed64.FromRaw(3 * sign), Fixed64.Zero);
        GridTracer.Resident.GetSegmentCandidatesInto(world, beyond, beyond, results, scratch);
        Assert.Empty(results);
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(0, 1, 0)]
    [InlineData(0, 0, 1)]
    public void AxialSegment_UsesOnlyCrossedCellsAndRejectsOutsideFace(int x, int y, int z)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridWorldTestFactory.AddGrid(world, Vector3d.Zero, new Vector3d(4, 4, 4));
        Vector3d axis = new(x, y, z);
        Vector3d start = Vector3d.One * Fixed64.FromFraction(5, 4);
        var results = new SwiftList<Voxel>();
        var scratch = new GridTraceScratch();
        GridTracer.Resident.GetSegmentCandidatesInto(world, start, start + axis * Fixed64.Two, results, scratch);
        Assert.Equal(3, results.Count);
        for (int i = 0; i < 3; i++)
            Assert.Contains(results, voxel => voxel.Index == new VoxelIndex(1 + i * x, 1 + i * y, 1 + i * z));
        Vector3d outside = -axis * Fixed64.FromFraction(3, 4);
        GridTracer.Resident.GetSegmentCandidatesInto(world, outside, outside, results, scratch);
        Assert.Empty(results);
    }

    [Fact]
    public void ShortSparseDiagonal_ReturnsOnlyMaterializedAddresses()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var first = new VoxelIndex(1, 0, 0);
        var second = new VoxelIndex(0, 0, 1);
        Assert.True(world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.One,
            layout: new GridLayout(GridStorageKind.Sparse)), new[] { first, second }, out _));
        var results = new SwiftList<Voxel>();
        GridTracer.Resident.GetSegmentCandidatesInto(world, Vector3d.Zero, Vector3d.One, results, new());
        Assert.Equal(2, results.Count);
        Assert.Contains(results, voxel => voxel.Index == first);
        Assert.Contains(results, voxel => voxel.Index == second);
    }

    [Theory]
    [InlineData(0, 2, 2)]
    [InlineData(2, 0, 2)]
    [InlineData(2, 2, 0)]
    public void DiagonalInCoordinatePlane_VisitsSharedEdgesInThatLayerOnly(int x, int y, int z)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridWorldTestFactory.AddGrid(world, Vector3d.Zero, new Vector3d(2, 2, 2));
        var results = new SwiftList<Voxel>();
        GridTracer.Resident.GetSegmentCandidatesInto(world, Vector3d.Zero, new Vector3d(x, y, z), results, new());
        Assert.Equal(7, results.Count);
        Assert.All(results, voxel =>
        {
            VoxelIndex i = voxel.Index;
            Assert.True((x != 0 || i.x == 0) && (y != 0 || i.y == 0) && (z != 0 || i.z == 0));
            Assert.True(Math.Abs((x == 0 ? i.y : i.x) - (z == 0 ? i.y : i.z)) <= 1);
        });
    }

    [Fact]
    public void ObliqueSegment_LeavesShortGridAxisBeforeReachingFarEnd()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridWorldTestFactory.AddGrid(world, Vector3d.Zero, new Vector3d(1, 0, 5));
        var results = new SwiftList<Voxel>();
        GridTracer.Resident.GetSegmentCandidatesInto(world, new Vector3d(-2, 0, 0), new Vector3d(8, 0, 5), results, new());
        Assert.Equal(3, results.Count);
        Assert.Contains(results, v => v.Index == new VoxelIndex(0, 0, 1));
        Assert.Contains(results, v => v.Index == new VoxelIndex(1, 0, 1));
        Assert.Contains(results, v => v.Index == new VoxelIndex(1, 0, 2));

        // The next ray has already crossed the first X cell when it enters the first Z slab.
        GridTracer.Resident.GetSegmentCandidatesInto(world, new Vector3d(0, 0, -4), new Vector3d(2, 0, 4), results, new());
        Assert.Equal(3, results.Count);
        Assert.All(results, v => Assert.Equal(1, v.Index.x));
        Assert.Equal(new[] { 0, 1, 2 }, results.Select(v => v.Index.z).Order());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FullScalarDomainDiagonal_FindsSparseCornerTouchAndSkipsHoles(bool reverse)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var touched = new VoxelIndex(1, 0, 2);
        var separated = new VoxelIndex(0, 0, 2);
        Assert.True(world.TryAddGrid(new GridConfiguration(new Vector3d(-1, 0, -1), new Vector3d(1, 0, 1),
            layout: new GridLayout(GridStorageKind.Sparse)), new[] { touched, separated }, out _));
        var voxels = new SwiftList<Voxel>();
        Vector3d start = new(Fixed64.MinValue, Fixed64.Zero, Fixed64.MinValue);
        Vector3d end = new(Fixed64.MaxValue, Fixed64.Zero, Fixed64.MaxValue);
        GridTracer.Resident.GetSegmentCandidatesInto(world, reverse ? end : start, reverse ? start : end, voxels, new());
        Assert.Equal(touched, Assert.Single(voxels).Index);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void HexVertexAtTopEndpoint_EmitsOnlyResidentPrism(HexOrientation orientation)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var metrics = GridTopologyMetrics.Hex(Fixed64.One, Fixed64.Two, orientation);
        var touched = new VoxelIndex(2, 0, 1);
        var separated = new VoxelIndex(0, 0, 0);
        var configuration = new GridConfiguration(Vector3d.Zero,
            HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(3, 0, 3), metrics),
            topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics,
            layout: new GridLayout(GridStorageKind.Sparse));
        Assert.True(world.TryAddGrid(configuration, new[] { touched, separated }, out ushort id));
        Assert.True(world.ActiveGrids[id].TryGetVoxel(touched, out var voxel));
        var voxels = new SwiftList<Voxel>();
        Vector3d rim = voxel.WorldPosition + Vector3d.Up
            + (orientation == HexOrientation.PointyTop ? Vector3d.Forward : Vector3d.Right);

        GridTracer.Resident.GetSegmentCandidatesInto(world, rim + Vector3d.Up, rim, voxels, new());
        Assert.Same(voxel, Assert.Single(voxels));
        GridTracer.Resident.GetSegmentCandidatesInto(world, rim, rim + Vector3d.Up, voxels, new());
        Assert.Same(voxel, Assert.Single(voxels));
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void VerticalHexSegment_SelectsPopulatedLayersInItsFootprint(HexOrientation orientation)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var metrics = GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, orientation);
        VoxelIndex limit = new(4, 4, 4);
        var config = new GridConfiguration(Vector3d.Zero, HexCoordinateUtility.AxialToWorldOffset(limit, metrics),
            topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics,
            layout: new GridLayout(GridStorageKind.Sparse));
        var occupied = (from q in Enumerable.Range(0, 5)
                        from y in Enumerable.Range(0, 5)
                        from r in Enumerable.Range(0, 5)
                        where y != 2
                        select new VoxelIndex(q, y, r)).ToArray();
        Assert.True(world.TryAddGrid(config, occupied, out ushort id));
        VoxelGrid grid = world.ActiveGrids[id];
        Vector3d column = grid.GetWorldPosition(new VoxelIndex(2, 0, 2));
        var results = new SwiftList<Voxel>();
        var scratch = new GridTraceScratch();
        GridTracer.Resident.GetSegmentCandidatesInto(world, column, column + Vector3d.Up * (Fixed64)5, results, scratch);
        Assert.Equal(new[] { 0, 1, 3, 4 }, results.Select(v => v.Index.y).Order());
        Assert.All(results, v => Assert.True(v.Index.x == 2 && v.Index.z == 2));
        GridTracer.Resident.GetSegmentCandidatesInto(world, column + Vector3d.Up * (Fixed64)5, column, results, scratch);
        Assert.Equal(new[] { 0, 1, 3, 4 }, results.Select(v => v.Index.y).Order());
        Vector3d above = column + Vector3d.Up * Fixed64.FromFraction(19, 4);
        GridTracer.Resident.GetSegmentCandidatesInto(world, above, above, results, scratch);
        Assert.Empty(results);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void HexSegment_SkewGridCornerOutsideAllColumnsIsEmpty(HexOrientation orientation)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var metrics = GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, orientation);
        Vector3d far = HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(12, 0, 12), metrics);
        var grid = GridWorldTestFactory.AddGrid(world, new GridConfiguration(Vector3d.Zero, far,
            topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics));
        Vector3d corner = orientation == HexOrientation.PointyTop
            ? new Vector3d(grid.BoundsMin.X, Fixed64.Zero, grid.BoundsMax.Z)
            : new Vector3d(grid.BoundsMax.X, Fixed64.Zero, grid.BoundsMin.Z);
        var results = new SwiftList<Voxel>();
        GridTracer.Resident.GetSegmentCandidatesInto(world, corner, corner, results, new());
        Assert.Empty(results);

        // The first column on an odd row is staggered inward. A point at the outer grid
        // box near that row can lie beyond every cell in the row.
        Fixed64 row = Fixed64.FromFraction(3, 2);
        Fixed64 outsideColumn = -Fixed64.FromFraction(3, 4);
        Vector3d edge = orientation == HexOrientation.PointyTop
            ? new Vector3d(outsideColumn, Fixed64.Zero, row)
            : new Vector3d(row, Fixed64.Zero, outsideColumn);
        GridTracer.Resident.GetSegmentCandidatesInto(world, edge, edge, results, new());
        Assert.Empty(results);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void DescendingHexRow_ExcludesColumnsBeyondEitherEndpoint(HexOrientation orientation)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var metrics = GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, orientation);
        Vector3d far = HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(6, 0, 6), metrics);
        GridWorldTestFactory.AddGrid(world, new GridConfiguration(Vector3d.Zero, far,
            topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics));
        bool pointy = orientation == HexOrientation.PointyTop;
        Vector3d row = (pointy ? Vector3d.Forward : Vector3d.Right) * Fixed64.FromFraction(3, 2);
        Vector3d column = pointy ? Vector3d.Right : Vector3d.Forward;
        var results = new SwiftList<Voxel>();
        GridTracer.Resident.GetSegmentCandidatesInto(world, row + column * (Fixed64)7, row + column * (Fixed64)4, results, new());
        Assert.Equal(new[] { 2, 3, 4 }, results.Select(v => pointy ? v.Index.x : v.Index.z).Order());
        Assert.All(results, v => Assert.Equal(1, pointy ? v.Index.z : v.Index.x));
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void HexSegment_DescendingIntoAnIsolatedPrismIncludesItsEndpoint(HexOrientation orientation)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var metrics = GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, orientation);
        GridWorldTestFactory.AddGrid(world, new GridConfiguration(Vector3d.Zero, Vector3d.Zero,
            topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics));
        var results = new SwiftList<Voxel>();
        GridTracer.Resident.GetSegmentCandidatesInto(world, new Vector3d(3, 3, 3), Vector3d.Zero, results, new());
        Assert.Equal(new VoxelIndex(0, 0, 0), Assert.Single(results).Index);
    }

    [Fact]
    public void NullOrInactiveWorld_ClearsResultsAndBuffersAreRequired()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        var results = new SwiftList<Voxel>();
        var scratch = new GridTraceScratch();
        Assert.Throws<ArgumentNullException>(() => GridTracer.Resident.GetSegmentCandidatesInto(
            world, Vector3d.Zero, Vector3d.Zero, null, scratch));
        Assert.Throws<ArgumentNullException>(() => GridTracer.Resident.GetSegmentCandidatesInto(
            world, Vector3d.Zero, Vector3d.Zero, results, null));
        GridTracer.Resident.GetSegmentCandidatesInto(world, Vector3d.Zero, Vector3d.Zero, results, scratch);
        var voxel = Assert.Single(results);
        GridTracer.Resident.GetSegmentCandidatesInto(null, Vector3d.Zero, Vector3d.Zero, results, scratch);
        Assert.Empty(results);
        results.Add(voxel);
        world.Dispose();
        GridTracer.Resident.GetSegmentCandidatesInto(world, Vector3d.Zero, Vector3d.Zero, results, scratch);
        Assert.Empty(results);
    }
}
