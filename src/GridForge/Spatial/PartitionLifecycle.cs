//=======================================================================
// PartitionLifecycle.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Threading;
using GridForge.Grids;

namespace GridForge.Spatial;

/// <summary>Lets GridForge dispatch lifecycle callbacks to voxel and scan-cell partitions.</summary>
/// <typeparam name="TParent">The physical voxel or scan cell that owns the partition.</typeparam>
internal interface IPartition<in TParent>
{
    void ReleaseEntry();
    void NotifyAdded(TParent parent);
    void NotifyRemoved(TParent parent);
}

/// <summary>Tracks the assigned parent and reserves a partition until overlapping callbacks finish.</summary>
/// <typeparam name="TIndex">The runtime identity of the owning voxel or scan cell.</typeparam>
internal struct PartitionAttachment<TIndex> where TIndex : struct
{
    internal TIndex WorldIndex { get; private set; }
    private int _adding;
    private volatile State _state;

    private enum State : byte { Free, Published, Removing }

    internal readonly bool IsPublished => _state == State.Published;

    internal void Withdraw() => _state = State.Removing;
    internal void ReleaseEntry() => _state = State.Free;

    // Claim before locking a provider. Opposing teardown hooks can offer their
    // entries to each other's parent, but must not wait on each other's locks.
    internal bool TryBeginAdd()
    {
        if (Interlocked.CompareExchange(ref _adding, 1, 0) != 0)
            return false;

        if (_state == State.Free)
            return true;

        EndAdd();
        return false;
    }

    internal void EndAdd() => Volatile.Write(ref _adding, 0);

    internal void Publish(in TIndex index)
    {
        WorldIndex = index;
        _state = State.Published;
    }

    internal bool FinishAdd<TParent, TPartition>(
        PartitionProvider<TPartition> provider, TParent parent, TPartition partition)
        where TPartition : class, IPartition<TParent>
    {
        try
        {
            partition.NotifyAdded(parent);
            return IsPublished;
        }
        catch (Exception ex)
        {
            lock (provider)
            {
                // A self-removing hook may already have installed a replacement.
                if (IsPublished)
                {
                    provider.TryRemove(partition.GetType(), out _);
                    ReleaseEntry();
                }
            }

            GridForgeLogger.Channel.Error($"Error attempting to attach partition {partition.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    internal void FinishRemoval<TParent>(IPartition<TParent> partition, TParent parent, string hook)
    {
        try
        {
            partition.NotifyRemoved(parent);
        }
        catch (Exception ex)
        {
            GridForgeLogger.Channel.Error($"Attempting to call {hook} on {partition.GetType().Name}: {ex.Message}");
        }
        finally
        {
            ReleaseEntry();
        }
    }
}

/// <summary>Withdraws a parent's partitions in bulk while keeping all entries visible through the last callback.</summary>
internal static class PartitionLifecycle
{
    // Called under the provider monitor. Later hooks can still observe earlier entries.
    internal static void RemoveAll<TParent, TPartition>(
        this PartitionProvider<TPartition> provider, TParent parent, string hook, ref GridChangePublication publication)
        where TPartition : class, IPartition<TParent>
    {
        var entries = provider.GetEnumerator();
        while (entries.MoveNext())
        {
            TPartition partition = entries.Current;
            try
            {
                partition.NotifyRemoved(parent);
            }
            catch (Exception ex)
            {
                publication.Report("Partition", partition.GetType().Name, hook, ex);
            }
        }

        entries = provider.GetEnumerator();
        while (entries.MoveNext())
            entries.Current.ReleaseEntry();

        provider.Clear();
    }
}
