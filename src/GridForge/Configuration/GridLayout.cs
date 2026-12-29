//=======================================================================
// GridLayout.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Text.Json.Serialization;
using GridForge.Grids.Storage;
using MemoryPack;

namespace GridForge.Configuration;

/// <summary>Immutable storage and scan settings for one grid.</summary>
/// <remarks>Layout does not affect geometric identity or the derived grid name.
/// Both storage kinds support scan dimensions. Sparse block sizing is independent.</remarks>
[Serializable]
[MemoryPackable(GenerateType.VersionTolerant)]
public sealed partial record GridLayout
{
    /// <summary>Default scan dimensions, eight local addresses per axis.</summary>
    public static GridDimensions DefaultScanCellDimensions { get; } = new(8);

    /// <summary>Default sparse block edge in local addresses.</summary>
    public const int DefaultSparseBlockSize = 8;

    /// <summary>Dense storage with the default scan dimensions.</summary>
    public static GridLayout Default { get; } = new();

    // Slot 0 was the former non-nullable block override. Never reuse it.
    /// <summary>Dense grids materialize every voxel. Sparse grids materialize configured addresses.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    [MemoryPackOrder(1)]
    public GridStorageKind StorageKind { get; }

    /// <summary>Block edge in local addresses, or null for dense storage.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [MemoryPackOrder(2)]
    public int? SparseBlockSize { get; }

    /// <summary>Addresses in each scan group, clipped to the grid at its edges.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    [MemoryPackOrder(3)]
    public GridDimensions ScanCellDimensions { get; }

    /// <summary>Uses the default scan dimensions with the requested storage.</summary>
    /// <param name="storageKind">Physical voxel storage kind.</param>
    /// <param name="sparseBlockSize">Positive edge for sparse storage only. Defaults to eight.</param>
    public GridLayout(GridStorageKind storageKind = GridStorageKind.Dense, int? sparseBlockSize = null)
        : this(DefaultScanCellDimensions, storageKind, sparseBlockSize) { }

    /// <summary>Chooses the scan counts independently of physical storage.</summary>
    /// <param name="scanCellDimensions">Positive local counts in X/Y/Z or Q/layer/R order.</param>
    /// <param name="storageKind">Physical voxel storage kind.</param>
    /// <param name="sparseBlockSize">Positive edge for sparse storage only. Defaults to eight.</param>
    /// <remarks>Grid normalization checks both maps before registration.</remarks>
    [JsonConstructor]
    [MemoryPackConstructor]
    public GridLayout(GridDimensions scanCellDimensions, GridStorageKind storageKind = GridStorageKind.Dense,
        int? sparseBlockSize = null)
    {
        StorageKind = storageKind;
        SparseBlockSize = storageKind == GridStorageKind.Sparse ? sparseBlockSize ?? DefaultSparseBlockSize : sparseBlockSize;
        ScanCellDimensions = scanCellDimensions;
    }

    internal bool IsValid(GridDimensions dimensions)
    {
        GridDimensions scan = ScanCellDimensions;
        if (scan.X <= 0 || scan.Y <= 0 || scan.Z <= 0 || !FitsMap(dimensions.GroupedBy(scan)))
            return false;

        if (StorageKind == GridStorageKind.Dense)
            return SparseBlockSize == null;

        int edge = SparseBlockSize.GetValueOrDefault();
        return StorageKind == GridStorageKind.Sparse && edge > 0 && FitsMap(dimensions.GroupedBy(new GridDimensions(edge)));
    }

    // Each product is bounded by the validated physical address count. Beyond 2^29
    // direct-index slots, doubling can round up to an unallocatable int.MaxValue.
    private static bool FitsMap(GridDimensions groups) =>
        groups.X * groups.Y * groups.Z <= 1 << 29;
}
