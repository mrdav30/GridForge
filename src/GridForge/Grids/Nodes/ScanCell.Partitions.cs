//=======================================================================
// ScanCell.Partitions.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Threading;
using GridForge.Spatial;

namespace GridForge.Grids;

/// <content>
/// Manages typed partitions for one scan-cell lifetime, including bounded lookup,
/// attachment callbacks and withdrawal before the cell returns to the pool.
/// </content>
public partial class ScanCell
{
    // Prewarming and first attachment share the same storage and monitor across reuse.
    private PartitionProvider<ScanCellPartition>? _partitionProvider;
    private int _partitionHooks;
    private int _partitionState;
    private const int Open = 0, Closing = 1, Closed = 2;

    /// <summary>Gets whether this cell publishes any partitions, independently of occupant activity.</summary>
    public bool IsPartitioned => _partitionProvider is { IsEmpty: false };

    internal void InitializePartitions(bool prewarm)
    {
        if (prewarm)
            EnsurePartitionProvider();
        Volatile.Write(ref _partitionState, Open);
    }

    internal PartitionProvider<ScanCellPartition> EnsurePartitionProvider() =>
        LazyInitializer.EnsureInitialized(ref _partitionProvider, static () => new PartitionProvider<ScanCellPartition>())!;

    internal void ClosePartitions() => Volatile.Write(ref _partitionState, Closing);

    // Seal before observing the lazily published provider. An overlapping first add must
    // either see Closing under its monitor or be included in the teardown below.
    internal bool RemovePartitions(ref GridChangePublication publication)
    {
        Interlocked.Exchange(ref _partitionState, Closing);
        var provider = Volatile.Read(ref _partitionProvider);
        if (provider == null)
        {
            Volatile.Write(ref _partitionState, Closed);
            return true;
        }

        lock (provider)
        {
            provider.RemoveAll(this, "OnRemoveFromScanCell", ref publication);
            Volatile.Write(ref _partitionState, Closed);
            // An ordinary hook can outlive teardown. Its borrowed reference cannot be pooled.
            return Volatile.Read(ref _partitionHooks) == 0;
        }
    }

    /// <summary>Attaches a partition under its exact concrete type for the indicated lifetime.</summary>
    /// <param name="index">The captured cell identity, including its materialization.</param>
    /// <param name="partition">An instance available for attachment to one cell.</param>
    /// <returns>True if the hook completed and the entry remains attached. A stale or retiring cell,
    /// a null or reserved instance, an occupied type slot or a failed add returns false.</returns>
    public bool TryAddPartition(WorldScanCellIndex index, ScanCellPartition partition)
    {
        if (partition == null || !partition.Attachment.TryBeginAdd())
            return false;

        try
        {
            var provider = EnsurePartitionProvider();
            lock (provider)
            {
                if (!CanMutatePartitions(index) || !provider.TryAdd(partition.GetType(), partition))
                    return false;

                partition.Attachment.Publish(index);
                Interlocked.Increment(ref _partitionHooks);
            }

            try
            {
                return partition.Attachment.FinishAdd(provider, this, partition);
            }
            finally
            {
                Interlocked.Decrement(ref _partitionHooks);
            }
        }
        finally
        {
            partition.Attachment.EndAdd();
        }
    }

    /// <summary>Withdraws an exact type before invoking its removal hook.</summary>
    /// <param name="index">The captured cell identity.</param>
    /// <typeparam name="T">Concrete partition type.</typeparam>
    /// <returns>True after withdrawal, including when a hook throws. False for an absent type or a stale or retiring cell.</returns>
    public bool TryRemovePartition<T>(WorldScanCellIndex index) where T : ScanCellPartition
    {
        var provider = Volatile.Read(ref _partitionProvider);
        if (provider == null)
            return false;

        ScanCellPartition? partition;
        lock (provider)
        {
            if (!CanMutatePartitions(index) || !provider.TryRemove(typeof(T), out partition))
                return false;

            partition!.Attachment.Withdraw();
            Interlocked.Increment(ref _partitionHooks);
        }
        try
        {
            partition.Attachment.FinishRemoval(partition, this, "OnRemoveFromScanCell");
            return true;
        }
        finally
        {
            Interlocked.Decrement(ref _partitionHooks);
        }
    }

    private bool CanMutatePartitions(WorldScanCellIndex index) =>
        Volatile.Read(ref _partitionState) == Open && Matches(index) && _owner!.AcceptsPartitions;

    /// <summary>Looks up an exact type in a particular scan cell lifetime.</summary>
    /// <param name="index">The captured cell identity.</param>
    /// <param name="partition">Borrowed reference for this operation, or null on failure.</param>
    /// <typeparam name="T">Concrete partition type.</typeparam>
    /// <returns>True if the cell still matches and publishes this type.</returns>
    public bool TryGetPartition<T>(WorldScanCellIndex index, out T? partition) where T : ScanCellPartition
    {
        partition = null;
        var provider = Volatile.Read(ref _partitionProvider);
        if (provider == null)
            return false;

        lock (provider)
            return CanReadPartitions(index) && provider.TryGet(out partition);
    }

    private bool CanReadPartitions(WorldScanCellIndex index) =>
        Volatile.Read(ref _partitionState) != Closed && Matches(index);

    /// <summary>Looks up an exact type without waiting. Only completion can establish absence.</summary>
    /// <param name="index">The captured cell identity.</param>
    /// <param name="discoveryLimit">Reserve one unit for the requested type and one per other attachment.</param>
    /// <param name="discoveryWork">Work charged, including the full allowance on exhaustion.</param>
    /// <param name="partition">Borrowed result for this operation on success, otherwise null.</param>
    /// <typeparam name="T">Concrete partition type.</typeparam>
    /// <returns>Completed on hit or miss, WorkBudgetExceeded on exhaustion, WorldNotReady if busy,
    /// or Stale for an expired identity. Busy and stale charge zero.</returns>
    public GridBoundedVoxelStatus TryGetPartitionBounded<T>(
        WorldScanCellIndex index, ulong discoveryLimit, out ulong discoveryWork, out T? partition)
        where T : ScanCellPartition =>
        TryGetPartitionBounded(index, discoveryLimit, null, null, out discoveryWork, out partition);

    /// <summary>Looks up an exact type without waiting, excluding two caller-owned cache types from charging.</summary>
    /// <param name="index">The captured cell identity.</param>
    /// <param name="discoveryLimit">One unit for the requested type plus one per other nonexcluded attachment.</param>
    /// <param name="discoveryWork">Work charged, including the full allowance on exhaustion.</param>
    /// <param name="partition">Borrowed result for this operation on success, otherwise null.</param>
    /// <typeparam name="T">Concrete partition type. The requested type always reserves one unit.</typeparam>
    /// <typeparam name="TFirstExcluded">First exact cache type to exclude.</typeparam>
    /// <typeparam name="TSecondExcluded">Second exact cache type to exclude.</typeparam>
    /// <returns>Completed on hit or miss, WorkBudgetExceeded on exhaustion, WorldNotReady if busy,
    /// or Stale for an expired identity. Busy and stale charge zero.</returns>
    public GridBoundedVoxelStatus TryGetPartitionBounded<T, TFirstExcluded, TSecondExcluded>(
        WorldScanCellIndex index, ulong discoveryLimit, out ulong discoveryWork, out T? partition)
        where T : ScanCellPartition
        where TFirstExcluded : ScanCellPartition
        where TSecondExcluded : ScanCellPartition =>
        TryGetPartitionBounded(index, discoveryLimit, typeof(TFirstExcluded), typeof(TSecondExcluded),
            out discoveryWork, out partition);

    private GridBoundedVoxelStatus TryGetPartitionBounded<T>(
        WorldScanCellIndex index, ulong limit, Type? firstExcluded, Type? secondExcluded,
        out ulong work, out T? partition) where T : ScanCellPartition
    {
        work = 0;
        partition = null;
        var provider = Volatile.Read(ref _partitionProvider);
        if (provider == null)
        {
            if (!CanReadPartitions(index))
                return GridBoundedVoxelStatus.Stale;
            if (limit == 0)
                return GridBoundedVoxelStatus.WorkBudgetExceeded;

            work = 1;
            return GridBoundedVoxelStatus.Completed;
        }

        if (!Monitor.TryEnter(provider))
            return GridBoundedVoxelStatus.WorldNotReady;

        try
        {
            if (!CanReadPartitions(index))
                return GridBoundedVoxelStatus.Stale;
            if (!provider.TryGetWithinInspectionLimit(typeof(T), firstExcluded, secondExcluded,
                    limit, out work, out ScanCellPartition? candidate))
                return GridBoundedVoxelStatus.WorkBudgetExceeded;

            partition = candidate as T;
            return GridBoundedVoxelStatus.Completed;
        }
        finally
        {
            Monitor.Exit(provider);
        }
    }
}
