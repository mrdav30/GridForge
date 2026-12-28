//=======================================================================
// SparseVoxelGridStorage.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using FixedMathSharp;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;
using SwiftCollections.Query;

namespace GridForge.Grids.Storage;

internal sealed class SparseVoxelGridStorage : IVoxelGridStorage
{
    public GridStorageKind Kind
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => GridStorageKind.Sparse;
    }

    public int ConfiguredVoxelCount { get; private set; }

    public SwiftSparseMap<ScanCell>? ScanCells { get; private set; }

    private SwiftSparseMap<SparseVoxelBlock>? _blocks;
    private Voxel[]? _voxels;
    private int _scanCellSize;
    private int _scanWidth;
    private int _scanHeight;
    private int _scanLength;
    private int _scanLayerSize;
    private SwiftFixedBVH<Voxel>? _closestVoxelTree;
    private int[]? _closestQueryStack;

    public void Initialize(VoxelGrid grid, VoxelIndex[] configuredVoxels)
    {
        _scanCellSize = grid.ScanCellSize;
        _scanWidth = grid.ScanWidth;
        _scanHeight = grid.ScanHeight;
        _scanLength = grid.ScanLength;
        _scanLayerSize = grid.ScanWidth * grid.ScanHeight;

        ConfiguredVoxelCount = configuredVoxels.Length;
        if (ConfiguredVoxelCount == 0)
            return;

        SwiftDictionary<int, int> blockCapacities = Pools.SparseVoxelBlockCapacityPool.Rent();
        try
        {
            CountConfiguredVoxelsPerBlock(grid, configuredVoxels, blockCapacities);
            ScanCells = Pools.ScanCellMapPool.Rent();
            _blocks = Pools.SparseVoxelBlockMapPool.Rent();
            _voxels = ArrayPool<Voxel>.Shared.Rent(ConfiguredVoxelCount);
            _closestVoxelTree = new SwiftFixedBVH<Voxel>(GetClosestVoxelTreeCapacity(ConfiguredVoxelCount));

            for (int i = 0; i < configuredVoxels.Length; i++)
            {
                VoxelIndex index = configuredVoxels[i];
                int cellKey = grid.GetScanCellKey(index);

                if (!_blocks.TryGetValue(cellKey, out SparseVoxelBlock? block))
                {
                    block = Pools.SparseVoxelBlockPool.Rent();
                    block.Initialize(grid, cellKey, blockCapacities[cellKey]);
                    _blocks.Add(cellKey, block);
                    ScanCells.Add(cellKey, block.ScanCell!);
                }

                Voxel voxel = block.AddPreparedVoxel(grid, index);
                _voxels[i] = voxel;
                AddVoxelToClosestTree(voxel, ConfiguredVoxelCount);
            }
        }
        finally
        {
            Pools.SparseVoxelBlockCapacityPool.Release(blockCapacities);
        }
    }

    public void Reset(VoxelGrid grid, ref GridChangePublication publication)
    {
        ReleaseBlocks(grid, ref publication);
        ReleaseScanCells();
        ReleaseVoxelCache();
        ReleaseClosestVoxelTree();

        ConfiguredVoxelCount = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetVoxel(int x, int y, int z, out Voxel? result)
    {
        result = null;
        SparseVoxelBlock? block = FindBlock(x, y, z);
        return block != null && block.TryGetVoxel(new VoxelIndex(x, y, z), out result);
    }

    internal bool TryInspectVoxel(VoxelIndex index, ulong limit, ref ulong work, out Voxel? result)
    {
        result = null;
        SparseVoxelBlock? block = FindBlock(index.x, index.y, index.z);
        if (block == null)
            return true;

        // Every comparison removes at least half the remaining entries, rounded up.
        // Reserve from the sorted block's live count before inspecting any voxel.
        ulong comparisons = 0;
        for (int remaining = block.Count; remaining != 0; remaining >>= 1)
            comparisons++;

        if (comparisons > limit - work)
            return false;

        work += comparisons;
        if (!block.TryGetVoxel(index, out result))
            result = null;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private SparseVoxelBlock? FindBlock(int x, int y, int z)
    {
        if (_blocks == null)
            return null;

        _blocks.TryGetValue(GetScanCellKey(x, y, z), out SparseVoxelBlock? block);
        return block;
    }

    public bool TryGetClosestVoxel(
        VoxelIndex closestIndex,
        Vector3d position,
        out Voxel? result)
    {
        result = null;

        if (_voxels == null || ConfiguredVoxelCount == 0)
            return false;

        if (TryGetVoxel(closestIndex.x, closestIndex.y, closestIndex.z, out result))
            return true;

        result = GetClosestVoxelFromTree(position);
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetScanCell(int key, out ScanCell? result)
    {
        result = null;
        return ScanCells?.TryGetValue(key, out result) == true;
    }

    public IEnumerable<Voxel> EnumerateVoxels()
    {
        if (_voxels == null)
            yield break;

        for (int i = 0; i < ConfiguredVoxelCount; i++)
            yield return _voxels[i];
    }

    public void VisitVoxels<TVisitor>(ref TVisitor visitor)
        where TVisitor : struct, IVoxelStorageVisitor
    {
        if (_voxels == null)
            return;

        for (int i = 0; i < ConfiguredVoxelCount; i++)
        {
            if (!visitor.Visit(_voxels[i]))
                return;
        }
    }

    public bool TryAddVoxel(VoxelGrid grid, VoxelIndex index, out Voxel? voxel, ulong materializationSequence = 0)
    {
        voxel = null;
        int cellKey = grid.GetScanCellKey(index);
        if (cellKey < 0)
            return false;

        EnsureStorageMaps();

        if (!_blocks!.TryGetValue(cellKey, out SparseVoxelBlock? block))
        {
            block = Pools.SparseVoxelBlockPool.Rent();
            block.Initialize(grid, cellKey, capacity: 1);
            _blocks.Add(cellKey, block);
            ScanCells!.Add(cellKey, block.ScanCell!);
        }

        if (!block!.TryAddVoxel(grid, index, out voxel, materializationSequence))
            return false;

        AddVoxelToCache(voxel!);
        AddVoxelToClosestTree(voxel!, ConfiguredVoxelCount + 1);
        ConfiguredVoxelCount++;
        return true;
    }

    public bool TryRemoveVoxel(VoxelGrid grid, VoxelIndex index, out Voxel? voxel)
    {
        voxel = null;
        if (_blocks == null)
            return false;

        int cellKey = grid.GetScanCellKey(index);
        if (cellKey < 0)
            return false;

        if (!_blocks.TryGetValue(cellKey, out SparseVoxelBlock? block))
            return false;

        if (!block!.TryDetachVoxel(index, out voxel))
            return false;

        // Keep the index and position live until both lookup structures release the voxel.
        RemoveVoxelFromCache(index);
        RemoveVoxelFromClosestTree(voxel!);
        ConfiguredVoxelCount--;
        voxel!.Reset(grid);
        Pools.VoxelPool.Release(voxel);

        if (block.Count == 0)
            ReleaseBlock(cellKey, block);

        ReleaseEmptyStorageMapsIfNeeded();
        return true;
    }

    // The configured cache is sorted by Q, layer, R. Block traversal can
    // reorder layers. Only ordinary lists reach this path, so Add cannot
    // invoke a host callback while the cache is in use.
    internal void AddHexVoxels(in HexCoverageRange range, SwiftList<Voxel> results)
    {
        for (int q = range.FirstQ; q <= range.LastQ; q++)
        {
            range.GetRow(q, out int first, out int last);
            for (int layer = range.FirstLayer; layer <= range.LastLayer; layer++)
            {
                TryFindVoxelCacheIndex(new VoxelIndex(q, layer, first), out int start);
                if (start == ConfiguredVoxelCount)
                    return;

                // The insertion point skips missing columns and layers. Resume
                // at the first configured one and recompute its row limits.
                VoxelIndex next = _voxels![start].Index;
                if (next.x > q)
                {
                    q = next.x - 1;
                    break;
                }
                if (next.y > layer)
                {
                    layer = next.y - 1;
                    continue;
                }

                VoxelIndex end = new VoxelIndex(q, layer, last);
                for (int i = start; i < ConfiguredVoxelCount && _voxels[i].Index.CompareTo(end) <= 0; i++)
                    results.Add(_voxels[i]);
            }
        }
    }

    public void AddVoxelsInIndexRange(
        VoxelIndex min,
        VoxelIndex max,
        SwiftList<Voxel> results,
        SwiftHashSet<Voxel>? redundancy)
    {
        if (_blocks == null || _scanCellSize <= 0)
            return;

        int scanXMin = min.x / _scanCellSize;
        int scanYMin = min.y / _scanCellSize;
        int scanZMin = min.z / _scanCellSize;
        int scanXMax = max.x / _scanCellSize;
        int scanYMax = max.y / _scanCellSize;
        int scanZMax = max.z / _scanCellSize;

        for (long scanX = scanXMin; scanX <= scanXMax; scanX++)
        {
            for (long scanY = scanYMin; scanY <= scanYMax; scanY++)
            {
                for (long scanZ = scanZMin; scanZ <= scanZMax; scanZ++)
                {
                    int cellKey = GetScanCellKeyFromScanCoordinates(
                        (int)scanX,
                        (int)scanY,
                        (int)scanZ);
                    if (cellKey >= 0 && _blocks.TryGetValue(cellKey, out SparseVoxelBlock? block))
                        block.AddVoxelsInIndexRange(min, max, results, redundancy);
                }
            }
        }
    }

    public void AddScanCellsInRange(
        VoxelGrid _,
        int xMin,
        int yMin,
        int zMin,
        int xMax,
        int yMax,
        int zMax,
        SwiftList<ScanCell> results,
        SwiftHashSet<ScanCell> redundancy)
    {
        if (_blocks == null)
            return;

        for (long x = xMin; x <= xMax; x++)
        {
            for (long y = yMin; y <= yMax; y++)
            {
                for (long z = zMin; z <= zMax; z++)
                {
                    int cellKey = GetScanCellKeyFromScanCoordinates(
                        (int)x,
                        (int)y,
                        (int)z);
                    if (cellKey >= 0
                        && _blocks.TryGetValue(cellKey, out SparseVoxelBlock? block)
                        && redundancy.Add(block.ScanCell!))
                    {
                        results.Add(block.ScanCell!);
                    }
                }
            }
        }
    }

    private static void CountConfiguredVoxelsPerBlock(
        VoxelGrid grid,
        VoxelIndex[] configuredVoxels,
        SwiftDictionary<int, int> result)
    {
        result.EnsureCapacity(configuredVoxels.Length);
        for (int i = 0; i < configuredVoxels.Length; i++)
        {
            int key = grid.GetScanCellKey(configuredVoxels[i]);
            if (result.TryGetValue(key, out int count))
                result[key] = count + 1;
            else
                result.Add(key, 1);
        }
    }

    private void EnsureStorageMaps()
    {
        ScanCells ??= Pools.ScanCellMapPool.Rent();
        _blocks ??= Pools.SparseVoxelBlockMapPool.Rent();
    }

    private void AddVoxelToCache(Voxel voxel)
    {
        EnsureVoxelCacheCapacity(ConfiguredVoxelCount + 1);
        TryFindVoxelCacheIndex(voxel.Index, out int insertIndex);

        if (insertIndex < ConfiguredVoxelCount)
            Array.Copy(_voxels!, insertIndex, _voxels!, insertIndex + 1, ConfiguredVoxelCount - insertIndex);

        _voxels![insertIndex] = voxel;
    }

    private void AddVoxelToClosestTree(Voxel voxel, int targetVoxelCount)
    {
        _closestVoxelTree ??= new SwiftFixedBVH<Voxel>(GetClosestVoxelTreeCapacity(targetVoxelCount));
        _closestVoxelTree.EnsureCapacity(GetClosestVoxelTreeCapacity(targetVoxelCount));
        _closestVoxelTree.Insert(voxel, CreateVoxelPointBounds(voxel));
        EnsureClosestQueryStackCapacity(_closestVoxelTree.NodePool.Length);
    }

    private void RemoveVoxelFromClosestTree(Voxel voxel)
    {
        _closestVoxelTree!.Remove(voxel);
        if (_closestVoxelTree.Count == 0)
            ReleaseClosestVoxelTree();
    }

    private void RemoveVoxelFromCache(VoxelIndex index)
    {
        Voxel[] voxels = _voxels!;
        TryFindVoxelCacheIndex(index, out int voxelArrayIndex);

        int moveCount = ConfiguredVoxelCount - voxelArrayIndex - 1;
        if (moveCount > 0)
            Array.Copy(voxels, voxelArrayIndex + 1, voxels, voxelArrayIndex, moveCount);

        voxels[ConfiguredVoxelCount - 1] = null!;
        if (ConfiguredVoxelCount == 1)
        {
            ArrayPool<Voxel>.Shared.Return(voxels, clearArray: true);
            _voxels = null;
        }
    }

    private void EnsureVoxelCacheCapacity(int minCapacity)
    {
        if (_voxels != null && _voxels.Length >= minCapacity)
            return;

        int capacity = _voxels == null
            ? minCapacity
            : Math.Max(minCapacity, _voxels.Length << 1);
        Voxel[] replacement = ArrayPool<Voxel>.Shared.Rent(capacity);

        if (_voxels != null)
        {
            Array.Copy(_voxels, replacement, ConfiguredVoxelCount);
            ArrayPool<Voxel>.Shared.Return(_voxels, clearArray: true);
        }

        _voxels = replacement;
    }

    private bool TryFindVoxelCacheIndex(VoxelIndex index, out int voxelArrayIndex)
    {
        voxelArrayIndex = 0;
        Voxel[] voxels = _voxels!;

        int min = 0;
        int max = ConfiguredVoxelCount - 1;
        while (min <= max)
        {
            int mid = min + ((max - min) >> 1);
            int compare = voxels[mid].Index.CompareTo(index);
            if (compare == 0)
            {
                voxelArrayIndex = mid;
                return true;
            }

            if (compare < 0)
                min = mid + 1;
            else
                max = mid - 1;
        }

        voxelArrayIndex = min;
        return false;
    }

    private Voxel GetClosestVoxelFromTree(Vector3d position)
    {
        Voxel best = _voxels![0];
        ClosestQueryDistance bestDistance = new ClosestQueryDistance(position, best.WorldPosition);
        SwiftBVHNode<Voxel, FixedBoundVolume>[] nodes = _closestVoxelTree!.NodePool;
        EnsureClosestQueryStackCapacity(nodes.Length);
        int[] stack = _closestQueryStack!;
        int count = 1;
        stack[0] = _closestVoxelTree.RootNodeIndex;

        while (count > 0)
        {
            ref SwiftBVHNode<Voxel, FixedBoundVolume> node = ref nodes[stack[--count]];
            while (!node.IsLeaf)
            {
                int near = node.LeftChildIndex;
                int far = node.RightChildIndex;
                Fixed64 nearDistance = GetBoundsDistanceSquared(position, nodes[near].Bounds);
                Fixed64 farDistance = GetBoundsDistanceSquared(position, nodes[far].Bounds);
                if (nearDistance > farDistance)
                {
                    (near, far) = (far, near);
                    (nearDistance, farDistance) = (farDistance, nearDistance);
                }
                if (bestDistance.Excludes(nearDistance))
                    break;

                // Descend immediately. Only the pending farther subtree needs a stack slot.
                if (!bestDistance.Excludes(farDistance))
                    stack[count++] = far;
                node = ref nodes[near];
            }

            if (node.IsLeaf)
            {
                Voxel candidate = node.Value;
                ClosestQueryDistance distance = new ClosestQueryDistance(position, candidate.WorldPosition);
                int comparison = distance.CompareTo(bestDistance, position);
                if (comparison < 0 || (comparison == 0 && candidate.Index.CompareTo(best.Index) < 0))
                {
                    best = candidate;
                    bestDistance = distance;
                }
            }
        }
        return best;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Fixed64 GetBoundsDistanceSquared(Vector3d point, FixedBoundVolume bounds)
    {
        Fixed64 x = GetAxisDistance(point.X, bounds.Min.X, bounds.Max.X);
        Fixed64 y = GetAxisDistance(point.Y, bounds.Min.Y, bounds.Max.Y);
        Fixed64 z = GetAxisDistance(point.Z, bounds.Min.Z, bounds.Max.Z);
        return x * x + y * y + z * z;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Fixed64 GetAxisDistance(Fixed64 value, Fixed64 min, Fixed64 max) =>
        value < min ? min - value : value > max ? value - max : Fixed64.Zero;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static FixedBoundVolume CreateVoxelPointBounds(Voxel voxel) =>
        new(voxel.WorldPosition, voxel.WorldPosition);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetClosestVoxelTreeCapacity(int voxelCapacity)
    {
        if (voxelCapacity <= 1)
            return 1;

        return voxelCapacity > int.MaxValue / 2
            ? int.MaxValue
            : voxelCapacity << 1;
    }

    private void EnsureClosestQueryStackCapacity(int minCapacity)
    {
        if (_closestQueryStack != null && _closestQueryStack.Length >= minCapacity)
            return;

        int[] replacement = ArrayPool<int>.Shared.Rent(minCapacity);
        if (_closestQueryStack != null)
            ArrayPool<int>.Shared.Return(_closestQueryStack);

        _closestQueryStack = replacement;
    }

    private void ReleaseBlock(int cellKey, SparseVoxelBlock block)
    {
        ScanCells!.Remove(cellKey);
        _blocks!.Remove(cellKey);
        Pools.SparseVoxelBlockPool.Release(block);
    }

    private void ReleaseEmptyStorageMapsIfNeeded()
    {
        if (ConfiguredVoxelCount != 0)
            return;

        Pools.SparseVoxelBlockMapPool.Release(_blocks!);
        _blocks = null;

        Pools.ScanCellMapPool.Release(ScanCells!);
        ScanCells = null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetScanCellKey(int x, int y, int z)
    {
        int scanX = x / _scanCellSize;
        int scanY = y / _scanCellSize;
        int scanZ = z / _scanCellSize;

        return GetScanCellKeyFromScanCoordinates(scanX, scanY, scanZ);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetScanCellKeyFromScanCoordinates(int scanX, int scanY, int scanZ)
    {
        if ((uint)scanX >= (uint)_scanWidth
            || (uint)scanY >= (uint)_scanHeight
            || (uint)scanZ >= (uint)_scanLength)
        {
            return -1;
        }

        return scanX + scanY * _scanWidth + scanZ * _scanLayerSize;
    }

    private void ReleaseBlocks(VoxelGrid grid, ref GridChangePublication publication)
    {
        if (_blocks == null)
            return;

        Span<SparseVoxelBlock> blocks = _blocks.Values;
        // Index lookup in a later callback still reads these blocks. Renting
        // even one of their voxels elsewhere would invalidate the sorted keys.
        for (int i = 0; i < blocks.Length; i++)
            blocks[i].ResetVoxels(grid, ref publication);
        for (int i = 0; i < blocks.Length; i++)
            Pools.SparseVoxelBlockPool.Release(blocks[i]);

        Pools.SparseVoxelBlockMapPool.Release(_blocks);
        _blocks = null;
    }

    private void ReleaseScanCells()
    {
        if (ScanCells == null)
            return;

        Pools.ScanCellMapPool.Release(ScanCells);
        ScanCells = null;
    }

    private void ReleaseVoxelCache()
    {
        if (_voxels != null)
            ArrayPool<Voxel>.Shared.Return(_voxels, clearArray: true);

        _voxels = null;
        _scanCellSize = 0;
        _scanWidth = 0;
        _scanHeight = 0;
        _scanLength = 0;
        _scanLayerSize = 0;
    }

    private void ReleaseClosestVoxelTree()
    {
        _closestVoxelTree?.Clear();
        _closestVoxelTree = null;

        if (_closestQueryStack != null)
            ArrayPool<int>.Shared.Return(_closestQueryStack);

        _closestQueryStack = null;
    }
}
