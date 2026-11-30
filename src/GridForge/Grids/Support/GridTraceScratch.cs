//=======================================================================
// GridTraceScratch.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using SwiftCollections;

namespace GridForge.Grids;

/// <summary>
/// Reusable temporary storage for allocation-sensitive grid tracing and coverage operations.
/// </summary>
public sealed class GridTraceScratch
{
    internal SwiftList<ushort> CandidateGrids { get; } = new();

    internal SwiftHashSet<Voxel> VoxelRedundancy { get; } = new();

    private SwiftList<Voxel>? _residentVoxels;
    private SwiftList<ushort>? _maskCandidates;

    internal SwiftList<ushort> MaskCandidates => _maskCandidates ??= new SwiftList<ushort>();

    // Needed only for an effective bounds query with overlapping grids.
    internal SwiftList<Voxel> ResidentVoxels => _residentVoxels ??= new SwiftList<Voxel>();

    /// <summary>
    /// Clears all temporary trace state while retaining allocated backing storage.
    /// </summary>
    public void Clear()
    {
        CandidateGrids.Clear();
        VoxelRedundancy.Clear();
        _residentVoxels?.Clear();
        _maskCandidates?.Clear();
    }
}
