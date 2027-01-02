using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using FixedMathSharp;
using FixedMathSharp.Geometry;
using GridForge.Blockers;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using GridForge.Utility;
using SwiftCollections;
using Xunit;

namespace GridForge.Grids.Tests;

/// <summary>Checks voxel and scan-cell coverage for world-space traces.</summary>
[Collection("GridForgeCollection")]
public class GridTracerTests : IDisposable
{
    private static readonly Vector3d CrossTierQueryPoint = new(500, 0, 0);
    private GridWorld _world;

    public GridTracerTests()
    {
        _world = GridWorldTestFactory.CreateWorld();
    }

    public void Dispose()
    {
        _world.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void TraceLine_ShouldReturnCorrectVoxels()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(-50, -1, -50), new Vector3d(50, 1, 50)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];

        Vector3d start = Vector3d.FromDouble(5, 0.5, 5);
        Vector3d end = Vector3d.FromDouble(45.28, 1, 18.31);

        List<Voxel> tracedVoxels = new();

        foreach (var gridVoxelSet in GridTracer.TraceLine(_world, start, end, includeEnd: true))
        {
            if (gridVoxelSet.Grid.GridIndex == gridIndex)
                tracedVoxels.AddRange(gridVoxelSet.Voxels);
        }

        Assert.NotEmpty(tracedVoxels);

        grid.TryGetVoxel(start, out Voxel startVoxel);
        grid.TryGetVoxel(end, out Voxel endVoxel);

        // Ensure that the first and last voxel correspond to the start and end positions
        Assert.Equal(startVoxel.WorldIndex, tracedVoxels.First().WorldIndex);
        Assert.Equal(endVoxel.WorldIndex, tracedVoxels.Last().WorldIndex);
    }

    [Fact]
    public void TraceLine_ShouldNotReturnEmptySetsForMissingSparseVoxels()
    {
        GridConfiguration config = CreateSparseConfig(new Vector3d(0, 0, 0), new Vector3d(4, 0, 4));

        Assert.True(_world.TryAddGrid(config, new[] { new VoxelIndex(4, 0, 4) }, out _));

        GridVoxelSet[] coveredSets = GridTracer.TraceLine(
            _world,
            new Vector3d(0, 0, 0),
            new Vector3d(2, 0, 2),
            includeEnd: true).ToArray();

        Assert.Empty(coveredSets);
    }

    [Theory(Timeout = 5000)]
    [InlineData(false)]
    [InlineData(true)]
    public Task SampledTraceRejectsSaturatedStepCount(bool grouped) => Task.Run(() =>
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Assert.True(world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.Zero), out _));
        Fixed64 padding = new Fixed64(1_100_000_000);

        if (grouped)
        {
            Assert.Throws<OverflowException>(() =>
                GridTracer.Resident.TraceLine(world, Vector3d.Zero, Vector3d.Right, padding).ToArray());
        }
        else
        {
            SwiftList<Voxel> cells = new SwiftList<Voxel>();
            Assert.Throws<OverflowException>(() =>
                GridTracer.TraceLineInto(world, Vector3d.Zero, Vector3d.Right, cells, padding));
            Assert.Empty(cells);
        }
    }, TestContext.Current.CancellationToken);

    [Fact]
    public void TraceLine_ShouldIncludeConfiguredSparseEndpointWhenIntermediateVoxelsAreMissing()
    {
        GridConfiguration config = CreateSparseConfig(new Vector3d(0, 0, 0), new Vector3d(4, 0, 4));
        VoxelIndex endpointIndex = new(4, 0, 4);

        Assert.True(_world.TryAddGrid(config, new[] { endpointIndex }, out _));

        VoxelIndex[] tracedIndices = GridTracer.TraceLine(
                _world,
                new Vector3d(0, 0, 0),
                new Vector3d(4, 0, 4),
                includeEnd: true)
            .SelectMany(set => set.Voxels)
            .Select(voxel => voxel.Index)
            .ToArray();

        Assert.Equal(new[] { endpointIndex }, tracedIndices);
    }

    [Fact]
    public void TraceLineInto_ShouldValidateClearAndMatchEnumerablePath()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(8, 2, 8)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Assert.True(grid.TryGetVoxel(new Vector3d(0, 0, 0), out Voxel staleVoxel));
        Vector3d start = new(1, 0, 1);
        Vector3d end = new(7, 2, 5);
        SwiftList<Voxel> results = new();
        GridTraceScratch scratch = new();

        Assert.Throws<ArgumentNullException>(() => GridTracer.TraceLineInto(
            _world,
            start,
            end,
            (SwiftList<Voxel>)null));
        Assert.Throws<ArgumentNullException>(() => GridTracer.TraceLineInto(
            _world,
            start,
            end,
            (SwiftList<Voxel>)null,
            scratch));
        Assert.Throws<ArgumentNullException>(() => GridTracer.TraceLineInto(
            _world,
            start,
            end,
            results,
            (GridTraceScratch)null));

        WorldVoxelIndex[] expected = CopyCoveredVoxelIndices(GridTracer.TraceLine(
            _world,
            start,
            end,
            includeEnd: true));

        results.Add(staleVoxel);
        GridTracer.TraceLineInto(_world, start, end, results, includeEnd: true);

        Assert.Equal(expected, CopyCoveredVoxelIndices(results));
        Assert.DoesNotContain(staleVoxel, results);

        results.Add(staleVoxel);
        GridTracer.TraceLineInto(_world, start, end, results, scratch, includeEnd: true);

        Assert.Equal(expected, CopyCoveredVoxelIndices(results));
        Assert.DoesNotContain(staleVoxel, results);

        GridWorld inactiveWorld = GridWorldTestFactory.CreateWorld();
        inactiveWorld.Dispose();
        results.Add(staleVoxel);

        GridTracer.TraceLineInto(null, start, end, results);

        Assert.Empty(results);

        results.Add(staleVoxel);
        GridTracer.TraceLineInto(null, start, end, results, scratch);

        Assert.Empty(results);

        results.Add(staleVoxel);

        GridTracer.TraceLineInto(inactiveWorld, start, end, results, scratch);

        Assert.Empty(results);
    }

    [Fact]
    public void LargeDomainQueries_PreserveCoverageAndTraceParityWithoutCellVolumeTraversal()
    {
        ResetWorld(spatialGridCellSize: 50);
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(-2, 0, 0),
                new Vector3d(2, 0, 0),
                layout: new GridLayout(new GridDimensions(2))),
            out ushort firstGridIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(100, 0, 0),
                new Vector3d(102, 0, 0),
                layout: new GridLayout(new GridDimensions(2))),
            out ushort secondGridIndex));

        Vector3d domainMin = new(-48_000, -48_000, -48_000);
        Vector3d domainMax = new(48_000, 48_000, 48_000);
        WorldVoxelIndex[] covered = CopyCoveredVoxelIndices(
            GridTracer.GetCoveredVoxels(_world, domainMin, domainMax));
        Assert.Equal(
            new[] { firstGridIndex, secondGridIndex },
            covered.Select(index => index.GridIndex).Distinct().ToArray());

        SwiftList<Voxel> voxels = new();
        GridTraceScratch traceScratch = new();
        GridTracer.GetCoveredVoxelsInto(
            _world,
            domainMin,
            domainMax,
            voxels,
            traceScratch);
        Assert.Equal(covered, CopyCoveredVoxelIndices(voxels));
        Assert.Equal(
            covered,
            CopyCoveredVoxelIndices(
                GridTracer.GetCoveredVoxels(_world, domainMin, domainMax)));

        (ushort GridIndex, int CellKey)[] scanCells =
            CopyCoveredScanCells(
                GridTracer.GetCoveredScanCells(
                    _world,
                    domainMin,
                    domainMax));
        SwiftList<ScanCell> scanCellResults = new();
        GridScanScratch scanScratch = new();
        GridTracer.GetCoveredScanCellsInto(
            _world,
            domainMin,
            domainMax,
            scanCellResults,
            scanScratch);
        Assert.Equal(scanCells, CopyCoveredScanCells(scanCellResults));
        Assert.Equal(
            scanCells,
            CopyCoveredScanCells(
                GridTracer.GetCoveredScanCells(
                    _world,
                    domainMin,
                    domainMax)));

        Vector3d lineStart = new(-48_000, 0, 0);
        Vector3d lineEnd = new(48_000, 0, 0);
        WorldVoxelIndex[] traced = CopyCoveredVoxelIndices(
            GridTracer.TraceLine(
                _world,
                lineStart,
                lineEnd,
                includeEnd: true));
        GridTracer.TraceLineInto(
            _world,
            lineStart,
            lineEnd,
            voxels,
            traceScratch,
            includeEnd: true);
        Assert.Equal(traced, CopyCoveredVoxelIndices(voxels));
        Assert.Equal(
            traced,
            CopyCoveredVoxelIndices(
                GridTracer.TraceLine(
                    _world,
                    lineStart,
                    lineEnd,
                    includeEnd: true)));
    }

    [Fact]
    public void AdaptiveDiscovery_PreservesGridSlotOrderAcrossQuerySizes()
    {
        ResetWorld(spatialGridCellSize: 1_000);
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(1_001, 0, 0),
                new Vector3d(1_001, 0, 0)),
            out ushort firstGridIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                Vector3d.Zero,
                Vector3d.Zero),
            out ushort secondGridIndex));
        for (int index = 0; index < 16; index++)
        {
            Fixed64 coordinate = (Fixed64)(1_000_000 + index * 2_000);
            Assert.True(_world.TryAddGrid(
                new GridConfiguration(
                    new Vector3d(
                        coordinate,
                        Fixed64.Zero,
                        Fixed64.Zero),
                    new Vector3d(
                        coordinate,
                        Fixed64.Zero,
                        Fixed64.Zero)),
                out _));
        }

        SwiftList<Voxel> local = new();
        GridTraceScratch scratch = new();
        GridTracer.GetCoveredVoxelsInto(
            _world,
            Vector3d.Zero,
            new Vector3d(1_001, 0, 0),
            local,
            scratch);
        ushort[] localOrder = local
            .Select(voxel => voxel.GridIndex)
            .Distinct()
            .ToArray();

        SwiftList<Voxel> large = new();
        GridTracer.GetCoveredVoxelsInto(
            _world,
            new Vector3d(-48_000, -48_000, -48_000),
            new Vector3d(48_000, 48_000, 48_000),
            large,
            scratch);
        ushort[] largeOrder = large
            .Select(voxel => voxel.GridIndex)
            .Distinct()
            .ToArray();

        Assert.Equal(
            new[] { firstGridIndex, secondGridIndex },
            localOrder);
        Assert.Equal(localOrder, largeOrder);
    }

    [Fact]
    public void Traversal_ShouldPreserveCrossTierOrderAfterSlotReuse()
    {
        ResetWorld(spatialGridCellSize: 1_000);
        (GridConfiguration oversizedConfiguration, ushort oversizedIndex, ushort ordinaryIndex) =
            AddCrossTierQueryGrids(_world);
        List<ushort> expectedOrder = new() { oversizedIndex, ordinaryIndex };
        for (int pairIndex = 0; pairIndex < 3; pairIndex++)
        {
            Assert.True(_world.TryAddGrid(
                new GridConfiguration(
                    Vector3d.Zero,
                    new Vector3d(65_000 + pairIndex * 1_000, 0, 0),
                    layout: new GridLayout(new GridDimensions(1), GridStorageKind.Sparse, sparseBlockSize: 1)),
                new[] { new VoxelIndex(500, 0, 0) },
                out ushort oversizedPairIndex));
            Assert.True(_world.TryAddGrid(
                new GridConfiguration(
                    CrossTierQueryPoint,
                    CrossTierQueryPoint,
                    topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)(pairIndex + 2)),
                    layout: new GridLayout(new GridDimensions(1))),
                out ushort ordinaryPairIndex));
            expectedOrder.Add(oversizedPairIndex);
            expectedOrder.Add(ordinaryPairIndex);
        }

        AssertTraversalOrder(_world, expectedOrder.ToArray());

        Assert.True(_world.TryRemoveGrid(oversizedIndex));
        Assert.True(_world.TryAddGrid(
            oversizedConfiguration,
            new[] { new VoxelIndex(500, 0, 0) },
            out ushort reusedIndex));
        Assert.Equal(oversizedIndex, reusedIndex);
        AssertTraversalOrder(_world, expectedOrder.ToArray());
    }

    [Fact]
    public void CallerOwnedTraversal_ShouldAllocateZeroAfterWarmupAcrossIndexTiers()
    {
        ResetWorld(spatialGridCellSize: 1_000);
        AddCrossTierQueryGrids(_world);
        SwiftList<Voxel> voxels = new();
        SwiftList<ScanCell> scanCells = new();
        GridTraceScratch traceScratch = new();
        GridScanScratch scanScratch = new();

        GridTracer.TraceLineInto(
            _world,
            CrossTierQueryPoint,
            CrossTierQueryPoint,
            voxels,
            traceScratch,
            includeEnd: true);
        GridTracer.GetCoveredVoxelsInto(
            _world,
            CrossTierQueryPoint,
            CrossTierQueryPoint,
            voxels,
            traceScratch);
        GridTracer.GetCoveredScanCellsInto(
            _world,
            CrossTierQueryPoint,
            CrossTierQueryPoint,
            scanCells,
            scanScratch);

        long before = GC.GetAllocatedBytesForCurrentThread();
        GridTracer.TraceLineInto(
            _world,
            CrossTierQueryPoint,
            CrossTierQueryPoint,
            voxels,
            traceScratch,
            includeEnd: true);
        GridTracer.GetCoveredVoxelsInto(
            _world,
            CrossTierQueryPoint,
            CrossTierQueryPoint,
            voxels,
            traceScratch);
        GridTracer.GetCoveredScanCellsInto(
            _world,
            CrossTierQueryPoint,
            CrossTierQueryPoint,
            scanCells,
            scanScratch);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void TraceLine_AdaptiveDiscoveryScalesWithSparseActiveGrids()
    {
        ResetWorld(spatialGridCellSize: 1);
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(1_000_000, 0, 0),
                new Vector3d(1_000_000, 0, 0)),
            out ushort firstGridIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, Vector3d.Zero),
            out ushort secondGridIndex));

        List<(ushort GridIndex, int VoxelCount)> traced = new();
        foreach (GridVoxelSet voxelSet in GridTracer.TraceLine(
            _world,
            Vector3d.Zero,
            new Vector3d(1_000_000, 0, 0),
            includeEnd: true))
        {
            traced.Add((voxelSet.Grid.GridIndex, voxelSet.Voxels.Count));
        }

        Assert.Equal(
            new[]
            {
                (firstGridIndex, 1),
                (secondGridIndex, 1)
            },
            traced);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void TraceLine_CoarseSpatialCandidateRejectsExactGridMiss(
        int separatedAxis)
    {
        ResetWorld(spatialGridCellSize: 100);
        Vector3d gridMin = separatedAxis switch
        {
            0 => new Vector3d(2, 0, 0),
            1 => new Vector3d(0, 2, 0),
            _ => new Vector3d(0, 0, 2),
        };
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                gridMin,
                gridMin + Vector3d.One),
            out _));

        Assert.Empty(GridTracer.TraceLine(
            _world,
            Vector3d.Zero,
            Vector3d.One,
            padding: -Fixed64.One,
            includeEnd: true));
    }

    [Fact]
    public void TraceLine_ShouldRejectConstantAxisMissWithinCandidatePadding()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(0, 1, 0),
                new Vector3d(1, 2, 1)),
            out _));

        Assert.Empty(GridTracer.TraceLine(
            _world,
            Vector3d.Zero,
            new Vector3d(1, 0, 1)));
    }

    [Fact]
    public void TraceLine_RejectsDiagonalMissInsideCandidateBounds()
    {
        ResetWorld(spatialGridCellSize: 100);
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(0, 9, 0),
                new Vector3d(1, 10, 1)),
            out _));

        Vector3d start = Vector3d.Zero;
        Vector3d end = new(10, 10, 0);
        Assert.Empty(GridTracer.TraceLine(
            _world,
            start,
            end,
            includeEnd: true));

        SwiftList<Voxel> results = new();
        GridTracer.TraceLineInto(
            _world,
            start,
            end,
            results,
            includeEnd: true);
        Assert.Empty(results);
    }

    [Fact]
    public void CoveredScanCells_AdaptiveDiscoveryScalesWithSparseActiveGrids()
    {
        ResetWorld(spatialGridCellSize: 1);
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(0, 1_000_000, 0),
                new Vector3d(0, 1_000_000, 0),
                layout: new GridLayout(new GridDimensions(1))),
            out ushort firstGridIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                Vector3d.Zero,
                Vector3d.Zero,
                layout: new GridLayout(new GridDimensions(1))),
            out ushort secondGridIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(0, 500_000, 0),
                new Vector3d(0, 500_000, 0),
                layout: new GridLayout(new GridDimensions(1))),
            out ushort thirdGridIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(0, 750_000, 0),
                new Vector3d(0, 750_000, 0),
                layout: new GridLayout(new GridDimensions(1))),
            out ushort fourthGridIndex));

        ScanCell[] covered = GridTracer.GetCoveredScanCells(
                _world,
                Vector3d.Zero,
                new Vector3d(0, 1_000_000, 0))
            .ToArray();

        Assert.Equal(4, covered.Length);
        Assert.Equal(firstGridIndex, covered[0].GridIndex);
        Assert.Equal(secondGridIndex, covered[1].GridIndex);
        Assert.Equal(thirdGridIndex, covered[2].GridIndex);
        Assert.Equal(fourthGridIndex, covered[3].GridIndex);
    }

    [Theory]
    [InlineData(long.MinValue)]
    [InlineData(long.MaxValue)]
    public void AdaptiveDiscovery_TerminatesAtScalarDomainFaces(
        long coordinateRaw)
    {
        ResetWorld(spatialGridCellSize: 1);
        Fixed64 coordinate = Fixed64.FromRaw(coordinateRaw);
        Vector3d point = new(coordinate, Fixed64.Zero, coordinate);
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(point, point, topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.MinIncrement)),
            out ushort targetGridIndex));
        for (int index = 0; index < 8; index++)
        {
            Fixed64 dummy = (Fixed64)(index * 4);
            Assert.True(_world.TryAddGrid(
                new GridConfiguration(
                    new Vector3d(
                        dummy,
                        Fixed64.Zero,
                        Fixed64.Zero),
                    new Vector3d(
                        dummy,
                        Fixed64.Zero,
                        Fixed64.Zero)),
                out _));
        }

        SwiftList<Voxel> results = new();
        GridTracer.GetCoveredVoxelsInto(
            _world,
            point,
            point,
            results,
            new GridTraceScratch());

        Voxel voxel = Assert.Single(results);
        Assert.Equal(targetGridIndex, voxel.GridIndex);
        Assert.Equal(point, voxel.WorldPosition);
    }

    [Theory]
    [InlineData(long.MinValue)]
    [InlineData(long.MaxValue)]
    public void HexCoverage_TerminatesAtScalarDomainFaces(
        long coordinateRaw)
    {
        ResetWorld(spatialGridCellSize: 1);
        Fixed64 coordinate = Fixed64.FromRaw(coordinateRaw);
        Vector3d point = new(coordinate, Fixed64.Zero, coordinate);
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
            Fixed64.One,
            Fixed64.One,
            HexOrientation.PointyTop);
        Assert.True(_world.TryAddGrid(
            CreateHexConfiguration(
                point,
                metrics,
                new VoxelIndex(0, 0, 0),
                scanCellSize: 1),
            out ushort gridIndex));

        SwiftList<Voxel> voxels = new();
        GridTracer.GetCoveredVoxelsInto(
            _world,
            point,
            point,
            voxels,
            new GridTraceScratch());
        SwiftList<ScanCell> scanCells = new();
        GridTracer.GetCoveredScanCellsInto(
            _world,
            point,
            point,
            scanCells,
            new GridScanScratch());

        Assert.Equal(gridIndex, Assert.Single(voxels).GridIndex);
        Assert.Equal(gridIndex, Assert.Single(scanCells).GridIndex);
        Assert.True(GridTracer.Resident.TryGetDenseHexCoverage(_world.ActiveGrids[gridIndex],
            point, point, out var range, Fixed64.Half, FixedBoundBox.FromMinMax(point, point)));
        Assert.True(range.Contains(new VoxelIndex(0, 0, 0)));
    }

    [Theory]
    [InlineData(GridStorageKind.Dense)]
    [InlineData(GridStorageKind.Sparse)]
    public void ScanCellRangeAppend_TerminatesAtMaximumIndex(
        GridStorageKind storageKind)
    {
        ResetWorld();
        GridConfiguration configuration = new(
            Vector3d.Zero,
            Vector3d.Zero,
            layout: new GridLayout(new GridDimensions(1), storageKind, sparseBlockSize: storageKind == GridStorageKind.Sparse ? 1 : null));
        bool added = storageKind == GridStorageKind.Sparse
            ? _world.TryAddGrid(
                configuration,
                new[] { new VoxelIndex(0, 0, 0) },
                out ushort gridIndex)
            : _world.TryAddGrid(configuration, out gridIndex);
        Assert.True(added);

        SwiftList<ScanCell> results = new();
        _world.ActiveGrids[gridIndex].AddScanCellsInRange(
            int.MaxValue,
            int.MaxValue,
            int.MaxValue,
            int.MaxValue,
            int.MaxValue,
            int.MaxValue,
            results);

        Assert.Empty(results);
    }

    [Fact]
    public void TraceLineInto2D_ShouldMatchEnumerableAndCallerOwnedVector3dPaths()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(8, 2, 8)),
            out _));
        Vector2d start = new(1, 1);
        Vector2d end = new(7, 5);
        Fixed64 layerY = (Fixed64)2;
        SwiftList<Voxel> results = new();
        GridTraceScratch scratch = new();

        WorldVoxelIndex[] expected = CopyCoveredVoxelIndices(GridTracer.TraceLine(
            _world,
            GridPlane2d.ToWorld(start, layerY),
            GridPlane2d.ToWorld(end, layerY)));
        WorldVoxelIndex[] actual = CopyCoveredVoxelIndices(GridTracer.TraceLine(
            _world,
            start,
            end,
            layerY: layerY));

        Assert.Equal(expected, actual);

        GridTracer.TraceLineInto(_world, start, end, results, layerY: layerY);
        Assert.Equal(expected, CopyCoveredVoxelIndices(results));

        GridTracer.TraceLineInto(_world, start, end, results, scratch, layerY: layerY);
        Assert.Equal(expected, CopyCoveredVoxelIndices(results));
    }

    [Fact]
    public void TryGetDenseHexCoverage_ShouldReturnEmptyForMissingOrRectangularGrids()
    {
        AssertMissing(null);
        AssertMissing(new VoxelGrid());
        Assert.True(_world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.One), out ushort slot));
        AssertMissing(_world.ActiveGrids[slot]);

        static void AssertMissing(VoxelGrid grid)
        {
            Assert.False(GridTracer.Resident.TryGetDenseHexCoverage(grid, Vector3d.Zero, Vector3d.One, out var empty));
            Assert.False(empty.TryGetRow(0, out _, out _));
        }
    }

    [Fact]
    public void TryGetDenseVoxelRange_ShouldMatchEveryResidentVoxelAfterPaddingOrderingAndClipping()
    {
        var config = new GridConfiguration(new Vector3d(-6, -2, -4), new Vector3d(6, 2, 4),
            topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)3, (Fixed64)2, (Fixed64)2));
        Assert.True(_world.TryAddGrid(config, out ushort slot));
        var grid = _world.ActiveGrids[slot];
        var from = new Vector3d(-7, 0, 2);
        var to = new Vector3d(-3, 0, -2);

        Assert.True(GridTracer.Resident.TryGetDenseVoxelRange(grid, from, to, out var min, out var max, Fixed64.Half));
        Assert.Equal(new VoxelIndex(0, 0, 1), min);
        Assert.Equal(new VoxelIndex(2, 2, 3), max);

        var voxels = new SwiftList<Voxel>();
        GridTracer.Resident.GetCoveredVoxelsInto(_world, from, to, voxels, new GridTraceScratch(), Fixed64.Half);
        int i = 0;
        for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
                for (int z = min.z; z <= max.z; z++)
                    Assert.Equal(new VoxelIndex(x, y, z), voxels[i++].Index);
        Assert.Equal(voxels.Count, i);
    }

    [Fact]
    public void TryGetDenseVoxelRange_ShouldReturnDefaultCornersForMissingOrUnsupportedCoverage()
    {
        AssertMissing(null);
        AssertMissing(new VoxelGrid());
        Assert.True(_world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.One), out ushort slot));
        AssertMissing(_world.ActiveGrids[slot], new Vector3d(2, 0, 0));
        Assert.True(_world.TryRemoveGrid(slot));

        Assert.True(_world.TryAddGrid(CreateSparseConfig(Vector3d.Zero, Vector3d.One),
            new[] { new VoxelIndex(0, 0, 0) }, out slot));
        AssertMissing(_world.ActiveGrids[slot]);
        Assert.True(_world.TryRemoveGrid(slot));

        var hex = CreateHexConfiguration(GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One), new VoxelIndex(1, 0, 1));
        Assert.True(_world.TryAddGrid(hex, out slot));
        AssertMissing(_world.ActiveGrids[slot]);

        static void AssertMissing(VoxelGrid candidate, Vector3d point = default)
        {
            Assert.False(GridTracer.Resident.TryGetDenseVoxelRange(candidate, point, point,
                out var minimum, out var maximum));
            Assert.False(minimum.IsAllocated);
            Assert.False(maximum.IsAllocated);
        }
    }

    [Fact]
    public void GetCoveredVoxels_ShouldReturnConfiguredSparseVoxelsOnly()
    {
        GridConfiguration config = CreateSparseConfig(new Vector3d(0, 0, 0), new Vector3d(4, 0, 4));
        VoxelIndex[] configured =
        {
            new(1, 0, 1),
            new(3, 0, 3)
        };

        Assert.True(_world.TryAddGrid(config, configured, out _));

        GridVoxelSet[] missingSets = GridTracer.GetCoveredVoxels(
            _world,
            new Vector3d(0, 0, 0),
            new Vector3d(0, 0, 0)).ToArray();
        VoxelIndex[] coveredIndices = GridTracer.GetCoveredVoxels(
                _world,
                new Vector3d(0, 0, 0),
                new Vector3d(4, 0, 4))
            .SelectMany(set => set.Voxels)
            .Select(voxel => voxel.Index)
            .ToArray();

        Assert.Empty(missingSets);
        Assert.Equal(configured, coveredIndices);
    }

    [Fact]
    public void GetCoveredScanCells_ShouldReturnSparseScanCellsForConfiguredBlocksOnly()
    {
        GridConfiguration config = CreateSparseConfig(
            new Vector3d(0, 0, 0),
            new Vector3d(5, 0, 5),
            scanCellSize: 2);

        Assert.True(_world.TryAddGrid(
            config,
            new[] { new VoxelIndex(0, 0, 0), new VoxelIndex(4, 0, 4) },
            out _));

        int[] missingCellKeys = GridTracer.GetCoveredScanCells(
                _world,
                new Vector3d(2, 0, 2),
                new Vector3d(3, 0, 3))
            .Select(cell => cell.CellKey)
            .ToArray();
        int[] coveredCellKeys = GridTracer.GetCoveredScanCells(
                _world,
                new Vector3d(0, 0, 0),
                new Vector3d(5, 0, 5))
            .Select(cell => cell.CellKey)
            .ToArray();

        Assert.Empty(missingCellKeys);
        Assert.Equal(new[] { 0, 8 }, coveredCellKeys);
    }

    [Fact]
    public void TraceLine_ShouldNotIncludeEndWhenSpecified()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(-10, 0, -10), new Vector3d(10, 0, 10)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];

        Vector3d start = new(-5, 0, -5);
        Vector3d end = new(5, 0, 5);

        List<Voxel> tracedVoxels = new();

        foreach (var gridVoxelSet in GridTracer.TraceLine(_world, start, end, includeEnd: false))
        {
            if (gridVoxelSet.Grid.GridIndex == gridIndex)
                tracedVoxels.AddRange(gridVoxelSet.Voxels);
        }

        Assert.NotEmpty(tracedVoxels);

        grid.TryGetVoxel(end, out Voxel endVoxel);

        // Ensure that the last voxel is not the end voxel
        Assert.NotEqual(endVoxel, tracedVoxels.Last());
    }

    [Fact]
    public void TraceLine2D_ShouldReturnCorrectVoxels()
    {
        _world.TryAddGrid(
            new GridConfiguration(new Vector3d(-10, 0, -10), new Vector3d(10, 0, 10)),
            out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];

        Vector2d start = new(-5, -5);
        Vector2d end = new(5, 5);

        List<Voxel> tracedVoxels = new();

        foreach (var gridVoxelSet in GridTracer.TraceLine(_world, start, end, includeEnd: true))
        {
            if (gridVoxelSet.Grid.GridIndex == gridIndex)
                tracedVoxels.AddRange(gridVoxelSet.Voxels);
        }

        Assert.NotEmpty(tracedVoxels);

        grid.TryGetVoxel(start.ToVector3d(Fixed64.Zero), out Voxel startVoxel);
        grid.TryGetVoxel(end.ToVector3d(Fixed64.Zero), out Voxel endVoxel);

        // Ensure the start and end voxels are included
        Assert.Equal(startVoxel.WorldIndex, tracedVoxels.First().WorldIndex);
        Assert.Equal(endVoxel.WorldIndex, tracedVoxels.Last().WorldIndex);
    }

    [Fact]
    public void TraceLine2D_ShouldMatchEquivalentVector3dTraceOnExplicitLayer()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(8, 2, 8)),
            out _));
        Vector2d start = Vector2d.FromDouble(1.2, 1.2);
        Vector2d end = Vector2d.FromDouble(6.8, 4.8);
        Fixed64 layerY = (Fixed64)2;

        WorldVoxelIndex[] expected = CopyCoveredVoxelIndices(GridTracer.TraceLine(
            _world,
            GridPlane2d.ToWorld(start, layerY),
            GridPlane2d.ToWorld(end, layerY),
            includeEnd: true));
        WorldVoxelIndex[] actual = CopyCoveredVoxelIndices(GridTracer.TraceLine(
            _world,
            start,
            end,
            includeEnd: true,
            layerY: layerY));

        Assert.Equal(expected, actual);
        Assert.All(actual, index => Assert.Equal(2, index.VoxelIndex.y));
    }

    [Fact]
    public void TraceLine2D_ShouldPreservePositionalPaddingAndIncludeEndMeaning()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(8, 0, 8)),
            out _));
        Vector2d start = new(1, 1);
        Vector2d end = new(5, 1);
        Fixed64 padding = Fixed64.One;

        WorldVoxelIndex[] expected = CopyCoveredVoxelIndices(GridTracer.TraceLine(
            _world,
            GridPlane2d.ToWorld(start),
            GridPlane2d.ToWorld(end),
            padding,
            includeEnd: false));
        WorldVoxelIndex[] actual = CopyCoveredVoxelIndices(GridTracer.TraceLine(
            _world,
            start,
            end,
            padding,
            includeEnd: false));
        WorldVoxelIndex[] unpadded = CopyCoveredVoxelIndices(GridTracer.TraceLine(
            _world,
            GridPlane2d.ToWorld(start),
            GridPlane2d.ToWorld(end),
            includeEnd: false));

        Assert.Equal(expected, actual);
        Assert.NotEqual(unpadded, actual);
    }

    [Fact]
    public void TraceLine_ShouldFullyCoverAllVoxelsBetweenTwoPoints()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(-10, 0, -10), new Vector3d(10, 0, 10)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];

        Vector3d start = new(-5, 0, -5);
        Vector3d end = new(5, 0, 5);

        var tracedVoxels = GridTracer.TraceLine(_world, start, end, includeEnd: true)
            .SelectMany(set => set.Voxels).ToList();

        Assert.NotEmpty(tracedVoxels);
        Assert.Contains(tracedVoxels, voxel => voxel.WorldPosition == start);
        Assert.Contains(tracedVoxels, voxel => voxel.WorldPosition == end);
    }

    [Fact]
    public void TraceLine_ShouldBeStableForEquivalentFractionalEndpoints()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(10, 0, 10)),
            out _));

        Vector3d[] firstTrace = GridTracer.TraceLine(
                _world,
                Vector3d.FromDouble(1.01, 0, 1.01),
                Vector3d.FromDouble(5.01, 0, 5.01),
                includeEnd: true)
            .SelectMany(set => set.Voxels)
            .Select(voxel => voxel.WorldPosition)
            .ToArray();

        Vector3d[] secondTrace = GridTracer.TraceLine(
                _world,
                Vector3d.FromDouble(1.99, 0, 1.99),
                Vector3d.FromDouble(5.49, 0, 5.49),
                includeEnd: true)
            .SelectMany(set => set.Voxels)
            .Select(voxel => voxel.WorldPosition)
            .ToArray();

        Assert.Equal(firstTrace, secondTrace);
    }

    [Fact]
    public void TraceLine_ShouldRespectDescendingDirectionAfterSnapping()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(-10, 0, -10), new Vector3d(10, 0, 10)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];

        Vector3d start = Vector3d.FromDouble(5.8, 0, 5.8);
        Vector3d end = Vector3d.FromDouble(-5.2, 0, -5.2);

        Vector3d[] tracedPositions = GridTracer.TraceLine(_world, start, end, includeEnd: true)
            .SelectMany(set => set.Voxels)
            .Select(voxel => voxel.WorldPosition)
            .ToArray();

        Assert.NotEmpty(tracedPositions);
        Assert.Contains(new Vector3d(0, 0, 0), tracedPositions);
        Assert.True(grid.TryGetVoxel(start, out Voxel startVoxel));
        Assert.True(grid.TryGetVoxel(end, out Voxel endVoxel));
        Assert.Equal(startVoxel.WorldPosition, tracedPositions.First());
        Assert.Equal(endVoxel.WorldPosition, tracedPositions.Last());
    }

    [Fact]
    public void Blocker_ShouldOnlyAffectSnappedBounds()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(-50, 0, -50), new Vector3d(50, 0, 50)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];

        FixedBoundBox boundingBox = FixedBoundBox.FromMinMax(Vector3d.FromDouble(-5.3, 0, -5.3), Vector3d.FromDouble(5.8, 0, 5.8));
        var blocker = new BoundsBlocker(_world, boundingBox);
        blocker.ApplyBlockage();

        Vector3d snappedMin = grid.FloorToGrid(boundingBox.Min);
        Vector3d snappedMax = grid.CeilToGrid(boundingBox.Max);

        foreach (var coveredVoxels in GridTracer.GetCoveredVoxels(_world, boundingBox.Min, boundingBox.Max))
        {
            foreach (var voxel in coveredVoxels.Voxels)
            {
                Assert.True(voxel.WorldPosition.X >= snappedMin.X
                    && voxel.WorldPosition.X <= snappedMax.X, "Voxel X coordinate is out of bounds");
                Assert.True(voxel.WorldPosition.Y >= snappedMin.Y
                    && voxel.WorldPosition.Y <= snappedMax.Y, "Voxel Y coordinate is out of bounds");
                Assert.True(voxel.WorldPosition.Z >= snappedMin.Z
                    && voxel.WorldPosition.Z <= snappedMax.Z, "Voxel Z coordinate is out of bounds");
            }
        }
    }

    [Fact]
    public void GetCoveredVoxels2D_ShouldMatchEquivalentVector3dBounds()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(6, 2, 6)),
            out _));
        Vector2d boundsMin = new(1, 1);
        Vector2d boundsMax = new(3, 4);
        Fixed64 layerY = (Fixed64)2;

        WorldVoxelIndex[] expected = CopyCoveredVoxelIndices(GridTracer.GetCoveredVoxels(
            _world,
            GridPlane2d.ToWorld(boundsMin, layerY),
            GridPlane2d.ToWorld(boundsMax, layerY)));
        WorldVoxelIndex[] actual = CopyCoveredVoxelIndices(GridTracer.GetCoveredVoxels(
            _world,
            boundsMin,
            boundsMax,
            layerY));

        Assert.Equal(expected, actual);
        Assert.All(actual, index => Assert.Equal(2, index.VoxelIndex.y));
    }

    [Fact]
    public void GetCoveredVoxels2D_ShouldHandleDescendingBoundsPaddingAndMultiGridCoverage()
    {
        ResetWorld(spatialGridCellSize: 4);

        try
        {
            Assert.True(_world.TryAddGrid(
                new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(3, 0, 3)),
                out ushort firstGridIndex));
            Assert.True(_world.TryAddGrid(
                new GridConfiguration(new Vector3d(4, 0, 0), new Vector3d(7, 0, 3)),
                out ushort secondGridIndex));
            Vector2d boundsMin = Vector2d.FromDouble(4.2, 2.2);
            Vector2d boundsMax = Vector2d.FromDouble(2.8, 0.8);
            Fixed64 padding = Fixed64.One;

            WorldVoxelIndex[] expected = CopyCoveredVoxelIndices(GridTracer.GetCoveredVoxels(
                _world,
                GridPlane2d.ToWorld(boundsMin),
                GridPlane2d.ToWorld(boundsMax),
                padding));
            WorldVoxelIndex[] actual = CopyCoveredVoxelIndices(GridTracer.GetCoveredVoxels(
                _world,
                boundsMin,
                boundsMax,
                padding: padding));

            Assert.Equal(expected, actual);
            Assert.Contains(actual, index => index.GridIndex == firstGridIndex);
            Assert.Contains(actual, index => index.GridIndex == secondGridIndex);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void GetCoveredScanCells_ShouldUsePaddedSnappedBoundsForSpatialHashLookup()
    {
        ResetWorld(spatialGridCellSize: 10);

        try
        {
            Assert.True(_world.TryAddGrid(
                new GridConfiguration(new Vector3d(10, 0, 0), new Vector3d(19, 0, 9),
                    layout: new GridLayout(new GridDimensions(2))),
                out _));

            ScanCell[] coveredScanCells = GridTracer.GetCoveredScanCells(
                _world,
                Vector3d.FromDouble(9.6, 0, 0),
                Vector3d.FromDouble(9.6, 0, 0),
                padding: Fixed64.One).ToArray();

            Assert.NotEmpty(coveredScanCells);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void GetCoveredScanCells2D_ShouldMatchEnumerableAndCallerOwnedVector3dPaths()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(8, 2, 8),
                layout: new GridLayout(new GridDimensions(2))),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Assert.True(grid.TryGetScanCell(new Vector3d(0, 0, 0), out ScanCell staleCell));
        Vector2d boundsMin = new(1, 1);
        Vector2d boundsMax = new(5, 5);
        Fixed64 layerY = (Fixed64)2;
        SwiftList<ScanCell> results = new();
        GridScanScratch scratch = new();

        (ushort GridIndex, int CellKey)[] expected = CopyCoveredScanCells(GridTracer.GetCoveredScanCells(
            _world,
            GridPlane2d.ToWorld(boundsMin, layerY),
            GridPlane2d.ToWorld(boundsMax, layerY)));
        (ushort GridIndex, int CellKey)[] actual = CopyCoveredScanCells(GridTracer.GetCoveredScanCells(
            _world,
            boundsMin,
            boundsMax,
            layerY));

        Assert.Equal(expected, actual);

        results.Add(staleCell);
        GridTracer.GetCoveredScanCellsInto(_world, boundsMin, boundsMax, results, layerY);
        Assert.Equal(expected, CopyCoveredScanCells(results));
        Assert.DoesNotContain(staleCell, results);

        results.Add(staleCell);
        GridTracer.GetCoveredScanCellsInto(_world, boundsMin, boundsMax, results, scratch, layerY);
        Assert.Equal(expected, CopyCoveredScanCells(results));
        Assert.DoesNotContain(staleCell, results);
    }

    [Fact]
    public void GetCoveredScanCellsArea_ShouldMatchVector2dAndCallerOwnedPaths()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(8, 2, 8),
                layout: new GridLayout(new GridDimensions(2))),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Assert.True(grid.TryGetScanCell(new Vector3d(0, 0, 0), out ScanCell staleCell));
        FixedBoundArea area = FixedBoundArea.FromMinMax(new Vector2d(1, 1), new Vector2d(5, 5));
        Fixed64 layerY = (Fixed64)2;
        SwiftList<ScanCell> results = new();
        GridScanScratch scratch = new();

        (ushort GridIndex, int CellKey)[] expected = CopyCoveredScanCells(GridTracer.GetCoveredScanCells(
            _world,
            area.Min,
            area.Max,
            layerY));
        (ushort GridIndex, int CellKey)[] actual = CopyCoveredScanCells(GridTracer.GetCoveredScanCells(
            _world,
            area,
            layerY));

        Assert.Equal(expected, actual);

        results.Add(staleCell);
        GridTracer.GetCoveredScanCellsInto(_world, area, results, layerY);
        Assert.Equal(expected, CopyCoveredScanCells(results));
        Assert.DoesNotContain(staleCell, results);

        results.Add(staleCell);
        GridTracer.GetCoveredScanCellsInto(_world, area, results, scratch, layerY);
        Assert.Equal(expected, CopyCoveredScanCells(results));
        Assert.DoesNotContain(staleCell, results);
    }

    [Fact]
    public void GetCoveredVoxelsInto_ShouldValidateClearAndFillCallerOwnedResults()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(4, 0, 4)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Assert.True(grid.TryGetVoxel(new Vector3d(0, 0, 0), out Voxel staleVoxel));
        SwiftList<Voxel> results = new();
        GridTraceScratch scratch = new();

        Assert.Throws<ArgumentNullException>(() => GridTracer.GetCoveredVoxelsInto(
            _world,
            Vector3d.Zero,
            Vector3d.Zero,
            (SwiftList<Voxel>)null));
        Assert.Throws<ArgumentNullException>(() => GridTracer.GetCoveredVoxelsInto(
            _world,
            Vector3d.Zero,
            Vector3d.Zero,
            (SwiftList<Voxel>)null,
            scratch));
        Assert.Throws<ArgumentNullException>(() => GridTracer.GetCoveredVoxelsInto(
            _world,
            Vector3d.Zero,
            Vector3d.Zero,
            results,
            (GridTraceScratch)null));

        WorldVoxelIndex[] expected = CopyCoveredVoxelIndices(GridTracer.GetCoveredVoxels(
            _world,
            new Vector3d(2, 0, 2),
            new Vector3d(4, 0, 4)));

        results.Add(staleVoxel);
        GridTracer.GetCoveredVoxelsInto(
            _world,
            new Vector3d(2, 0, 2),
            new Vector3d(4, 0, 4),
            results);

        Assert.Equal(expected, CopyCoveredVoxelIndices(results));
        Assert.DoesNotContain(staleVoxel, results);

        results.Add(staleVoxel);
        GridTracer.GetCoveredVoxelsInto(
            _world,
            new Vector3d(2, 0, 2),
            new Vector3d(4, 0, 4),
            results,
            scratch);

        Assert.Equal(expected, CopyCoveredVoxelIndices(results));
        Assert.DoesNotContain(staleVoxel, results);

        GridWorld inactiveWorld = GridWorldTestFactory.CreateWorld();
        inactiveWorld.Dispose();
        results.Add(staleVoxel);

        GridTracer.GetCoveredVoxelsInto(
            null,
            Vector3d.Zero,
            Vector3d.Zero,
            results);

        Assert.Empty(results);

        results.Add(staleVoxel);
        GridTracer.GetCoveredVoxelsInto(
            null,
            Vector3d.Zero,
            Vector3d.Zero,
            results,
            scratch);

        Assert.Empty(results);

        results.Add(staleVoxel);

        GridTracer.GetCoveredVoxelsInto(
            inactiveWorld,
            Vector3d.Zero,
            Vector3d.Zero,
            results,
            scratch);

        Assert.Empty(results);
    }

    [Fact]
    public void GetCoveredVoxelsInto2D_ShouldMatchEnumerableAndCallerOwnedVector3dPaths()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(8, 2, 8)),
            out _));
        Vector2d boundsMin = new(1, 1);
        Vector2d boundsMax = new(5, 5);
        Fixed64 layerY = (Fixed64)2;
        SwiftList<Voxel> results = new();
        GridTraceScratch scratch = new();

        WorldVoxelIndex[] expected = CopyCoveredVoxelIndices(GridTracer.GetCoveredVoxels(
            _world,
            GridPlane2d.ToWorld(boundsMin, layerY),
            GridPlane2d.ToWorld(boundsMax, layerY)));
        WorldVoxelIndex[] actual = CopyCoveredVoxelIndices(GridTracer.GetCoveredVoxels(
            _world,
            boundsMin,
            boundsMax,
            layerY));

        Assert.Equal(expected, actual);

        GridTracer.GetCoveredVoxelsInto(_world, boundsMin, boundsMax, results, layerY);
        Assert.Equal(expected, CopyCoveredVoxelIndices(results));

        GridTracer.GetCoveredVoxelsInto(_world, boundsMin, boundsMax, results, scratch, layerY);
        Assert.Equal(expected, CopyCoveredVoxelIndices(results));
    }

    [Fact]
    public void GetCoveredVoxelsArea_ShouldMatchVector2dAndCallerOwnedPaths()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(8, 2, 8)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Assert.True(grid.TryGetVoxel(new Vector3d(0, 0, 0), out Voxel staleVoxel));
        FixedBoundArea area = FixedBoundArea.FromMinMax(new Vector2d(1, 1), new Vector2d(5, 5));
        Fixed64 layerY = (Fixed64)2;
        SwiftList<Voxel> results = new();
        GridTraceScratch scratch = new();

        WorldVoxelIndex[] expected = CopyCoveredVoxelIndices(GridTracer.GetCoveredVoxels(
            _world,
            area.Min,
            area.Max,
            layerY));
        WorldVoxelIndex[] actual = CopyCoveredVoxelIndices(GridTracer.GetCoveredVoxels(
            _world,
            area,
            layerY));

        Assert.Equal(expected, actual);

        results.Add(staleVoxel);
        GridTracer.GetCoveredVoxelsInto(_world, area, results, layerY);
        Assert.Equal(expected, CopyCoveredVoxelIndices(results));
        Assert.DoesNotContain(staleVoxel, results);

        results.Add(staleVoxel);
        GridTracer.GetCoveredVoxelsInto(_world, area, results, scratch, layerY);
        Assert.Equal(expected, CopyCoveredVoxelIndices(results));
        Assert.DoesNotContain(staleVoxel, results);
    }

    [Fact]
    public void GridTracerPublicEntryPoints_ShouldReturnEmptyForNullOrInactiveWorld()
    {
        GridWorld inactiveWorld = GridWorldTestFactory.CreateWorld();
        inactiveWorld.Dispose();

        Assert.Empty(GridTracer.TraceLine(null, Vector3d.Zero, Vector3d.Zero));
        Assert.Empty(GridTracer.TraceLine(inactiveWorld, Vector3d.Zero, Vector3d.Zero));
        Assert.Empty(GridTracer.GetCoveredVoxels(null, Vector3d.Zero, Vector3d.Zero));
        Assert.Empty(GridTracer.GetCoveredVoxels(inactiveWorld, Vector3d.Zero, Vector3d.Zero));
        Assert.Empty(GridTracer.GetCoveredScanCells(null, Vector3d.Zero, Vector3d.Zero));
        Assert.Empty(GridTracer.GetCoveredScanCells(inactiveWorld, Vector3d.Zero, Vector3d.Zero));
        Assert.Empty(GridTracer.GetCoveredVoxels(_world, Vector3d.Zero, Vector3d.Zero, Fixed64.Zero));
        Assert.Empty(GridTracer.GetCoveredScanCells(_world, Vector3d.Zero, Vector3d.Zero, Fixed64.Zero));
    }

    [Fact]
    public void GetCoveredScanCellsInto_ShouldValidateClearAndFillCallerOwnedResults()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(8, 0, 8),
                layout: new GridLayout(new GridDimensions(2))),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Assert.True(grid.TryGetScanCell(new Vector3d(0, 0, 0), out ScanCell staleCell));
        SwiftList<ScanCell> results = new();
        GridScanScratch scratch = new();

        Assert.Throws<ArgumentNullException>(() => GridTracer.GetCoveredScanCellsInto(
            _world,
            Vector3d.Zero,
            Vector3d.Zero,
            (SwiftList<ScanCell>)null));
        Assert.Throws<ArgumentNullException>(() => GridTracer.GetCoveredScanCellsInto(
            _world,
            Vector3d.Zero,
            Vector3d.Zero,
            (SwiftList<ScanCell>)null,
            scratch));
        Assert.Throws<ArgumentNullException>(() => GridTracer.GetCoveredScanCellsInto(
            _world,
            Vector3d.Zero,
            Vector3d.Zero,
            results,
            (GridScanScratch)null));

        results.Add(staleCell);

        GridTracer.GetCoveredScanCellsInto(
            _world,
            new Vector3d(4, 0, 4),
            new Vector3d(8, 0, 8),
            results);

        Assert.NotEmpty(results);
        Assert.DoesNotContain(staleCell, results);

        results.Add(staleCell);

        GridTracer.GetCoveredScanCellsInto(
            _world,
            new Vector3d(4, 0, 4),
            new Vector3d(8, 0, 8),
            results,
            scratch);

        Assert.NotEmpty(results);
        Assert.DoesNotContain(staleCell, results);

        GridWorld inactiveWorld = GridWorldTestFactory.CreateWorld();
        inactiveWorld.Dispose();
        results.Add(staleCell);

        GridTracer.GetCoveredScanCellsInto(
            null,
            Vector3d.Zero,
            Vector3d.Zero,
            results);

        Assert.Empty(results);

        results.Add(staleCell);

        GridTracer.GetCoveredScanCellsInto(
            null,
            Vector3d.Zero,
            Vector3d.Zero,
            results,
            scratch);

        Assert.Empty(results);

        results.Add(staleCell);

        GridTracer.GetCoveredScanCellsInto(
            inactiveWorld,
            Vector3d.Zero,
            Vector3d.Zero,
            results);

        Assert.Empty(results);

        results.Add(staleCell);

        GridTracer.GetCoveredScanCellsInto(
            inactiveWorld,
            Vector3d.Zero,
            Vector3d.Zero,
            results,
            scratch);

        Assert.Empty(results);
    }

    [Fact]
    public void TraceLine_ShouldReturnUniqueVoxelsAcrossMultipleSpatialCells()
    {
        ResetWorld(spatialGridCellSize: 10);

        try
        {
            Assert.True(_world.TryAddGrid(
                new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(20, 0, 0)),
                out ushort gridIndex));
            int tracedSetCount = 0;
            ushort tracedGridIndex = ushort.MaxValue;
            List<WorldVoxelIndex> tracedVoxelIndices = new();

            foreach (GridVoxelSet tracedSet in GridTracer.TraceLine(
                _world,
                new Vector3d(0, 0, 0),
                new Vector3d(35, 0, 0),
                includeEnd: false))
            {
                tracedSetCount++;
                tracedGridIndex = tracedSet.Grid.GridIndex;
                tracedVoxelIndices.AddRange(tracedSet.Voxels.Select(voxel => voxel.WorldIndex));
            }

            Assert.Equal(1, tracedSetCount);
            Assert.Equal(gridIndex, tracedGridIndex);
            Assert.Equal(
                tracedVoxelIndices.Distinct().Count(),
                tracedVoxelIndices.Count);
            Assert.Equal(21, tracedVoxelIndices.Count);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void TraceLine_ShouldPreservePerAxisDirectionWhenAxesDiffer()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(6, 2, 6)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];

        Vector3d start = Vector3d.FromDouble(5.8, 0, 5.8);
        Vector3d end = Vector3d.FromDouble(1.2, 2, 1.2);

        Vector3d[] tracedPositions = GridTracer.TraceLine(_world, start, end, includeEnd: true)
            .SelectMany(set => set.Voxels)
            .Select(voxel => voxel.WorldPosition)
            .ToArray();

        Assert.NotEmpty(tracedPositions);
        Assert.True(grid.TryGetVoxel(start, out Voxel startVoxel));
        Assert.True(grid.TryGetVoxel(end, out Voxel endVoxel));
        Assert.Equal(startVoxel.WorldPosition, tracedPositions.First());
        Assert.Equal(endVoxel.WorldPosition, tracedPositions.Last());
        Assert.Contains(new Vector3d(3, 1, 3), tracedPositions);
    }

    [Fact]
    public void TraceLine_ShouldPreserveDescendingYDirectionAfterSnapping()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(6, 2, 6)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];

        Vector3d start = Vector3d.FromDouble(1.2, 2, 1.2);
        Vector3d end = Vector3d.FromDouble(5.8, 0, 5.8);

        Vector3d[] tracedPositions = GridTracer.TraceLine(_world, start, end, includeEnd: true)
            .SelectMany(set => set.Voxels)
            .Select(voxel => voxel.WorldPosition)
            .ToArray();

        Assert.NotEmpty(tracedPositions);
        Assert.True(grid.TryGetVoxel(start, out Voxel startVoxel));
        Assert.True(grid.TryGetVoxel(end, out Voxel endVoxel));
        Assert.Equal(startVoxel.WorldPosition, tracedPositions.First());
        Assert.Equal(endVoxel.WorldPosition, tracedPositions.Last());
        Assert.Contains(new Vector3d(3, 1, 3), tracedPositions);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void TraceLine_ShouldUseHexAxialInterpolation(HexOrientation orientation)
    {
        ResetWorld(spatialGridCellSize: 64);

        try
        {
            GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
                new Fixed64(2),
                Fixed64.One,
                orientation);
            GridConfiguration configuration = CreateHexConfiguration(metrics, new VoxelIndex(3, 0, 0));
            VoxelIndex[] expected =
            {
                new(0, 0, 0),
                new(1, 0, 0),
                new(2, 0, 0),
                new(3, 0, 0)
            };

            Assert.True(_world.TryAddGrid(configuration, out _));

            Vector3d start = configuration.BoundsMin;
            Vector3d end = configuration.BoundsMin + HexCoordinateUtility.AxialToWorldOffset(expected[^1], metrics);

            VoxelIndex[] tracedIndices = GridTracer.TraceLine(_world, start, end, includeEnd: true)
                .SelectMany(set => set.Voxels)
                .Select(voxel => voxel.Index)
                .ToArray();

            Assert.Equal(expected, tracedIndices);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void TraceLine_ShouldReturnSingleHexVoxelWhenEndpointsMatch()
    {
        ResetWorld(spatialGridCellSize: 64);

        try
        {
            GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
                new Fixed64(2),
                Fixed64.One,
                HexOrientation.PointyTop);
            GridConfiguration configuration = CreateHexConfiguration(metrics, new VoxelIndex(1, 0, 1));

            Assert.True(_world.TryAddGrid(configuration, out ushort gridIndex));

            VoxelGrid grid = _world.ActiveGrids[gridIndex];
            Vector3d start = grid.BoundsMin;
            VoxelIndex[] tracedIndices = GridTracer.TraceLine(_world, start, start, includeEnd: false)
                .SelectMany(set => set.Voxels)
                .Select(voxel => voxel.Index)
                .ToArray();

            Assert.Equal(new[] { new VoxelIndex(0, 0, 0) }, tracedIndices);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void TraceLine_ShouldSkipHexCandidateGridWhenLineSegmentDoesNotIntersectGridBounds()
    {
        ResetWorld(spatialGridCellSize: 64);

        try
        {
            GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
                Fixed64.One,
                Fixed64.One,
                HexOrientation.PointyTop);
            GridConfiguration intersectedConfiguration = CreateHexConfiguration(
                new Vector3d(0, 0, 0),
                metrics,
                new VoxelIndex(3, 0, 3));
            GridConfiguration falseCandidateConfiguration = CreateHexConfiguration(
                new Vector3d(0, 0, 8),
                metrics,
                new VoxelIndex(3, 0, 3));

            Assert.True(_world.TryAddGrid(intersectedConfiguration, out ushort intersectedGridIndex));
            Assert.True(_world.TryAddGrid(falseCandidateConfiguration, out ushort falseCandidateGridIndex));

            WorldVoxelIndex[] tracedIndices = CopyCoveredVoxelIndices(GridTracer.TraceLine(
                _world,
                new Vector3d(0, 0, 0),
                new Vector3d(8, 0, 0),
                includeEnd: true));

            Assert.Contains(tracedIndices, index => index.GridIndex == intersectedGridIndex);
            Assert.DoesNotContain(tracedIndices, index => index.GridIndex == falseCandidateGridIndex);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void TraceLine_ShouldContinueSegmentWhenEnteringLaterHexGrid()
    {
        ResetWorld(spatialGridCellSize: 64);

        try
        {
            GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
                new Fixed64(2),
                Fixed64.One,
                HexOrientation.PointyTop);
            GridConfiguration rectangularConfiguration = new(
                new Vector3d(0, 0, -1),
                new Vector3d(4, 0, 3));
            GridConfiguration hexConfiguration = CreateHexConfiguration(
                new Vector3d(8, 0, 0),
                metrics,
                new VoxelIndex(3, 0, 3));

            Assert.True(_world.TryAddGrid(rectangularConfiguration, out _));
            Assert.True(_world.TryAddGrid(hexConfiguration, out ushort hexGridIndex));

            VoxelGrid hexGrid = _world.ActiveGrids[hexGridIndex];
            Vector3d start = rectangularConfiguration.BoundsMin;
            Vector3d end = hexGrid.GetWorldPosition(new VoxelIndex(3, 0, 3));
            Fixed64 entryT = (hexGrid.BoundsMin.X - start.X) / (end.X - start.X);
            Vector3d expectedHexEntry = new(
                hexGrid.BoundsMin.X,
                start.Y + (end.Y - start.Y) * entryT,
                start.Z + (end.Z - start.Z) * entryT);

            Assert.True(hexGrid.TryGetClosestVoxel(expectedHexEntry, out Voxel expectedFirstHexVoxel));

            VoxelIndex[] tracedHexIndices = GridTracer.TraceLine(_world, start, end, includeEnd: true)
                .Where(set => set.Grid.GridIndex == hexGridIndex)
                .SelectMany(set => set.Voxels)
                .Select(voxel => voxel.Index)
                .ToArray();

            Assert.NotEmpty(tracedHexIndices);
            Assert.Equal(expectedFirstHexVoxel.Index, tracedHexIndices[0]);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void TraceLine_ShouldIncludeHexBoundaryVoxelWhenEndFallsPastGridEdge()
    {
        ResetWorld(spatialGridCellSize: 64);

        try
        {
            GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
                new Fixed64(2),
                Fixed64.One,
                HexOrientation.PointyTop);
            GridConfiguration configuration = CreateHexConfiguration(metrics, new VoxelIndex(3, 0, 0));

            Assert.True(_world.TryAddGrid(configuration, out _));

            Vector3d start = configuration.BoundsMin;
            Vector3d end = configuration.BoundsMin + HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(5, 0, 0), metrics);

            VoxelIndex[] tracedIndices = GridTracer.TraceLine(_world, start, end, includeEnd: false)
                .SelectMany(set => set.Voxels)
                .Select(voxel => voxel.Index)
                .ToArray();

            Assert.Contains(new VoxelIndex(3, 0, 0), tracedIndices);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void TraceLine_ShouldIncludeConfiguredSparseHexBoundaryVoxelWhenEndFallsPastGridEdge()
    {
        ResetWorld(spatialGridCellSize: 64);

        try
        {
            GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
                new Fixed64(2),
                Fixed64.One,
                HexOrientation.PointyTop);
            VoxelIndex originIndex = new(0, 0, 0);
            VoxelIndex boundaryIndex = new(3, 0, 0);
            GridConfiguration configuration = CreateSparseHexConfiguration(metrics, boundaryIndex);

            Assert.True(_world.TryAddGrid(configuration, new[] { originIndex, boundaryIndex }, out _));

            Vector3d start = configuration.BoundsMin;
            Vector3d end = configuration.BoundsMin + HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(5, 0, 0), metrics);

            VoxelIndex[] tracedIndices = GridTracer.TraceLine(_world, start, end, includeEnd: false)
                .SelectMany(set => set.Voxels)
                .Select(voxel => voxel.Index)
                .ToArray();

            Assert.Equal(new[] { originIndex, boundaryIndex }, tracedIndices);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void TraceLine_ShouldExcludeHexEndVoxelWhenIncludeEndIsFalse()
    {
        ResetWorld(spatialGridCellSize: 64);

        try
        {
            GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
                new Fixed64(2),
                Fixed64.One,
                HexOrientation.PointyTop);
            VoxelIndex endIndex = new(3, 0, 0);
            GridConfiguration configuration = CreateHexConfiguration(metrics, endIndex);

            Assert.True(_world.TryAddGrid(configuration, out _));

            Vector3d start = configuration.BoundsMin;
            Vector3d end = configuration.BoundsMin + HexCoordinateUtility.AxialToWorldOffset(endIndex, metrics);

            VoxelIndex[] tracedIndices = GridTracer.TraceLine(_world, start, end, includeEnd: false)
                .SelectMany(set => set.Voxels)
                .Select(voxel => voxel.Index)
                .ToArray();

            Assert.DoesNotContain(endIndex, tracedIndices);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void TraceLine_IncludesHexBoundaryBeforeEndpointOutsideFootprint()
    {
        ResetWorld(spatialGridCellSize: 64);

        try
        {
            GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
                new Fixed64(2),
                Fixed64.One,
                HexOrientation.PointyTop);
            GridConfiguration configuration = CreateHexConfiguration(
                metrics,
                new VoxelIndex(3, 0, 3));

            Assert.True(_world.TryAddGrid(configuration, out _));

            VoxelGrid grid = _world.ActiveGrids[0];
            Vector3d endOutsideHexFootprint = new(
                grid.BoundsMax.X,
                grid.BoundsMin.Y,
                grid.BoundsMin.Z);
            Assert.False(grid.TryGetVoxelIndex(
                endOutsideHexFootprint,
                out _));
            Vector3d clippedBoundary = grid.FloorToGrid(
                endOutsideHexFootprint);
            Assert.True(grid.TryGetVoxelIndex(
                clippedBoundary,
                out VoxelIndex boundaryIndex));

            VoxelIndex[] tracedIndices = GridTracer.TraceLine(
                    _world,
                    grid.BoundsMin,
                    endOutsideHexFootprint,
                    includeEnd: false)
                .SelectMany(set => set.Voxels)
                .Select(voxel => voxel.Index)
                .ToArray();

            Assert.Contains(boundaryIndex, tracedIndices);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void HexCoverageQueries_ShouldSkipCandidateGridWhenBoundsDoNotOverlap()
    {
        ResetWorld(spatialGridCellSize: 1024);

        try
        {
            GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
                new Fixed64(2),
                Fixed64.One,
                HexOrientation.PointyTop);
            GridConfiguration configuration = CreateHexConfiguration(metrics, new VoxelIndex(1, 0, 1), scanCellSize: 1);

            Assert.True(_world.TryAddGrid(configuration, out ushort gridIndex));

            VoxelGrid grid = _world.ActiveGrids[gridIndex];
            Vector3d queryMin = grid.BoundsMax + new Vector3d(4, 0, 4);
            Vector3d queryMax = queryMin;

            Assert.Empty(GridTracer.GetCoveredVoxels(_world, queryMin, queryMax).ToArray());
            Assert.Empty(GridTracer.GetCoveredScanCells(_world, queryMin, queryMax).ToArray());
            Assert.False(grid.TryGetVoxelIndex(queryMin, out _));
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void GetCoveredScanCells_ShouldSkipRectangularCandidateGridWhenBoundsDoNotOverlap()
    {
        ResetWorld(spatialGridCellSize: 1024);

        try
        {
            Assert.True(_world.TryAddGrid(
                new GridConfiguration(Vector3d.Zero, new Vector3d(1, 0, 1), layout: new GridLayout(new GridDimensions(1))),
                out ushort gridIndex));

            VoxelGrid grid = _world.ActiveGrids[gridIndex];
            Vector3d query = grid.BoundsMax + Vector3d.One;

            ScanCell[] scanCells = GridTracer.GetCoveredScanCells(
                    _world,
                    query,
                    query)
                .ToArray();
            Voxel[] voxels = GridTracer.GetCoveredVoxels(_world, query, query)
                .SelectMany(set => set.Voxels)
                .ToArray();

            Assert.Empty(scanCells);
            Assert.Empty(voxels);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void GetCoveredVoxels_ShouldUseConservativeHexCoverageWhenAabbCornerIsOutsideHexFootprint()
    {
        ResetWorld(spatialGridCellSize: 64);

        try
        {
            GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
                new Fixed64(2),
                Fixed64.One,
                HexOrientation.PointyTop);
            GridConfiguration configuration = CreateHexConfiguration(metrics, new VoxelIndex(1, 0, 1));
            VoxelIndex expectedOrigin = new(0, 0, 0);
            VoxelIndex expectedEast = new(1, 0, 0);

            Assert.True(_world.TryAddGrid(configuration, out ushort gridIndex));

            VoxelGrid grid = _world.ActiveGrids[gridIndex];
            Vector3d outsideHexFootprint = new(grid.BoundsMax.X, grid.BoundsMin.Y, grid.BoundsMin.Z);
            VoxelIndex[] coveredIndices = GridTracer.GetCoveredVoxels(_world, grid.BoundsMin, outsideHexFootprint)
                .SelectMany(set => set.Voxels)
                .Select(voxel => voxel.Index)
                .ToArray();

            Assert.Contains(expectedOrigin, coveredIndices);
            Assert.Contains(expectedEast, coveredIndices);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void GetCoveredVoxels_ShouldReturnConfiguredSparseHexVoxelsOnly()
    {
        ResetWorld(spatialGridCellSize: 64);

        try
        {
            GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
                new Fixed64(2),
                Fixed64.One,
                HexOrientation.PointyTop);
            GridConfiguration configuration = CreateSparseHexConfiguration(metrics, new VoxelIndex(1, 0, 1), scanCellSize: 1);
            VoxelIndex originIndex = new(0, 0, 0);
            VoxelIndex eastIndex = new(1, 0, 0);
            VoxelIndex missingIndex = new(1, 0, 1);

            Assert.True(_world.TryAddGrid(configuration, new[] { originIndex, eastIndex }, out ushort gridIndex));

            VoxelGrid grid = _world.ActiveGrids[gridIndex];
            Vector3d outsideHexFootprint = new(grid.BoundsMax.X, grid.BoundsMin.Y, grid.BoundsMin.Z);
            VoxelIndex[] coveredIndices = GridTracer.GetCoveredVoxels(_world, grid.BoundsMin, outsideHexFootprint)
                .SelectMany(set => set.Voxels)
                .Select(voxel => voxel.Index)
                .ToArray();
            int[] coveredCellKeys = GridTracer.GetCoveredScanCells(_world, grid.BoundsMin, outsideHexFootprint)
                .Select(cell => cell.CellKey)
                .ToArray();

            Assert.Equal(new[] { originIndex, eastIndex }, coveredIndices);
            Assert.Contains(grid.GetScanCellKey(originIndex), coveredCellKeys);
            Assert.Contains(grid.GetScanCellKey(eastIndex), coveredCellKeys);
            Assert.DoesNotContain(grid.GetScanCellKey(missingIndex), coveredCellKeys);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void GetCoveredScanCells_ShouldUseConservativeHexCoverageWhenAabbCornerIsOutsideHexFootprint()
    {
        ResetWorld(spatialGridCellSize: 64);

        try
        {
            GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
                new Fixed64(2),
                Fixed64.One,
                HexOrientation.PointyTop);
            GridConfiguration configuration = CreateHexConfiguration(metrics, new VoxelIndex(1, 0, 1), scanCellSize: 1);

            Assert.True(_world.TryAddGrid(configuration, out ushort gridIndex));

            VoxelGrid grid = _world.ActiveGrids[gridIndex];
            Vector3d outsideHexFootprint = new(grid.BoundsMax.X, grid.BoundsMin.Y, grid.BoundsMin.Z);
            int[] coveredCellKeys = GridTracer.GetCoveredScanCells(_world, grid.BoundsMin, outsideHexFootprint)
                .Select(cell => cell.CellKey)
                .ToArray();

            Assert.Contains(grid.GetScanCellKey(new VoxelIndex(0, 0, 0)), coveredCellKeys);
            Assert.Contains(grid.GetScanCellKey(new VoxelIndex(1, 0, 0)), coveredCellKeys);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void GetCoveredVoxels_ShouldReturnEachCandidateGridOnce()
    {
        ResetWorld(spatialGridCellSize: 10);

        try
        {
            Assert.True(_world.TryAddGrid(
                new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(20, 0, 0)),
                out ushort gridIndex));
            int coveredSetCount = 0;
            ushort coveredGridIndex = ushort.MaxValue;
            List<WorldVoxelIndex> coveredVoxelIndices = new();

            foreach (GridVoxelSet coveredSet in GridTracer.GetCoveredVoxels(
                _world,
                new Vector3d(0, 0, 0),
                new Vector3d(20, 0, 0)))
            {
                coveredSetCount++;
                coveredGridIndex = coveredSet.Grid.GridIndex;
                coveredVoxelIndices.AddRange(coveredSet.Voxels.Select(voxel => voxel.WorldIndex));
            }

            Assert.Equal(1, coveredSetCount);
            Assert.Equal(gridIndex, coveredGridIndex);
            Assert.Equal(21, coveredVoxelIndices.Count);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void GetCoveredScanCells_ShouldReturnUniqueCellsAcrossMultipleSpatialCells()
    {
        ResetWorld(spatialGridCellSize: 10);

        try
        {
            Assert.True(_world.TryAddGrid(
                new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(20, 0, 0),
                    layout: new GridLayout(new GridDimensions(4))),
                out _));
            ScanCell[] coveredScanCells = GridTracer.GetCoveredScanCells(
                _world,
                new Vector3d(0, 0, 0),
                new Vector3d(20, 0, 0)).ToArray();

            Assert.NotEmpty(coveredScanCells);
            Assert.Equal(
                coveredScanCells.Select(cell => cell.CellKey).Distinct().Count(),
                coveredScanCells.Length);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Fact]
    public void TraceLine_PrivateIndexAppend_ShouldSkipMissingAndDuplicateHexVoxels()
    {
        ResetWorld(spatialGridCellSize: 64);

        try
        {
            GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
                new Fixed64(2),
                Fixed64.One,
                HexOrientation.PointyTop);
            VoxelIndex originIndex = new(0, 0, 0);
            VoxelIndex missingIndex = new(1, 0, 0);
            GridConfiguration configuration = CreateSparseHexConfiguration(metrics, new VoxelIndex(1, 0, 0));

            Assert.True(_world.TryAddGrid(configuration, new[] { originIndex }, out ushort gridIndex));

            VoxelGrid grid = _world.ActiveGrids[gridIndex];
            SwiftList<Voxel> voxels = new();
            SwiftHashSet<Voxel> redundancy = new();

            InvokeAddTraceVoxelByIndex(grid, missingIndex, voxels, redundancy);
            Assert.Empty(voxels);

            InvokeAddTraceVoxelByIndex(grid, originIndex, voxels, redundancy);
            InvokeAddTraceVoxelByIndex(grid, originIndex, voxels, redundancy);

            Assert.Single(voxels);
            Assert.Equal(originIndex, voxels[0].Index);
        }
        finally
        {
            ResetWorld();
        }
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(1, 0, false)]
    [InlineData(-1, 0, false)]
    [InlineData(0, 1, false)]
    [InlineData(0, -1, false)]
    public void CoveragePredicateRejectsCentersOutsideEachHorizontalBoundary(int x, int z, bool covered)
    {
        Vector3d center = new(2, 7, 3);
        Vector2d bounds = new(2 + x, 3 + z);
        Assert.Equal(covered, TopologyVoxelRangeUtility.ContainsHorizontalCenter(bounds, bounds, center));
    }

    private void ResetWorld(int spatialGridCellSize = GridWorld.DefaultSpatialGridCellSize)
    {
        _world.Dispose();
        _world = GridWorldTestFactory.CreateWorld(spatialGridCellSize);
    }

    private static (GridConfiguration Configuration, ushort OversizedIndex, ushort OrdinaryIndex)
        AddCrossTierQueryGrids(GridWorld world)
    {
        GridConfiguration oversizedConfiguration = new(
            Vector3d.Zero,
            new Vector3d(64_000, 0, 0),
            layout: new GridLayout(new GridDimensions(1), GridStorageKind.Sparse, sparseBlockSize: 1));
        Assert.True(world.TryAddGrid(
            oversizedConfiguration,
            new[] { new VoxelIndex(500, 0, 0) },
            out ushort oversizedIndex));
        Assert.True(world.TryAddGrid(
            new GridConfiguration(CrossTierQueryPoint, CrossTierQueryPoint, layout: new GridLayout(new GridDimensions(1))),
            out ushort ordinaryIndex));

        return (oversizedConfiguration, oversizedIndex, ordinaryIndex);
    }

    private static void AssertTraversalOrder(GridWorld world, ushort[] expected)
    {
        Assert.Equal(
            expected,
            GridTracer.Resident.TraceLine(
                    world,
                    CrossTierQueryPoint,
                    CrossTierQueryPoint,
                    includeEnd: true)
                .Select(set => set.Grid.GridIndex));
        Assert.Equal(
            expected,
            GridTracer.Resident.GetCoveredVoxels(
                    world,
                    CrossTierQueryPoint,
                    CrossTierQueryPoint)
                .Select(set => set.Grid.GridIndex));
        Assert.Equal(
            expected,
            GridTracer.GetCoveredScanCells(
                    world,
                    CrossTierQueryPoint,
                    CrossTierQueryPoint)
                .Select(scanCell => scanCell.GridIndex)
                .Distinct());

        SwiftList<Voxel> voxels = new();
        GridTraceScratch traceScratch = new();

        GridTracer.Resident.TraceLineInto(
            world,
            CrossTierQueryPoint,
            CrossTierQueryPoint,
            voxels,
            traceScratch,
            includeEnd: true);
        Assert.Equal(expected, voxels.Select(voxel => voxel.GridIndex).Distinct());

        GridTracer.Resident.GetCoveredVoxelsInto(
            world,
            CrossTierQueryPoint,
            CrossTierQueryPoint,
            voxels,
            traceScratch);
        Assert.Equal(expected, voxels.Select(voxel => voxel.GridIndex).Distinct());

        SwiftList<ScanCell> scanCells = new();
        GridTracer.GetCoveredScanCellsInto(
            world,
            CrossTierQueryPoint,
            CrossTierQueryPoint,
            scanCells,
            new GridScanScratch());
        Assert.Equal(expected, scanCells.Select(scanCell => scanCell.GridIndex).Distinct());
    }

    private static WorldVoxelIndex[] CopyCoveredVoxelIndices(IEnumerable<GridVoxelSet> coveredSets)
    {
        List<WorldVoxelIndex> indices = new();

        foreach (GridVoxelSet coveredSet in coveredSets)
        {
            foreach (Voxel voxel in coveredSet.Voxels)
                indices.Add(voxel.WorldIndex);
        }

        return indices.ToArray();
    }

    private static WorldVoxelIndex[] CopyCoveredVoxelIndices(IEnumerable<Voxel> coveredVoxels)
    {
        List<WorldVoxelIndex> indices = new();

        foreach (Voxel voxel in coveredVoxels)
            indices.Add(voxel.WorldIndex);

        return indices.ToArray();
    }

    private static (ushort GridIndex, int CellKey)[] CopyCoveredScanCells(IEnumerable<ScanCell> scanCells)
    {
        List<(ushort GridIndex, int CellKey)> cells = new();

        foreach (ScanCell scanCell in scanCells)
            cells.Add((scanCell.GridIndex, scanCell.CellKey));

        return cells.ToArray();
    }

    private static void InvokeAddTraceVoxelByIndex(
        VoxelGrid grid,
        VoxelIndex index,
        SwiftList<Voxel> voxels,
        SwiftHashSet<Voxel> redundancy)
    {
        MethodInfo method = typeof(GridTracer).GetMethod(
            "AddTraceVoxelByIndex",
            BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not find GridTracer.AddTraceVoxelByIndex.");

        method.Invoke(null, new object[] { grid, index, voxels, redundancy });
    }

    private static GridConfiguration CreateSparseConfig(
        Vector3d min,
        Vector3d max,
        int scanCellSize = 8)
    {
        return new GridConfiguration(
            min,
            max,
            layout: new GridLayout(new GridDimensions(scanCellSize), GridStorageKind.Sparse, sparseBlockSize: scanCellSize));
    }

    private static GridConfiguration CreateSparseHexConfiguration(
        GridTopologyMetrics metrics,
        VoxelIndex maxIndex,
        int scanCellSize = 8)
    {
        Vector3d boundsMax = HexCoordinateUtility.AxialToWorldOffset(maxIndex, metrics);
        return new GridConfiguration(
            Vector3d.Zero,
            boundsMax,
            topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: metrics,
            layout: new GridLayout(new GridDimensions(scanCellSize), GridStorageKind.Sparse, sparseBlockSize: scanCellSize));
    }

    private static GridConfiguration CreateHexConfiguration(
        GridTopologyMetrics metrics,
        VoxelIndex maxIndex,
        int scanCellSize = 8) =>
        CreateHexConfiguration(Vector3d.Zero, metrics, maxIndex, scanCellSize);

    private static GridConfiguration CreateHexConfiguration(
        Vector3d boundsMin,
        GridTopologyMetrics metrics,
        VoxelIndex maxIndex,
        int scanCellSize = 8)
    {
        Vector3d boundsMax = boundsMin + HexCoordinateUtility.AxialToWorldOffset(maxIndex, metrics);
        return new GridConfiguration(
            boundsMin,
            boundsMax,
            topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: metrics,
            layout: new GridLayout(new GridDimensions(scanCellSize)));
    }
}
