//=======================================================================
// VoxelPartition.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System.Threading;
using GridForge.Grids;

namespace GridForge.Spatial;

/// <summary>Provides voxel-local metadata or behavior that one voxel at a time can retain.</summary>
/// <remarks>Attach and detach the instance through the voxel's partition methods. Different
/// voxels can hold distinct instances of the same concrete class. To copy a partition, construct
/// a new instance and copy its payload. A shallow clone also copies private attachment state.</remarks>
public abstract class VoxelPartition
{
    // An add hook can remove its own entry, and a removal hook can outlive the add.
    // Keep the add claim until the add returns and the entry reserved until removal completes.
    private int _addInProgress;
    private volatile EntryState _entryState;

    private enum EntryState : byte
    {
        Free,
        Published,
        Removing
    }

    /// <summary>Gets the world-scoped index most recently assigned by an attaching voxel.</summary>
    /// <value>The default index before the first attachment. Detachment preserves the last
    /// index. See <see cref="IsPartitioned"/> to inspect current attachment.</value>
    public WorldVoxelIndex WorldIndex { get; private set; }

    /// <summary>Gets whether a voxel currently publishes this partition for lookup.</summary>
    /// <value>True during the add hook and through bulk teardown callbacks until withdrawal,
    /// unless the entry has been removed. Ordinary removal clears the flag before its hook.
    /// When false, an unfinished lifecycle callback can still reserve the instance.</value>
    public bool IsPartitioned => _entryState == EntryState.Published;

    /// <summary>Runs after the voxel stores this instance and assigns its parent index.</summary>
    /// <param name="voxel">The physical voxel adding the partition. Its reference is borrowed and
    /// can identify a different voxel after grid removal and pooled reuse.</param>
    /// <remarks>Throwing fails the attachment and withdraws its entry. Side effects of the hook
    /// on other objects are preserved.</remarks>
    protected virtual void OnAddToVoxel(Voxel voxel) { }

    /// <summary>Runs when the owning voxel removes this instance or tears down its contents.</summary>
    /// <param name="voxel">The physical voxel removing the partition. Release stored references
    /// to it before it returns to the voxel pool.</param>
    /// <remarks>Ordinary removal withdraws the entry before this hook. Bulk teardown keeps all
    /// original entries observable through the last hook. Throwing is logged and removal continues.</remarks>
    protected virtual void OnRemoveFromVoxel(Voxel voxel) { }

    internal bool TryBeginAdd()
    {
        if (Interlocked.CompareExchange(ref _addInProgress, 1, 0) != 0)
            return false;

        if (_entryState == EntryState.Free)
            return true;

        EndAdd();
        return false;
    }

    internal void Publish(WorldVoxelIndex index)
    {
        WorldIndex = index;
        _entryState = EntryState.Published;
    }

    internal void NotifyAdded(Voxel voxel) => OnAddToVoxel(voxel);

    internal void NotifyRemoved(Voxel voxel) => OnRemoveFromVoxel(voxel);

    internal void Withdraw() => _entryState = EntryState.Removing;

    internal void ReleaseEntry() => _entryState = EntryState.Free;

    internal void EndAdd() => Volatile.Write(ref _addInProgress, 0);
}
