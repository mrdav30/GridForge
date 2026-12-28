//=======================================================================
// DenseVoxelGridStorage.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using FixedMathSharp;
using GridForge.Spatial;
using SwiftCollections;

namespace GridForge.Grids.Storage;

internal sealed class DenseVoxelGridStorage : IVoxelGridStorage
{
    public GridStorageKind Kind
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => GridStorageKind.Dense;
    }

    public int ConfiguredVoxelCount { get; private set; }

    public SwiftSparseMap<ScanCell>? ScanCells { get; private set; }

    internal Voxel[]? Voxels { get; private set; }

    private int _height;
    private int _length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int Offset(int x, int y, int z) => (x * _height + y) * _length + z;

    public void Initialize(VoxelGrid grid)
    {
        _height = grid.Height;
        _length = grid.Length;
        ConfiguredVoxelCount = grid.Size;

        GenerateScanCells(grid);
        GenerateVoxels(grid);
    }

    public void Reset(VoxelGrid grid, ref GridChangePublication publication)
    {
        ReleaseVoxels(grid, ref publication);
        ReleaseScanCells();

        ConfiguredVoxelCount = 0;
        _height = 0;
        _length = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetVoxel(int x, int y, int z, out Voxel? result)
    {
        result = Voxels![Offset(x, y, z)];
        return result!.IsAllocated;
    }

    public bool TryGetClosestVoxel(
        VoxelIndex closestIndex,
        Vector3d position,
        out Voxel? result)
    {
        result = Voxels![Offset(closestIndex.x, closestIndex.y, closestIndex.z)];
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
        // The grid can be removed and its storage reused while control is
        // with a caller. A new registration always owns a different array.
        Voxel[]? source = Voxels;
        if (source == null)
            yield break;

        foreach (Voxel voxel in source)
        {
            yield return voxel;
            if (source != Voxels)
                yield break;
        }
    }

    public void VisitVoxels<TVisitor>(ref TVisitor visitor)
        where TVisitor : struct, IVoxelStorageVisitor
    {
        Voxel[]? source = Voxels;
        if (source == null)
            return;

        foreach (Voxel voxel in source)
        {
            if (!visitor.Visit(voxel) || source != Voxels)
                return;
        }
    }

    public void AddVoxelsInIndexRange(
        VoxelIndex min,
        VoxelIndex max,
        SwiftList<Voxel> results,
        SwiftHashSet<Voxel>? redundancy)
    {
        Voxel[]? source = Voxels;
        if (source == null)
            return;

        // The caller clips the range to the dense grid. Z is contiguous
        // and the entire grid fits in one array, including the last row.
        // Preserve per-item Add overrides on caller-owned lists and duplicate
        // checks on overlapping ranges (for example, sampled segments).
        bool copyRows = redundancy == null && results.GetType() == typeof(SwiftList<Voxel>);
        int rowLength = max.z - min.z + 1;
        for (int x = min.x; x <= max.x; x++)
        {
            for (int y = min.y; y <= max.y; y++)
            {
                int start = Offset(x, y, min.z);
                if (copyRows)
                {
                    results.AddRange(source.AsSpan(start, rowLength));
                    continue;
                }

                foreach (Voxel voxel in source.AsSpan(start, rowLength))
                {
                    if (redundancy != null && !redundancy.Add(voxel))
                        continue;

                    results.Add(voxel);
                    if (source != Voxels)
                        return;
                }
            }
        }
    }

    public void AddScanCellsInRange(
        VoxelGrid grid,
        int xMin,
        int yMin,
        int zMin,
        int xMax,
        int yMax,
        int zMax,
        SwiftList<ScanCell> results,
        SwiftHashSet<ScanCell> redundancy)
    {
        if (ScanCells == null)
            return;

        for (long x = xMin; x <= xMax; x++)
        {
            for (long y = yMin; y <= yMax; y++)
            {
                for (long z = zMin; z <= zMax; z++)
                {
                    int scanCellKey = grid.GetScanCellKey(
                        (int)x,
                        (int)y,
                        (int)z);
                    if (scanCellKey >= 0)
                    {
                        bool found = ScanCells.TryGetValue(scanCellKey, out ScanCell? scanCell);
                        Debug.Assert(found);
                        if (redundancy.Add(scanCell!))
                            results.Add(scanCell!);
                    }
                }
            }
        }
    }

    private void GenerateScanCells(VoxelGrid grid)
    {
        ScanCells = Pools.ScanCellMapPool.Rent();

        for (int x = 0; x < grid.ScanWidth; x++)
        {
            for (int y = 0; y < grid.ScanHeight; y++)
            {
                for (int z = 0; z < grid.ScanLength; z++)
                {
                    int cellKey = grid.GetScanCellKey(x, y, z);

                    ScanCell scanCell = Pools.ScanCellPool.Rent();
                    scanCell.Initialize(grid, cellKey);
                    ScanCells.Add(cellKey, scanCell);
                }
            }
        }
    }

    private void GenerateVoxels(VoxelGrid grid)
    {
        Voxels = new Voxel[ConfiguredVoxelCount];

        for (int x = 0; x < grid.Width; x++)
        {
            for (int y = 0; y < _height; y++)
            {
                for (int z = 0; z < _length; z++)
                {
                    VoxelIndex index = new(x, y, z);
                    Vector3d position = grid.GetWorldPosition(index);
                    Voxel voxel = Pools.VoxelPool.Rent();

                    voxel.Initialize(
                        new WorldVoxelIndex(grid.World!.SpawnToken, grid.GridIndex, grid.SpawnToken, index),
                        position,
                        grid.GetScanCellKey(index),
                        grid.IsOnBoundary(index),
                        grid.Version);

                    Voxels[Offset(x, y, z)] = voxel;
                }
            }
        }
    }

    private void ReleaseVoxels(VoxelGrid grid, ref GridChangePublication publication)
    {
        if (Voxels == null)
            return;

        foreach (Voxel voxel in Voxels)
            voxel.Reset(grid, ref publication);

        // Host callbacks on later cells can rent voxels in a different world.
        // Keep this grid's references out of the pool until its last callback returns.
        ReleaseVoxelVisitor release = default;
        VisitVoxels(ref release);
        Voxels = null;
    }

    private readonly struct ReleaseVoxelVisitor : IVoxelStorageVisitor
    {
        public bool Visit(Voxel voxel)
        {
            Pools.VoxelPool.Release(voxel);
            return true;
        }
    }

    private void ReleaseScanCells()
    {
        if (ScanCells == null)
            return;

        foreach (ScanCell cell in ScanCells.Values)
            Pools.ScanCellPool.Release(cell);

        Pools.ScanCellMapPool.Release(ScanCells);
        ScanCells = null;
    }
}
