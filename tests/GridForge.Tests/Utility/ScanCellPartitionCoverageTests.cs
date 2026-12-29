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

/// <summary>Checks that scan-cell traces include resident partitions across clipped boundaries and overlapping grids.</summary>
[Collection("GridForgeCollection")]
public sealed class ScanCellPartitionCoverageTests
{
    private sealed class Payload : ScanCellPartition { }

    [Theory]
    [InlineData(GridStorageKind.Dense, null)]
    [InlineData(GridStorageKind.Sparse, null)]
    [InlineData(GridStorageKind.Dense, HexOrientation.FlatTop)]
    [InlineData(GridStorageKind.Sparse, HexOrientation.FlatTop)]
    [InlineData(GridStorageKind.Dense, HexOrientation.PointyTop)]
    [InlineData(GridStorageKind.Sparse, HexOrientation.PointyTop)]
    public void Trace_NominatesEveryResidentPartitionAcrossClippedGroupFaces(
        GridStorageKind storage, HexOrientation? orientation)
    {
        using GridWorld world = new();
        var metrics = orientation.HasValue
            ? GridTopologyMetrics.Hex(Fixed64.One, (Fixed64)3, orientation.Value)
            : GridTopologyMetrics.Rectangular((Fixed64)2, (Fixed64)3, (Fixed64)4);
        Vector3d min = new(-16, -9, -20);
        Vector3d max = min + (orientation.HasValue
            ? HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(3, 2, 4), metrics)
            : new Vector3d(6, 6, 16));
        var configuration = new GridConfiguration(min, max,
            new GridLayout(new GridDimensions(3, 2, 4), storage),
            orientation.HasValue ? GridTopologyKind.HexPrism : GridTopologyKind.RectangularPrism, metrics);
        VoxelIndex[] addresses = [new(2, 1, 3), new(3, 1, 3), new(2, 2, 3), new(2, 1, 4), new(3, 2, 4)];
        Assert.True(world.TryAddGrid(configuration, addresses, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.Equal(new GridDimensions(4, 3, 5), grid.Dimensions);

        var cells = new SwiftList<ScanCell>();
        var scans = new GridScanScratch();
        GridTracer.GetCoveredScanCellsInto(world, min, max, cells, scans);
        Assert.Equal(storage == GridStorageKind.Dense ? 8 : 5, cells.Count);
        foreach (ScanCell cell in cells)
            Assert.True(cell.TryAddPartition(cell.WorldIndex, new Payload()));

        var voxels = new SwiftList<Voxel>();
        var traces = new GridTraceScratch();
        void Check(Vector3d corner, Fixed64 padding)
        {
            GridTracer.Resident.GetCoveredVoxelsInto(world, corner, corner, voxels, traces, padding);
            GridTracer.GetCoveredScanCellsInto(world, corner, corner, cells, scans, padding);
            Assert.Equal(cells.Count, cells.Select(c => c.WorldIndex).Distinct().Count());
            foreach (Voxel voxel in voxels)
            {
                Assert.True(grid.TryGetScanCell(voxel.Index, out var owner));
                Assert.Contains(owner, cells);
                Assert.True(owner.TryGetPartition<Payload>(owner.WorldIndex, out var payload));
                Assert.Equal(owner.WorldIndex, payload.WorldIndex);
            }
        }

        Vector3d step = new(Fixed64.MinIncrement, Fixed64.MinIncrement, Fixed64.MinIncrement);
        foreach (var index in addresses)
        {
            Assert.True(grid.TryGetVoxel(index, out var voxel));
            Vector3d center = voxel.WorldPosition;
            Check(center, Fixed64.Zero);
            Assert.Contains(voxel, voxels);
            Check(center - step, Fixed64.Zero);
            Check(center + step, Fixed64.Zero);
            Check(center, Fixed64.Half);
        }
    }

    [Fact]
    public void Trace_ReportsBothResidentPartitionsEvenWhenWinningSparseGridHasOnlyAHoleAtQuery()
    {
        using GridWorld world = new();
        var lower = new GridConfiguration(Vector3d.Zero, new Vector3d(3, 0, 0));
        var upper = new GridConfiguration(Vector3d.Zero, lower.BoundsMax, new GridLayout(GridStorageKind.Sparse));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(lower, "floor", 0), out ushort first));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(upper, "mask", 1),
            [new VoxelIndex(0, 0, 0)], out ushort second));

        var point = Vector3d.Right;
        Assert.True(world.ActiveGrids[first].TryGetScanCell(point, out var hidden));
        Assert.True(world.ActiveGrids[second].TryGetScanCell(point, out var mask));
        var payload = new Payload();
        Assert.True(hidden.TryAddPartition(hidden.WorldIndex, payload));
        Assert.True(mask.TryAddPartition(mask.WorldIndex, new Payload()));
        Assert.Equal(new[] { hidden, mask }, GridTracer.GetCoveredScanCells(world, point, point));
        Assert.True(hidden.TryGetPartition<Payload>(hidden.WorldIndex, out var found));
        Assert.Same(payload, found);

        var voxels = new SwiftList<Voxel>();
        var traces = new GridTraceScratch();
        GridTracer.Resident.GetCoveredVoxelsInto(world, point, point, voxels, traces);
        Assert.Equal(first, Assert.Single(voxels).GridIndex);
        GridTracer.GetCoveredVoxelsInto(world, point, point, voxels, traces);
        Assert.Empty(voxels);
        Assert.True(world.TryRemoveGrid(second));
        Assert.Same(hidden, Assert.Single(GridTracer.GetCoveredScanCells(world, point, point)));
        GridTracer.GetCoveredVoxelsInto(world, point, point, voxels, traces);
        Assert.Equal(first, Assert.Single(voxels).GridIndex);
    }
}
