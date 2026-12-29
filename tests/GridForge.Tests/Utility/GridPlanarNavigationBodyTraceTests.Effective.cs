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

public sealed partial class GridPlanarNavigationBodyTraceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EffectiveBridge_CoversTheWinningGenerationUntilRemoval(bool bridgeFirst)
    {
        GridConfiguration bridgeGeometry = new GridConfiguration(Vector3d.Right, Vector3d.Right,
            layout: new GridLayout(GridStorageKind.Sparse));
        GridRegistrationDefinition bridge = new GridRegistrationDefinition(bridgeGeometry, "bridge", priority: 1);
        if (bridgeFirst)
            Assert.True(_world.TryRegisterGrid(bridge, out _));
        VoxelGrid banks = Add(Vector3d.Zero, new Vector3d(2, 0, 0),
            new[] { default(VoxelIndex), new VoxelIndex(2, 0, 0) });
        if (!bridgeFirst)
            Assert.True(_world.TryRegisterGrid(bridge, out _));
        Assert.True(_world.TryGetNamedGrid("bridge", out VoxelGrid span));
        WorldVoxelIndex left = Address(banks, default);
        WorldVoxelIndex middle = Address(span, default);
        WorldVoxelIndex right = Address(banks, new VoxelIndex(2, 0, 0));
        WorldVoxelIndex gap = Address(banks, new VoxelIndex(1, 0, 0));
        Vector2d end = new Vector2d(2, 0);

        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage,
            Effective(left, middle, Vector2d.Zero, Vector2d.Right).Status);
        Assert.Equal(middle, Assert.Single(_results, cell => !cell.IsPhysicallyPresent).Cell);
        Assert.True(span.TryAddVoxel(default, out _));
        GridNavigationBodyTraceReport crossing = Effective(left, middle, Vector2d.Zero, Vector2d.Right);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, crossing.Status);
        Assert.Equal(new[] { left, middle }, _results.Select(cell => cell.Cell));
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Effective(middle, right, Vector2d.Right, end).Status);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry,
            Effective(left, gap, Vector2d.Zero, Vector2d.Right).Status);
        Assert.Empty(_results);
        Assert.True(_world.TryRemoveGrid(span.GridIndex));
        GridNavigationBodyTraceReport revealed = Effective(left, gap, Vector2d.Zero, Vector2d.Right);
        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, revealed.Status);
        Assert.True(revealed.RunStamp.ChangeSequence > crossing.RunStamp.ChangeSequence);
        Assert.Equal(gap, Assert.Single(_results, cell => !cell.IsPhysicallyPresent).Cell);
        Assert.True(_world.TryRegisterGrid(bridge, out ushort replacement));
        Assert.Equal(middle.GridIndex, replacement);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry,
            Effective(left, middle, Vector2d.Zero, Vector2d.Right).Status);
        Assert.Empty(_results);
        AssertScratchEmpty();
    }

    [Fact]
    public void EffectiveCapsule_DiscoversAnUnmappedSparseFlankAndChargesHiddenAddresses()
    {
        VoxelGrid floor = Add(new Vector3d(0, 0, -1), new Vector3d(0, 0, 1));
        // The upper grid is twice as tall but has the same XZ footprint at the embedding.
        GridConfiguration mask = new GridConfiguration(Vector3d.Forward, Vector3d.Forward, topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.One, new Fixed64(2), Fixed64.One),
            layout: new GridLayout(GridStorageKind.Sparse));
        Assert.True(_world.TryRegisterGrid(new GridRegistrationDefinition(mask, "flank", 5), out ushort slot));
        WorldVoxelIndex center = Address(floor, new VoxelIndex(0, 0, 1));
        Fixed64 radius = Fixed64.FromFraction(1, 8);
        GridNavigationBodyTraceReport Prove(Fixed64 axis, long work) => GridTracer.TraceEffectivePlanarNavigationBodyInto(
            _world, Fixed64.Zero, center, center, Vector2d.Zero, Vector2d.Zero, axis, radius,
            _results, _scratch, 8, 128, 128, work);

        // With the same radius a circle fits; extending its core reaches both Z flanks.
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Prove(Fixed64.Zero, 136).Status);
        GridNavigationBodyTraceReport report = Prove(Fixed64.One, 136);
        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, report.Status);
        Assert.Equal(3, _results.Count);
        Assert.Equal(Address(_world.ActiveGrids[slot], default), Assert.Single(_results, c => !c.IsPhysicallyPresent).Cell);
        Assert.All(_results, cell => Assert.Equal(GridNavigationBodyTraceCellRole.RequiredCoverage, cell.Role));
        Assert.Equal(GridNavigationBodyTraceStatus.CandidateWorkLimitExceeded, Prove(Fixed64.One, report.CandidateWorkCount - 1).Status);
        Assert.Empty(_results);
        AssertScratchEmpty();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void EffectiveCoincidentEndpoints_UsePriorityThenLowerLiveSlot(int priority)
    {
        GridConfiguration cell = new GridConfiguration(Vector3d.Zero, Vector3d.Zero);
        Assert.True(_world.TryRegisterGrid(new GridRegistrationDefinition(cell, "first"), out ushort first));
        Assert.True(_world.TryRegisterGrid(new GridRegistrationDefinition(cell, "second", priority), out ushort second));
        WorldVoxelIndex winner = Address(_world.ActiveGrids[priority > 0 ? second : first], default);
        WorldVoxelIndex hidden = Address(_world.ActiveGrids[priority > 0 ? first : second], default);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Effective(winner, winner, Vector2d.Zero, Vector2d.Zero).Status);
        Assert.Equal(winner, Assert.Single(_results).Cell);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, Effective(hidden, winner, Vector2d.Zero, Vector2d.Zero).Status);
        Assert.Empty(_results);
    }

    [Fact]
    public void EffectiveLayer_UsesEmbeddingAndRejectsAHorizontalFace()
    {
        VoxelGrid grid = Add(new Vector3d(0, -1, 0), new Vector3d(0, 1, 0));
        WorldVoxelIndex lower = Address(grid, default);
        WorldVoxelIndex center = Address(grid, new VoxelIndex(0, 1, 0));
        Assert.Equal(GridNavigationBodyTraceStatus.Complete,
            Effective(lower, lower, Vector2d.Zero, Vector2d.Zero, Fixed64.FromFraction(-3, 4)).Status);
        Assert.Equal(lower, Assert.Single(_results).Cell);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry,
            Effective(lower, lower, Vector2d.Zero, Vector2d.Zero, -Fixed64.Half).Status);
        Assert.Empty(_results);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry,
            Effective(lower, lower, Vector2d.Zero, Vector2d.Zero).Status);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Effective(center, center, Vector2d.Zero, Vector2d.Zero).Status);
        Assert.Equal(center, Assert.Single(_results).Cell);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    public void EffectiveEmbedding_OddRawLayerHeightSelectsTheInteriorOnEitherSide(long embeddingRaw, int layer)
    {
        Fixed64 height = Fixed64.FromRaw(3);
        VoxelGrid grid = Add(Vector3d.Zero, new Vector3d(Fixed64.Zero, height, Fixed64.Zero),
            metrics: GridTopologyMetrics.Rectangular(Fixed64.One, height, Fixed64.One));
        WorldVoxelIndex center = Address(grid, new VoxelIndex(0, layer, 0));
        Assert.Equal(GridNavigationBodyTraceStatus.Complete,
            Effective(center, center, Vector2d.Zero, Vector2d.Zero, Fixed64.FromRaw(embeddingRaw)).Status);
        Assert.Equal(center, Assert.Single(_results).Cell);
    }

    [Fact]
    public void EffectiveEmbedding_TangentForeignLayerFaceOnlyRejectsAfterInteriorOverlap()
    {
        VoxelGrid floor = Add(new Vector3d(-1, 0, -1), new Vector3d(1, 0, 1),
            metrics: GridTopologyMetrics.Rectangular(Fixed64.One, new Fixed64(4), Fixed64.One));
        var adjacent = new Vector3d(1, 1, 0);
        Add(adjacent, adjacent);
        WorldVoxelIndex source = Address(floor, new VoxelIndex(1, 0, 1));
        GridNavigationBodyTraceReport Sweep(Fixed64 radius) =>
            GridTracer.TraceEffectivePlanarNavigationBodyInto(_world, Fixed64.Half, source, source, Vector2d.Zero,
                Vector2d.Zero, Fixed64.Zero, radius, _results, _scratch, 8, 128, 128, 136);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Sweep(Fixed64.Half).Status);
        Assert.Equal(source, Assert.Single(_results).Cell);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry,
            Sweep(Fixed64.Half + Fixed64.FromRaw(1)).Status);
        Assert.Empty(_results);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EffectiveEmbedding_RejectsIncompatibleFootprintsOnlyWhenTheyContribute(bool hex)
    {
        VoxelGrid floor = Add(Vector3d.Zero, Vector3d.Zero);
        WorldVoxelIndex source = Address(floor, default);
        var metrics = hex ? GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, HexOrientation.PointyTop)
            : GridTopologyMetrics.Rectangular(new Fixed64(2), Fixed64.One, new Fixed64(2));
        var kind = hex ? GridTopologyKind.HexPrism : GridTopologyKind.RectangularPrism;
        Add(Vector3d.Up, Vector3d.Up, Array.Empty<VoxelIndex>(), metrics, kind);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Effective(source, source, Vector2d.Zero, Vector2d.Zero).Status);
        Add(Vector3d.Zero, Vector3d.Zero, Array.Empty<VoxelIndex>(), metrics, kind);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry,
            Effective(source, source, Vector2d.Zero, Vector2d.Zero).Status);
        Assert.Empty(_results);
    }

    [Theory]
    [InlineData(0, 16, 16, GridNavigationBodyTraceStatus.GridCandidateLimitExceeded)]
    [InlineData(1, 8, 16, GridNavigationBodyTraceStatus.AddressLimitExceeded)]
    [InlineData(1, 16, 8, GridNavigationBodyTraceStatus.OutputLimitExceeded)]
    public void EffectiveCapsule_RespectsPreallocatedStorage(int grids, int addresses, int output,
        GridNavigationBodyTraceStatus status)
    {
        VoxelGrid grid = Add(new Vector3d(-1, 0, -1), new Vector3d(1, 0, 1));
        WorldVoxelIndex center = Address(grid, new VoxelIndex(1, 0, 1));
        var scratch = new GridNavigationBodyTraceScratch(grids, addresses);
        var results = new SwiftList<GridNavigationBodyTraceCell>(output);
        int gridCapacity = scratch.CandidateGrids.Capacity;
        int addressCapacity = scratch.AddressCandidates.Capacity;
        int resultCapacity = results.Capacity;
        var report = GridTracer.TraceEffectivePlanarNavigationBodyInto(_world, Fixed64.Zero, center, center,
            Vector2d.Zero, Vector2d.Zero, Fixed64.Zero, Fixed64.One, results, scratch, 99, 99, 99, 198);
        Assert.Equal(status, report.Status);
        Assert.Empty(results);
        Assert.Equal(gridCapacity, scratch.CandidateGrids.Capacity);
        Assert.Equal(addressCapacity, scratch.AddressCandidates.Capacity);
        Assert.Equal(resultCapacity, results.Capacity);
        Assert.Empty(scratch.CandidateGrids);
        Assert.Empty(scratch.AddressCandidates);
        Assert.Empty(scratch.UnionMembers);
    }

    [Fact]
    public void EffectiveSweep_EmptyWorldCannotSupplyPreviouslyValidEndpoints()
    {
        VoxelGrid grid = Add(Vector3d.Zero, Vector3d.Zero);
        WorldVoxelIndex source = Address(grid, default);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Effective(source, source, Vector2d.Zero, Vector2d.Zero).Status);
        _world.Reset();
        var report = Effective(source, source, Vector2d.Zero, Vector2d.Zero);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, report.Status);
        Assert.Empty(_results);
        AssertScratchEmpty();
    }

    [Fact]
    public void EffectiveSweep_RejectsUnrepresentableDiscoveryBounds()
    {
        VoxelGrid grid = Add(Vector3d.Zero, Vector3d.Zero);
        WorldVoxelIndex source = Address(grid, default);
        // The radius fits, but broad discovery also has to reach nearby cell centers.
        Vector2d extreme = new Vector2d(Fixed64.MaxValue - Fixed64.Half, Fixed64.Zero);
        var report = Effective(source, source, extreme, extreme);
        Assert.Equal(GridNavigationBodyTraceStatus.ArithmeticOverflow, report.Status);
        Assert.Empty(_results);
        AssertScratchEmpty();
    }

    [Fact]
    public void EffectiveGridDiscoveryChargesAHiddenRegistrationAgainstTheWorkLimit()
    {
        VoxelGrid grid = Add(Vector3d.Zero, Vector3d.Zero);
        var overlay = new GridConfiguration(Vector3d.Zero, Vector3d.Zero);
        Assert.True(_world.TryRegisterGrid(new GridRegistrationDefinition(overlay, "lower", -1), out _));
        WorldVoxelIndex endpoint = Address(grid, default);
        var report = GridTracer.TraceEffectivePlanarNavigationBodyInto(_world, Fixed64.Zero, endpoint, endpoint,
            Vector2d.Zero, Vector2d.Zero, Fixed64.Zero, Fixed64.Half, _results, _scratch, 8, 128, 128, 1);
        Assert.Equal(GridNavigationBodyTraceStatus.CandidateWorkLimitExceeded, report.Status);
        Assert.Equal(1, report.CandidateWorkCount);
        Assert.Empty(_results);
        AssertScratchEmpty();
    }

    [Fact]
    public void EffectiveCircleMissesTheCornerOfAForeignLayerFace()
    {
        VoxelGrid grid = Add(new Vector3d(-1, 0, -1), new Vector3d(1, 0, 1),
            metrics: GridTopologyMetrics.Rectangular(Fixed64.One, new Fixed64(4), Fixed64.One));
        Vector3d corner = new Vector3d(1, 1, 1);
        Add(corner, corner);
        WorldVoxelIndex endpoint = Address(grid, new VoxelIndex(1, 0, 1));
        var report = GridTracer.TraceEffectivePlanarNavigationBodyInto(_world, Fixed64.Half, endpoint, endpoint,
            Vector2d.Zero, Vector2d.Zero, Fixed64.Zero, Fixed64.FromFraction(5, 8),
            _results, _scratch, 8, 128, 128, 136);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, report.Status);
        Assert.All(_results, cell => Assert.Equal(grid.GridIndex, cell.Cell.GridIndex));
    }

    private GridNavigationBodyTraceReport Effective(WorldVoxelIndex source, WorldVoxelIndex target,
        Vector2d from, Vector2d to, Fixed64 embeddingY = default) =>
        GridTracer.TraceEffectivePlanarNavigationBodyInto(_world, embeddingY, source, target, from, to, Fixed64.Zero,
            Fixed64.FromFraction(1, 8), _results, _scratch, 8, 128, 128, 136);
}
