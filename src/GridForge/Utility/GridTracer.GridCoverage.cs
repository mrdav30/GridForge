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
        SwiftList<ScanCell> scanCells,
        SwiftHashSet<ScanCell> voxelRedundancyCheck)
    {
        if (currentGrid.Topology.Kind == GridTopologyKind.HexPrism)
        {
            AddCoveredHexScanCellsForGrid(
                currentGrid,
                queryMin,
                queryMax,
                scanCells,
                voxelRedundancyCheck);
            return;
        }

        if (!TryGetCoveredScanCellRange(
                currentGrid,
                queryMin,
                queryMax,
                out int xMin,
                out int yMin,
                out int zMin,
                out int xMax,
                out int yMax,
                out int zMax))
        {
            return;
        }

        currentGrid.AddScanCellsInRange(
            xMin,
            yMin,
            zMin,
            xMax,
            yMax,
            zMax,
            scanCells,
            voxelRedundancyCheck);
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

    private static void AddCoveredHexScanCellsForGrid(
        VoxelGrid currentGrid,
        Vector3d queryMin,
        Vector3d queryMax,
        SwiftList<ScanCell> scanCells,
        SwiftHashSet<ScanCell> scanCellRedundancyCheck)
    {
        if (!TopologyVoxelRangeUtility.TryGetCandidateRange(
                currentGrid,
                queryMin,
                queryMax,
                out VoxelIndex minIndex,
                out VoxelIndex maxIndex))
        {
            return;
        }

        currentGrid.AddScanCellsInRange(
            minIndex.x / currentGrid.ScanCellSize,
            minIndex.y / currentGrid.ScanCellSize,
            minIndex.z / currentGrid.ScanCellSize,
            maxIndex.x / currentGrid.ScanCellSize,
            maxIndex.y / currentGrid.ScanCellSize,
            maxIndex.z / currentGrid.ScanCellSize,
            scanCells,
            scanCellRedundancyCheck);
    }
}
