//=======================================================================
// GridTracer.GridCoverage.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using FixedMathSharp;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;
using SwiftCollections.Pool;

namespace GridForge.Utility;

/// <content>
/// Grid coverage utilities for resolving scan cells and voxels that intersect
/// a given world-space query bounds, including specialized handling for hex-prism topologies.
/// </content>
public static partial class GridTracer
{
    private static void AddCoveredScanCellsForGrid(
        VoxelGrid currentGrid,
        Vector3d queryMin,
        Vector3d queryMax,
        SwiftList<ScanCell> scanCells)
    {
        if (!TopologyVoxelRangeUtility.TryGetCandidateRange(currentGrid, queryMin, queryMax,
                out VoxelIndex minIndex, out VoxelIndex maxIndex))
        {
            return;
        }

        // Each resident grid appears once. Project its clipped address range
        // once so every key is unique, even where different grids overlap.
        var min = currentGrid.ScanCellDimensions.Project(minIndex);
        var max = currentGrid.ScanCellDimensions.Project(maxIndex);
        currentGrid.AddScanCellsInRange(min.x, min.y, min.z, max.x, max.y, max.z, scanCells);
    }

    private static void AddCoveredVoxelsForGrid(
        VoxelGrid currentGrid,
        Vector3d queryMin,
        Vector3d queryMax,
        SwiftList<GridVoxelSet> gridVoxelSets)
    {
        SwiftList<Voxel> voxelList = SwiftListPool<Voxel>.Shared.Rent();
        AddCoveredGridVoxels(currentGrid, queryMin, queryMax, voxelList);

        if (voxelList.Count > 0)
            gridVoxelSets.Add(new GridVoxelSet(currentGrid, voxelList));
        else
            SwiftListPool<Voxel>.Shared.Release(voxelList);
    }

    private static void AddCoveredGridVoxels(
        VoxelGrid currentGrid,
        Vector3d queryMin,
        Vector3d queryMax,
        SwiftList<Voxel> voxelList)
    {
        if (currentGrid.Topology.Kind == GridTopologyKind.HexPrism)
        {
            AddCoveredHexGridVoxels(
                currentGrid,
                queryMin,
                queryMax,
                voxelList);
            return;
        }

        if (!TopologyVoxelRangeUtility.TryGetCandidateRange(
                currentGrid,
                queryMin,
                queryMax,
                out VoxelIndex minIndex,
                out VoxelIndex maxIndex))
        {
            return;
        }

        // Grid candidates are unique. One range per grid cannot revisit a
        // physical voxel, even when resident layers share world positions.
        currentGrid.AddVoxelsInIndexRange(minIndex, maxIndex, voxelList, redundancy: null);
    }

    private static void AddCoveredHexGridVoxels(
        VoxelGrid currentGrid,
        Vector3d queryMin,
        Vector3d queryMax,
        SwiftList<Voxel> voxelList)
    {
        if (!TopologyVoxelRangeUtility.TryClipHexBounds(currentGrid, queryMin, queryMax,
                out Vector3d min, out Vector3d max))
        {
            return;
        }

        var range = new HexCoverageRange(currentGrid, min, max);
        bool bulk = voxelList.GetType() == typeof(SwiftList<Voxel>);
        if (bulk && currentGrid.StorageKind == GridStorageKind.Sparse)
        {
            currentGrid.AddSparseHexVoxels(range, voxelList);
            return;
        }

        // Custom lists can change sparse membership or replace the grid
        // during Add. Resolve each remaining address against live storage.
        GridWorld world = currentGrid.World!;
        WorldVoxelIndex identity = new WorldVoxelIndex(world.SpawnToken, currentGrid.GridIndex, currentGrid.SpawnToken, default);
        for (int q = range.FirstQ; q <= range.LastQ; q++)
        {
            range.GetRow(q, out int first, out int last);
            if (bulk)
            {
                currentGrid.AddVoxelsInIndexRange(new VoxelIndex(q, range.FirstLayer, first),
                    new VoxelIndex(q, range.LastLayer, last), voxelList, redundancy: null);
                continue;
            }

            for (int y = range.FirstLayer; y <= range.LastLayer; y++)
            {
                for (int r = first; r <= last; r++)
                {
                    if (!currentGrid.TryGetVoxel(q, y, r, out Voxel? voxel))
                        continue;

                    voxelList.Add(voxel!);
                    if (!world.TryGetGrid(identity, out _))
                        return;
                }
            }
        }
    }
}
