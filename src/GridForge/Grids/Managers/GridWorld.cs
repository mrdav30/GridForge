//=======================================================================
// GridWorld.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Diagnostics;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;
using SwiftCollections.Pool;
using SwiftCollections.Query;

namespace GridForge.Grids;

/// <summary>
/// Owns the mutable runtime state for one GridForge world.
/// </summary>
public sealed partial class GridWorld : IDisposable
{
    #region Constants

    /// <summary>
    /// Maximum number of grids that can be managed within a world.
    /// </summary>
    public const ushort MaxGrids = ushort.MaxValue - 1;

    /// <summary>
    /// The default rectangular cell edge in world units.
    /// </summary>
    public static readonly Fixed64 DefaultRectangularCellSize = Fixed64.One;

    /// <summary>
    /// The default cell size used to tune ordinary-grid lookup.
    /// Oversized grids are indexed automatically outside this tier.
    /// </summary>
    public const int DefaultSpatialGridCellSize = 50;

    private const int BoundaryContactSourceWordCount = (MaxGrids + 63) / 64;
    private const int BoundaryContactSourceSummaryWordCount =
        (BoundaryContactSourceWordCount + 63) / 64;

    #endregion

    #region Properties

    private static readonly Comparison<VoxelIndex> CompareVoxelIndices =
        static (left, right) => left.CompareTo(right);

    /// <summary>
    /// The cell size used to tune ordinary-grid lookup in this world.
    /// Oversized grids are indexed automatically outside this tier.
    /// </summary>
    /// <value>The cell size used to tune ordinary-grid lookup in this world. Oversized grids are indexed automatically outside this tier.</value>
    public int SpatialGridCellSize { get; }

    /// <summary>
    /// Collection of all active grids owned by this world.
    /// </summary>
    /// <remarks>Use the world's registration methods to change membership.</remarks>
    /// <value>World-owned live mutable storage, exposed for inspection. Do not modify it directly: use world registration/removal methods so spatial indexing, identity, versions, and events remain coherent. Reset clears the storage; borrowed grid references can then be pooled and reused.</value>
    public SwiftSlotMap<VoxelGrid> ActiveGrids { get; }

    /// <summary>
    /// Maps each normalized geometry shared by exactly one resident registration to its slot. Absent and ambiguous keys are omitted.
    /// </summary>
    /// <value>World-owned live mutable storage, exposed for inspection. Do not modify it directly: use world registration/removal methods so spatial indexing, identity, versions, and events remain coherent. Reset clears the storage; borrowed grid references can then be pooled and reused.</value>
    public SwiftDictionary<GridConfigurationKey, ushort> BoundsTracker { get; }

    /// <summary>
    /// Nonzero process-unique 64-bit runtime allocation token for this active world.
    /// Zero indicates an inactive world.
    /// </summary>
    /// <value>Nonzero process-unique 64-bit runtime allocation token for this active world. Zero indicates an inactive world.</value>
    public long SpawnToken { get; private set; }

    /// <summary>
    /// The current version of the world, incremented on major changes.
    /// </summary>
    /// <value>A wrapping 32-bit revision. A value can repeat within the same world lifetime.</value>
    public uint Version { get; private set; }

    /// <summary>
    /// The most recent world-local committed change sequence.
    /// </summary>
    /// <value>Zero before the first commit. Each committed mutation advances this value without wrapping,
    /// including across ordinary resets. A mutation requiring unavailable stamps throws <see cref="OverflowException"/>.</value>
    public ulong ChangeSequence
    {
        get
        {
            lock (ChangeSyncRoot)
                return _changeSequence;
        }
    }

    /// <summary>Whether physical registration envelopes may overlap in positive volume.</summary>
    /// <remarks>Touching rectangular faces alone do not count. Hex envelopes and
    /// unrepresentable envelopes can conservatively require exact composition.</remarks>
    public bool MayHaveOverlappingRegistrations
    {
        get
        {
            lock (ChangeSyncRoot)
                return _overlappingContactPairs != 0 || HasExceptionalComposition;
        }
    }

    /// <summary>The last reset or registration change that may affect positive-volume cell masking.</summary>
    /// <value>A world-local change stamp. Indexed registrations touching only at a face, edge or corner
    /// preserve it. Use <see cref="ChangeSequence"/> to revalidate a closed physical point pick, which
    /// can change at such a boundary or when a sparse voxel materializes.</value>
    public ulong CompositionChangeSequence
    {
        get
        {
            lock (ChangeSyncRoot)
                return _compositionChangeSequence;
        }
    }

    /// <summary>
    /// Indicates whether this world is currently active.
    /// </summary>
    /// <value>Indicates whether this world is currently active.</value>
    public bool IsActive { get; private set; }

    internal Fixed64 MaxTopologyCellEdge { get; private set; }

    internal bool PrewarmCellProviders { get; private set; }

    internal void EnterReadLock() => _gridLock.EnterReadLock();

    internal void ExitReadLock() => _gridLock.ExitReadLock();

    internal bool IsWriteLockHeld => _gridLock.IsWriteLockHeld;

    private static long s_worldAllocationCounter;
    private static long s_obstacleRegistrationCounter;

    private readonly ReaderWriterLockSlim _gridLock = new();
    internal object ChangeSyncRoot { get; } = new object();
    // Published and detached atomically by GridOccupantManager; records use the registry lock.
    internal WorldOccupancyRegistry? OccupancyRegistry;
    private readonly SwiftQueue<GridCommittedChange> _committedChanges = new SwiftQueue<GridCommittedChange>();
    private readonly SwiftList<ushort> _gridCandidates = new();
    private int _overlappingContactPairs;

    private bool HasExceptionalComposition => ActiveGrids.Count > 1 && _spatialIndex.ContactEnvelopeCount != ActiveGrids.Count;

    private readonly SwiftDictionary<ushort, SwiftList<ushort>> _boundaryContactTargetsBySource = new();
    private readonly SwiftDictionary<ushort, SwiftList<ushort>> _boundaryContactSourcesByTarget = new();
    private readonly GridSpatialIndex _spatialIndex;
    private ulong[]? _boundaryContactSourceWords;
    private ulong[]? _boundaryContactSourceSummaryWords;
    private int _boundaryContactSourceSummaryLength;
    private readonly SwiftDictionary<string, ushort> _gridSlotsByName =
        new(SwiftDictionary<string, ushort>.DefaultCapacity, StringComparer.Ordinal);
    private SwiftDictionary<GridConfigurationKey, (int Count, int SlotXor)>? _sharedGeometry;
    private long _gridGenerationCounter;
    private ulong _changeSequence;
    private ulong _publishedChangeSequence;
    private ulong _compositionChangeSequence;
    private ulong _reservedChangeStamps;
    private ulong AvailableChangeStamps => ulong.MaxValue - _changeSequence - _reservedChangeStamps;

    private bool _deactivationInProgress;
    private bool _disposeRequested;

    private volatile bool _isDisposed;
    // Zero when idle. The first enqueue claims the drain under ChangeSyncRoot.
    private volatile int _committedPublicationOwnerThreadId;
    private int _navigationMaintenanceOwnerThreadId;

    #endregion

    #region Events

    private Action<GridEventInfo>? _onActiveGridAdded;
    private Action<GridEventInfo>? _onActiveGridRemoved;
    private Action<GridEventInfo>? _onActiveGridChange;
    private Action<GridEventInfo>? _onChangeCommitted;
    private Action? _onReset;
    internal event Action<WorldVoxelIndex, GridDiagnosticChangeKind>? DiagnosticCellChanged;

    /// <summary>
    /// Event triggered when a new grid is added to this world.
    /// </summary>
    public event Action<GridEventInfo> OnActiveGridAdded
    {
        add
        {
            lock (ChangeSyncRoot)
                _onActiveGridAdded += value;
        }
        remove
        {
            lock (ChangeSyncRoot)
                _onActiveGridAdded -= value;
        }
    }

    /// <summary>
    /// Event triggered when a grid is removed from this world.
    /// </summary>
    public event Action<GridEventInfo> OnActiveGridRemoved
    {
        add
        {
            lock (ChangeSyncRoot)
                _onActiveGridRemoved += value;
        }
        remove
        {
            lock (ChangeSyncRoot)
                _onActiveGridRemoved -= value;
        }
    }

    /// <summary>
    /// Event triggered when a grid in this world undergoes a significant change.
    /// </summary>
    public event Action<GridEventInfo> OnActiveGridChange
    {
        add
        {
            lock (ChangeSyncRoot)
                _onActiveGridChange += value;
        }
        remove
        {
            lock (ChangeSyncRoot)
                _onActiveGridChange -= value;
        }
    }

    /// <summary>
    /// Receives every committed grid lifecycle, sparse-presence, and obstacle mutation in
    /// ascending <see cref="GridEventInfo.ChangeSequence"/> order.
    /// </summary>
    public event Action<GridEventInfo> OnChangeCommitted
    {
        add
        {
            lock (ChangeSyncRoot)
                _onChangeCommitted += value;
        }
        remove
        {
            lock (ChangeSyncRoot)
                _onChangeCommitted -= value;
        }
    }

    /// <summary>
    /// Event triggered when this world is reset.
    /// </summary>
    public event Action OnReset
    {
        add
        {
            lock (ChangeSyncRoot)
                _onReset += value;
        }
        remove
        {
            lock (ChangeSyncRoot)
                _onReset -= value;
        }
    }

    #endregion

    /// <summary>
    /// Initializes a new world with optional ordinary-grid lookup tuning.
    /// </summary>
    /// <param name="spatialGridCellSize">Optional ordinary-grid lookup cell size for this world.</param>
    public GridWorld(int spatialGridCellSize = DefaultSpatialGridCellSize)
    {
        ActiveGrids = new SwiftSlotMap<VoxelGrid>();
        BoundsTracker = new SwiftDictionary<GridConfigurationKey, ushort>();

        SpatialGridCellSize = ResolveSpatialGridCellSize(spatialGridCellSize);
        _spatialIndex = new GridSpatialIndex(SpatialGridCellSize);
        SpawnToken = RuntimeIdentityAllocator.Allocate(ref s_worldAllocationCounter);
        Version = 1;
        IsActive = true;
    }

    #region Lifecycle

    /// <summary>Reserves the first two typed partition slots on every resident scan cell.</summary>
    /// <remarks>
    /// Call once during setup to move the first attachment's storage allocation out of simulation.
    /// Later grids and sparse edits reserve storage as cells materialize, including after an ordinary
    /// reset. This does not create partitions, change occupancy or publish a world change. Payloads
    /// and overflow storage beyond two types remain separate allocations.
    /// </remarks>
    public void PrewarmScanCellPartitions()
    {
        lock (ChangeSyncRoot)
        {
            if (!IsActive || PrewarmCellProviders)
                return;

            // An empty sparse grid may have no map. Visit only materialized cells.
            foreach (VoxelGrid grid in ActiveGrids)
            {
                if (grid.ScanCells is { } cells)
                    foreach (ScanCell cell in cells.Values)
                        cell.EnsurePartitionProvider();
            }
            PrewarmCellProviders = true;
        }
    }

    /// <summary>
    /// Clears all grids and spatial data owned by this world.
    /// </summary>
    /// <param name="deactivate">If true, marks the world inactive and releases its event handlers.</param>
    /// <remarks>OnReset runs before grid teardown. Ordinary reset keeps the world active and its allocation token, clears registrations and grids, and increments its version; all borrowed grid/voxel/scan-cell references become invalid. Deactivation clears the world token and subscriptions even when the remaining sequence cannot represent teardown. If pre-reset callbacks spend the capacity for detailed clears, an admitted ordinary reset still publishes its reserved WorldReset marker. If reporting a callback error throws, teardown finishes and the first reporting exception is rethrown after local publication drains.</remarks>
    /// <exception cref="OverflowException">An ordinary reset cannot publish the existing obstacle clears and reset marker. Initial rejection occurs before OnReset.</exception>
    public void Reset(bool deactivate = false)
    {
        if (deactivate)
            Deactivate(dispose: false);
        else
            ResetWorld(deactivate: false);
    }

    private void ResetWorld(bool deactivate)
    {
        if (!IsActive)
        {
            GridForgeLogger.Channel.Warn($"Grid world not active. Cannot reset an inactive world.");
            return;
        }

        GridChangePublication publication = default;
        bool reservedMarker = NotifyResetHandlers(deactivate, ref publication);
        // A pre-teardown observer may already have deactivated or disposed this instance.
        if (!IsActive)
        {
            lock (ChangeSyncRoot)
                ReleaseResetMarker(reservedMarker);
            publication.ThrowIfFailed();
            return;
        }
        bool publicationWasIdle = false;
        _gridLock.EnterWriteLock();
        try
        {
            lock (ChangeSyncRoot)
            {
                ReleaseResetMarker(reservedMarker);
                bool publishClears = CanStampReset();
                if (!publishClears && !deactivate && !reservedMarker)
                    throw ChangeSequenceExhausted();

                publicationWasIdle = _committedPublicationOwnerThreadId == 0;
                if (deactivate)
                    GridOccupantManager.ReleaseTrackedOccupancies(this);
                else
                    GridOccupantManager.ClearTrackedOccupancies(this);
                ReleaseActiveGrids(publishClears, ref publication);
                Version++;

                if (publishClears || reservedMarker)
                {
                    GridEventInfo resetEvent = new GridEventInfo(
                        SpawnToken,
                        ushort.MaxValue,
                        0,
                        default,
                        0,
                        GridEventKind.WorldReset,
                        changeStamp: AllocateChangeStamp());
                    _compositionChangeSequence = resetEvent.ChangeSequence;
                    EnqueueCommittedChange(new GridCommittedChange(resetEvent));
                }

                if (deactivate)
                    IsActive = false;
            }
        }
        finally
        {
            _gridLock.ExitWriteLock();
            if (publicationWasIdle && _committedPublicationOwnerThreadId == Environment.CurrentManagedThreadId)
                DrainCommittedChanges(ref publication);
        }
        publication.ThrowIfFailed();
    }

    private bool NotifyResetHandlers(bool deactivate, ref GridChangePublication publication)
    {
        Action? resetHandlers = _onReset;
        if (resetHandlers == null)
            return false;

        bool reserveMarker;
        _gridLock.EnterReadLock();
        try
        {
            lock (ChangeSyncRoot)
            {
                reserveMarker = CanStampReset();
                if (reserveMarker)
                    _reservedChangeStamps++;
                else if (!deactivate)
                    throw ChangeSequenceExhausted();
            }
        }
        finally
        {
            _gridLock.ExitReadLock();
        }

        var handlerDelegates = resetHandlers.GetInvocationList();
        for (int i = 0; i < handlerDelegates.Length; i++)
        {
            try
            {
                ((Action)handlerDelegates[i])();
            }
            catch (Exception ex)
            {
                publication.Report("World", SpawnToken, "reset notification error", ex);
            }
        }
        return reserveMarker;
    }

    private void ReleaseResetMarker(bool reserved)
    {
        if (reserved)
            _reservedChangeStamps--;
    }

    private bool CanStampReset()
    {
        ulong available = AvailableChangeStamps;
        if (available > (ulong)MaxGrids * int.MaxValue)
            return true;
        if (available == 0)
            return false;

        // In the terminal range one clear is required per blocked cell, regardless of stacking.
        foreach (VoxelGrid grid in ActiveGrids)
        {
            int clears = grid.BlockedVoxelCount;
            if ((ulong)clears >= available)
                return false;
            available -= (ulong)clears;
        }
        return true;
    }

    internal void AdmitObstacleClear(VoxelGrid grid)
    {
        if (grid.RemovalWorldToken == 0)
        {
            EnsureChangeStampAvailable();
            return;
        }
        Debug.Assert(grid.BlockedVoxelCount > 0);
        _reservedChangeStamps--;
    }

    internal void FinishGridRemoval(VoxelGrid grid)
    {
        lock (ChangeSyncRoot)
        {
            _reservedChangeStamps -= (uint)grid.BlockedVoxelCount;
            grid.RemovalWorldToken = 0;
        }
    }

    private void ReleaseActiveGrids(bool publishClears, ref GridChangePublication publication)
    {
        // Detach every registration before a partition callback can rent a released
        // grid in another world. CopyTo preserves ascending live-slot teardown order.
        int count = ActiveGrids.Count;
        VoxelGrid[] retiring = ArrayPool<VoxelGrid>.Shared.Rent(count);
        try
        {
            ActiveGrids.CopyTo(retiring, 0);
            for (int i = 0; i < count; i++)
                retiring[i].ScanOwner.AcceptsPartitions = false;
            ActiveGrids.Clear();
            _overlappingContactPairs = 0;
            _spatialIndex.Clear();
            ReleaseBoundaryContactPairs();
            _boundedGrids.Clear();
            _gridSlotsByName.Clear();
            _sharedGeometry?.Clear();
            BoundsTracker.Clear();
            MaxTopologyCellEdge = Fixed64.Zero;

            if (!publishClears)
            {
                // A partition callback on an earlier grid may clear a later grid.
                for (int i = 0; i < count; i++)
                    retiring[i].SuppressTeardownObstacleClears = true;
            }

            for (int i = 0; i < count; i++)
                Pools.ReleaseGrid(retiring[i], ref publication);
        }
        finally
        {
            ArrayPool<VoxelGrid>.Shared.Return(retiring, clearArray: true);
        }
    }

    /// <summary>Deactivates this world, releases its grids and event handlers, and disposes its lock.</summary>
    /// <remarks>Repeated disposal is harmless. Disposal requested from a deactivation callback releases the lock when that teardown completes. A diagnostic reporting failure is rethrown after disposal completes. Other operations must not race with disposal.</remarks>
    public void Dispose() => Deactivate(dispose: true);

    private void Deactivate(bool dispose)
    {
        lock (ChangeSyncRoot)
        {
            _disposeRequested |= dispose;
            if (_deactivationInProgress)
                return;
            _deactivationInProgress = true;
        }
        try
        {
            ResetWorld(deactivate: true);
        }
        finally
        {
            lock (ChangeSyncRoot)
            {
                _deactivationInProgress = false;
                if (!IsActive)
                {
                    SpawnToken = 0;
                    _onActiveGridAdded = null;
                    _onActiveGridRemoved = null;
                    _onActiveGridChange = null;
                    _onChangeCommitted = null;
                    _onReset = null;
                    DiagnosticCellChanged = null;
                    _physicalPickSlots = null;
                    _physicalPickPrisms = null;
                    if (_disposeRequested && !_isDisposed)
                    {
                        _gridLock.Dispose();
                        _isDisposed = true;
                        GC.SuppressFinalize(this);
                    }
                }
                _disposeRequested = false;
            }
        }
    }

    #endregion

    #region Grid Management

    /// <summary>
    /// Allocates a nonzero process-unique identity for one obstacle registration lifetime.
    /// </summary>
    /// <returns>A fresh opaque obstacle token.</returns>
    /// <exception cref="InvalidOperationException">The world is inactive or its token space is exhausted.</exception>
    public ObstacleToken AllocateObstacleToken()
    {
        if (!IsActive)
            throw new InvalidOperationException("Cannot allocate an obstacle token from an inactive world.");

        return new ObstacleToken(RuntimeIdentityAllocator.Allocate(ref s_obstacleRegistrationCounter));
    }

    /// <summary>
    /// Captures presence and obstacle state for a sorted requested address span without
    /// enumerating unrelated grids or unrequested physical voxels.
    /// </summary>
    /// <param name="configurationKey">The exact normalized configuration identity to resolve.</param>
    /// <param name="requestedVoxels">Strictly ascending, unique, in-bounds topology-local addresses.</param>
    /// <param name="baseline">The atomic baseline on success.</param>
    /// <returns>True when the requested active grid generation was captured; otherwise false.</returns>
    public bool TryCaptureNavigationBaseline(
        GridConfigurationKey configurationKey,
        ReadOnlySpan<VoxelIndex> requestedVoxels,
        out GridNavigationBaseline? baseline) =>
        TryCaptureNavigationBaseline(null, configurationKey, requestedVoxels, out baseline);

    /// <summary>Captures a resident registration by its ordinal name and expected normalized geometry.</summary>
    /// <param name="name">The resolved name of the requested registration.</param>
    /// <param name="configurationKey">The expected normalized geometry key.</param>
    /// <param name="requestedVoxels">Strictly ascending, unique local addresses.</param>
    /// <param name="baseline">The captured generation and states on success, otherwise null.</param>
    /// <returns>True when the active registration matches and all requested addresses are valid.</returns>
    public bool TryCaptureNamedNavigationBaseline(string name, GridConfigurationKey configurationKey,
        ReadOnlySpan<VoxelIndex> requestedVoxels, out GridNavigationBaseline? baseline)
    {
        ChronicleGuard.ThrowIfNull(name, nameof(name));
        return TryCaptureNavigationBaseline(name, configurationKey, requestedVoxels, out baseline);
    }

    private bool TryCaptureNavigationBaseline(string? name, GridConfigurationKey configurationKey,
        ReadOnlySpan<VoxelIndex> requestedVoxels, out GridNavigationBaseline? baseline)
    {
        baseline = null;
        if (!IsActive)
            return false;

        if (Volatile.Read(ref _navigationMaintenanceOwnerThreadId)
            == Environment.CurrentManagedThreadId)
        {
            return TryCaptureNavigationBaselineCore(name, configurationKey, requestedVoxels, out baseline);
        }

        _gridLock.EnterReadLock();
        try
        {
            lock (ChangeSyncRoot)
                return TryCaptureNavigationBaselineCore(name, configurationKey, requestedVoxels, out baseline);
        }
        finally
        {
            _gridLock.ExitReadLock();
        }
    }

    /// <summary>
    /// Executes one short navigation maintenance snapshot while grid mutations are frozen.
    /// Committed-change prefix detachment and all required navigation baseline captures can
    /// therefore observe one deterministic world state.
    /// </summary>
    /// <param name="maintenance">The non-mutating maintenance callback to execute.</param>
    /// <remarks>
    /// The callback may call <see cref="TryCaptureNavigationBaseline(GridConfigurationKey, ReadOnlySpan{VoxelIndex}, out GridNavigationBaseline)"/> without lock recursion.
    /// It must not mutate this world, wait for code that may mutate this world, or retain live
    /// grid/voxel references beyond the callback. A thread publishing this world's committed changes
    /// cannot enter maintenance, including from a partition cleanup callback before delivery begins.
    /// </remarks>
    /// <exception cref="System.ArgumentNullException"><paramref name="maintenance"/> is null.</exception>
    /// <exception cref="System.InvalidOperationException">The world is inactive or the calling thread owns committed-change publication for this world.</exception>
    public void ExecuteNavigationMaintenanceSnapshot(Action maintenance)
    {
        ChronicleGuard.ThrowIfNull(maintenance, nameof(maintenance));
        ThrowIfNavigationMaintenanceUnavailable();

        EnterNavigationMaintenanceSnapshot();
        try
        {
            maintenance();
        }
        finally
        {
            ExitNavigationMaintenanceSnapshot();
        }
    }

    /// <summary>
    /// Begins or restarts a bounded exact boundary-contact query against the current committed world state.
    /// </summary>
    /// <param name="cursor">The caller-owned cursor to reset and bind.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="cursor"/> is null.</exception>
    /// <exception cref="System.InvalidOperationException">The world is inactive or the calling thread owns committed-change publication for this world.</exception>
    public void BeginBoundaryContacts(GridBoundaryContactCursor cursor) =>
        BeginBoundaryContacts(cursor, effective: false);

    /// <summary>Begins a bounded query for contacts between materialized cells visible under grid priority.</summary>
    /// <param name="cursor">The reusable caller-owned cursor.</param>
    /// <remarks>Coincident rectangular cells resolve by priority and live slot. An incompatible interior
    /// overlap or a potentially contacting unrepresentable prism invalidates the run as
    /// <see cref="GridBoundaryContactCursorStatus.UnsupportedGeometry"/>.</remarks>
    public void BeginEffectiveBoundaryContacts(GridEffectiveBoundaryContactCursor cursor) =>
        BeginBoundaryContacts(cursor, effective: true);

    private void BeginBoundaryContacts(GridBoundaryContactCursor cursor, bool effective)
    {
        ChronicleGuard.ThrowIfNull(cursor, nameof(cursor));
        ThrowIfNavigationMaintenanceUnavailable();

        EnterNavigationMaintenanceSnapshot();
        try
        {
            cursor.Begin(SpawnToken, Version, _changeSequence);
            ConfigureBoundaryContactScope(cursor, effective);
        }
        finally
        {
            ExitNavigationMaintenanceSnapshot();
        }
    }

    /// <summary>
    /// Begins or restarts a bounded exact boundary-contact query restricted to one active grid.
    /// </summary>
    /// <param name="configurationKey">The exact normalized configuration identity to resolve.</param>
    /// <param name="cursor">The caller-owned cursor to reset and bind.</param>
    /// <returns>True when the requested active grid was bound; otherwise false.</returns>
    /// <exception cref="System.ArgumentNullException">cursor is null.</exception>
    /// <exception cref="System.InvalidOperationException">The world is inactive or the calling thread owns committed-change publication for this world.</exception>
    public bool TryBeginBoundaryContacts(
        GridConfigurationKey configurationKey,
        GridBoundaryContactCursor cursor) =>
        TryBeginBoundaryContacts(configurationKey, cursor, effective: false);

    /// <summary>Begins a bounded effective contact query for pairs incident to one uniquely resolved grid.</summary>
    /// <param name="configurationKey">The normalized configuration key to bind.</param>
    /// <param name="cursor">The caller-owned cursor. All residents participate in visibility.</param>
    /// <returns>True if the key identifies one active grid.</returns>
    public bool TryBeginEffectiveBoundaryContacts(GridConfigurationKey configurationKey, GridEffectiveBoundaryContactCursor cursor) =>
        TryBeginBoundaryContacts(configurationKey, cursor, effective: true);

    /// <summary>Begins an effective query incident to one exact registration, including grids sharing geometry.</summary>
    /// <param name="generation">The slot, grid token, configuration and last change sequence to validate.</param>
    /// <param name="worldSpawnToken">The world token captured with the generation.</param>
    /// <param name="cursor">The reusable caller-owned effective cursor.</param>
    /// <returns>True when the registration still matches. On failure the cursor is stale.</returns>
    public bool TryBeginEffectiveBoundaryContacts(GridCoveredAddressGeneration generation, long worldSpawnToken,
        GridEffectiveBoundaryContactCursor cursor) =>
        TryBeginBoundaryContacts(generation.ConfigurationKey, cursor, effective: true, generation, worldSpawnToken);

    private bool TryBeginBoundaryContacts(GridConfigurationKey configurationKey, GridBoundaryContactCursor cursor, bool effective,
        GridCoveredAddressGeneration? generation = null, long worldSpawnToken = 0)
    {
        ChronicleGuard.ThrowIfNull(cursor, nameof(cursor));
        ThrowIfNavigationMaintenanceUnavailable();

        EnterNavigationMaintenanceSnapshot();
        try
        {
            ushort gridIndex;
            if (generation is GridCoveredAddressGeneration exact)
            {
                if (worldSpawnToken != SpawnToken || !MatchesCoveredGeneration(exact))
                {
                    cursor.MarkStale();
                    return false;
                }
                gridIndex = exact.GridIndex;
            }
            else if (!BoundsTracker.TryGetValue(configurationKey, out gridIndex))
            {
                cursor.MarkStale();
                return false;
            }

            VoxelGrid grid = ActiveGrids[gridIndex];
            cursor.BeginFiltered(
                SpawnToken,
                Version,
                _changeSequence,
                gridIndex,
                grid.SpawnToken,
                grid.LastChangeSequence);
            ConfigureBoundaryContactScope(cursor, effective);
            return true;
        }
        finally
        {
            ExitNavigationMaintenanceSnapshot();
        }
    }

    /// <summary>
    /// Advances a bounded exact boundary-contact query under one short navigation-maintenance snapshot.
    /// </summary>
    /// <param name="cursor">The caller-owned cursor previously begun through this world.</param>
    /// <param name="results">Caller-owned destination. This call overwrites only the reported output prefix; the tail is unchanged. Discard the entire run if it becomes stale or reports unsupported geometry.</param>
    /// <param name="candidateProbeLimit">The maximum pair, address, and effective visibility probes for this chunk.</param>
    /// <param name="outputLimit">The maximum contacts to write during this chunk.</param>
    /// <param name="candidateProbesConsumed">The exact number of candidate probes consumed by this chunk.</param>
    /// <param name="outputCount">The number of contacts written to <paramref name="results"/>.</param>
    /// <returns>The resulting cursor state.</returns>
    /// <remarks>
    /// A <see cref="GridBoundaryContactCursorStatus.Stale"/> result writes no contacts and resets the
    /// cursor ordinal. The caller must discard every contact returned since the preceding begin.
    /// Completed cursors remain bound and are revalidated on every later call, including zero-budget calls.
    /// Effective runs report unsupported geometry on an advance that writes zero contacts. Any previously
    /// reported prefix is tentative until completion.
    /// </remarks>
    /// <exception cref="System.ArgumentNullException"><paramref name="cursor"/> is null.</exception>
    /// <exception cref="System.ArgumentOutOfRangeException">A work/output limit is negative or outputLimit exceeds the destination span length.</exception>
    /// <exception cref="System.InvalidOperationException">The world is inactive or the calling thread owns committed-change publication for this world.</exception>
    public GridBoundaryContactCursorStatus AdvanceBoundaryContacts(
        GridBoundaryContactCursor cursor,
        Span<VoxelContactManifold> results,
        int candidateProbeLimit,
        int outputLimit,
        out int candidateProbesConsumed,
        out int outputCount)
    {
        ChronicleGuard.ThrowIfNull(cursor, nameof(cursor));
        ChronicleGuard.ThrowIfNegative(candidateProbeLimit, nameof(candidateProbeLimit));
        ChronicleGuard.ThrowIfNegative(outputLimit, nameof(outputLimit));
        if (outputLimit > results.Length)
            throw new ArgumentOutOfRangeException(nameof(outputLimit));

        return AdvanceBoundaryContactsUnderGate(
            cursor,
            results,
            default,
            includeConfigurationKeys: false,
            candidateProbeLimit,
            outputLimit,
            out candidateProbesConsumed,
            out outputCount);
    }

    /// <summary>
    /// Advances a bounded exact boundary-contact query and emits durable grid identities with each contact.
    /// </summary>
    /// <param name="cursor">The caller-owned cursor previously begun through this world.</param>
    /// <param name="results">Caller-owned destination. This call overwrites only the reported output prefix; the tail is unchanged. Discard the entire run if it becomes stale or reports unsupported geometry.</param>
    /// <param name="candidateProbeLimit">The maximum pair, address, and effective visibility probes for this chunk.</param>
    /// <param name="outputLimit">The maximum contacts to write during this chunk.</param>
    /// <param name="candidateProbesConsumed">The exact number of candidate probes consumed by this chunk.</param>
    /// <param name="outputCount">The number of contacts written to <paramref name="results"/>.</param>
    /// <returns>The resulting cursor state.</returns>
    /// <remarks>
    /// Every emitted identity belongs to <see cref="GridBoundaryContactCursor.RunStamp"/>.
    /// A stale result writes no contacts and resets that stamp to its default value. Unsupported geometry
    /// in an effective run writes zero contacts and invalidates all previously reported contacts.
    /// </remarks>
    /// <exception cref="System.ArgumentNullException"><paramref name="cursor"/> is null.</exception>
    /// <exception cref="System.ArgumentOutOfRangeException">A work/output limit is negative or outputLimit exceeds the destination span length.</exception>
    /// <exception cref="System.InvalidOperationException">The world is inactive or the calling thread owns committed-change publication for this world.</exception>
    public GridBoundaryContactCursorStatus AdvanceBoundaryContacts(
        GridBoundaryContactCursor cursor,
        Span<GridBoundaryContact> results,
        int candidateProbeLimit,
        int outputLimit,
        out int candidateProbesConsumed,
        out int outputCount)
    {
        ChronicleGuard.ThrowIfNull(cursor, nameof(cursor));
        ChronicleGuard.ThrowIfNegative(candidateProbeLimit, nameof(candidateProbeLimit));
        ChronicleGuard.ThrowIfNegative(outputLimit, nameof(outputLimit));
        if (outputLimit > results.Length)
            throw new ArgumentOutOfRangeException(nameof(outputLimit));

        return AdvanceBoundaryContactsUnderGate(
            cursor,
            default,
            results,
            includeConfigurationKeys: true,
            candidateProbeLimit,
            outputLimit,
            out candidateProbesConsumed,
            out outputCount);
    }

    private GridBoundaryContactCursorStatus AdvanceBoundaryContactsUnderGate(
        GridBoundaryContactCursor cursor,
        Span<VoxelContactManifold> manifoldResults,
        Span<GridBoundaryContact> boundResults,
        bool includeConfigurationKeys,
        int candidateProbeLimit,
        int outputLimit,
        out int candidateProbesConsumed,
        out int outputCount)
    {
        ThrowIfNavigationMaintenanceUnavailable();
        candidateProbesConsumed = 0;
        outputCount = 0;
        EnterNavigationMaintenanceSnapshot();
        try
        {
            return AdvanceBoundaryContactsCore(
                cursor,
                manifoldResults,
                boundResults,
                includeConfigurationKeys,
                candidateProbeLimit,
                outputLimit,
                out candidateProbesConsumed,
                out outputCount);
        }
        finally
        {
            ExitNavigationMaintenanceSnapshot();
        }
    }

    private GridBoundaryContactCursorStatus AdvanceBoundaryContactsCore(
        GridBoundaryContactCursor cursor,
        Span<VoxelContactManifold> manifoldResults,
        Span<GridBoundaryContact> boundResults,
        bool includeConfigurationKeys,
        int candidateProbeLimit,
        int outputLimit,
        out int candidateProbesConsumed,
        out int outputCount)
    {
        candidateProbesConsumed = 0;
        outputCount = 0;
        if (!IsBoundaryContactCursorCurrent(cursor))
            return cursor.MarkStale();

        GridEffectiveBoundaryContactCursor? effective = cursor as GridEffectiveBoundaryContactCursor;
        if (effective is { Effective: false })
            effective = null;
        while (cursor.CurrentStatus == GridBoundaryContactCursorStatus.More)
        {
            if (effective != null)
            {
                if (effective.UnsupportedGeometry)
                {
                    // Report the terminal state on a clean output prefix, even after a zero-budget resume.
                    if (outputCount == 0)
                        cursor.CurrentStatus = GridBoundaryContactCursorStatus.UnsupportedGeometry;
                    return cursor.CurrentStatus;
                }
                if (effective.CheckExceptionalPairs || effective.MaskEndpoint != 0)
                {
                    if (candidateProbesConsumed == candidateProbeLimit)
                        return GridBoundaryContactCursorStatus.More;
                    ConsumeBoundaryContactProbe(cursor, ref candidateProbesConsumed);
                    if (effective.CheckExceptionalPairs)
                        ProbeExceptionalBoundaryContactPair(effective);
                    else
                        ProbeBoundaryContactMask(effective);
                    continue;
                }
            }

            if (cursor.HasPendingContact)
            {
                if (outputCount == outputLimit)
                    return GridBoundaryContactCursorStatus.More;

                if (includeConfigurationKeys)
                {
                    boundResults[outputCount++] = new GridBoundaryContact(
                        cursor.SourceConfigurationKey,
                        cursor.TargetConfigurationKey,
                        cursor.PendingContact);
                }
                else
                {
                    manifoldResults[outputCount++] = cursor.PendingContact;
                }
                cursor.PendingContact = default;
                cursor.HasPendingContact = false;
                if (outputCount == outputLimit)
                    return GridBoundaryContactCursorStatus.More;
            }

            switch (cursor.Stage)
            {
                case GridBoundaryContactCursor.TraversalStage.Pair:
                    if (cursor.IsFiltered)
                    {
                        if (!TryAdvanceFilteredBoundaryContactPair(
                                cursor,
                                candidateProbeLimit,
                                ref candidateProbesConsumed,
                                out ushort filteredSource,
                                out ushort filteredTarget))
                        {
                            return cursor.CurrentStatus;
                        }

                        BindBoundaryContactPair(cursor, filteredSource, filteredTarget);
                        cursor.Stage = GridBoundaryContactCursor.TraversalStage.Source;
                        continue;
                    }

                    if (!cursor.HasPairSource)
                    {
                        if (cursor.PairSourceWord != 0)
                        {
                            int sourceBit = GetTrailingZeroCount(cursor.PairSourceWord);
                            cursor.PairSourceWord &= cursor.PairSourceWord - 1UL;
                            cursor.PairSourceGridIndex = (ushort)(
                                (cursor.PairSourceWordIndex << 6) + sourceBit);
                            cursor.PairTargetOrdinal = 0;
                            cursor.HasPairSource = true;
                            continue;
                        }

                        if (cursor.PairSourceSummaryWord != 0)
                        {
                            if (candidateProbesConsumed == candidateProbeLimit)
                                return GridBoundaryContactCursorStatus.More;

                            int wordBit = GetTrailingZeroCount(cursor.PairSourceSummaryWord);
                            cursor.PairSourceSummaryWord &= cursor.PairSourceSummaryWord - 1UL;
                            cursor.PairSourceWordIndex =
                                ((cursor.PairSourceSummaryWordIndex - 1) << 6) + wordBit;
                            cursor.PairSourceWord = _boundaryContactSourceWords![cursor.PairSourceWordIndex];
                            ConsumeBoundaryContactProbe(cursor, ref candidateProbesConsumed);
                            continue;
                        }

                        if (_boundaryContactSourceSummaryWords == null
                            || cursor.PairSourceSummaryWordIndex
                                >= _boundaryContactSourceSummaryLength)
                        {
                            cursor.CurrentStatus = GridBoundaryContactCursorStatus.Complete;
                            break;
                        }

                        if (candidateProbesConsumed == candidateProbeLimit)
                            return GridBoundaryContactCursorStatus.More;

                        cursor.PairSourceSummaryWord = _boundaryContactSourceSummaryWords[
                            cursor.PairSourceSummaryWordIndex++];
                        ConsumeBoundaryContactProbe(cursor, ref candidateProbesConsumed);
                        continue;
                    }

                    bool foundPairTargets = _boundaryContactTargetsBySource.TryGetValue(
                        cursor.PairSourceGridIndex,
                        out SwiftList<ushort>? pairTargets);
                    Debug.Assert(foundPairTargets && pairTargets != null);
                    if (cursor.PairTargetOrdinal >= pairTargets.Count)
                    {
                        cursor.HasPairSource = false;
                        continue;
                    }

                    if (candidateProbesConsumed == candidateProbeLimit)
                        return GridBoundaryContactCursorStatus.More;

                    ushort pairTarget = pairTargets[cursor.PairTargetOrdinal++];
                    ConsumeBoundaryContactProbe(cursor, ref candidateProbesConsumed);
                    BindBoundaryContactPair(cursor, cursor.PairSourceGridIndex, pairTarget);
                    cursor.Stage = GridBoundaryContactCursor.TraversalStage.Source;
                    continue;

                case GridBoundaryContactCursor.TraversalStage.Source:
                    VoxelGrid sourceGrid = ActiveGrids[cursor.SourceGridIndex];
                    VoxelGrid targetGrid = ActiveGrids[cursor.TargetGridIndex];
                    if (!cursor.HasSourceRange)
                    {
                        cursor.ClearPairProgress();
                        continue;
                    }

                    if (candidateProbesConsumed == candidateProbeLimit)
                        return GridBoundaryContactCursorStatus.More;

                    VoxelIndex sourceIndex = cursor.SourceAddress;
                    cursor.HasSourceRange = AdvanceBoundaryContactAddress(
                        ref cursor.SourceAddress,
                        cursor.SourceMinimum,
                        cursor.SourceMaximum);
                    ConsumeBoundaryContactProbe(cursor, ref candidateProbesConsumed);
                    // Pair registration verified both endpoint prisms. All intervening
                    // centers lie between them and share the same prism extents.
                    bool createdSourcePrism = TryCreateTopologyPrism(sourceGrid, sourceIndex, out cursor.SourcePrism);
                    Debug.Assert(createdSourcePrism);
                    if (!TopologyVoxelRangeUtility.TryGetCandidateRange(
                            targetGrid,
                            cursor.SourcePrism.GetAabb().Expand(targetGrid.Topology.MaxCellEdge),
                            out cursor.TargetMinimum,
                            out cursor.TargetMaximum))
                    {
                        continue;
                    }

                    cursor.TargetAddress = cursor.TargetMinimum;
                    cursor.Stage = GridBoundaryContactCursor.TraversalStage.Target;
                    continue;

                default:
                    if (candidateProbesConsumed == candidateProbeLimit)
                        return GridBoundaryContactCursorStatus.More;

                    ProbeBoundaryContactTarget(cursor, effective, ref candidateProbesConsumed);
                    continue;
            }
        }
        return cursor.CurrentStatus;
    }

    private bool IsBoundaryContactCursorCurrent(GridBoundaryContactCursor cursor)
    {
        if (cursor.CurrentStatus == GridBoundaryContactCursorStatus.Stale
            || cursor.WorldSpawnToken != SpawnToken
            || cursor.WorldVersion != Version
            || cursor.WorldChangeSequence != _changeSequence)
        {
            return false;
        }

        if (cursor.IsFiltered
            && ActiveGrids[cursor.FilterGridIndex].LastChangeSequence
                != cursor.FilterGridLastChangeSequence)
        {
            return false;
        }

        if (cursor.SourceGridSpawnToken == 0)
            return true;

        return ActiveGrids[cursor.SourceGridIndex].LastChangeSequence
                == cursor.SourceGridLastChangeSequence
            && ActiveGrids[cursor.TargetGridIndex].LastChangeSequence
                == cursor.TargetGridLastChangeSequence;
    }

    private bool TryAdvanceFilteredBoundaryContactPair(
        GridBoundaryContactCursor cursor,
        int candidateProbeLimit,
        ref int candidateProbesConsumed,
        out ushort sourceGridIndex,
        out ushort targetGridIndex)
    {
        sourceGridIndex = 0;
        targetGridIndex = 0;
        while (cursor.FilteredPairPhase < 2)
        {
            SwiftDictionary<ushort, SwiftList<ushort>> rows = cursor.FilteredPairPhase == 0
                ? _boundaryContactSourcesByTarget
                : _boundaryContactTargetsBySource;
            if (!cursor.HasFilteredPairRow)
            {
                if (candidateProbesConsumed == candidateProbeLimit)
                    return false;

                cursor.FilteredPairRowCount = rows.TryGetValue(
                    cursor.FilterGridIndex,
                    out SwiftList<ushort>? row)
                    ? row.Count
                    : 0;
                cursor.FilteredPairRowOrdinal = 0;
                if (cursor.FilteredPairRowCount != 0)
                {
                    cursor.PendingFilteredGridIndex = row![0];
                    cursor.FilteredPairRowOrdinal = 1;
                    cursor.HasPendingFilteredPair = true;
                }
                cursor.HasFilteredPairRow = true;
                ConsumeBoundaryContactProbe(cursor, ref candidateProbesConsumed);
            }

            if (cursor.HasPendingFilteredPair)
            {
                if (candidateProbesConsumed == candidateProbeLimit)
                    return false;

                ushort incidentGridIndex = cursor.PendingFilteredGridIndex;
                cursor.PendingFilteredGridIndex = 0;
                cursor.HasPendingFilteredPair = false;
                ConsumeBoundaryContactProbe(cursor, ref candidateProbesConsumed);
                if (cursor.FilteredPairPhase == 0)
                {
                    sourceGridIndex = incidentGridIndex;
                    targetGridIndex = cursor.FilterGridIndex;
                }
                else
                {
                    sourceGridIndex = cursor.FilterGridIndex;
                    targetGridIndex = incidentGridIndex;
                }

                return true;
            }

            if (cursor.FilteredPairRowOrdinal < cursor.FilteredPairRowCount)
            {
                if (candidateProbesConsumed == candidateProbeLimit)
                    return false;

                bool foundRow = rows.TryGetValue(
                    cursor.FilterGridIndex,
                    out SwiftList<ushort>? row);
                Debug.Assert(foundRow && row != null);
                cursor.PendingFilteredGridIndex = row[cursor.FilteredPairRowOrdinal++];
                cursor.HasPendingFilteredPair = true;
                ConsumeBoundaryContactProbe(cursor, ref candidateProbesConsumed);
                continue;
            }

            cursor.FilteredPairPhase++;
            cursor.FilteredPairRowCount = 0;
            cursor.FilteredPairRowOrdinal = 0;
            cursor.HasFilteredPairRow = false;
        }

        cursor.CurrentStatus = GridBoundaryContactCursorStatus.Complete;
        return false;
    }

    private void BindBoundaryContactPair(
        GridBoundaryContactCursor cursor,
        ushort sourceGridIndex,
        ushort targetGridIndex)
    {
        VoxelGrid sourceGrid = ActiveGrids[sourceGridIndex];
        VoxelGrid targetGrid = ActiveGrids[targetGridIndex];
        cursor.SourceGridIndex = sourceGridIndex;
        cursor.TargetGridIndex = targetGridIndex;
        cursor.SourceGridSpawnToken = sourceGrid.SpawnToken;
        cursor.TargetGridSpawnToken = targetGrid.SpawnToken;
        cursor.SourceGridLastChangeSequence = sourceGrid.LastChangeSequence;
        cursor.TargetGridLastChangeSequence = targetGrid.LastChangeSequence;
        cursor.SourceConfigurationKey = sourceGrid.Configuration.ToGridKey();
        cursor.TargetConfigurationKey = targetGrid.Configuration.ToGridKey();

        bool createdEnvelope = TryCreateBoundaryContactEnvelope(
            targetGrid,
            out FixedBoundVolume targetEnvelope);
        bool createdSourcePrism = TryCreateTopologyPrism(
            sourceGrid,
            default,
            out GridCellPrism firstSourcePrism);
        Debug.Assert(createdEnvelope && createdSourcePrism);

        TopologyVoxelAabb firstSourceBounds = firstSourcePrism.GetAabb();
        Vector3d lowerExtent = sourceGrid.BoundsMin - firstSourceBounds.Min;
        Vector3d upperExtent = firstSourceBounds.Max - sourceGrid.BoundsMin;
        var sourceCandidateBounds = new TopologyVoxelAabb(
            targetEnvelope.Min - upperExtent,
            targetEnvelope.Max + lowerExtent);
        cursor.HasSourceRange = TopologyVoxelRangeUtility.TryGetCandidateRange(
            sourceGrid,
            sourceCandidateBounds,
            out cursor.SourceMinimum,
            out cursor.SourceMaximum);
        cursor.SourceAddress = cursor.SourceMinimum;
    }

    private void ProbeBoundaryContactTarget(
        GridBoundaryContactCursor cursor,
        GridEffectiveBoundaryContactCursor? effective,
        ref int candidateProbesConsumed)
    {
        VoxelGrid targetGrid = ActiveGrids[cursor.TargetGridIndex];
        VoxelIndex targetIndex = cursor.TargetAddress;
        if (!AdvanceBoundaryContactAddress(
                ref cursor.TargetAddress,
                cursor.TargetMinimum,
                cursor.TargetMaximum))
        {
            cursor.Stage = GridBoundaryContactCursor.TraversalStage.Source;
        }
        ConsumeBoundaryContactProbe(cursor, ref candidateProbesConsumed);

        bool createdTargetPrism = TryCreateTopologyPrism(
            targetGrid,
            targetIndex,
            out GridCellPrism targetPrism);
        Debug.Assert(createdTargetPrism);

        VoxelContactManifold contact = GridCellGeometry.GetContact(cursor.SourcePrism, targetPrism);
        if (contact.Kind == VoxelContactKind.Separated)
            return;

        if (effective != null)
        {
            VoxelGrid source = ActiveGrids[cursor.SourceGridIndex];
            if (contact.Kind == VoxelContactKind.VolumeOverlap)
            {
                // A coincident whole cell has one owner and cannot form a cross-grid contact.
                effective.UnsupportedGeometry = !ShareRectangularLattice(source, targetGrid);
                return;
            }
            if (!source.TryGetVoxel(contact.Source.VoxelIndex, out _) || !targetGrid.TryGetVoxel(targetIndex, out _))
                return;
            effective.MaskTargetPrism = targetPrism;
            effective.MaskEndpoint = 1;
            effective.Mask = default;
        }
        cursor.PendingContact = contact;
        cursor.HasPendingContact = true;
    }

    private static bool AdvanceBoundaryContactAddress(
        ref VoxelIndex address,
        VoxelIndex minimum,
        VoxelIndex maximum)
    {
        if (address.z < maximum.z)
        {
            address.z++;
            return true;
        }

        address.z = minimum.z;
        if (address.y < maximum.y)
        {
            address.y++;
            return true;
        }

        address.y = minimum.y;
        if (address.x < maximum.x)
        {
            address.x++;
            return true;
        }

        return false;
    }

    private bool TryCreateTopologyPrism(
        VoxelGrid grid,
        VoxelIndex index,
        out GridCellPrism prism)
    {
        return GridCellGeometry.TryCreatePrism(
            grid.Configuration.TopologyKind,
            grid.Configuration.TopologyMetrics,
            grid.GetWorldPosition(index),
            new WorldVoxelIndex(SpawnToken, grid.GridIndex, grid.SpawnToken, index),
            out prism);
    }

    private static int GetTrailingZeroCount(ulong value)
    {
        int count = 0;
        while ((value & 1UL) == 0)
        {
            value >>= 1;
            count++;
        }

        return count;
    }

    private static void ConsumeBoundaryContactProbe(
        GridBoundaryContactCursor cursor,
        ref int candidateProbesConsumed)
    {
        candidateProbesConsumed++;
        if (cursor.CandidateOrdinal != ulong.MaxValue)
            cursor.CandidateOrdinal++;
    }

    private void ThrowIfNavigationMaintenanceUnavailable()
    {
        ChronicleGuard.ThrowIfTrue(
            !IsActive,
            message: "Cannot capture navigation maintenance state from an inactive world.");
        ChronicleGuard.ThrowIfTrue(
            _committedPublicationOwnerThreadId == Environment.CurrentManagedThreadId,
            message: "Cannot enter navigation maintenance on the thread publishing this world's committed changes.");
    }

    private bool TryEnterNavigationMaintenanceSnapshot()
    {
        _gridLock.EnterReadLock();
        Monitor.Enter(ChangeSyncRoot);
        if (_publishedChangeSequence != _changeSequence)
        {
            Monitor.Exit(ChangeSyncRoot);
            _gridLock.ExitReadLock();
            return false;
        }

        _navigationMaintenanceOwnerThreadId = Environment.CurrentManagedThreadId;
        return true;
    }

    private void ExitNavigationMaintenanceSnapshot()
    {
        _navigationMaintenanceOwnerThreadId = 0;
        Monitor.Exit(ChangeSyncRoot);
        _gridLock.ExitReadLock();
    }

    private void EnterNavigationMaintenanceSnapshot()
    {
        // A committed handler may legally perform a reentrant structural mutation. Never
        // wait for that handler while holding the read lock it needs to promote past.
        while (!TryEnterNavigationMaintenanceSnapshot())
        {
            lock (ChangeSyncRoot)
            {
                while (_publishedChangeSequence != _changeSequence)
                    Monitor.Wait(ChangeSyncRoot);
            }
        }
    }

    private bool TryCaptureNavigationBaselineCore(
        string? name,
        GridConfigurationKey configurationKey,
        ReadOnlySpan<VoxelIndex> requestedVoxels,
        out GridNavigationBaseline? baseline)
    {
        Debug.Assert(Monitor.IsEntered(ChangeSyncRoot));
        baseline = null;
        ushort slot;
        if (name == null)
        {
            if (!BoundsTracker.TryGetValue(configurationKey, out slot))
                return false;
        }
        else if (!_gridSlotsByName.TryGetValue(name, out slot)
            || ActiveGrids[slot].Configuration.ToGridKey() != configurationKey)
        {
            return false;
        }

        VoxelGrid grid = ActiveGrids[slot];
        if (!AreNavigationBaselineAddressesValid(grid, requestedVoxels))
            return false;

        NavigationBaselineVoxelState[] states = new NavigationBaselineVoxelState[requestedVoxels.Length];
        for (int i = 0; i < requestedVoxels.Length; i++)
        {
            VoxelIndex requestedVoxel = requestedVoxels[i];
            bool isPresent = grid.TryGetVoxel(requestedVoxel, out Voxel? voxel);
            states[i] = new NavigationBaselineVoxelState(
                requestedVoxel,
                isPresent,
                isPresent ? voxel!.ObstacleCount : (byte)0);
        }

        baseline = new GridNavigationBaseline(
            _changeSequence,
            SpawnToken,
            grid.SpawnToken,
            grid.LastChangeSequence,
            grid.GridIndex,
            configurationKey,
            states);
        return true;
    }

    private static bool AreNavigationBaselineAddressesValid(
        VoxelGrid grid,
        ReadOnlySpan<VoxelIndex> requestedVoxels)
    {
        for (int i = 0; i < requestedVoxels.Length; i++)
        {
            VoxelIndex requestedVoxel = requestedVoxels[i];
            if (!grid.IsValidVoxelIndex(requestedVoxel.x, requestedVoxel.y, requestedVoxel.z)
                || (i > 0 && requestedVoxels[i - 1].CompareTo(requestedVoxel) >= 0))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Adds a new grid to this world and registers it in the spatial index.
    /// </summary>
    /// <param name="configuration">The grid configuration to normalize and register.</param>
    /// <param name="allocatedIndex">The allocated world-local grid slot on success.</param>
    /// <returns>True if the grid was added; otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryAddGrid(GridConfiguration configuration, out ushort allocatedIndex) =>
        TryRegisterGrid(new GridRegistrationDefinition(configuration), out allocatedIndex);

    /// <summary>
    /// Adds a new grid to this world and materializes the supplied sparse voxel indices when sparse storage is configured.
    /// Dense grids ignore the configured voxel input and materialize every in-bounds voxel.
    /// </summary>
    /// <param name="configuration">The grid configuration to normalize and register.</param>
    /// <param name="configuredVoxels">Grid-local voxel indices to materialize for sparse storage.</param>
    /// <param name="allocatedIndex">The allocated world-local grid slot on success.</param>
    /// <returns>True if the grid was added; otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryAddGrid(
        GridConfiguration configuration,
        IEnumerable<VoxelIndex>? configuredVoxels,
        out ushort allocatedIndex) =>
        TryRegisterGrid(new GridRegistrationDefinition(configuration), configuredVoxels, out allocatedIndex);

    /// <summary>
    /// Adds a new grid to this world and materializes true cells from the supplied sparse voxel mask when sparse storage is configured.
    /// Dense grids ignore the configured voxel input and materialize every in-bounds voxel.
    /// </summary>
    /// <param name="configuration">The grid configuration to normalize and register.</param>
    /// <param name="configuredVoxels">A [x, y, z] mask whose true values identify sparse voxels to materialize. Sparse masks must match the normalized grid dimensions.</param>
    /// <param name="allocatedIndex">The allocated world-local grid slot on success.</param>
    /// <returns>True if the grid was added; otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryAddGrid(
        GridConfiguration configuration,
        bool[,,]? configuredVoxels,
        out ushort allocatedIndex) =>
        TryRegisterGrid(new GridRegistrationDefinition(configuration), configuredVoxels, out allocatedIndex);

    /// <summary>Registers one immutable definition. A missing name is derived from normalized geometry and priority.</summary>
    /// <param name="definition">The authored version-one definition.</param>
    /// <param name="allocatedIndex">The new slot on success. A valid duplicate name reports the incumbent slot when the active world has capacity. Other rejections report UInt16.MaxValue.</param>
    /// <returns>True when this call registered a new grid.</returns>
    /// <exception cref="OverflowException">An otherwise admissible add cannot publish its change stamp.</exception>
    public bool TryRegisterGrid(GridRegistrationDefinition definition, out ushort allocatedIndex) =>
        TryAddGridCore(definition, null, null, out allocatedIndex);

    /// <summary>Registers a definition with caller-supplied sparse voxel indices. Dense storage ignores the indices.</summary>
    /// <param name="definition">The authored version-one definition.</param>
    /// <param name="configuredVoxels">Sparse local addresses to materialize.</param>
    /// <param name="allocatedIndex">The new slot on success. A valid duplicate name reports the incumbent slot when the active world has capacity. Other rejections report UInt16.MaxValue.</param>
    /// <returns>True when this call registered a new grid.</returns>
    /// <exception cref="OverflowException">An otherwise admissible add cannot publish its change stamp.</exception>
    public bool TryRegisterGrid(GridRegistrationDefinition definition, IEnumerable<VoxelIndex>? configuredVoxels, out ushort allocatedIndex) =>
        TryAddGridCore(definition, configuredVoxels, null, out allocatedIndex);

    /// <summary>Registers a definition with a sparse local occupancy mask. Dense storage ignores the mask.</summary>
    /// <param name="definition">The authored version-one definition.</param>
    /// <param name="configuredVoxels">The grid-sized mask of physical sparse addresses.</param>
    /// <param name="allocatedIndex">The new slot on success. A valid duplicate name reports the incumbent slot when the active world has capacity. Other rejections report UInt16.MaxValue.</param>
    /// <returns>True when this call registered a new grid.</returns>
    /// <exception cref="OverflowException">An otherwise admissible add cannot publish its change stamp.</exception>
    public bool TryRegisterGrid(GridRegistrationDefinition definition, bool[,,]? configuredVoxels, out ushort allocatedIndex) =>
        TryAddGridCore(definition, null, configuredVoxels, out allocatedIndex);

    /// <summary>Resolves the current resident registration by its exact ordinal name, including hidden grids.</summary>
    /// <param name="name">The requested resolved name.</param>
    /// <param name="grid">The borrowed resident grid on success, otherwise null.</param>
    /// <returns>True when the name currently belongs to a grid in this world.</returns>
    public bool TryGetNamedGrid(string? name, out VoxelGrid? grid)
    {
        lock (ChangeSyncRoot)
        {
            if (name != null && _gridSlotsByName.TryGetValue(name, out ushort slot))
            {
                grid = ActiveGrids[slot];
                return true;
            }
            grid = null;
            return false;
        }
    }

    private bool TryAddGridCore(
        GridRegistrationDefinition definition,
        IEnumerable<VoxelIndex>? configuredVoxels,
        bool[,,]? configuredVoxelMask,
        out ushort allocatedIndex)
    {
        allocatedIndex = ushort.MaxValue;

        if (!definition.Configuration.TryNormalize(out NormalizedGridConfiguration descriptor)
            || definition.Version != 1 || (definition.Name != null && string.IsNullOrWhiteSpace(definition.Name)))
            return false;

        if (!TryPrepareConfiguredVoxels(
            descriptor.Configuration,
            descriptor.Dimensions,
            configuredVoxels,
            configuredVoxelMask,
            out VoxelIndex[] preparedVoxels))
        {
            return false;
        }

        if (_isDisposed)
        {
            GridForgeLogger.Channel.Error($"Grid world not active. Cannot add grids to an inactive world.");
            return false;
        }

        GridConfigurationKey boundsKey = descriptor.Key;
        VoxelGrid? newGrid = null;
        GridEventInfo addedGridInfo = default;
        bool drainCommittedChanges;

        _gridLock.EnterWriteLock();
        try
        {
            lock (ChangeSyncRoot)
            {
                if (!CanAddGrid())
                    return false;

                string name = definition.ResolveName(boundsKey);
                if (TryFindExistingGridUnsafe(name, out allocatedIndex))
                    return false;

                EnsureChangeStampAvailable();
                long gridGeneration = RuntimeIdentityAllocator.Allocate(ref _gridGenerationCounter);
                newGrid = Pools.GridPool.Rent();

                allocatedIndex = (ushort)ActiveGrids.Add(newGrid);
                _gridSlotsByName.Add(name, allocatedIndex);
                AddGeometryMember(boundsKey, allocatedIndex);

                newGrid.Initialize(this, allocatedIndex, gridGeneration, descriptor, preparedVoxels, name, definition.Priority);
                UpdateMaxTopologyCellEdge(newGrid.Topology.MaxCellEdge);
                int previousPairs = _overlappingContactPairs;
                RegisterGrid(newGrid, allocatedIndex);
                bool indexed = _boundedGrids.TryAddUnique(newGrid);
                Debug.Assert(indexed);

                Version++;
                addedGridInfo = CreateGridEventInfo(
                    newGrid,
                    GridEventKind.GridAdded,
                    AllocateChangeStamp());
                if (previousPairs != _overlappingContactPairs || HasExceptionalComposition)
                    _compositionChangeSequence = addedGridInfo.ChangeSequence;
                drainCommittedChanges = EnqueueCommittedChange(new GridCommittedChange(addedGridInfo));
            }
        }
        finally
        {
            _gridLock.ExitWriteLock();
        }

        if (drainCommittedChanges)
            DrainCommittedChanges();
        return true;
    }

    /// <summary>
    /// Removes a grid from this world and updates all references to ensure integrity.
    /// </summary>
    /// <param name="removeIndex">The world-local grid slot to remove.</param>
    /// <returns>True if the grid was removed; otherwise false.</returns>
    /// <remarks>Partition removal callbacks see the detached grid. If reporting a callback error throws, cleanup returns the grid to the pool and finishes any publication owned by this call before rethrowing the first reporting error.</remarks>
    /// <exception cref="OverflowException">The world cannot publish the removal and all obstacle clears for this grid.</exception>
    public bool TryRemoveGrid(ushort removeIndex)
    {
        if (!IsActive)
            return false;

        VoxelGrid? gridToRemove = null;
        GridEventInfo removedGridInfo = default;
        bool drainCommittedChanges;

        _gridLock.EnterWriteLock();
        try
        {
            lock (ChangeSyncRoot)
            {
                if (!IsActive || !ActiveGrids.IsAllocated(removeIndex))
                    return false;

                gridToRemove = ActiveGrids[removeIndex];
                int clearReservation = gridToRemove.BlockedVoxelCount;
                if ((ulong)clearReservation >= AvailableChangeStamps)
                    throw ChangeSequenceExhausted();
                Fixed64 removedMaxCellEdge = gridToRemove.Topology.MaxCellEdge;
                bool exceptionalComposition = HasExceptionalComposition;
                int previousPairs = _overlappingContactPairs;
                UnregisterGrid(gridToRemove, removeIndex);
                bool removed = _boundedGrids.Remove(gridToRemove);
                Debug.Assert(removed);
                _gridSlotsByName.Remove(gridToRemove.Name!);
                RemoveGeometryMember(gridToRemove.Configuration.ToGridKey(), removeIndex);
                gridToRemove.ScanOwner.AcceptsPartitions = false;
                ActiveGrids.RemoveAt(removeIndex);
                RecalculateMaxTopologyCellEdgeIfNeeded(removedMaxCellEdge);

                Version++;
                removedGridInfo = CreateGridEventInfo(
                    gridToRemove,
                    GridEventKind.GridRemoved,
                    AllocateChangeStamp());
                if (previousPairs != _overlappingContactPairs || exceptionalComposition)
                    _compositionChangeSequence = removedGridInfo.ChangeSequence;
                drainCommittedChanges = EnqueueCommittedChange(new GridCommittedChange(removedGridInfo));
                // Detached grid cleanup runs partition callbacks outside the world write lock.
                // Other mutations cannot spend the stamps its obstacle clears still need.
                gridToRemove.RemovalWorldToken = SpawnToken;
                _reservedChangeStamps += (uint)clearReservation;
            }
        }
        finally
        {
            _gridLock.ExitWriteLock();
        }

        GridChangePublication publication = default;
        try
        {
            Pools.ReleaseGrid(gridToRemove!, ref publication);
        }
        finally
        {
            if (drainCommittedChanges)
                DrainCommittedChanges(ref publication);
        }

        // A callback can register into a freed slot or dispose the world. Preserve
        // that slot choice and serialize trimming with concurrent registrations.
        if (IsActive)
        {
            _gridLock.EnterWriteLock();
            try
            {
                if (ActiveGrids.Count == 0)
                    ActiveGrids.TrimExcessCapacity();
            }
            finally
            {
                _gridLock.ExitWriteLock();
            }
        }

        publication.ThrowIfFailed();
        return true;
    }

    #endregion

    private bool CanAddGrid()
    {
        if (!IsActive)
        {
            GridForgeLogger.Channel.Error($"Grid world not active. Cannot add grids to an inactive world.");
            return false;
        }

        if ((uint)ActiveGrids.Count >= MaxGrids)
        {
            GridForgeLogger.Channel.Warn($"No more grids can be added at this time.");
            return false;
        }

        return true;
    }

    private static bool TryPrepareConfiguredVoxels(
        GridConfiguration configuration,
        GridDimensions dimensions,
        IEnumerable<VoxelIndex>? configuredVoxels,
        bool[,,]? configuredVoxelMask,
        out VoxelIndex[] preparedVoxels)
    {
        preparedVoxels = Array.Empty<VoxelIndex>();
        if (configuration.Layout.StorageKind != GridStorageKind.Sparse)
            return true;

        if (configuredVoxelMask != null)
            return TryPrepareConfiguredVoxelMask(configuredVoxelMask, dimensions, out preparedVoxels);

        return TryPrepareConfiguredVoxelIndices(configuredVoxels, dimensions, out preparedVoxels);
    }

    private static bool TryPrepareConfiguredVoxelMask(
        bool[,,] configuredVoxelMask,
        GridDimensions dimensions,
        out VoxelIndex[] preparedVoxels)
    {
        preparedVoxels = Array.Empty<VoxelIndex>();

        if (configuredVoxelMask.GetLength(0) != dimensions.X
            || configuredVoxelMask.GetLength(1) != dimensions.Y
            || configuredVoxelMask.GetLength(2) != dimensions.Z)
        {
            GridForgeLogger.Channel.Warn($"Sparse voxel mask dimensions must match normalized grid dimensions.");
            return false;
        }

        int configuredCount = 0;
        for (int x = 0; x < dimensions.X; x++)
        {
            for (int y = 0; y < dimensions.Y; y++)
            {
                for (int z = 0; z < dimensions.Z; z++)
                {
                    if (configuredVoxelMask[x, y, z])
                        configuredCount++;
                }
            }
        }

        if (configuredCount == 0)
            return true;

        preparedVoxels = new VoxelIndex[configuredCount];
        int index = 0;
        for (int x = 0; x < dimensions.X; x++)
        {
            for (int y = 0; y < dimensions.Y; y++)
            {
                for (int z = 0; z < dimensions.Z; z++)
                {
                    if (configuredVoxelMask[x, y, z])
                        preparedVoxels[index++] = new VoxelIndex(x, y, z);
                }
            }
        }

        return true;
    }

    private static bool TryPrepareConfiguredVoxelIndices(
        IEnumerable<VoxelIndex>? configuredVoxels,
        GridDimensions dimensions,
        out VoxelIndex[] preparedVoxels)
    {
        preparedVoxels = Array.Empty<VoxelIndex>();
        if (configuredVoxels == null)
            return true;

        if (configuredVoxels is VoxelIndex[] source)
            return TryPrepareConfiguredVoxelArray(source, dimensions, out preparedVoxels);

        SwiftList<VoxelIndex> indices = configuredVoxels is ICollection<VoxelIndex> collection
            ? new SwiftList<VoxelIndex>(collection.Count)
            : new SwiftList<VoxelIndex>();

        foreach (VoxelIndex configuredVoxel in configuredVoxels)
        {
            if (!dimensions.Contains(configuredVoxel.x, configuredVoxel.y, configuredVoxel.z))
                return RejectConfiguredVoxel(configuredVoxel);

            indices.Add(configuredVoxel);
        }

        if (indices.Count == 0)
            return true;

        preparedVoxels = indices.ToArray();
        SortAndCompactPreparedVoxels(ref preparedVoxels);
        return true;
    }

    private static bool TryPrepareConfiguredVoxelArray(
        VoxelIndex[] source, GridDimensions dimensions, out VoxelIndex[] preparedVoxels)
    {
        preparedVoxels = Array.Empty<VoxelIndex>();
        if (source.Length == 0)
            return true;

        VoxelIndex[] snapshot = new VoxelIndex[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            VoxelIndex index = source[i];
            if (!dimensions.Contains(index.x, index.y, index.z))
                return RejectConfiguredVoxel(index);
            snapshot[i] = index;
        }

        // Equal coordinates can carry different IsAllocated flags. Preserve the sort's
        // choice of representative for duplicates, even when they are already adjacent.
        for (int i = 1; i < snapshot.Length; i++)
        {
            if (snapshot[i - 1].CompareTo(snapshot[i]) >= 0)
            {
                SortAndCompactPreparedVoxels(ref snapshot);
                break;
            }
        }
        preparedVoxels = snapshot;
        return true;
    }

    private static bool RejectConfiguredVoxel(VoxelIndex index)
    {
        GridForgeLogger.Channel.Warn($"Sparse voxel index {index} is outside normalized grid dimensions.",
            method: nameof(TryPrepareConfiguredVoxelIndices));
        return false;
    }

    private static void SortAndCompactPreparedVoxels(ref VoxelIndex[] preparedVoxels)
    {
        Array.Sort(preparedVoxels, CompareVoxelIndices);
        int writeIndex = 1;
        VoxelIndex previous = preparedVoxels[0];
        for (int readIndex = 1; readIndex < preparedVoxels.Length; readIndex++)
        {
            VoxelIndex current = preparedVoxels[readIndex];
            if (current == previous)
                continue;

            preparedVoxels[writeIndex++] = current;
            previous = current;
        }

        if (writeIndex != preparedVoxels.Length)
            Array.Resize(ref preparedVoxels, writeIndex);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void UpdateMaxTopologyCellEdge(Fixed64 candidate)
    {
        if (candidate > MaxTopologyCellEdge)
            MaxTopologyCellEdge = candidate;
    }

    private void RecalculateMaxTopologyCellEdgeIfNeeded(Fixed64 removedMaxCellEdge)
    {
        if (removedMaxCellEdge < MaxTopologyCellEdge)
            return;

        Fixed64 maxCellEdge = Fixed64.Zero;
        foreach (VoxelGrid grid in ActiveGrids)
        {
            if (grid.Topology.MaxCellEdge > maxCellEdge)
                maxCellEdge = grid.Topology.MaxCellEdge;
        }

        MaxTopologyCellEdge = maxCellEdge;
    }

    private bool TryFindExistingGridUnsafe(string name, out ushort allocatedIndex)
    {
        if (_gridSlotsByName.TryGetValue(name, out allocatedIndex))
        {
            GridForgeLogger.Channel.Warn($"A grid with the name '{name}' has already been allocated.");
            return true;
        }

        allocatedIndex = ushort.MaxValue;
        return false;
    }

    // Ambiguous geometries need only a count and the XOR of their distinct slot IDs:
    // removing members in any order leaves the remaining ID when the count returns to one.
    private void AddGeometryMember(GridConfigurationKey key, ushort slot)
    {
        if (_sharedGeometry != null && _sharedGeometry.TryGetValue(key, out var group))
        {
            _sharedGeometry[key] = (group.Count + 1, group.SlotXor ^ slot);
            return;
        }

        if (BoundsTracker.Add(key, slot))
            return;

        ushort existing = BoundsTracker[key];
        BoundsTracker.Remove(key);
        _sharedGeometry ??= new SwiftDictionary<GridConfigurationKey, (int, int)>();
        _sharedGeometry.Add(key, (2, existing ^ slot));
    }

    private void RemoveGeometryMember(GridConfigurationKey key, ushort slot)
    {
        if (BoundsTracker.Remove(key))
            return;

        var group = _sharedGeometry![key];
        int remaining = group.SlotXor ^ slot;
        if (group.Count == 2)
        {
            _sharedGeometry.Remove(key);
            BoundsTracker.Add(key, (ushort)remaining);
        }
        else
            _sharedGeometry[key] = (group.Count - 1, remaining);
    }

    private void RegisterGrid(VoxelGrid newGrid, ushort allocatedIndex)
    {
        bool hasContactEnvelope = TryCreateBoundaryContactEnvelope(
            newGrid,
            out FixedBoundVolume contactEnvelope);
        _spatialIndex.Insert(
            allocatedIndex,
            new FixedBoundVolume(newGrid.BoundsMin, newGrid.BoundsMax),
            hasContactEnvelope ? contactEnvelope : null);

        if (hasContactEnvelope)
        {
            _spatialIndex.CollectContactCandidates(contactEnvelope, _gridCandidates);
            for (int i = 0; i < _gridCandidates.Count; i++)
            {
                ushort candidateIndex = _gridCandidates[i];
                if (candidateIndex != allocatedIndex)
                {
                    InsertBoundaryContactPair(allocatedIndex, candidateIndex);
                    if (ContactInteriorsMayOverlap(contactEnvelope, ActiveGrids[candidateIndex], out _, out _))
                        _overlappingContactPairs++;
                }
            }
        }

        _spatialIndex.CollectCandidates(
            CreateExpandedBounds(
                newGrid.BoundsMin,
                newGrid.BoundsMax,
                newGrid.Topology.OverlapTolerance),
            ActiveGrids,
            _gridCandidates);

        for (int candidateIndex = 0; candidateIndex < _gridCandidates.Count; candidateIndex++)
        {
            ushort neighborIndex = _gridCandidates[candidateIndex];
            if (neighborIndex == allocatedIndex)
                continue;

            VoxelGrid neighborGrid = ActiveGrids[neighborIndex];
            newGrid.TryAddGridNeighbor(neighborGrid);
            neighborGrid.TryAddGridNeighbor(newGrid);
        }
    }

    private void UnregisterGrid(VoxelGrid gridToRemove, ushort removeIndex)
    {
        if (_overlappingContactPairs > 0 && TryCreateBoundaryContactEnvelope(gridToRemove, out FixedBoundVolume envelope))
        {
            _spatialIndex.CollectContactCandidates(envelope, _gridCandidates);
            foreach (ushort slot in _gridCandidates)
            {
                if (slot != removeIndex && ContactInteriorsMayOverlap(envelope, ActiveGrids[slot], out _, out _))
                    _overlappingContactPairs--;
            }
        }
        _spatialIndex.Remove(removeIndex);
        RemoveBoundaryContactPairs(removeIndex);
        UnlinkGridNeighbors(gridToRemove);
    }

    private static bool ContactInteriorsMayOverlap(FixedBoundVolume envelope, VoxelGrid candidate, out Vector3d min, out Vector3d max)
    {
        bool representable = TryCreateBoundaryContactEnvelope(candidate, out FixedBoundVolume other);
        Debug.Assert(representable);
        min = Vector3d.Max(envelope.Min, other.Min);
        max = Vector3d.Min(envelope.Max, other.Max);
        return min.X < max.X && min.Y < max.Y && min.Z < max.Z;
    }

    private static bool TryCreateBoundaryContactEnvelope(
        VoxelGrid grid,
        out FixedBoundVolume envelope)
    {
        envelope = default;
        if (!GridCellGeometry.TryCreatePrism(
                grid.Configuration.TopologyKind,
                grid.Configuration.TopologyMetrics,
                grid.BoundsMin,
                default,
                out GridCellPrism minimumPrism)
            || !GridCellGeometry.TryCreatePrism(
                grid.Configuration.TopologyKind,
                grid.Configuration.TopologyMetrics,
                grid.BoundsMax,
                default,
                out GridCellPrism maximumPrism))
        {
            return false;
        }

        TopologyVoxelAabb minimum = minimumPrism.GetAabb();
        TopologyVoxelAabb maximum = maximumPrism.GetAabb();
        envelope = new FixedBoundVolume(
            new Vector3d(
                FixedMath.Min(minimum.Min.X, maximum.Min.X),
                FixedMath.Min(minimum.Min.Y, maximum.Min.Y),
                FixedMath.Min(minimum.Min.Z, maximum.Min.Z)),
            new Vector3d(
                FixedMath.Max(minimum.Max.X, maximum.Max.X),
                FixedMath.Max(minimum.Max.Y, maximum.Max.Y),
                FixedMath.Max(minimum.Max.Z, maximum.Max.Z)));
        return true;
    }

    private void InsertBoundaryContactPair(ushort firstGridIndex, ushort secondGridIndex)
    {
        ushort source = firstGridIndex < secondGridIndex ? firstGridIndex : secondGridIndex;
        ushort target = firstGridIndex < secondGridIndex ? secondGridIndex : firstGridIndex;
        SwiftList<ushort> targets = GetOrCreateBoundaryContactRow(
            _boundaryContactTargetsBySource,
            source,
            out bool addedSourceRow);
        InsertSorted(targets, target);

        InsertSorted(
            GetOrCreateBoundaryContactRow(_boundaryContactSourcesByTarget, target, out _),
            source);
        if (addedSourceRow)
            SetBoundaryContactSource(source);
    }

    private void RemoveBoundaryContactPairs(ushort gridIndex)
    {
        if (_boundaryContactTargetsBySource.TryGetValue(
                gridIndex,
                out SwiftList<ushort>? targets))
        {
            for (int i = 0; i < targets.Count; i++)
            {
                RemoveBoundaryContactIncident(
                    _boundaryContactSourcesByTarget,
                    targets[i],
                    gridIndex,
                    clearSourceBit: false);
            }

            _boundaryContactTargetsBySource.Remove(gridIndex);
            SwiftListPool<ushort>.Shared.Release(targets);
            ClearBoundaryContactSource(gridIndex);
        }

        if (_boundaryContactSourcesByTarget.TryGetValue(
                gridIndex,
                out SwiftList<ushort>? sources))
        {
            for (int i = 0; i < sources.Count; i++)
            {
                RemoveBoundaryContactIncident(
                    _boundaryContactTargetsBySource,
                    sources[i],
                    gridIndex,
                    clearSourceBit: true);
            }

            _boundaryContactSourcesByTarget.Remove(gridIndex);
            SwiftListPool<ushort>.Shared.Release(sources);
        }
    }

    private void RemoveBoundaryContactIncident(
        SwiftDictionary<ushort, SwiftList<ushort>> rows,
        ushort rowIndex,
        ushort incidentIndex,
        bool clearSourceBit)
    {
        bool foundRow = rows.TryGetValue(rowIndex, out SwiftList<ushort>? row);
        Debug.Assert(foundRow && row != null);
        RemoveSorted(row, incidentIndex);
        if (row.Count != 0)
            return;

        rows.Remove(rowIndex);
        SwiftListPool<ushort>.Shared.Release(row);
        if (clearSourceBit)
            ClearBoundaryContactSource(rowIndex);
    }

    private static SwiftList<ushort> GetOrCreateBoundaryContactRow(
        SwiftDictionary<ushort, SwiftList<ushort>> rows,
        ushort rowIndex,
        out bool added)
    {
        if (rows.TryGetValue(rowIndex, out SwiftList<ushort>? row))
        {
            added = false;
            return row;
        }

        row = SwiftListPool<ushort>.Shared.Rent();
        rows.Add(rowIndex, row);
        added = true;
        return row;
    }

    private static void InsertSorted(SwiftList<ushort> row, ushort value)
    {
        int index = FindSortedIndex(row, value);
        row.Insert(index, value);
    }

    private static void RemoveSorted(SwiftList<ushort> row, ushort value)
    {
        int index = FindSortedIndex(row, value);
        Debug.Assert(index < row.Count && row[index] == value);
        row.RemoveAt(index);
    }

    private static int FindSortedIndex(SwiftList<ushort> row, ushort value)
    {
        int minimum = 0;
        int maximum = row.Count;
        while (minimum < maximum)
        {
            int middle = minimum + ((maximum - minimum) >> 1);
            if (row[middle] < value)
                minimum = middle + 1;
            else
                maximum = middle;
        }

        return minimum;
    }

    private void SetBoundaryContactSource(ushort source)
    {
        _boundaryContactSourceWords ??= new ulong[BoundaryContactSourceWordCount];
        _boundaryContactSourceSummaryWords ??= new ulong[BoundaryContactSourceSummaryWordCount];
        int wordIndex = source >> 6;
        _boundaryContactSourceWords[wordIndex] |= 1UL << (source & 63);
        _boundaryContactSourceSummaryWords[wordIndex >> 6] |= 1UL << (wordIndex & 63);
        _boundaryContactSourceSummaryLength = Math.Max(
            _boundaryContactSourceSummaryLength,
            (wordIndex >> 6) + 1);
    }

    private void ClearBoundaryContactSource(ushort source)
    {
        Debug.Assert(_boundaryContactSourceWords != null && _boundaryContactSourceSummaryWords != null);
        int wordIndex = source >> 6;
        _boundaryContactSourceWords![wordIndex] &= ~(1UL << (source & 63));
        if (_boundaryContactSourceWords[wordIndex] == 0)
            _boundaryContactSourceSummaryWords![wordIndex >> 6] &= ~(1UL << (wordIndex & 63));

        while (_boundaryContactSourceSummaryLength > 0
            && _boundaryContactSourceSummaryWords[_boundaryContactSourceSummaryLength - 1] == 0)
        {
            _boundaryContactSourceSummaryLength--;
        }

    }

    private void ReleaseBoundaryContactPairs()
    {
        foreach (SwiftList<ushort> row in _boundaryContactTargetsBySource.Values)
            SwiftListPool<ushort>.Shared.Release(row);
        foreach (SwiftList<ushort> row in _boundaryContactSourcesByTarget.Values)
            SwiftListPool<ushort>.Shared.Release(row);

        _boundaryContactTargetsBySource.Clear();
        _boundaryContactSourcesByTarget.Clear();
        _boundaryContactSourceWords = null;
        _boundaryContactSourceSummaryWords = null;
        _boundaryContactSourceSummaryLength = 0;
    }

    private void UnlinkGridNeighbors(VoxelGrid gridToRemove)
    {
        if (!gridToRemove.IsConjoined)
            return;

        var neighborSets = gridToRemove.Neighbors!.DenseValues;
        int neighborSetCount = gridToRemove.Neighbors.Count;
        for (int neighborSetIndex = 0; neighborSetIndex < neighborSetCount; neighborSetIndex++)
        {
            foreach (int neighborIndex in neighborSets[neighborSetIndex])
            {
                VoxelGrid neighborGrid = ActiveGrids[neighborIndex];
                neighborGrid.TryRemoveGridNeighbor(gridToRemove);
            }
        }
    }

    internal bool CollectGridCandidates(
        Vector3d boundsMin,
        Vector3d boundsMax,
        SwiftList<ushort> candidates,
        int candidateLimit)
    {
        ChronicleGuard.ThrowIfNegative(candidateLimit, nameof(candidateLimit));
        candidates.Clear();
        if (ActiveGrids.Count == 0)
            return true;

        FixedBoundVolume queryBounds = new(boundsMin, boundsMax);
        // With a single slot the direct scan has no holes to traverse and
        // computes the same intersection without projecting into hash cells.
        if (ActiveGrids.PeakCount > 1 && ActiveGrids.Count <= candidateLimit)
        {
            _spatialIndex.CollectCandidates(queryBounds, ActiveGrids, candidates);
            return true;
        }

        foreach (VoxelGrid grid in ActiveGrids)
        {
            FixedBoundVolume gridBounds = new(grid.BoundsMin, grid.BoundsMax);
            if (!gridBounds.Intersects(queryBounds))
                continue;
            if (candidates.Count >= candidateLimit)
                return false;

            candidates.Add(grid.GridIndex);
        }

        if (candidates.Count > 1)
            candidates.SortInPlace();
        return true;
    }

    private static FixedBoundVolume CreateExpandedBounds(
        Vector3d boundsMin,
        Vector3d boundsMax,
        Fixed64 padding)
    {
        Vector3d expansion = new(padding, padding, padding);
        return new FixedBoundVolume(boundsMin - expansion, boundsMax + expansion);
    }

    #region Lookup

    /// <summary>
    /// Retrieves a grid by its world-local index.
    /// </summary>
    /// <param name="index">The world-local grid slot to resolve.</param>
    /// <param name="outGrid">The resolved grid, if found.</param>
    /// <returns>True if the grid was resolved; otherwise false.</returns>
    public bool TryGetGrid(int index, out VoxelGrid? outGrid)
    {
        outGrid = null;
        if (!CanResolveGrid(index))
            return false;

        outGrid = ActiveGrids[index];
        return true;
    }

    /// <summary>
    /// Retrieves the grid containing a given world position.
    /// </summary>
    /// <param name="position">The world position to resolve.</param>
    /// <param name="outGrid">The resolved grid, if found.</param>
    /// <returns>True if a containing grid was found; otherwise false.</returns>
    public bool TryGetGrid(Vector3d position, out VoxelGrid? outGrid)
    {
        outGrid = null;
        if (!CanResolvePosition())
            return false;

        _spatialIndex.CollectPointCandidates(position, _gridCandidates);
        if (TryGetContainingGrid(position, _gridCandidates, out outGrid))
            return true;

        GridForgeLogger.Channel.Info($"No grid contains position {position}.");
        return false;
    }

    /// <summary>
    /// Retrieves the grid containing a 2D XZ-plane world position on the default world Y layer.
    /// </summary>
    /// <param name="position">The 2D position whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="outGrid">The resolved grid, if found.</param>
    /// <returns>True if a containing grid was found; otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetGrid(Vector2d position, out VoxelGrid? outGrid) =>
         TryGetGrid(position, default, out outGrid);

    /// <summary>
    /// Retrieves the grid containing a 2D XZ-plane world position on the supplied world Y layer.
    /// </summary>
    /// <param name="position">The 2D position whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="layerY">The world Y layer to resolve. Defaults to zero when omitted by paired overloads.</param>
    /// <param name="outGrid">The resolved grid, if found.</param>
    /// <returns>True if a containing grid was found; otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetGrid(Vector2d position, Fixed64 layerY, out VoxelGrid? outGrid) =>
        TryGetGrid(GridPlane2d.ToWorld(position, layerY), out outGrid);

    /// <summary>
    /// Retrieves the active grid whose bounds are nearest to the supplied world position.
    /// </summary>
    /// <param name="position">The world position to resolve.</param>
    /// <param name="outGrid">The closest grid, if found.</param>
    /// <param name="topologyKind">Optional topology filter. When supplied, only grids using the requested topology are considered.</param>
    /// <returns>True if a closest active grid was resolved; otherwise false.</returns>
    public bool TryGetClosestGrid(
        Vector3d position,
        out VoxelGrid? outGrid,
        GridTopologyKind? topologyKind = null)
    {
        outGrid = null;
        if (!CanResolveActiveGrid())
            return false;

        ClosestQueryDistance closestBoundsDistance = default;
        foreach (VoxelGrid candidateGrid in ActiveGrids)
        {
            if (!candidateGrid.IsActive
                || !MatchesTopologyKind(candidateGrid, topologyKind))
            {
                continue;
            }

            Vector3d boundsPoint = Vector3d.Clamp(position, candidateGrid.BoundsMin, candidateGrid.BoundsMax);
            if (position == boundsPoint)
            {
                outGrid = candidateGrid;
                return true;
            }

            ClosestQueryDistance boundsDistance = new ClosestQueryDistance(position, boundsPoint);
            if (outGrid == null || boundsDistance.CompareTo(closestBoundsDistance, position) < 0)
            {
                outGrid = candidateGrid;
                closestBoundsDistance = boundsDistance;
            }
        }

        return outGrid != null;
    }

    /// <summary>
    /// Retrieves the active grid whose bounds are nearest to a 2D XZ-plane world position on the default world Y layer.
    /// </summary>
    /// <param name="position">The 2D position whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="outGrid">The closest grid, if found.</param>
    /// <param name="topologyKind">Optional topology filter. When supplied, only grids using the requested topology are considered.</param>
    /// <returns>True if a closest active grid was resolved; otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetClosestGrid(
        Vector2d position,
        out VoxelGrid? outGrid,
        GridTopologyKind? topologyKind = null) =>
        TryGetClosestGrid(position, default, out outGrid, topologyKind);

    /// <summary>
    /// Retrieves the active grid whose bounds are nearest to a 2D XZ-plane world position on the supplied world Y layer.
    /// </summary>
    /// <param name="position">The 2D position whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="layerY">The world Y layer to resolve. Defaults to zero when omitted by paired overloads.</param>
    /// <param name="outGrid">The closest grid, if found.</param>
    /// <param name="topologyKind">Optional topology filter. When supplied, only grids using the requested topology are considered.</param>
    /// <returns>True if a closest active grid was resolved; otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetClosestGrid(
        Vector2d position,
        Fixed64 layerY,
        out VoxelGrid? outGrid,
        GridTopologyKind? topologyKind = null) =>
        TryGetClosestGrid(GridPlane2d.ToWorld(position, layerY), out outGrid, topologyKind);

    /// <summary>
    /// Retrieves a grid by a world-scoped voxel identity.
    /// </summary>
    /// <param name="worldVoxelIndex">The voxel identity whose grid should be resolved.</param>
    /// <param name="result">The resolved grid, if found.</param>
    /// <returns>True if the grid was resolved; otherwise false.</returns>
    public bool TryGetGrid(WorldVoxelIndex worldVoxelIndex, out VoxelGrid? result)
    {
        result = null;
        if (worldVoxelIndex.WorldSpawnToken != SpawnToken
            || !TryGetGrid(worldVoxelIndex.GridIndex, out VoxelGrid? resolvedGrid)
            || worldVoxelIndex.GridSpawnToken != resolvedGrid!.SpawnToken)
        {
            return false;
        }

        result = resolvedGrid;
        return true;
    }

    /// <summary>Resolves a borrowed scan cell only while its world, grid and cell lifetimes match.</summary>
    /// <param name="index">The saved runtime identity.</param>
    /// <param name="cell">The current cell on success, otherwise null.</param>
    /// <returns>False for missing, foreign or retired cells, including a sparse cell recreated in place.</returns>
    public bool TryGetScanCell(WorldScanCellIndex index, out ScanCell? cell)
    {
        if (index.WorldSpawnToken == SpawnToken
            && TryGetGrid(index.GridIndex, out VoxelGrid? grid)
            && grid!.SpawnToken == index.GridSpawnToken
            && grid.TryGetScanCell(index.CellKey, out cell)
            && cell!.Matches(index))
            return true;

        cell = null;
        return false;
    }

    /// <summary>
    /// Retrieves the grid and voxel containing a given world position.
    /// </summary>
    /// <param name="position">The world position to resolve.</param>
    /// <param name="outGrid">The resolved grid, if found.</param>
    /// <param name="outVoxel">The resolved voxel, if found.</param>
    /// <returns>True if both the grid and voxel were resolved; otherwise false.</returns>
    public bool TryGetGridAndVoxel(
        Vector3d position,
        out VoxelGrid? outGrid,
        out Voxel? outVoxel)
    {
        outVoxel = null;
        return TryGetGrid(position, out outGrid)
            && outGrid!.TryGetVoxel(position, out outVoxel);
    }

    /// <summary>
    /// Retrieves the grid and voxel containing a 2D XZ-plane world position on the default world Y layer.
    /// </summary>
    /// <param name="position">The 2D position whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="outGrid">The resolved grid, if found.</param>
    /// <param name="outVoxel">The resolved voxel, if found.</param>
    /// <returns>True if both the grid and voxel were resolved; otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetGridAndVoxel(
        Vector2d position,
        out VoxelGrid? outGrid,
        out Voxel? outVoxel) =>
         TryGetGridAndVoxel(position, default, out outGrid, out outVoxel);

    /// <summary>
    /// Retrieves the grid and voxel containing a 2D XZ-plane world position on the supplied world Y layer.
    /// </summary>
    /// <param name="position">The 2D position whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="layerY">The world Y layer to resolve. Defaults to zero when omitted by paired overloads.</param>
    /// <param name="outGrid">The resolved grid, if found.</param>
    /// <param name="outVoxel">The resolved voxel, if found.</param>
    /// <returns>True if both the grid and voxel were resolved; otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetGridAndVoxel(
        Vector2d position,
        Fixed64 layerY,
        out VoxelGrid? outGrid,
        out Voxel? outVoxel) =>
         TryGetGridAndVoxel(GridPlane2d.ToWorld(position, layerY), out outGrid, out outVoxel);

    /// <summary>
    /// Retrieves the physical voxel whose center is nearest to the supplied world position and the grid that owns it.
    /// Sparse grids only consider configured physical voxels.
    /// </summary>
    /// <param name="position">The world position to resolve.</param>
    /// <param name="outGrid">The grid that owns the closest physical voxel, if found.</param>
    /// <param name="outVoxel">The closest physical voxel, if found.</param>
    /// <param name="topologyKind">Optional topology filter. When supplied, only grids using the requested topology are considered.</param>
    /// <returns>True if a physical voxel was resolved; otherwise false.</returns>
    public bool TryGetClosestGridAndVoxel(
        Vector3d position,
        out VoxelGrid? outGrid,
        out Voxel? outVoxel,
        GridTopologyKind? topologyKind = null)
    {
        outGrid = null;
        outVoxel = null;
        if (!CanResolveActiveGrid())
            return false;

        ClosestQueryDistance closestDistance = default;
        if (TryGetClosestGrid(position, out VoxelGrid? closestBoundsGrid, topologyKind)
            && closestBoundsGrid!.ConfiguredVoxelCount != 0)
        {
            bool resolved = closestBoundsGrid.TryGetClosestVoxel(position, out outVoxel);
            Debug.Assert(resolved);
            outGrid = closestBoundsGrid;
            closestDistance = new ClosestQueryDistance(position, outVoxel!.WorldPosition);
        }

        foreach (VoxelGrid candidateGrid in ActiveGrids)
        {
            if (candidateGrid == null
                || !candidateGrid.IsActive
                || candidateGrid.ConfiguredVoxelCount == 0
                || !MatchesTopologyKind(candidateGrid, topologyKind))
            {
                continue;
            }
            if (ReferenceEquals(candidateGrid, outGrid))
                continue;

            Vector3d boundsPoint = Vector3d.Clamp(position, candidateGrid.BoundsMin, candidateGrid.BoundsMax);
            ClosestQueryDistance boundsDistance = new ClosestQueryDistance(position, boundsPoint);
            if (outVoxel != null && boundsDistance.CompareTo(closestDistance, position) > 0)
                continue;

            candidateGrid.TryGetClosestVoxel(position, out Voxel? candidateVoxel);
            ClosestQueryDistance candidateDistance = new ClosestQueryDistance(position, candidateVoxel!.WorldPosition);
            int comparison = outVoxel == null ? -1 : candidateDistance.CompareTo(closestDistance, position);
            if (comparison < 0 || (comparison == 0 && candidateGrid.GridIndex < outGrid!.GridIndex))
            {
                outGrid = candidateGrid;
                outVoxel = candidateVoxel;
                closestDistance = candidateDistance;
            }
        }

        return outVoxel != null;
    }

    /// <summary>
    /// Retrieves the physical voxel whose center is nearest to a 2D XZ-plane world position on the default world Y layer and the grid that owns it.
    /// Sparse grids only consider configured physical voxels.
    /// </summary>
    /// <param name="position">The 2D position whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="outGrid">The grid that owns the closest physical voxel, if found.</param>
    /// <param name="outVoxel">The closest physical voxel, if found.</param>
    /// <param name="topologyKind">Optional topology filter. When supplied, only grids using the requested topology are considered.</param>
    /// <returns>True if a physical voxel was resolved; otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetClosestGridAndVoxel(
        Vector2d position,
        out VoxelGrid? outGrid,
        out Voxel? outVoxel,
        GridTopologyKind? topologyKind = null) =>
        TryGetClosestGridAndVoxel(position, default, out outGrid, out outVoxel, topologyKind);

    /// <summary>
    /// Retrieves the physical voxel whose center is nearest to a 2D XZ-plane world position on the supplied world Y layer and the grid that owns it.
    /// Sparse grids only consider configured physical voxels.
    /// </summary>
    /// <param name="position">The 2D position whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="layerY">The world Y layer to resolve. Defaults to zero when omitted by paired overloads.</param>
    /// <param name="outGrid">The grid that owns the closest physical voxel, if found.</param>
    /// <param name="outVoxel">The closest physical voxel, if found.</param>
    /// <param name="topologyKind">Optional topology filter. When supplied, only grids using the requested topology are considered.</param>
    /// <returns>True if a physical voxel was resolved; otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetClosestGridAndVoxel(
        Vector2d position,
        Fixed64 layerY,
        out VoxelGrid? outGrid,
        out Voxel? outVoxel,
        GridTopologyKind? topologyKind = null) =>
        TryGetClosestGridAndVoxel(GridPlane2d.ToWorld(position, layerY), out outGrid, out outVoxel, topologyKind);

    /// <summary>
    /// Retrieves the grid and voxel for a given voxel identity.
    /// </summary>
    /// <param name="worldVoxelIndex">The voxel identity to resolve.</param>
    /// <param name="outGrid">The resolved grid, if found.</param>
    /// <param name="result">The resolved voxel, if found.</param>
    /// <returns>True if both the grid and voxel were resolved; otherwise false.</returns>
    public bool TryGetGridAndVoxel(
        WorldVoxelIndex worldVoxelIndex,
        out VoxelGrid? outGrid,
        out Voxel? result)
    {
        result = null;
        return TryGetGrid(worldVoxelIndex, out outGrid)
            && outGrid!.TryGetVoxel(worldVoxelIndex.VoxelIndex, out result);
    }

    /// <summary>
    /// Retrieves a voxel from a world position.
    /// </summary>
    /// <param name="position">The world position to resolve.</param>
    /// <param name="result">The resolved voxel, if found.</param>
    /// <returns>True if the voxel was resolved; otherwise false.</returns>
    public bool TryGetVoxel(
        Vector3d position,
        out Voxel? result)
    {
        result = null;
        return TryGetGrid(position, out VoxelGrid? grid)
            && grid!.TryGetVoxel(position, out result);
    }

    /// <summary>
    /// Retrieves a voxel from a 2D XZ-plane world position on the default world Y layer.
    /// </summary>
    /// <param name="position">The 2D position whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="result">The resolved voxel, if found.</param>
    /// <returns>True if the voxel was resolved; otherwise false.</returns>
    public bool TryGetVoxel(
        Vector2d position,
        out Voxel? result)
    {
        return TryGetVoxel(position, default, out result);
    }

    /// <summary>
    /// Retrieves a voxel from a 2D XZ-plane world position on the supplied world Y layer.
    /// </summary>
    /// <param name="position">The 2D position whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="layerY">The world Y layer to resolve. Defaults to zero when omitted by paired overloads.</param>
    /// <param name="result">The resolved voxel, if found.</param>
    /// <returns>True if the voxel was resolved; otherwise false.</returns>
    public bool TryGetVoxel(
        Vector2d position,
        Fixed64 layerY,
        out Voxel? result)
    {
        return TryGetVoxel(GridPlane2d.ToWorld(position, layerY), out result);
    }

    /// <summary>
    /// Retrieves the physical voxel whose center is nearest to the supplied world position.
    /// Sparse grids only consider configured physical voxels.
    /// </summary>
    /// <param name="position">The world position to resolve.</param>
    /// <param name="result">The closest physical voxel, if found.</param>
    /// <param name="topologyKind">Optional topology filter. When supplied, only grids using the requested topology are considered.</param>
    /// <returns>True if a physical voxel was resolved; otherwise false.</returns>
    public bool TryGetClosestVoxel(
        Vector3d position,
        out Voxel? result,
        GridTopologyKind? topologyKind = null)
    {
        result = null;
        if (!TryGetClosestGridAndVoxel(position, out _, out Voxel? closestVoxel, topologyKind))
            return false;

        result = closestVoxel;
        return true;
    }

    /// <summary>
    /// Retrieves the physical voxel whose center is nearest to a 2D XZ-plane world position on the default world Y layer.
    /// Sparse grids only consider configured physical voxels.
    /// </summary>
    /// <param name="position">The 2D position whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="result">The closest physical voxel, if found.</param>
    /// <param name="topologyKind">Optional topology filter. When supplied, only grids using the requested topology are considered.</param>
    /// <returns>True if a physical voxel was resolved; otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetClosestVoxel(
        Vector2d position,
        out Voxel? result,
        GridTopologyKind? topologyKind = null) =>
        TryGetClosestVoxel(position, default, out result, topologyKind);

    /// <summary>
    /// Retrieves the physical voxel whose center is nearest to a 2D XZ-plane world position on the supplied world Y layer.
    /// Sparse grids only consider configured physical voxels.
    /// </summary>
    /// <param name="position">The 2D position whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="layerY">The world Y layer to resolve. Defaults to zero when omitted by paired overloads.</param>
    /// <param name="result">The closest physical voxel, if found.</param>
    /// <param name="topologyKind">Optional topology filter. When supplied, only grids using the requested topology are considered.</param>
    /// <returns>True if a physical voxel was resolved; otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetClosestVoxel(
        Vector2d position,
        Fixed64 layerY,
        out Voxel? result,
        GridTopologyKind? topologyKind = null) =>
        TryGetClosestVoxel(GridPlane2d.ToWorld(position, layerY), out result, topologyKind);

    /// <summary>
    /// Retrieves a voxel from a world-scoped voxel identity.
    /// </summary>
    /// <param name="worldVoxelIndex">The voxel identity to resolve.</param>
    /// <param name="result">The resolved voxel, if found.</param>
    /// <returns>True if the voxel was resolved; otherwise false.</returns>
    public bool TryGetVoxel(
        WorldVoxelIndex worldVoxelIndex,
        out Voxel? result)
    {
        result = null;
        return TryGetGrid(worldVoxelIndex, out VoxelGrid? grid)
            && grid!.TryGetVoxel(worldVoxelIndex.VoxelIndex, out result);
    }

    #endregion

    #region Internal Helpers

    /// <summary>
    /// Increments the version of the specified grid and optionally the world version.
    /// </summary>
    /// <param name="index">The world-local grid slot whose version should be incremented.</param>
    /// <param name="significant">True also increments the wrapping world version. This method does not publish a committed-change event.</param>
    /// <remarks>A revision can equal an earlier value after a full cycle of explicit increments.
    /// Hosts that require permanent invalidation of their own changes must also track their lifetime.</remarks>
    public void IncrementGridVersion(int index, bool significant = false)
    {
        if (!IsActive)
        {
            GridForgeLogger.Channel.Warn($"Grid world not active. Cannot increment grid versions.");
            return;
        }

        _gridLock.EnterWriteLock();
        try
        {
            if (significant)
                Version++;

            if (ActiveGrids.IsAllocated(index))
                ActiveGrids[index].IncrementVersion();
        }
        finally
        {
            _gridLock.ExitWriteLock();
        }
    }

    /// <summary>
    /// Finds active grids in this world that overlap the supplied target grid.
    /// </summary>
    /// <param name="targetGrid">The target grid in the same world as the source grid.</param>
    /// <returns>A newly allocated caller-owned list snapshot in ascending grid-slot order. Its grid references are borrowed and may be reset or reused after world mutation.</returns>
    public IEnumerable<VoxelGrid> FindOverlappingGrids(VoxelGrid targetGrid)
    {
        SwiftList<VoxelGrid> overlappingGrids = new();
        FindOverlappingGridsInto(targetGrid, overlappingGrids);
        return overlappingGrids;
    }

    /// <summary>
    /// Clears and fills caller-owned storage with active grids that overlap the supplied target grid.
    /// </summary>
    /// <param name="targetGrid">The grid whose expanded topology bounds define the overlap query.</param>
    /// <param name="results">Caller-owned storage cleared and filled in ascending grid-slot order.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="targetGrid"/>, <paramref name="results"/> is null.</exception>
    public void FindOverlappingGridsInto(VoxelGrid targetGrid, SwiftList<VoxelGrid> results)
    {
        ChronicleGuard.ThrowIfNull(targetGrid, nameof(targetGrid));
        ChronicleGuard.ThrowIfNull(results, nameof(results));

        results.Clear();

        if (!IsActive)
        {
            GridForgeLogger.Channel.Warn($"Grid world not active. Cannot resolve overlaps.");
            return;
        }

        _spatialIndex.CollectCandidates(
            CreateExpandedBounds(
                targetGrid.BoundsMin,
                targetGrid.BoundsMax,
                targetGrid.Topology.OverlapTolerance),
            ActiveGrids,
            _gridCandidates);
        for (int candidateIndex = 0; candidateIndex < _gridCandidates.Count; candidateIndex++)
            TryAddOverlappingGrid(targetGrid, _gridCandidates[candidateIndex], results);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool MatchesTopologyKind(VoxelGrid grid, GridTopologyKind? topologyKind) =>
        !topologyKind.HasValue || grid.TopologyKind == topologyKind.Value;

    private bool CanResolveGrid(int index)
    {
        if (!CanResolveActiveGrid())
            return false;

        if ((uint)index >= MaxGrids)
        {
            GridForgeLogger.Channel.Error($"GridIndex '{index}' is out-of-bounds for ActiveGrids.");
            return false;
        }

        return IsGridIndexAllocated(index);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool CanResolveActiveGrid()
    {
        if (IsActive)
            return true;

        GridForgeLogger.Channel.Warn($"Grid world not active. Cannot resolve grids.");
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsGridIndexAllocated(int index)
    {
        if (ActiveGrids.IsAllocated(index))
            return true;

        GridForgeLogger.Channel.Error($"GridIndex '{index}' has not been allocated to ActiveGrids.");
        return false;
    }

    private bool CanResolvePosition()
    {
        if (IsActive)
            return true;

        GridForgeLogger.Channel.Warn($"Grid world not active. Cannot resolve positions.");
        return false;
    }

    private bool TryGetContainingGrid(
        Vector3d position,
        SwiftList<ushort> gridList,
        out VoxelGrid? outGrid)
    {
        outGrid = null;

        for (int index = 0; index < gridList.Count; index++)
        {
            ushort candidateIndex = gridList[index];
            VoxelGrid candidateGrid = ActiveGrids[candidateIndex];
            if ((outGrid == null || candidateGrid.TakesPrecedenceOver(outGrid)) && candidateGrid.IsInBounds(position))
                outGrid = candidateGrid;
        }

        return outGrid != null;
    }

    private void TryAddOverlappingGrid(
        VoxelGrid targetGrid,
        ushort neighborIndex,
        SwiftList<VoxelGrid> overlappingGrids)
    {
        if (neighborIndex == targetGrid.GridIndex)
            return;

        overlappingGrids.Add(ActiveGrids[neighborIndex]);
    }

    #endregion

    #region Private Helpers

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ResolveSpatialGridCellSize(int spatialGridCellSize)
    {
        if (spatialGridCellSize <= 0)
        {
            GridForgeLogger.Channel.Warn($"Spatial grid cell size must be greater than zero. Falling back to default size {DefaultSpatialGridCellSize}.");
            return DefaultSpatialGridCellSize;
        }

        return spatialGridCellSize;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private GridEventInfo CreateGridEventInfo(
        VoxelGrid grid,
        GridEventKind changeKind,
        GridChangeStamp changeStamp)
    {
        grid.LastChangeSequence = changeStamp.Sequence;
        return new GridEventInfo(this, grid, changeKind, changeStamp);
    }

    internal GridEventInfo CreateGridEventInfo(
        VoxelGrid grid,
        GridEventKind changeKind,
        VoxelIndex voxelIndex,
        Vector3d affectedBoundsMin,
        Vector3d affectedBoundsMax,
        GridChangeStamp changeStamp,
        bool hasVoxelState,
        bool isVoxelPresent,
        byte obstacleCount)
    {
        grid.LastChangeSequence = changeStamp.Sequence;
        return new GridEventInfo(
            grid.OwnerWorldToken,
            grid.GridIndex,
            grid.SpawnToken,
            grid.Configuration,
            grid.Version,
            changeKind,
            voxelIndex,
            affectedBoundsMin,
            affectedBoundsMax,
            changeStamp,
            hasVoxelState,
            isVoxelPresent,
            obstacleCount);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void EnsureChangeStampAvailable()
    {
        Debug.Assert(Monitor.IsEntered(ChangeSyncRoot));
        if (IsChangeSequenceExhausted)
            throw ChangeSequenceExhausted();
    }

    // Read under ChangeSyncRoot. Only the exhausted path needs a separate membership lookup
    // to distinguish an ordinary no-op from a change that would require another stamp.
    internal bool IsChangeSequenceExhausted => AvailableChangeStamps == 0;

    internal static bool RejectExhaustedMutation(bool wouldChange) =>
        wouldChange ? throw ChangeSequenceExhausted() : false;

    private static OverflowException ChangeSequenceExhausted() =>
        new OverflowException("The world has no available committed change stamps.");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal GridChangeStamp AllocateChangeStamp()
    {
        Debug.Assert(Monitor.IsEntered(ChangeSyncRoot));
        _changeSequence = checked(_changeSequence + 1);
        return new GridChangeStamp(_changeSequence, _changeSequence);
    }

    internal bool EnqueueCommittedChange(GridCommittedChange change)
    {
        Debug.Assert(Monitor.IsEntered(ChangeSyncRoot));
        _committedChanges.Enqueue(change);
        if (_committedPublicationOwnerThreadId != 0)
            return false;

        _committedPublicationOwnerThreadId = Environment.CurrentManagedThreadId;
        return true;
    }

    internal void DrainCommittedChanges()
    {
        GridChangePublication publication = default;
        DrainCommittedChanges(ref publication);
        publication.ThrowIfFailed();
    }

    internal void DrainCommittedChanges(ref GridChangePublication publication)
    {
        while (TryDequeueCommittedChange(out GridCommittedChange change))
        {
            GridObstacleManager.NotifyCommittedExact(this, change, ref publication);
            switch (change.GridEvent.ChangeKind)
            {
                case GridEventKind.GridAdded:
                    NotifyActiveGridAdded(change.GridEvent, ref publication);
                    break;
                case GridEventKind.GridRemoved:
                    NotifyActiveGridRemoved(change.GridEvent, ref publication);
                    break;
                case GridEventKind.WorldReset:
                    break;
                default:
                    NotifyActiveGridChange(change.GridEvent, ref publication);
                    break;
            }

            NotifyChangeCommitted(change.GridEvent, ref publication);
            lock (ChangeSyncRoot)
            {
                _publishedChangeSequence = change.GridEvent.ChangeSequence;
                Monitor.PulseAll(ChangeSyncRoot);
            }
        }
    }

    private bool TryDequeueCommittedChange(out GridCommittedChange change)
    {
        lock (ChangeSyncRoot)
        {
            if (_committedChanges.TryDequeue(out change))
                return true;

            // Retire under the same lock as the next claim. A successor may start as soon as we exit.
            _committedPublicationOwnerThreadId = 0;
            return false;
        }
    }

    internal void NotifyDiagnosticCellChanged(WorldVoxelIndex index, GridDiagnosticChangeKind kind)
    {
        GridChangePublication publication = default;
        NotifyDiagnosticCellChanged(index, kind, ref publication);
        publication.ThrowIfFailed();
    }

    internal void NotifyDiagnosticCellChanged(WorldVoxelIndex index, GridDiagnosticChangeKind kind,
        ref GridChangePublication publication)
    {
        Action<WorldVoxelIndex, GridDiagnosticChangeKind>? handlers = DiagnosticCellChanged;
        if (handlers == null)
            return;

#if NET10_0_OR_GREATER
        foreach (var handler in Delegate.EnumerateInvocationList(handlers))
#else
        foreach (Action<WorldVoxelIndex, GridDiagnosticChangeKind> handler in handlers.GetInvocationList())
#endif
        {
            try
            {
                handler(index, kind);
            }
            catch (Exception ex)
            {
                publication.Report("Voxel", index, "diagnostic notification error", ex);
            }
        }
    }

    private void NotifyActiveGridAdded(GridEventInfo eventInfo, ref GridChangePublication publication) =>
        publication.Notify(_onActiveGridAdded, eventInfo, "Grid", eventInfo.GridIndex, "added notification error");

    private void NotifyActiveGridRemoved(GridEventInfo eventInfo, ref GridChangePublication publication) =>
        publication.Notify(_onActiveGridRemoved, eventInfo, "Grid", eventInfo.GridIndex, "removed notification error");

    private void NotifyActiveGridChange(GridEventInfo eventInfo, ref GridChangePublication publication) =>
        publication.Notify(_onActiveGridChange, eventInfo, "Grid", eventInfo.GridIndex, "change notification error");

    private void NotifyChangeCommitted(GridEventInfo eventInfo, ref GridChangePublication publication) =>
        publication.Notify(_onChangeCommitted, eventInfo, "Change", eventInfo.ChangeSequence, "committed notification error");

    #endregion
}
