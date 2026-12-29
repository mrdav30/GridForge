using System;
using System.Linq;
using System.Reflection;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Spatial;
using SwiftCollections;
using Xunit;

namespace GridForge.Grids.Tests;

/// <summary>Exercises dense and sparse storage at initialization, lookup and capacity boundaries.</summary>
[Collection("GridForgeCollection")]
public sealed class StorageGuardTests
{
    [Fact]
    public void DenseStorage_ShouldNoOpWhenUninitialized()
    {
        DenseVoxelGridStorage storage = new();
        CountingVoxelVisitor visitor = new(@continue: true);
        SwiftList<Voxel> voxels = new SwiftList<Voxel>();
        SwiftHashSet<Voxel> voxelRedundancy = new SwiftHashSet<Voxel>();
        SwiftList<ScanCell> scanCells = new SwiftList<ScanCell>();

        Assert.Equal(GridStorageKind.Dense, storage.Kind);
        Assert.Equal(0, storage.ConfiguredVoxelCount);
        Assert.False(storage.TryGetScanCell(0, out ScanCell scanCell));
        Assert.Null(scanCell);
        Assert.Empty(storage.EnumerateVoxels().ToArray());

        storage.AddVoxelsInIndexRange(new VoxelIndex(0, 0, 0), new VoxelIndex(1, 1, 1), voxels, voxelRedundancy);
        storage.AddScanCellsInRange(new VoxelGrid(), 0, 0, 0, 1, 1, 1, scanCells);
        storage.VisitVoxels(ref visitor);
        GridChangePublication publication = default;
        ScanCellStorage.Release(storage.ResetAndDetachScanCells(new VoxelGrid(), ref publication), ref publication);
        publication.ThrowIfFailed();

        Assert.Empty(voxels);
        Assert.Empty(scanCells);
        Assert.Equal(0, visitor.Count);
    }

    [Fact]
    public void DenseStorage_ShouldSkipDuplicateRangeResults()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Assert.True(world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(1, 0, 1)),
            out ushort gridIndex));
        VoxelGrid grid = world.ActiveGrids[gridIndex];
        DenseVoxelGridStorage storage = GetDenseStorage(grid);
        SwiftList<Voxel> voxels = new SwiftList<Voxel>();
        SwiftHashSet<Voxel> voxelRedundancy = new SwiftHashSet<Voxel>();
        SwiftList<ScanCell> scanCells = new SwiftList<ScanCell>();

        storage.AddVoxelsInIndexRange(new VoxelIndex(0, 0, 0), new VoxelIndex(1, 0, 1), voxels, voxelRedundancy);
        int firstCount = voxels.Count;
        storage.AddVoxelsInIndexRange(new VoxelIndex(0, 0, 0), new VoxelIndex(1, 0, 1), voxels, voxelRedundancy);
        storage.AddScanCellsInRange(grid, 0, 0, 0, 0, 0, 0, scanCells);
        var firstCell = Assert.Single(scanCells);
        scanCells.Clear();
        storage.AddScanCellsInRange(grid, -1, 0, 0, 0, 0, 0, scanCells);

        Assert.Equal(4, firstCount);
        Assert.Equal(firstCount, voxels.Count);
        Assert.Same(firstCell, Assert.Single(scanCells));
    }

    [Fact]
    public void SparseStorage_ShouldNoOpWhenUninitialized()
    {
        SparseVoxelGridStorage storage = new();
        CountingVoxelVisitor visitor = new(@continue: true);
        SwiftList<Voxel> voxels = new SwiftList<Voxel>();
        SwiftHashSet<Voxel> voxelRedundancy = new SwiftHashSet<Voxel>();
        SwiftList<ScanCell> scanCells = new SwiftList<ScanCell>();
        VoxelGrid grid = new VoxelGrid();

        Assert.Equal(GridStorageKind.Sparse, storage.Kind);
        Assert.Equal(0, storage.ConfiguredVoxelCount);
        Assert.False(storage.TryGetVoxel(0, 0, 0, out Voxel voxel));
        Assert.Null(voxel);
        Assert.False(storage.TryGetClosestVoxel(new VoxelIndex(0, 0, 0), Vector3d.Zero, out Voxel closest));
        Assert.Null(closest);
        Assert.False(storage.TryGetScanCell(0, out ScanCell scanCell));
        Assert.Null(scanCell);
        Assert.Empty(storage.EnumerateVoxels().ToArray());
        Assert.False(storage.TryRemoveVoxel(grid, new VoxelIndex(0, 0, 0), out ScanCell removed));
        Assert.Null(removed);

        storage.AddVoxelsInIndexRange(new VoxelIndex(0, 0, 0), new VoxelIndex(1, 1, 1), voxels, voxelRedundancy);
        storage.AddScanCellsInRange(grid, 0, 0, 0, 1, 1, 1, scanCells);
        storage.VisitVoxels(ref visitor);
        GridChangePublication publication = default;
        ScanCellStorage.Release(storage.ResetAndDetachScanCells(grid, ref publication), ref publication);
        publication.ThrowIfFailed();

        Assert.Empty(voxels);
        Assert.Empty(scanCells);
        Assert.Equal(0, visitor.Count);
    }

    [Fact]
    public void SparseStorage_VisitVoxels_ShouldStopWhenVisitorReturnsFalse()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Assert.True(world.TryAddGrid(
            new GridConfiguration(
                Vector3d.Zero,
                new Vector3d(1, 0, 0),
                layout: new GridLayout(GridStorageKind.Sparse)),
            out ushort gridIndex));
        VoxelGrid grid = world.ActiveGrids[gridIndex];
        SparseVoxelGridStorage storage = new();
        storage.Initialize(grid, new[] { new VoxelIndex(0, 0, 0), new VoxelIndex(1, 0, 0) });
        CountingVoxelVisitor visitor = new(@continue: false);

        storage.VisitVoxels(ref visitor);

        Assert.Equal(1, visitor.Count);
        GridChangePublication publication = default;
        ScanCellStorage.Release(storage.ResetAndDetachScanCells(grid, ref publication), ref publication);
        publication.ThrowIfFailed();
    }

    [Fact]
    public void SparseStorage_ShouldHandleDirectMissesAgainstInitializedMaps()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Assert.True(world.TryAddGrid(
            new GridConfiguration(
                Vector3d.Zero,
                new Vector3d(3, 0, 3),
                layout: new GridLayout(new GridDimensions(2), GridStorageKind.Sparse, sparseBlockSize: 2)),
            out ushort gridIndex));
        VoxelGrid grid = world.ActiveGrids[gridIndex];
        SparseVoxelGridStorage storage = new SparseVoxelGridStorage();
        SwiftList<ScanCell> scanCells = new SwiftList<ScanCell>();
        storage.Initialize(grid, Array.Empty<VoxelIndex>());

        Assert.False(storage.TryAddVoxel(grid, new VoxelIndex(99, 0, 0), out Voxel invalidGridVoxel));
        Assert.Null(invalidGridVoxel);

        Assert.True(storage.TryAddVoxel(grid, new VoxelIndex(0, 0, 0), out Voxel added));
        Assert.NotNull(added);
        Assert.False(storage.TryGetVoxel(0, -2, 0, out _));
        Assert.False(storage.TryGetVoxel(0, 0, -2, out _));
        Assert.False(storage.TryAddVoxel(grid, new VoxelIndex(0, 0, 0), out Voxel duplicate));
        Assert.Null(duplicate);
        Assert.False(storage.TryRemoveVoxel(grid, new VoxelIndex(-1, 0, 0), out ScanCell invalidRemoved));
        Assert.Null(invalidRemoved);
        Assert.False(storage.TryRemoveVoxel(grid, new VoxelIndex(-2, 0, 0), out ScanCell invalidCellRemoved));
        Assert.Null(invalidCellRemoved);
        Assert.False(storage.TryRemoveVoxel(grid, new VoxelIndex(2, 0, 0), out ScanCell missingBlock));
        Assert.Null(missingBlock);
        Assert.False(storage.TryRemoveVoxel(grid, new VoxelIndex(1, 0, 0), out ScanCell missing));
        Assert.Null(missing);

        Assert.True(storage.TryAddVoxel(grid, new VoxelIndex(1, 0, 0), out Voxel outOfRange));
        Assert.NotNull(outOfRange);

        storage.AddScanCellsInRange(grid, 0, 0, 0, 1, 0, 0, scanCells);
        var firstCell = Assert.Single(scanCells);
        scanCells.Clear();
        storage.AddScanCellsInRange(grid, 0, 0, 0, 1, 0, 0, scanCells);
        storage.AddScanCellsInRange(grid, 0, -1, 0, 0, -1, 0, scanCells);
        storage.AddScanCellsInRange(grid, 0, 0, -1, 0, 0, -1, scanCells);
        Assert.Same(firstCell, Assert.Single(scanCells));

        scanCells.Clear();
        storage.AddScanCellsInRange(grid, -1, 0, 0, -1, 0, 0, scanCells);
        Assert.Empty(scanCells);

        SwiftList<Voxel> voxels = new SwiftList<Voxel>();
        SwiftHashSet<Voxel> voxelRedundancy = new SwiftHashSet<Voxel>();
        storage.AddVoxelsInIndexRange(new VoxelIndex(0, 0, 0), new VoxelIndex(0, 0, 0), voxels, voxelRedundancy);
        Assert.Single(voxels);
        Assert.Same(added, voxels[0]);

        storage.AddVoxelsInIndexRange(new VoxelIndex(-4, 0, 0), new VoxelIndex(-1, 0, 0), voxels, voxelRedundancy);
        storage.AddVoxelsInIndexRange(new VoxelIndex(4, 0, 0), new VoxelIndex(4, 0, 0), voxels, voxelRedundancy);
        Assert.Single(voxels);

        voxels.Clear();
        voxelRedundancy.Clear();
        storage.AddVoxelsInIndexRange(new VoxelIndex(0, 0, 0), new VoxelIndex(3, 0, 0), voxels, voxelRedundancy);
        Assert.Equal(2, voxels.Count);
        Assert.Contains(added, voxels);
        Assert.Contains(outOfRange, voxels);

        Assert.True(storage.TryRemoveVoxel(grid, new VoxelIndex(0, 0, 0), out ScanCell removed));
        Assert.Null(removed);
        Assert.False(added.IsAllocated);
        Assert.True(storage.TryRemoveVoxel(grid, new VoxelIndex(1, 0, 0), out ScanCell retired));
        Assert.NotNull(retired);
        GridChangePublication publication = default;
        ScanCellStorage.Release(retired, ref publication);
        ScanCellStorage.Release(storage.ResetAndDetachScanCells(grid, ref publication), ref publication);
        publication.ThrowIfFailed();
    }

    [Fact]
    public void SparseStorage_ClosestTreeCapacity_ShouldFitBothChildrenWithoutOverflow()
    {
        Assert.Equal(1, InvokeGetClosestVoxelTreeCapacity(1));
        Assert.Equal(4, InvokeGetClosestVoxelTreeCapacity(2));
        Assert.Equal(int.MaxValue, InvokeGetClosestVoxelTreeCapacity(int.MaxValue));
    }

    [Fact]
    public void SparseVoxelBlock_ShouldNoOpWhenUninitialized()
    {
        SparseVoxelBlock block = new SparseVoxelBlock();
        SwiftList<Voxel> voxels = new SwiftList<Voxel>();
        SwiftHashSet<Voxel> voxelRedundancy = new SwiftHashSet<Voxel>();
        VoxelGrid grid = new VoxelGrid();
        VoxelIndex index = new VoxelIndex(0, 0, 0);

        Assert.False(block.TryGetVoxel(index, out Voxel voxel));
        Assert.Null(voxel);
        Assert.False(block.TryDetachVoxel(index, out Voxel removed));
        Assert.Null(removed);

        block.AddVoxelsInIndexRange(index, index, voxels, voxelRedundancy);
        GridChangePublication publication = default;
        block.ResetVoxels(grid, ref publication);
        block.Clear();
        publication.ThrowIfFailed();

        Assert.Empty(voxels);
        Assert.Equal(0, block.Count);
    }

    [Fact]
    public void SparseVoxelBlock_ShouldGrowFromZeroCapacityAndReuseExistingCapacity()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Assert.True(world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(1, 0, 0)),
            out ushort gridIndex));
        VoxelGrid grid = world.ActiveGrids[gridIndex];
        SparseVoxelBlock block = new SparseVoxelBlock();

        block.Initialize(capacity: 0);

        Assert.True(block.TryAddVoxel(grid, new VoxelIndex(0, 0, 0), out Voxel first));
        Assert.NotNull(first);
        Assert.True(block.TryAddVoxel(grid, new VoxelIndex(1, 0, 0), out Voxel second));
        Assert.NotNull(second);
        Assert.Equal(2, block.Count);

        SwiftList<Voxel> voxels = new SwiftList<Voxel>();
        SwiftHashSet<Voxel> redundancy = new SwiftHashSet<Voxel>();
        block.AddVoxelsInIndexRange(
            new VoxelIndex(0, 0, 0),
            new VoxelIndex(0, 0, 0),
            voxels,
            redundancy);

        Assert.Single(voxels);
        Assert.Same(first, voxels[0]);

        block.AddVoxelsInIndexRange(
            new VoxelIndex(0, 0, 0),
            new VoxelIndex(0, 0, 0),
            voxels,
            redundancy);
        Assert.Single(voxels);

        GridChangePublication publication = default;
        block.ResetVoxels(grid, ref publication);
        block.Clear();
        publication.ThrowIfFailed();
    }

    private static DenseVoxelGridStorage GetDenseStorage(VoxelGrid grid)
    {
        FieldInfo field = typeof(VoxelGrid).GetField(
            "_denseStorage",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not find VoxelGrid._denseStorage.");

        return (DenseVoxelGridStorage)field.GetValue(grid);
    }

    private static int InvokeGetClosestVoxelTreeCapacity(int voxelCapacity)
    {
        MethodInfo method = typeof(SparseVoxelGridStorage).GetMethod(
            "GetClosestVoxelTreeCapacity",
            BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not find SparseVoxelGridStorage.GetClosestVoxelTreeCapacity.");

        return (int)method.Invoke(null, new object[] { voxelCapacity });
    }

    private struct CountingVoxelVisitor : IVoxelStorageVisitor
    {
        private readonly bool _continue;
        public int Count;

        public CountingVoxelVisitor(bool @continue)
        {
            _continue = @continue;
            Count = 0;
        }

        public bool Visit(Voxel voxel)
        {
            Count++;
            return _continue;
        }
    }
}
