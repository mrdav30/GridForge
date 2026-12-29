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

/// <summary>Verifies scan-cell addressing, physical coverage and layer selection across layouts.</summary>
[Collection("GridForgeCollection")]
public class ScanCellDimensionsTests
{
    [Theory]
    [InlineData(GridStorageKind.Dense, null)]
    [InlineData(GridStorageKind.Sparse, null)]
    [InlineData(GridStorageKind.Dense, HexOrientation.FlatTop)]
    [InlineData(GridStorageKind.Sparse, HexOrientation.FlatTop)]
    [InlineData(GridStorageKind.Dense, HexOrientation.PointyTop)]
    [InlineData(GridStorageKind.Sparse, HexOrientation.PointyTop)]
    public void UnequalAxes_ProjectLocalAddressesAndTraceClippedGroups(GridStorageKind storage, HexOrientation? hex)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        // All three footprints normalize to 10 × 5 × 7 addresses, clipping the last group on every axis.
        Vector3d max = hex switch
        {
            HexOrientation.FlatTop => new Vector3d(-3, 3, -3),
            HexOrientation.PointyTop => new Vector3d(4, 3, -11),
            _ => new Vector3d(2, 3, 4)
        };
        bool sparse = storage == GridStorageKind.Sparse;
        GridConfiguration configuration = new(new Vector3d(-16, -9, -20), max,
            topologyKind: hex.HasValue ? GridTopologyKind.HexPrism : GridTopologyKind.RectangularPrism,
            topologyMetrics: hex.HasValue ? GridTopologyMetrics.Hex(Fixed64.One, (Fixed64)3, hex.Value)
                : GridTopologyMetrics.Rectangular((Fixed64)2, (Fixed64)3, (Fixed64)4),
            layout: new GridLayout(new GridDimensions(8, 3, 5), storage, sparseBlockSize: sparse ? 16 : null));
        VoxelIndex[] addresses =
        [
            new(7, 2, 4), new(8, 2, 4), new(7, 3, 4), new(7, 2, 5),
            new(8, 2, 5), new(8, 3, 5), new(8, 4, 5), new(9, 4, 6)
        ];
        Assert.True(world.TryAddGrid(configuration, addresses, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.Equal(new GridDimensions(10, 5, 7), grid.Dimensions);
        Assert.Equal((10, 5, 7), (grid.Width, grid.Height, grid.Length));
        Assert.Equal(new GridDimensions(8, 3, 5), grid.ScanCellDimensions);
        Assert.True(grid.TryGetScanCellRange(7, out var lower, out var upper));
        Assert.Equal(new VoxelIndex(8, 3, 5), lower);
        Assert.Equal(new VoxelIndex(9, 4, 6), upper);
        Assert.True(grid.TryGetScanCellRange(3, out lower, out upper));
        Assert.Equal(new VoxelIndex(8, 3, 0), lower);
        Assert.Equal(new VoxelIndex(9, 4, 4), upper);
        Assert.Equal(!sparse, grid.TryGetScanCell(3, out _));
        Assert.False(grid.TryGetScanCellRange(8, out _, out _));
        Assert.False(grid.TryGetScanCellRange(-1, out _, out _));
        int[] keys = [0, 1, 2, 4, 5, 7, 7, 7];
        for (int i = 0; i < addresses.Length; i++)
        {
            Assert.True(grid.TryGetVoxel(addresses[i], out Voxel voxel));
            Assert.Equal(keys[i], voxel.ScanCellKey);
            Assert.Equal(keys[i], grid.GetScanCellKey(voxel.WorldPosition));
            Assert.True(grid.TryGetScanCell(addresses[i], out ScanCell cell));
            Assert.True(grid.TryGetScanCell(voxel.WorldPosition, out ScanCell byPosition));
            Assert.Same(cell, byPosition);
        }

        Assert.Equal((1, 1, 1), grid.SnapToScanCell(grid.BoundsMax));
        Assert.Equal(sparse ? 3 : 8, grid.EnumerateVoxels().Count(v => v.ScanCellKey == 7));
        Assert.Equal(sparse ? new[] { 0, 4, 2, 1, 5, 7 } : new[] { 0, 4, 2, 6, 1, 5, 3, 7 },
            GridTracer.GetCoveredScanCells(world, grid.BoundsMin, grid.BoundsMax).Select(cell => cell.CellKey));
        Assert.Contains(GridTracer.GetCoveredScanCells(world, grid.BoundsMax, grid.BoundsMax), cell => cell.CellKey == 7);

        // An address outside the physical grid can still divide into a valid group.
        Assert.Equal(-1, grid.GetScanCellKey(new VoxelIndex(-1, 0, 0)));
        Assert.Equal(-1, grid.GetScanCellKey(new VoxelIndex(10, 4, 6)));
        Assert.Equal(-1, grid.GetScanCellKey(new VoxelIndex(9, 5, 6)));
        Assert.Equal(-1, grid.GetScanCellKey(new VoxelIndex(9, 4, 7)));
        Assert.False(grid.TryGetScanCell(new VoxelIndex(9, 4, 7), out _));

        CheckLayerScans(world, grid);
    }

    [Fact]
    public void ScanCellRange_ClipsBeforeAddingLargeEdgesAndRejectsInactiveGrids()
    {
        Assert.False(new VoxelGrid().TryGetScanCellRange(0, out var min, out var max));
        Assert.Equal(default, min);
        Assert.Equal(default, max);

        using var world = new GridWorld();
        const int size = 1_200_000_000;
        const int last = 1_500_000_000;
        var layout = new GridLayout(new GridDimensions(size), GridStorageKind.Sparse, size);
        var configuration = new GridConfiguration(Vector3d.Zero, new Vector3d(last, 0, 0), layout);
        Assert.True(world.TryAddGrid(configuration, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.False(grid.TryGetScanCell(1, out _));
        Assert.True(grid.TryGetScanCellRange(1, out min, out max));
        Assert.Equal(new VoxelIndex(size, 0, 0), min);
        Assert.Equal(new VoxelIndex(last, 0, 0), max);
        Assert.Equal(1, grid.GetScanCellKey(max));
    }

    private static void CheckLayerScans(GridWorld world, VoxelGrid grid)
    {
        TestOccupant Register(int layer)
        {
            Assert.True(grid.TryGetVoxel(new VoxelIndex(8, layer, 5), out Voxel voxel));
            TestOccupant occupant = new(voxel.WorldPosition);
            Assert.True(grid.TryAddVoxelOccupant(voxel, occupant));
            return occupant;
        }

        TestOccupant center = Register(3);
        TestOccupant above = Register(4);
        TestOccupant below = Register(2);
        Assert.Equal(new IVoxelOccupant[] { below, center, above },
            GridScanManager.ScanRadius(world, center.Position, (Fixed64)3));
        Assert.Same(center, Assert.Single(GridScanManager.ScanRadius(
            world, new Vector2d(center.Position.X, center.Position.Z), (Fixed64)3, center.Position.Y)));
    }

    [Fact]
    public void MixedLayouts_RespectSparseMaskAndLayerAcrossGridSeam()
    {
        using GridWorld world = new();
        VoxelGrid floor = GridWorldTestFactory.AddGrid(world, new GridConfiguration(
            Vector3d.Zero, new Vector3d(3, 0, 2), layout: new GridLayout(new GridDimensions(2, 2, 1))));
        VoxelGrid next = GridWorldTestFactory.AddGrid(world, new GridConfiguration(
            new Vector3d(4, 0, 0), new Vector3d(6, 0, 2), layout: new GridLayout(new GridDimensions(1))));
        VoxelGrid above = GridWorldTestFactory.AddGrid(world, new GridConfiguration(
            new Vector3d(0, 1, 0), new Vector3d(3, 2, 2), layout: new GridLayout(new GridDimensions(1, 2, 3))));
        var hidden = new TestOccupant(new Vector3d(3, 0, 1));
        var neighbor = new TestOccupant(new Vector3d(4, 0, 1));
        var upper = new TestOccupant(new Vector3d(3, 1, 1));
        Assert.True(floor.TryAddVoxelOccupant(hidden));
        Assert.True(next.TryAddVoxelOccupant(neighbor));
        Assert.True(above.TryAddVoxelOccupant(upper));

        var mask = new GridConfiguration(Vector3d.Zero, floor.BoundsMax,
            layout: new GridLayout(new GridDimensions(4, 1, 3), GridStorageKind.Sparse));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(mask, "mask", 1),
            new[] { new VoxelIndex(0, 0, 0) }, out ushort slot));
        Assert.False(world.ActiveGrids[slot].TryGetScanCell(new VoxelIndex(3, 0, 1), out _));
        Assert.True(world.ActiveGrids[slot].TryGetScanCell(hidden.Position, out _));
        var resident = new SwiftList<TestOccupant>();
        GridScanManager.Resident.ScanRadiusInto(world, hidden.Position, Fixed64.One, resident, new GridScanScratch());
        Assert.Equal(new[] { hidden, neighbor, upper }, resident);
        Assert.Equal(new IVoxelOccupant[] { neighbor, upper }, GridScanManager.ScanRadius(world, hidden.Position, Fixed64.One));
        Assert.Same(neighbor, Assert.Single(GridScanManager.ScanRadius(world, new Vector2d(3, 1), Fixed64.One)));
        Assert.True(world.TryRemoveGrid(slot));
        Assert.Equal(new IVoxelOccupant[] { hidden, neighbor }, GridScanManager.ScanRadius(world, new Vector2d(3, 1), Fixed64.One));
    }

    [Fact]
    public void RectangularGroupFaces_ChangeKeysAtTheExactWorldCoordinate()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration configuration = new(new Vector3d(-16, -9, -20), new Vector3d(2, 3, 4),
            topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)2, (Fixed64)3, (Fixed64)4),
            layout: new GridLayout(new GridDimensions(8, 3, 5)));
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, configuration);
        Fixed64 step = Fixed64.MinIncrement;
        Vector3d offset = new(step, step, step);
        Assert.Equal((0, 0, 0), grid.SnapToScanCell(-offset));
        Assert.Equal((1, 1, 1), grid.SnapToScanCell(Vector3d.Zero));
        Assert.Equal((1, 1, 1), grid.SnapToScanCell(offset));
        Assert.Equal(6, grid.GetScanCellKey(new Vector3d(-step, step, step)));
        Assert.Equal(5, grid.GetScanCellKey(new Vector3d(step, -step, step)));
        Assert.Equal(3, grid.GetScanCellKey(new Vector3d(step, step, -step)));
        Assert.Equal(7, Assert.Single(GridTracer.GetCoveredScanCells(world, Vector3d.Zero, offset)).CellKey);
    }
}
