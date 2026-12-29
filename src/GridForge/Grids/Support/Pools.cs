//=======================================================================
// Pools.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using GridForge.Grids.Storage;
using GridForge.Spatial;
using SwiftCollections;
using SwiftCollections.Pool;

namespace GridForge.Grids;

internal static class Pools
{
    #region Grid Pooling

    /// <summary>
    /// Object pool for reusing <see cref="VoxelGrid"/> instances.
    /// </summary>
    public static readonly SwiftObjectPool<VoxelGrid> GridPool = new(createFunc: () => new VoxelGrid());

    public static void ReleaseGrid(VoxelGrid grid, ref GridChangePublication publication)
    {
        grid.Reset(ref publication);
        GridPool.Release(grid);
    }

    /// <summary>
    /// Object pool for reusing <see cref="Voxel"/> instances.
    /// </summary>
    public static readonly SwiftObjectPool<Voxel> VoxelPool = new(
        createFunc: () => new Voxel(),
        actionOnRelease: voxel => voxel.Reset()
    );

    public static readonly SwiftObjectPool<SwiftSparseMap<ScanCell>> ScanCellMapPool = new(
        createFunc: () => new SwiftSparseMap<ScanCell>(),
        actionOnRelease: map => map.Clear()
    );

    public static readonly SwiftObjectPool<SwiftSparseMap<SparseVoxelBlock>> SparseVoxelBlockMapPool = new(
        createFunc: () => new SwiftSparseMap<SparseVoxelBlock>(),
        actionOnRelease: map => map.Clear()
    );

    public static readonly SwiftObjectPool<SparseVoxelBlock> SparseVoxelBlockPool = new(
        createFunc: () => new SparseVoxelBlock(),
        actionOnRelease: block => block.Clear()
    );

    public static readonly SwiftDictionaryPool<int, int> SparseVoxelBlockCapacityPool = new();

    /// <summary>
    /// Object pool for reusing <see cref="ScanCell"/> instances.
    /// </summary>
    public static readonly SwiftObjectPool<ScanCell> ScanCellPool = new(
        createFunc: () => new ScanCell(),
        actionOnRelease: cell => cell.Reset()
    );

    #endregion

    internal static readonly SwiftObjectPool<GridTraceScratch> TraceScratchPool = new(
        createFunc: () => new GridTraceScratch(), actionOnRelease: scratch => scratch.Clear());

    internal static readonly SwiftObjectPool<GridScanScratch> ScanScratchPool = new(
        createFunc: () => new GridScanScratch(), actionOnRelease: scratch => scratch.Clear());

    #region Node Pooling

    public static readonly SwiftDictionaryPool<VoxelIndex, int> VoxelOccupantIndexPool = new();

    public static readonly SwiftListPool<(VoxelIndex Index, SwiftSlotMap<OccupantEntry> Entries)> VoxelOccupantListPool = new();

    public static readonly SwiftObjectPool<SwiftSlotMap<OccupantEntry>> VoxelOccupantBucketPool = new(
        createFunc: () => new SwiftSlotMap<OccupantEntry>(),
        actionOnRelease: bucket => bucket.Clear()
    );

    #endregion

    public static void ClearPools()
    {
        TraceScratchPool.Clear();
        ScanScratchPool.Clear();
        GridPool.Clear();
        VoxelPool.Clear();
        ScanCellMapPool.Clear();
        SparseVoxelBlockMapPool.Clear();
        SparseVoxelBlockPool.Clear();
        SparseVoxelBlockCapacityPool.Clear();
        ScanCellPool.Clear();
        VoxelOccupantIndexPool.Clear();
        VoxelOccupantListPool.Clear();
        VoxelOccupantBucketPool.Clear();
    }
}
