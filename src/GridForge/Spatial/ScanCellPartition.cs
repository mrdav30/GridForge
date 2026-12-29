//=======================================================================
// ScanCellPartition.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using GridForge.Grids;

namespace GridForge.Spatial;

/// <summary>Typed state attached to a single live scan cell, independent of its occupants.</summary>
/// <remarks>Attach and detach through <see cref="ScanCell"/>. Create a new instance to
/// copy the payload. A shallow clone also copies private attachment state.</remarks>
public abstract class ScanCellPartition : IPartition<ScanCell>
{
    internal PartitionAttachment<WorldScanCellIndex> Attachment;

    /// <summary>Gets the last assigned cell lifetime, including after removal.</summary>
    public WorldScanCellIndex WorldIndex => Attachment.WorldIndex;

    /// <summary>Gets whether the cell publishes this instance for lookup.</summary>
    /// <remarks>Unfinished add or removal hooks can still reserve a withdrawn instance.</remarks>
    public bool IsPartitioned => Attachment.IsPublished;

    /// <summary>Runs after publication. Throwing withdraws this instance and fails the add.</summary>
    /// <param name="cell">Borrowed parent for this operation. Retain its index for later resolution.</param>
    protected virtual void OnAddToScanCell(ScanCell cell) { }

    /// <summary>Runs after ordinary withdrawal or before bulk teardown clears the original entries.</summary>
    /// <param name="cell">Borrowed parent. Release references to it before returning.</param>
    /// <remarks>Throwing is logged and removal continues.</remarks>
    protected virtual void OnRemoveFromScanCell(ScanCell cell) { }

    void IPartition<ScanCell>.ReleaseEntry() => Attachment.ReleaseEntry();
    void IPartition<ScanCell>.NotifyAdded(ScanCell parent) => OnAddToScanCell(parent);
    void IPartition<ScanCell>.NotifyRemoved(ScanCell parent) => OnRemoveFromScanCell(parent);
}
