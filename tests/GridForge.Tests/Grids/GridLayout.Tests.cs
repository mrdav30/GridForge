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
        new(new GridConfiguration(Vector3d.Zero, Vector3d.One,
            layout: new GridLayout(GridStorageKind.Sparse, sparseBlockSize: blockSize)), "town", 9);

    [Fact]
    public void DenseLayout_WithDefaultValuesIgnored_WritesRequiredFields()
    {
        var options = new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault };
        var dense = new GridConfiguration(Vector3d.Zero, Vector3d.One);
        string json = JsonSerializer.Serialize(dense, options);
        using JsonDocument saved = JsonDocument.Parse(json);
        Assert.Equal(0, saved.RootElement.GetProperty("Layout").GetProperty("StorageKind").GetInt32());
        Assert.Equal(dense, JsonSerializer.Deserialize<GridConfiguration>(json, options));
    }

    [Fact]
    public void InvalidLayout_RejectsBeforeEnumeratingOrPublishing()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration dense = new(Vector3d.Zero, Vector3d.One, layout: new GridLayout(sparseBlockSize: 1));
        GridConfiguration unknown = new(Vector3d.Zero, Vector3d.One, layout: new GridLayout((GridStorageKind)99));
        ulong sequence = world.ChangeSequence;
        IEnumerable<VoxelIndex> unreadable = new[] { 0 }.Select<int, VoxelIndex>(_ => throw new InvalidOperationException());
        Assert.False(default(GridConfiguration).TryNormalize(out var uninitialized));
        Assert.Equal(default, uninitialized);
        Assert.False(Town(0).Configuration.TryNormalize(out var rejectedGrid));
        Assert.Equal(default, rejectedGrid);
        Assert.False(Town(-1).Configuration.TryNormalize(out _));
        Assert.False(dense.TryNormalize(out _));
        Assert.False(unknown.TryNormalize(out _));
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
        Assert.Equal(16, descriptor.Configuration.Layout.SparseBlockSize);
        Assert.Equal(new GridDimensions(2), descriptor.Dimensions);
        Assert.True(world.TryRegisterGrid(restored, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.Equal("town", grid.Name);
        Assert.Equal(9, grid.Priority);
        Assert.Equal(descriptor.Configuration, grid.Configuration);
        Assert.Equal(16, grid.SparseBlockSize);
        Assert.Equal(descriptor.Dimensions, grid.Dimensions);
        Assert.Equal(new GridDimensions(8), grid.ScanCellDimensions);
    }

    [Fact]
    public void Json_RequiresLayoutAndRejectsMissingScanCountsAtAdmission()
    {
        // A previous root-level storage setting must not silently produce a dense grid.
        Assert.Throws<ArgumentNullException>(() => JsonSerializer.Deserialize<GridConfiguration>("""{"StorageKind":1}"""));
        var incomplete = JsonSerializer.Deserialize<GridConfiguration>("""{"Layout":{"StorageKind":1}}""");
        Assert.False(incomplete.TryNormalize(out _));
    }

    [Theory]
    [InlineData(0, 3, 8)]
    [InlineData(8, -1, 8)]
    [InlineData(8, 3, 0)]
    public void InvalidScanAxis_RejectsBeforeLoading(int x, int y, int z)
    {
        using GridWorld world = new();
        GridConfiguration config = new(Vector3d.Zero, Vector3d.One,
            layout: new GridLayout(new GridDimensions(x, y, z), GridStorageKind.Sparse));
        Assert.False(config.TryNormalize(out var descriptor));
        Assert.Equal(default, descriptor);
        IEnumerable<VoxelIndex> unreadable = new[] { 0 }.Select<int, VoxelIndex>(_ => throw new InvalidOperationException());
        Assert.False(world.TryAddGrid(config, unreadable, out _));
        Assert.Empty(world.ActiveGrids);
    }

    [Fact]
    public void MapLimits_AreCheckedIndependentlyBeforePublication()
    {
        Vector3d max = new(1023, 1023, 1023);
        GridConfiguration sparse = new(Vector3d.Zero, max, layout: new GridLayout(new GridDimensions(1), GridStorageKind.Sparse));
        Assert.False(sparse.TryNormalize(out _));

        // 2^29 scan keys and 2^27 block keys fit. The block map must still be checked
        // when an explicit scan override groups the entire grid in one cell.
        GridDimensions limit = new(2, 1, 1);
        GridConfiguration exact = new(Vector3d.Zero, max, layout: new GridLayout(limit, GridStorageKind.Sparse, sparseBlockSize: 2));
        Assert.True(exact.TryNormalize(out _));
        GridDimensions huge = new(int.MaxValue);
        GridConfiguration blocks = new(Vector3d.Zero, max, layout: new GridLayout(huge, GridStorageKind.Sparse, sparseBlockSize: 1));
        Assert.False(blocks.TryNormalize(out _));
        GridConfiguration dense = new(Vector3d.Zero, max, layout: new GridLayout(new GridDimensions(1)));
        Assert.False(dense.TryNormalize(out _));
        using GridWorld world = new();
        GridConfiguration one = new(Vector3d.Zero, Vector3d.One, layout: new GridLayout(huge));
        Assert.True(world.TryAddGrid(one, out ushort slot));
        Assert.Equal(huge, world.ActiveGrids[slot].ScanCellDimensions);
        Assert.Equal(0, world.ActiveGrids[slot].GetScanCellKey(Vector3d.One));
    }

    [Fact]
    public void ScanOverride_PreservesIndependentBlockSizeAndIdentityThroughJsonAndReuse()
    {
        using GridWorld world = new();
        GridDimensions size = new(8, 3, 8);
        GridConfiguration config = new(Vector3d.Zero, Vector3d.One, layout: new GridLayout(size, GridStorageKind.Sparse));
        var restored = JsonSerializer.Deserialize<GridConfiguration>(JsonSerializer.Serialize(config));
        Assert.Equal(config, restored);
        Assert.True(world.TryAddGrid(restored, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.Equal(size, grid.ScanCellDimensions);
        Assert.Equal(8, grid.SparseBlockSize);
        string name = grid.Name;
        Assert.True(world.TryRemoveGrid(slot));
        Assert.Equal(default, grid.ScanCellDimensions);
        Assert.Equal(default, grid.Dimensions);

        GridConfiguration scalar = new(Vector3d.Zero, Vector3d.One, layout: new GridLayout(new GridDimensions(5), GridStorageKind.Sparse));
        Assert.Equal(config.ToGridKey(), scalar.ToGridKey());
        Assert.True(world.TryAddGrid(scalar, out slot));
        Assert.Equal(name, world.ActiveGrids[slot].Name);
        Assert.Equal(new GridDimensions(5, 5, 5), world.ActiveGrids[slot].ScanCellDimensions);
        Assert.Equal(8, world.ActiveGrids[slot].SparseBlockSize);
    }

    [Theory]
    [InlineData(1, 16)]
    [InlineData(16, 1)]
    public void ExplicitLayout_RejectsUnrepresentableMapBeforeLoading(int scan, int block)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration config = new(Vector3d.Zero, new Vector3d(1023, 1023, 1023),
            layout: new GridLayout(new GridDimensions(scan), GridStorageKind.Sparse, sparseBlockSize: block));
        Assert.False(config.TryNormalize(out _));
        Assert.False(world.TryAddGrid(config, out _));
        Assert.Empty(world.ActiveGrids);
    }

    [Fact]
    public void OmittedLayout_MatchesExplicitDenseDefaultsAndPreservesGeometryAcrossStorageKinds()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration config = new(Vector3d.Zero, Vector3d.One);
        Assert.Equal(new GridLayout(new GridDimensions(8, 8, 8)), config.Layout);
        Assert.Equal(GridStorageKind.Dense, config.Layout.StorageKind);
        Assert.Null(config.Layout.SparseBlockSize);
        GridConfiguration restored = JsonSerializer.Deserialize<GridConfiguration>(JsonSerializer.Serialize(config));
        Assert.Equal(config, restored);
        Assert.True(world.TryAddGrid(restored, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        string name = grid.Name;
        Assert.Equal(new GridDimensions(8), grid.ScanCellDimensions);
        Assert.Null(grid.SparseBlockSize);
        Assert.True(world.TryRemoveGrid(slot));
        GridConfiguration custom = new(Vector3d.Zero, Vector3d.One, layout: new GridLayout(GridStorageKind.Sparse, 2));
        Assert.NotEqual(config, custom);
        Assert.True(world.TryAddGrid(custom, out slot));
        Assert.Equal(2, world.ActiveGrids[slot].SparseBlockSize);
        Assert.Equal(new GridDimensions(8), world.ActiveGrids[slot].ScanCellDimensions);
        Assert.Equal(name, world.ActiveGrids[slot].Name);
        Assert.Equal(config.ToGridKey(), world.ActiveGrids[slot].Configuration.ToGridKey());
        Assert.True(world.TryRemoveGrid(slot));
        Assert.True(world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.One), out slot));
        Assert.Null(world.ActiveGrids[slot].SparseBlockSize);
    }

    [Theory]
    [InlineData(1, 49)]
    [InlineData(2, 81)]
    [InlineData(2, 81, true)]
    [InlineData(4, 113)]
    public void MaskLayout_ChangesBlockOrderAndWorkWhileKeepingScanMembership(int edge, int budget, bool unequal = false)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridDimensions scan = unequal ? new GridDimensions(4, 3, 1) : new GridDimensions(2);
        GridConfiguration config = new(Vector3d.Zero, new Vector3d(3, 0, 3),
            layout: new GridLayout(scan, GridStorageKind.Sparse, sparseBlockSize: edge));
        var mask = new bool[4, 1, 4];
        for (int x = 0; x < 4; x++)
            for (int z = 0; z < 4; z++)
                mask[x, 0, z] = true;

        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(config), mask, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.Equal(edge, grid.SparseBlockSize);
        var cells = GridTracer.GetCoveredScanCells(world, grid.BoundsMin, grid.BoundsMax);
        Assert.Equal(unequal ? new[] { 0, 1, 2, 3 } : new[] { 0, 2, 1, 3 }, cells.Select(cell => cell.CellKey));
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
            topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, orientation),
            layout: new GridLayout(new GridDimensions(4), GridStorageKind.Sparse, sparseBlockSize: 2));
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
