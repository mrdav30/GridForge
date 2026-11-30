//=======================================================================
// GridScanScratch.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using GridForge.Spatial;
using SwiftCollections;

namespace GridForge.Grids;

/// <summary>
/// Reusable temporary storage for allocation-sensitive grid scan operations.
/// </summary>
public sealed class GridScanScratch
{
    internal SwiftList<ushort> CandidateGrids { get; } = new();

    internal SwiftList<ScanCell> ScanCells { get; } = new();

    internal SwiftHashSet<ScanCell> ScanCellRedundancy { get; } = new();

    internal SwiftHashSet<WorldVoxelIndex>? HiddenRegistrations { get; private set; }
    private SwiftList<ushort>? _remoteCandidates;
    internal SwiftList<ushort> RemoteCandidates => _remoteCandidates ??= new SwiftList<ushort>();

    internal void Hide(WorldVoxelIndex index) =>
        (HiddenRegistrations ??= new SwiftHashSet<WorldVoxelIndex>()).Add(index);

    /// <summary>
    /// Clears all temporary scan state while retaining allocated backing storage.
    /// </summary>
    public void Clear()
    {
        CandidateGrids.Clear();
        ScanCells.Clear();
        ScanCellRedundancy.Clear();
        HiddenRegistrations?.Clear();
    }
}
