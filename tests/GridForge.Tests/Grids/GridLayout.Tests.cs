using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using GridForge.Utility;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public class GridLayoutTests
{
    private static GridRegistrationDefinition Town(int blockSize) =>
        new(new GridConfiguration(Vector3d.Zero, Vector3d.One, storageKind: GridStorageKind.Sparse,
            layout: new GridLayout(sparseBlockSize: blockSize)), "town", 9);

    [Fact]
    public void InvalidLayout_RejectsBeforeEnumeratingOrPublishing()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration dense = new(Vector3d.Zero, Vector3d.One, layout: new GridLayout(1));
        ulong sequence = world.ChangeSequence;
        IEnumerable<VoxelIndex> unreadable = new[] { 0 }.Select<int, VoxelIndex>(_ => throw new InvalidOperationException());
        Assert.False(Town(0).Configuration.TryNormalize(out var rejectedGrid));
        Assert.Equal(default, rejectedGrid);
        Assert.False(Town(-1).Configuration.TryNormalize(out _));
        Assert.False(dense.TryNormalize(out _));
        Assert.False(world.TryRegisterGrid(Town(0), unreadable, out ushort rejected));
        Assert.Equal(ushort.MaxValue, rejected);
        Assert.False(world.TryRegisterGrid(Town(-1), out _));
        Assert.False(world.TryAddGrid(dense, out _));
        Assert.False(world.TryRegisterGrid(Town(1), new bool[1, 1, 1], out _));
        Assert.False(world.TryRegisterGrid(Town(1), new[] { new VoxelIndex(2, 0, 0) }, out _));
        Assert.Equal(sequence, world.ChangeSequence);
        Assert.False(world.TryGetNamedGrid("town", out _));

        Assert.True(world.TryRegisterGrid(Town(int.MaxValue), out ushort slot));
        Assert.True(world.TryGetNamedGrid("town", out VoxelGrid grid));
        Assert.Equal(slot, grid.GridIndex);
        Assert.Equal(9, grid.Priority);
        Assert.Equal(int.MaxValue, grid.SparseBlockSize);
        Assert.True(grid.TryAddVoxel(new VoxelIndex(1, 1, 1), out _));
        Assert.False(world.TryRegisterGrid(Town(1), out ushort incumbent));
        Assert.Equal(slot, incumbent);
    }

    [Fact]
    public void NamedDefinition_JsonRestoresLayoutThroughNormalizationAndRegistration()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridRegistrationDefinition definition = Town(16);
        string json = JsonSerializer.Serialize(definition);
        GridRegistrationDefinition restored = JsonSerializer.Deserialize<GridRegistrationDefinition>(json);
        Assert.Equal(definition, restored);
        Assert.True(restored.Configuration.TryNormalize(out var descriptor));
        Assert.Equal(16, descriptor.Configuration.Layout?.SparseBlockSize);
        Assert.True(world.TryRegisterGrid(restored, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.Equal("town", grid.Name);
        Assert.Equal(9, grid.Priority);
        Assert.Equal(descriptor.Configuration, grid.Configuration);
        Assert.Equal(16, grid.SparseBlockSize);
        Assert.Equal(GridConfiguration.DefaultScanCellSize, grid.ScanCellSize);
    }

    [Theory]
    [InlineData(1, 16)]
    [InlineData(16, 1)]
    public void ExplicitLayout_RejectsUnrepresentableMapBeforeLoading(int scan, int block)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration config = new(Vector3d.Zero, new Vector3d(1023, 1023, 1023),
            scanCellSize: scan, storageKind: GridStorageKind.Sparse, layout: new GridLayout(block));
        Assert.False(config.TryNormalize(out _));
        Assert.False(world.TryAddGrid(config, out _));
        Assert.Empty(world.ActiveGrids);
    }

    [Fact]
    public void OmittedLayout_FollowsNormalizedScanSizeAndLeavesDenseGridsUnchanged()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration config = new(Vector3d.Zero, Vector3d.One, scanCellSize: 3, storageKind: GridStorageKind.Sparse);
        string json = JsonSerializer.Serialize(config);
        Assert.DoesNotContain("\"Layout\"", json);
        GridConfiguration restored = JsonSerializer.Deserialize<GridConfiguration>(json);
        Assert.Null(restored.Layout);
        Assert.True(world.TryAddGrid(restored, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        string name = grid.Name;
        Assert.Equal(3, grid.SparseBlockSize);
        Assert.True(world.TryRemoveGrid(slot));
        GridConfiguration custom = new(Vector3d.Zero, Vector3d.One, scanCellSize: 3,
            storageKind: GridStorageKind.Sparse, layout: new GridLayout(2));
        Assert.NotEqual(config, custom);
        Assert.True(world.TryAddGrid(custom, out slot));
        Assert.Equal(2, world.ActiveGrids[slot].SparseBlockSize);
        Assert.Equal(name, world.ActiveGrids[slot].Name);
        Assert.Equal(config.ToGridKey(), world.ActiveGrids[slot].Configuration.ToGridKey());
        Assert.True(world.TryRemoveGrid(slot));
        Assert.True(world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.One), out slot));
        Assert.Null(world.ActiveGrids[slot].SparseBlockSize);
    }

    [Theory]
    [InlineData(1, 49)]
    [InlineData(2, 81)]
    [InlineData(4, 113)]
    public void MaskLayout_ChangesBlockOrderAndWorkWhileKeepingScanMembership(int edge, int budget)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration config = new(Vector3d.Zero, new Vector3d(3, 0, 3),
            scanCellSize: 2, storageKind: GridStorageKind.Sparse, layout: new GridLayout(edge));
        var mask = new bool[4, 1, 4];
        for (int x = 0; x < 4; x++)
            for (int z = 0; z < 4; z++)
                mask[x, 0, z] = true;

        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(config), mask, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.Equal(edge, grid.SparseBlockSize);
        Assert.Equal(2, grid.ScanCellSize);
        var cells = GridTracer.GetCoveredScanCells(world, grid.BoundsMin, grid.BoundsMax);
        Assert.Equal(new[] { 0, 2, 1, 3 }, cells.Select(cell => cell.CellKey));
        Assert.All(cells, cell => Assert.Equal(4, cell.ConfiguredVoxelCount));
        var expected = grid.EnumerateVoxels().ToArray();
        Assert.Equal(16, expected.Length);
        Assert.Equal(expected.OrderBy(v => v.Index.x / edge).ThenBy(v => v.Index.z / edge),
            GridTracer.GetCoveredVoxels(world, grid.BoundsMin, grid.BoundsMax).SelectMany(set => set.Voxels));

        // One grid, sixteen addresses, sixteen result clears and the comparison allowance per address.
        var buffer = new Voxel[16];
        Assert.Equal(GridBoundedVoxelStatus.Completed, world.CollectCoveredVoxelsBounded(
            grid.BoundsMin, grid.BoundsMax, false, (ulong)budget, buffer, out ulong work, out int count, out _));
        Assert.Equal((ulong)budget, work);
        Assert.Equal(16, count);
        Assert.Equal(expected, buffer);
        Assert.Equal(GridBoundedVoxelStatus.WorkBudgetExceeded, world.CollectCoveredVoxelsBounded(
            grid.BoundsMin, grid.BoundsMax, false, work - 1, buffer, out _, out count, out _));
        Assert.Equal(15, count);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void HexGrid_BlocksCanBeSmallerThanOneScanCell(HexOrientation orientation)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration config = new(new Vector3d(-1, -2, -1), new Vector3d(15, 2, 15),
            scanCellSize: 4, topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, orientation),
            storageKind: GridStorageKind.Sparse, layout: new GridLayout(2));
        VoxelIndex first = new(0, 0, 0);
        VoxelIndex last = new(2, 1, 1);
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(config), new[] { last, first, last }, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.True(grid.TryGetScanCell(last, out ScanCell shared));
        Assert.Equal(2, shared.ConfiguredVoxelCount);
        Assert.True(grid.TryRemoveVoxel(first));
        Assert.True(grid.TryGetScanCell(last, out ScanCell remaining));
        Assert.Same(shared, remaining);
        Assert.Equal(1, remaining.ConfiguredVoxelCount);
        Assert.True(grid.TryAddVoxel(first, out Voxel restored));
        Assert.Equal(shared.CellKey, restored.ScanCellKey);
    }
}
