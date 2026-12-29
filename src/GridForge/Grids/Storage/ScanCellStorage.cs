//=======================================================================
// ScanCellStorage.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using SwiftCollections;

namespace GridForge.Grids.Storage;

/// <summary>Shares scan-cell lookup, range traversal and retirement across dense and sparse storage.</summary>
internal static class ScanCellStorage
{
    internal static bool TryGetScanCell(this IVoxelGridStorage storage, int key, out ScanCell? result)
    {
        result = null;
        return storage.ScanCells?.TryGetValue(key, out result) == true;
    }

    internal static void Release(SwiftSparseMap<ScanCell>? cells, ref GridChangePublication publication)
    {
        if (cells == null)
            return;

        foreach (ScanCell cell in cells.Values)
            Release(cell, ref publication);

        Pools.ScanCellMapPool.Release(cells);
    }

    internal static void Release(ScanCell cell, ref GridChangePublication publication)
    {
        if (cell.RemovePartitions(ref publication))
            Pools.ScanCellPool.Release(cell);
        else
            cell.Reset(); // An ordinary hook still borrows this instance. Never recycle it.
    }

    internal static void AddScanCellsInRange(
        this IVoxelGridStorage storage,
        VoxelGrid grid,
        int xMin,
        int yMin,
        int zMin,
        int xMax,
        int yMax,
        int zMax,
        SwiftList<ScanCell> results)
    {
        var cells = storage.ScanCells;
        if (cells == null)
            return;

        for (long x = xMin; x <= xMax; x++)
        {
            for (long y = yMin; y <= yMax; y++)
            {
                for (long z = zMin; z <= zMax; z++)
                {
                    int key = grid.GetScanCellKey((int)x, (int)y, (int)z);
                    if (key >= 0 && cells.TryGetValue(key, out ScanCell? cell))
                        results.Add(cell);
                }
            }
        }
    }
}
