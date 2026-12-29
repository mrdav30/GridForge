//=======================================================================
// GridLayout.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Text.Json.Serialization;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using MemoryPack;

namespace GridForge.Configuration;

/// <summary>Immutable layout settings for a grid. Omit the layout to follow the scan cell size.</summary>
/// <remarks>Layout does not contribute to geometric identity or the derived grid name.</remarks>
[Serializable]
[MemoryPackable(GenerateType.VersionTolerant)]
public sealed partial record GridLayout
{
    /// <summary>The edge of a sparse storage block in local addresses along each axis.</summary>
    /// <value>A positive count for sparse grids.</value>
    [MemoryPackOrder(0)]
    public int SparseBlockSize { get; }

    /// <summary>Chooses the physical storage block size without changing the scan overlay.</summary>
    /// <param name="sparseBlockSize">Positive sparse block edge in addresses.</param>
    /// <remarks>Normalization requires sparse storage and at most 2^29 possible keys
    /// in each of the block and scan maps.</remarks>
    [JsonConstructor]
    [MemoryPackConstructor]
    public GridLayout(int sparseBlockSize) => SparseBlockSize = sparseBlockSize;

    internal bool IsValid(in GridConfiguration grid, in GridDimensions dimensions)
    {
        if (SparseBlockSize <= 0 || grid.StorageKind != GridStorageKind.Sparse)
            return false;

        // A direct-index map doubles capacity. Beyond 2^29 slots a growth can
        // request 2^30, which SwiftHashTools rounds to an unallocatable int.MaxValue.
        // The product is bounded by the already validated physical address count.
        int size = Math.Min(SparseBlockSize, grid.ScanCellSize);
        int width = (dimensions.Width - 1) / size + 1;
        int height = (dimensions.Height - 1) / size + 1;
        int length = (dimensions.Length - 1) / size + 1;
        return width * height * length <= 1 << 29;
    }
}
