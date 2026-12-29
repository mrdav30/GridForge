using System.Linq;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Spatial;
using GridForge.Utility;
using Xunit;

namespace GridForge.Grids.Tests;

/// <summary>Checks that sparse blocks and scan cells can retire independently without invalidating surviving memberships.</summary>
[Collection("GridForgeCollection")]
public class SparseBlockLifetimeTests
{
    private sealed class Region : ScanCellPartition { }
    private sealed class EditGuard : VoxelPartition { }

    private static VoxelGrid RegisterColumn(GridWorld world, params VoxelIndex[] indices)
    {
        GridConfiguration config = new(Vector3d.Zero, new Vector3d(0, 16, 0),
            layout: new GridLayout(storageKind: GridStorageKind.Sparse, sparseBlockSize: 16,
                scanCellDimensions: new GridDimensions(8, 3, 8)));
        Assert.True(world.TryAddGrid(config, indices, out ushort slot));
        return world.ActiveGrids[slot];
    }

    // Y 14 and 15 share a block. Y 15 and 16 share the clipped top scan cell.
    [Theory]
    [InlineData(14, 2)]
    [InlineData(16, 1)]
    public void RemovingLastVoxelOfBlockOrCell_PreservesNeighborTicket(int layer, int remainingInTopCell)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelIndex middle = new(0, 15, 0);
        VoxelIndex target = new(0, layer, 0);
        VoxelGrid grid = RegisterColumn(world, new VoxelIndex(0, 14, 0), middle, new VoxelIndex(0, 16, 0));
        Assert.Equal(16, grid.SparseBlockSize);
        Assert.True(grid.TryGetVoxel(middle, out Voxel survivor));
        Assert.True(grid.TryGetScanCell(middle, out ScanCell top));
        Assert.Equal(5, top.CellKey);
        Assert.Equal(2, top.ConfiguredVoxelCount);
        TestOccupant resident = new(survivor.WorldPosition);
        Assert.True(grid.TryAddVoxelOccupant(survivor, resident, out OccupantTicket ticket));

        Assert.True(grid.TryGetVoxel(target, out Voxel original));
        // A sleeping member still protects its physical voxel. The shared payload
        // remains discoverable even when an unrelated neighbor in the group changes.
        var topRegion = new Region();
        Assert.True(top.TryAddPartition(top.WorldIndex, topRegion));
        Assert.True(survivor.TryAddPartition(new EditGuard()));
        Assert.False(grid.TryRemoveVoxel(middle));
        Assert.True(grid.TryGetScanCell(target, out ScanCell targetCell));
        var oldId = targetCell.WorldIndex;
        if (layer == 14)
            Assert.True(targetCell.TryAddPartition(oldId, new Region()));
        WorldVoxelIndex address = original.WorldIndex;
        int key = original.ScanCellKey;
        TestOccupant visitor = new(original.WorldPosition);
        Assert.True(grid.TryAddVoxelOccupant(original, visitor, out OccupantTicket stale));
        Assert.False(grid.TryRemoveVoxel(target));
        Assert.True(GridOccupantManager.TryRemoveVoxelOccupant(world, address, visitor, stale));
        ObstacleToken obstacle = world.AllocateObstacleToken();
        Assert.True(grid.TryAddObstacle(original, obstacle));
        Assert.False(grid.TryRemoveVoxel(target));
        Assert.True(grid.TryRemoveObstacle(original, obstacle));
        Assert.False(grid.TryAddVoxel(target, out _));

        Assert.True(original.TryAddPartition(new EditGuard()));
        Assert.False(grid.TryRemoveVoxel(target));
        Assert.True(original.TryRemovePartition<EditGuard>());
        Assert.True(grid.TryRemoveVoxel(target));
        Assert.True(world.TryGetScanCell(topRegion.WorldIndex, out ScanCell live));
        Assert.True(live.TryGetPartition(topRegion.WorldIndex, out Region retained));
        Assert.Same(topRegion, retained);
        Assert.False(grid.TryGetScanCell(target, out _));
        Assert.Equal(layer == 16, grid.TryGetScanCell(key, out _));
        Assert.Equal(remainingInTopCell, top.ConfiguredVoxelCount);
        Assert.Equal(layer == 16 ? new[] { 14, 15 } : new[] { 15, 16 },
            GridTracer.GetCoveredVoxels(world, grid.BoundsMin, grid.BoundsMax)
                .SelectMany(set => set.Voxels).Select(v => v.Index.y));
        Assert.Equal(layer == 16 ? new[] { 4, 5 } : new[] { 5 },
            GridTracer.GetCoveredScanCells(world, grid.BoundsMin, grid.BoundsMax).Select(cell => cell.CellKey));
        Assert.True(top.TryGetOccupantAt(survivor.WorldIndex, ticket, out IVoxelOccupant found));
        Assert.Same(resident, found);

        Assert.True(grid.TryAddVoxel(target, out Voxel restored));
        Assert.Equal(key, restored.ScanCellKey);
        Assert.True(grid.TryGetScanCell(key, out ScanCell restoredCell));
        Assert.Equal(layer == 16, world.TryGetScanCell(oldId, out _));
        Assert.Equal(layer == 16, restoredCell.WorldIndex == oldId);
        Assert.Equal(layer == 16, restoredCell.TryGetPartition<Region>(oldId, out _));
        Assert.True(survivor.HasPartition<EditGuard>());
        Assert.True(grid.TryAddVoxelOccupant(restored, visitor, out OccupantTicket fresh));
        Assert.False(GridOccupantManager.TryRemoveVoxelOccupant(world, address, visitor, stale));
        Assert.True(GridScanManager.TryGetVoxelOccupant(world, address, fresh, out found));
        Assert.Same(visitor, found);
        Assert.True(grid.TryGetScanCell(middle, out ScanCell current));
        Assert.Same(top, current);
        Assert.Equal(2, current.ConfiguredVoxelCount);
        Assert.True(current.TryGetOccupantAt(survivor.WorldIndex, ticket, out found));
        Assert.Same(resident, found);
    }

    [Fact]
    public void BulkRemovalThenLiveAdds_StartWithEmptyCellsAndFreshTickets()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelIndex first = new(0, 15, 0);
        VoxelIndex last = new(0, 16, 0);
        VoxelGrid grid = RegisterColumn(world, first, last);
        Assert.True(grid.TryGetVoxel(first, out Voxel old));
        WorldVoxelIndex address = old.WorldIndex;
        TestOccupant resident = new(old.WorldPosition);
        Assert.True(grid.TryAddVoxelOccupant(old, resident, out OccupantTicket ticket));
        Assert.True(world.TryRemoveGrid(grid.GridIndex));
        Assert.False(GridOccupantManager.TryGetOccupancyTicket(world, resident, address, out _));

        grid = RegisterColumn(world);
        Assert.True(grid.TryAddVoxel(last, out _));
        Assert.True(grid.TryGetScanCell(last, out ScanCell cell));
        Assert.Equal(1, cell.ConfiguredVoxelCount);
        Assert.Empty(cell.GetOccupants());
        Assert.True(grid.TryAddVoxel(first, out Voxel live));
        Assert.True(grid.TryAddVoxelOccupant(live, resident));
        Assert.False(cell.TryGetOccupantAt(address, ticket, out _));
        Assert.True(grid.TryRemoveVoxelOccupant(live, resident));
        Assert.True(grid.TryRemoveVoxel(first));
        Assert.True(grid.TryRemoveVoxel(last));
        Assert.False(grid.TryGetScanCell(5, out _));
        Assert.Empty(grid.EnumerateVoxels());
    }
}
