//=======================================================================
// ScanCell.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using FixedMathSharp;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;
using SwiftCollections.Utility;

namespace GridForge.Grids;

/// <summary>Groups physical voxels for occupant scans and independent typed partitions.</summary>
/// <remarks>
/// Scan order follows the same ordered mutations across worlds. New voxel buckets append, and removing
/// a bucket fills its position from the end. Entries within a bucket follow slot order.
/// Instances and buckets are pooled. Finish enumeration before occupancy mutation or grid reset.
/// Retain <see cref="WorldIndex"/> to resolve this lifetime after a sparse edit.
/// </remarks>
public partial class ScanCell
{
    #region Properties

    /// <summary>
    /// The world-local index of the grid this scan cell belongs to.
    /// </summary>
    /// <value>The world-local index of the grid this scan cell belongs to.</value>
    public ushort GridIndex { get; private set; }

    /// <summary>
    /// The world that owns this scan cell through its parent grid.
    /// </summary>
    /// <value>The world that owns this scan cell through its parent grid.</value>
    public GridWorld? World => _owner?.World;

    private ScanCellOwner? _owner;

    /// <summary>
    /// A unique identifier for this scan cell in the grid.
    /// </summary>
    /// <value>A unique identifier for this scan cell in the grid.</value>
    public int CellKey { get; private set; }

    /// <summary>Identifies this cell until its last physical voxel or its grid is removed.</summary>
    /// <remarks>Keep this value across operations. A pooled cell reference can be reused.</remarks>
    public WorldScanCellIndex WorldIndex => Volatile.Read(ref _owner) is { } owner
        ? new(owner.WorldToken, GridIndex, owner.GridToken, CellKey, _materializationSequence)
        : default;

    private ulong _materializationSequence;

    internal bool Matches(WorldScanCellIndex index) => index.WorldSpawnToken != 0 && WorldIndex == index;

    // Sparse storage counts physical voxels independently of occupants and block lifetime.
    internal int ConfiguredVoxelCount;

    // Traverse only the packed buckets.
    private SwiftDictionary<VoxelIndex, int>? _bucketIndices;
    private SwiftList<(VoxelIndex Index, SwiftSlotMap<OccupantEntry> Entries)>? _voxelOccupants;

    private static long s_occupantGenerationCounter;

    internal static long LatestOccupantGeneration => Volatile.Read(ref s_occupantGenerationCounter);

    /// <summary>
    /// The total number of occupants in this scan cell.
    /// </summary>
    /// <value>The total number of occupants in this scan cell.</value>
    public int CellOccupantCount { get; private set; }

    /// <summary>
    /// Indicates whether this scan cell is currently allocated in the grid.
    /// </summary>
    /// <value>Indicates whether this scan cell is currently allocated in the grid.</value>
    public bool IsAllocated => _owner != null;

    /// <summary>
    /// Determines whether this scan cell is occupied by any occupants.
    /// A scan cell is only considered occupied if it is allocated and contains at least one occupant.
    /// </summary>
    /// <value>Determines whether this scan cell is occupied by any occupants. A scan cell is only considered occupied if it is allocated and contains at least one occupant.</value>
    public bool IsOccupied => IsAllocated && CellOccupantCount > 0;

    #endregion

    #region Initialization & Reset

    /// <summary>
    /// Initializes the scan cell with its owning grid and unique cell key.
    /// </summary>
    internal void Initialize(VoxelGrid grid, int cellKey, ulong materializationSequence = 0)
    {
        GridIndex = grid.GridIndex;
        _materializationSequence = materializationSequence;
        CellKey = cellKey;
        Volatile.Write(ref _owner, grid.ScanOwner);
        InitializePartitions(grid.World!.PrewarmCellProviders);
    }

    /// <summary>
    /// Resets the scan cell, clearing all occupants and returning memory to object pools.
    /// This effectively marks the scan cell as deallocated and removes all references.
    /// </summary>
    internal void Reset()
    {
        object? syncRoot = _owner;
        if (syncRoot == null)
            return;

        lock (syncRoot)
        {
            if (_voxelOccupants != null)
            {
                foreach (var (voxel, bucket) in _voxelOccupants)
                {
                    WorldVoxelIndex address = AddressOf(voxel);
                    foreach (OccupantEntry entry in bucket)
                        GridOccupantManager.ForgetTrackedOccupancy(World, entry.Occupant, address);

                    Pools.VoxelOccupantBucketPool.Release(bucket);
                }

                Pools.VoxelOccupantIndexPool.Release(_bucketIndices!);
                Pools.VoxelOccupantListPool.Release(_voxelOccupants);
                _bucketIndices = null;
                _voxelOccupants = null;
            }

            ConfiguredVoxelCount = 0;
            CellOccupantCount = 0;

            Volatile.Write(ref _owner, null);
            _materializationSequence = 0;
            GridIndex = ushort.MaxValue;
            CellKey = byte.MaxValue;
        }
    }

    #endregion

    #region Occupant Management

    /// <summary>
    /// Adds an occupant to this scan cell and tracks its presence.
    /// </summary>
    /// <param name="index">The grid-local index of the voxel validated by the occupant manager.</param>
    /// <param name="occupant">The occupant instance to add.</param>
    /// <returns>A generation-aware ticket for the occupant's bucket slot.</returns>
    internal OccupantTicket AddOccupant(VoxelIndex index, IVoxelOccupant occupant)
    {
        long generation = RuntimeIdentityAllocator.Allocate(ref s_occupantGenerationCounter);
        _bucketIndices ??= Pools.VoxelOccupantIndexPool.Rent();
        _voxelOccupants ??= Pools.VoxelOccupantListPool.Rent();
        if (!_bucketIndices.TryGetValue(index, out int position))
        {
            position = _voxelOccupants.Count;
            _bucketIndices.Add(index, position);
            _voxelOccupants.Add((index, Pools.VoxelOccupantBucketPool.Rent()));
        }

        int slot = _voxelOccupants[position].Entries.Add(new OccupantEntry(occupant, generation));
        CellOccupantCount++;
        return new OccupantTicket(slot, generation);
    }

    /// <summary>
    /// Removes an occupant from this scan cell.
    /// </summary>
    /// <param name="index">The global index of the voxel the occupant was assigned to.</param>
    /// <param name="ticket">The ticket assigned to the occupant instance from this scancell.</param>
    /// <returns>True if the occupant was successfully removed; otherwise, false.</returns>
    internal bool TryRemoveOccupant(
        WorldVoxelIndex index,
        OccupantTicket ticket)
    {
        if (!IsOccupied)
            return false;

        if (!TryGetBucketIndex(index, out int position))
            return false;

        SwiftSlotMap<OccupantEntry> bucket = _voxelOccupants![position].Entries;
        if (!ticket.IsValid
            || !bucket.TryGetValue(ticket.Slot, out OccupantEntry entry)
            || entry.Generation != ticket.Generation)
        {
            return false;
        }

        if (bucket.Count == 1)
        {
            // Fill the gap from the tail without changing any surviving occupant tickets.
            _bucketIndices!.Remove(index.VoxelIndex);
            int last = _voxelOccupants.Count - 1;
            if (position != last)
            {
                var moved = _voxelOccupants[last];
                _voxelOccupants[position] = moved;
                _bucketIndices[moved.Index] = position;
            }
            _voxelOccupants.RemoveAt(last);

            // Release while populated. SwiftSlotMap.Clear skips empty maps and would
            // leave the previous free-slot order visible to the next renter.
            Pools.VoxelOccupantBucketPool.Release(bucket);
        }
        else
        {
            bucket.RemoveAt(ticket.Slot);
        }

        CellOccupantCount--;

        return true;
    }

    #endregion

    #region Occupant Retrieval

    private WorldVoxelIndex AddressOf(VoxelIndex voxel) => new(_owner!.WorldToken, GridIndex, _owner.GridToken, voxel);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryGetBucketIndex(in WorldVoxelIndex index, out int position)
    {
        position = default;
        return _bucketIndices != null
            && index.WorldSpawnToken == _owner!.WorldToken
            && index.GridIndex == GridIndex
            && index.GridSpawnToken == _owner.GridToken
            && _bucketIndices.TryGetValue(index.VoxelIndex, out position);
    }

    /// <summary>
    /// Retrieves all occupants associated with this ScanCell.
    /// </summary>
    /// <returns>An enumerable of occupants within this scan cell.</returns>
    public IEnumerable<IVoxelOccupant> GetOccupants() => GetConditionalOccupants();

    /// <summary>
    /// Retrieves occupants whose group Ids match a given condition.
    /// </summary>
    /// <param name="occupantCondition">Optional occupant predicate. Null accepts every occupant that passes the other filters.</param>
    /// <param name="groupConditional">Optional group-ID predicate. Null accepts every group.</param>
    /// <returns>A lazy filtered view of occupant references. Occupancy mutation invalidates enumeration; predicates may propagate exceptions.</returns>
    public IEnumerable<IVoxelOccupant> GetConditionalOccupants(
        Func<IVoxelOccupant, bool>? occupantCondition = null,
        Func<byte, bool>? groupConditional = null)
    {
        if (_voxelOccupants == null)
            yield break;

        foreach (var (_, bucket) in _voxelOccupants)
        {
            foreach (OccupantEntry entry in bucket)
            {
                if (OccupantPassesFilters(entry.Occupant, occupantCondition, groupConditional))
                    yield return entry.Occupant;
            }
        }
    }

    /// <summary>
    /// Appends typed occupants within the squared radius to caller-owned storage without LINQ.
    /// </summary>
    internal void AddTypedOccupantsWithinRadiusTo<T>(
        SwiftList<T> results,
        Vector3d position,
        Fixed64 squaredRadius,
        Func<IVoxelOccupant, bool>? occupantCondition = null,
        Func<byte, bool>? groupCondition = null,
        SwiftHashSet<WorldVoxelIndex>? hidden = null) where T : IVoxelOccupant
    {
        if (_voxelOccupants == null)
            return;

        foreach (var (voxel, bucket) in _voxelOccupants)
        {
            if (hidden != null && hidden.Contains(AddressOf(voxel)))
                continue;
            foreach (OccupantEntry entry in bucket)
            {
                IVoxelOccupant occupant = entry.Occupant;
                if (!OccupantPassesFilters(occupant, occupantCondition, groupCondition))
                    continue;

                if (occupant is T typedOccupant && (occupant.Position - position).MagnitudeSquared <= squaredRadius)
                    results.Add(typedOccupant);
            }
        }
    }

    /// <summary>
    /// Appends typed occupants within the XZ squared radius on the selected local Y voxel layer.
    /// </summary>
    internal void AddTypedOccupantsWithinRadius2dTo<T>(
        SwiftList<T> results,
        Vector3d position,
        int localLayerY,
        Fixed64 squaredRadius,
        Func<IVoxelOccupant, bool>? occupantCondition = null,
        Func<byte, bool>? groupCondition = null,
        SwiftHashSet<WorldVoxelIndex>? hidden = null) where T : IVoxelOccupant
    {
        if (_voxelOccupants == null)
            return;

        foreach (var (voxel, bucket) in _voxelOccupants)
        {
            if (voxel.y != localLayerY)
                continue;

            if (hidden != null && hidden.Contains(AddressOf(voxel)))
                continue;
            foreach (OccupantEntry entry in bucket)
            {
                IVoxelOccupant occupant = entry.Occupant;
                if (!OccupantPassesFilters(occupant, occupantCondition, groupCondition))
                    continue;

                if (occupant is T typedOccupant
                    && GridPlane2d.DistanceSquaredXZ(occupant.Position, position) <= squaredRadius)
                {
                    results.Add(typedOccupant);
                }
            }
        }
    }

    /// <summary>Filters registrations by sphere or by an XZ circle on one local layer.</summary>
    internal void AddResidentHits<T>(
        SwiftList<OccupantHit<T>> results,
        Vector3d position,
        Fixed64 squaredRadius,
        int? localLayerY,
        Func<IVoxelOccupant, bool>? occupantCondition,
        Func<byte, bool>? groupCondition) where T : IVoxelOccupant
    {
        if (_voxelOccupants == null)
            return;

        bool planar = localLayerY.HasValue;
        int layer = localLayerY.GetValueOrDefault();
        foreach (var (voxel, bucket) in _voxelOccupants)
        {
            if (planar && voxel.y != layer)
                continue;

            foreach (OccupantEntry entry in bucket)
            {
                IVoxelOccupant occupant = entry.Occupant;
                if (!OccupantPassesFilters(occupant, occupantCondition, groupCondition) || occupant is not T typed)
                    continue;

                Fixed64 distanceSquared = planar
                    ? GridPlane2d.DistanceSquaredXZ(occupant.Position, position)
                    : (occupant.Position - position).MagnitudeSquared;
                if (distanceSquared <= squaredRadius)
                    results.Add(new OccupantHit<T>(typed, distanceSquared, entry.Generation));
            }
        }
    }

    internal void CollectHiddenRegistrations(GridWorld world, Vector3d min, Vector3d max, bool composed,
        GridScanScratch scratch, bool planar, Fixed64 layerY)
    {
        if (_voxelOccupants == null)
            return;

        VoxelGrid grid = world.ActiveGrids[GridIndex];
        int layer = planar ? GridScanManager.GetScanCellLocalLayerY(world, this, layerY) : -1;
        foreach (var (voxel, _) in _voxelOccupants)
        {
            if (planar && voxel.y != layer)
                continue;

            Vector3d center = grid.GetWorldPosition(voxel);
            SwiftList<ushort> candidates = scratch.CandidateGrids;
            bool needsOwner = composed;
            if (Vector3d.Clamp(center, min, max) != center)
            {
                candidates = scratch.RemoteCandidates;
                TopologyVoxelAabb cell = TopologyVoxelAabb.FromIndex(grid, voxel);
                needsOwner = world.CollectCellCompositionCandidates(cell.Min, cell.Max, candidates);
            }
            if (needsOwner && world.ResolveCellOwner(grid, center, candidates) != grid)
                scratch.Hide(AddressOf(voxel));
        }
    }

    private static bool OccupantPassesFilters(
        IVoxelOccupant occupant,
        Func<IVoxelOccupant, bool>? occupantCondition,
        Func<byte, bool>? groupCondition)
    {
        return (occupantCondition == null || occupantCondition(occupant))
            && (groupCondition == null || groupCondition(occupant.OccupantGroupId));
    }

    /// <summary>
    /// Retrieves all occupants associated with a world-scoped voxel identity within this scan cell.
    /// </summary>
    /// <param name="index">The voxel identity including world and grid generations and its local index.</param>
    /// <returns>A lazy sequence of occupant references in the selected registration bucket, or an empty sequence when absent.</returns>
    /// <remarks>The bucket is selected when this method is called; its entries are enumerated lazily in slot order. Finish enumeration before any occupancy mutation, grid reset, or pooled reuse, including between this call and the first enumeration. The result is a borrowed view, not a snapshot.</remarks>
    public IEnumerable<IVoxelOccupant> GetOccupantsFor(WorldVoxelIndex index) =>
        GetConditionalOccupantsFor(index, null, null);

    /// <summary>
    /// Selects the exact registration bucket before creating its borrowed filtered view.
    /// </summary>
    internal IEnumerable<IVoxelOccupant> GetConditionalOccupantsFor(
        WorldVoxelIndex index,
        Func<IVoxelOccupant, bool>? occupantCondition,
        Func<byte, bool>? groupCondition)
    {
        if (!TryGetBucketIndex(index, out int position))
            return Array.Empty<IVoxelOccupant>();

        return EnumerateVoxelOccupants(_voxelOccupants![position].Entries, occupantCondition, groupCondition);
    }

    private static IEnumerable<IVoxelOccupant> EnumerateVoxelOccupants(
        SwiftSlotMap<OccupantEntry> voxelOccupants,
        Func<IVoxelOccupant, bool>? occupantCondition,
        Func<byte, bool>? groupCondition)
    {
        foreach (OccupantEntry entry in voxelOccupants)
        {
            if (OccupantPassesFilters(entry.Occupant, occupantCondition, groupCondition))
                yield return entry.Occupant;
        }
    }

    /// <summary>
    /// Attempts to retrieve a specific occupant in this scan cell using a world-scoped voxel identity and occupant ticket.
    /// </summary>
    /// <param name="index">The world-scoped identity of the voxel the occupant belongs to.</param>
    /// <param name="occupantTicket">The unique ticket identifying the occupant.</param>
    /// <param name="voxelOccupant">The retrieved occupant if found.</param>
    /// <returns>True if the occupant was found, otherwise false.</returns>
    public bool TryGetOccupantAt(
        WorldVoxelIndex index,
        OccupantTicket occupantTicket,
        out IVoxelOccupant? voxelOccupant)
    {
        voxelOccupant = null;
        ScanCellOwner? owner = Volatile.Read(ref _owner);
        if (owner == null)
            return false;

        lock (owner)
        {
            if (!ReferenceEquals(owner, Volatile.Read(ref _owner))
                || !TryGetBucketIndex(index, out int position)
                || !occupantTicket.IsValid
                || !_voxelOccupants![position].Entries.TryGetValue(occupantTicket.Slot, out OccupantEntry entry)
                || entry.Generation != occupantTicket.Generation)
            {
                return false;
            }

            voxelOccupant = entry.Occupant;
            return true;
        }
    }

    #endregion

    /// <summary>Hashes the current grid slot and scan-cell key.</summary>
    /// <returns>A hash for lookup; collisions are possible and equality remains authoritative.</returns>
    /// <remarks>The hash can change when a pooled scan cell is reset/reused. Equality remains object reference equality; do not retain this object as a hash key across reuse.</remarks>
    public override int GetHashCode() => SwiftHashTools.CombineHashCodes(GridIndex, CellKey);
}
