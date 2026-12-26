//=======================================================================
// IVoxelGridStorage.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System.Collections.Generic;
using FixedMathSharp;
using GridForge.Spatial;
using SwiftCollections;

namespace GridForge.Grids.Storage;

internal interface IVoxelGridStorage
{
    GridStorageKind Kind { get; }

    int ConfiguredVoxelCount { get; }

    SwiftSparseMap<ScanCell>? ScanCells { get; }

    void Reset(VoxelGrid grid, ref GridChangePublication publication);

    bool TryGetVoxel(int x, int y, int z, out Voxel? result);

    bool TryGetClosestVoxel(
        VoxelIndex closestIndex,
        Vector3d position,
        out Voxel? result);

    bool TryGetScanCell(int key, out ScanCell? result);

    IEnumerable<Voxel> EnumerateVoxels();

    void VisitVoxels<TVisitor>(ref TVisitor visitor)
        where TVisitor : struct, IVoxelStorageVisitor;

    // Pass a set when appending potentially overlapping ranges. Within
    // one range, each physical voxel is visited exactly once.
    void AddVoxelsInIndexRange(
        VoxelIndex min,
        VoxelIndex max,
        SwiftList<Voxel> results,
        SwiftHashSet<Voxel>? redundancy);

    void AddScanCellsInRange(
        VoxelGrid grid,
        int xMin,
        int yMin,
        int zMin,
        int xMax,
        int yMax,
        int zMax,
        SwiftList<ScanCell> results,
        SwiftHashSet<ScanCell> redundancy);
}
