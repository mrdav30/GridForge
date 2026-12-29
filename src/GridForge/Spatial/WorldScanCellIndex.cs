//=======================================================================
// WorldScanCellIndex.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using GridForge.Grids;

namespace GridForge.Spatial;

/// <summary>Identifies one materialization of a scan cell in a live world.</summary>
/// <remarks>Capture <see cref="ScanCell.WorldIndex"/> before retaining a key. Resolve it with
/// <see cref="GridWorld.TryGetScanCell"/>. Rebuild these runtime identities after loading a world.</remarks>
public readonly record struct WorldScanCellIndex
{
    /// <summary>Allocation token of the world.</summary>
    public long WorldSpawnToken { get; }
    /// <summary>Allocation token of the grid within its world.</summary>
    public long GridSpawnToken { get; }
    /// <summary>Zero for initial storage, otherwise the change that first materialized this cell.</summary>
    public ulong MaterializationSequence { get; }
    /// <summary>Flattened topology-local scan address.</summary>
    public int CellKey { get; }
    /// <summary>Reusable grid slot in the world.</summary>
    public ushort GridIndex { get; }

    internal WorldScanCellIndex(long worldSpawnToken, ushort gridIndex, long gridSpawnToken,
        int cellKey, ulong materializationSequence) =>
        (WorldSpawnToken, GridIndex, GridSpawnToken, CellKey, MaterializationSequence) =
        (worldSpawnToken, gridIndex, gridSpawnToken, cellKey, materializationSequence);
}
