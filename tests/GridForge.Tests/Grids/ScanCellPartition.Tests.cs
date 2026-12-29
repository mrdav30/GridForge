using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Spatial;
using Xunit;

namespace GridForge.Grids.Tests;

/// <summary>Verifies scan-cell partition ownership, bounded lookup and callback ordering through teardown and reuse.</summary>
[Collection("GridForgeCollection")]
public sealed class ScanCellPartitionTests
{
    private class Payload : ScanCellPartition
    {
        public Action<ScanCell> Added;
        public Action<ScanCell> Removed;
        protected override void OnAddToScanCell(ScanCell cell) => Added?.Invoke(cell);
        protected override void OnRemoveFromScanCell(ScanCell cell) => Removed?.Invoke(cell);
    }

    private sealed class Static : Payload { }
    private sealed class Dynamic : Payload { }
    private sealed class Empty : Payload { }
    private sealed class Local : VoxelPartition { }

    private static ScanCell Register(GridWorld world)
    {
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.One);
        Assert.True(grid.TryGetScanCell(0, out ScanCell cell));
        return cell;
    }

    [Fact]
    public void Prewarm_ReservesTwoTypesForExistingAndFutureCellsAcrossReset()
    {
        using GridWorld world = new();
        Pools.ScanCellPool.Clear();
        ScanCell existing = Register(world);
        var sparse = new GridConfiguration(new Vector3d(10, 0, 0), new Vector3d(1000, 0, 0),
            new GridLayout(new GridDimensions(1), GridStorageKind.Sparse));
        Assert.True(world.TryAddGrid(sparse, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        var first = new Static();
        var second = new Dynamic();
        ulong sequence = world.ChangeSequence;
        world.PrewarmScanCellPartitions();
        world.PrewarmScanCellPartitions();
        Assert.Equal(sequence, world.ChangeSequence);
        Assert.False(grid.TryGetScanCell(0, out _));
        Check(existing);

        Assert.True(grid.TryAddVoxel(default, out _));
        Assert.True(grid.TryGetScanCell(0, out ScanCell created));
        Check(created);
        Assert.True(grid.TryRemoveVoxel(default));
        world.Reset();
        Pools.ScanCellPool.Clear();
        Check(Register(world));
        world.Reset(deactivate: true);
        world.PrewarmScanCellPartitions();
        Assert.False(world.IsActive);

        void Check(ScanCell cell)
        {
            Assert.False(cell.IsPartitioned);
            Assert.False(cell.IsOccupied);
            var id = cell.WorldIndex;
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool attached = cell.TryAddPartition(id, first) && cell.TryAddPartition(id, second);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(attached);
            Assert.Equal(0, allocated);
            Assert.True(cell.TryRemovePartition<Static>(id));
            Assert.True(cell.TryRemovePartition<Dynamic>(id));
        }
    }

    [Fact]
    public void RetainedPayload_UsesLiveCellIdentity_IndependentlyOfOccupantsAndVoxelAttachments()
    {
        using GridWorld world = new();
        using GridWorld other = new();
        ScanCell cell = Register(world);
        ScanCell foreign = Register(other);
        WorldScanCellIndex id = cell.WorldIndex;
        Assert.True(world.TryGetScanCell(id, out ScanCell resolved));
        Assert.Same(cell, resolved);
        Assert.Contains(resolved, new HashSet<ScanCell> { cell });
        Assert.False(other.TryGetScanCell(id, out _));
        Assert.False(world.TryGetScanCell(default, out _));
        Assert.False(cell.TryAddPartition(default, new Static()));
        Assert.False(cell.TryAddPartition(id, null));
        Assert.False(cell.TryRemovePartition<Static>(id));
        Assert.False(cell.TryGetPartition<Static>(id, out _));
        Assert.False(cell.IsPartitioned);
        Assert.True(world.ActiveGrids[id.GridIndex].TryGetVoxel(default(VoxelIndex), out Voxel voxel));
        var payload = new Static();
        bool published = false;
        payload.Added = parent => published = parent == cell && payload.IsPartitioned
            && parent.TryGetPartition(id, out Static found) && found == payload;
        Assert.True(cell.TryAddPartition(id, payload));
        Assert.True(published);
        Assert.True(cell.IsPartitioned);
        Assert.False(cell.IsOccupied);
        Assert.False(voxel.IsPartioned);
        Assert.True(voxel.TryAddPartition(new Local()));
        Assert.False(cell.TryAddPartition(id, new Static()));
        Assert.False(foreign.TryAddPartition(foreign.WorldIndex, payload));
        Assert.False(cell.TryGetPartition<Payload>(id, out _));
        Assert.True(voxel.TryRemovePartition<Local>());
        Assert.True(cell.TryGetPartition(id, out Static original));
        Assert.Same(payload, original);
        Assert.True(voxel.TryAddPartition(new Local()));
        bool withdrawn = false;
        payload.Removed = parent => withdrawn = !payload.IsPartitioned
            && !parent.TryGetPartition<Static>(id, out _) && voxel.HasPartition<Local>()
            && !foreign.TryAddPartition(foreign.WorldIndex, payload);
        Assert.True(cell.TryRemovePartition<Static>(id));
        Assert.True(withdrawn);
        Assert.False(cell.TryRemovePartition<Static>(id));
        Assert.Equal(id, payload.WorldIndex);
        Assert.True(foreign.TryAddPartition(foreign.WorldIndex, payload));
        Assert.Equal(foreign.WorldIndex, payload.WorldIndex);
    }

    [Fact]
    public void BoundedInspection_ChargesMissingAndOverflowEntriesAndRejectsReusedGrid()
    {
        using GridWorld world = new();
        ScanCell cell = Register(world);
        WorldScanCellIndex id = cell.WorldIndex;
        void Check(ulong limit, GridBoundedVoxelStatus status, ulong charge, Empty expected = null)
        {
            Assert.Equal(status, cell.TryGetPartitionBounded(id, limit, out ulong work, out Empty found));
            Assert.Equal(charge, work);
            Assert.Same(expected, found);
        }
        Check(0, GridBoundedVoxelStatus.WorkBudgetExceeded, 0);
        Check(1, GridBoundedVoxelStatus.Completed, 1);
        Assert.Equal(GridBoundedVoxelStatus.Completed,
            cell.TryGetPartitionBounded<Empty, Static, Dynamic>(id, 1, out ulong used, out Empty missing));
        Assert.Null(missing);
        Assert.Equal(1UL, used);
        Assert.True(cell.TryAddPartition(id, new Static()));
        Assert.True(cell.TryAddPartition(id, new Dynamic()));
        Check(2, GridBoundedVoxelStatus.WorkBudgetExceeded, 2);
        Check(3, GridBoundedVoxelStatus.Completed, 3);
        var empty = new Empty();
        Assert.True(cell.TryAddPartition(id, empty));
        Check(2, GridBoundedVoxelStatus.WorkBudgetExceeded, 2);
        Check(3, GridBoundedVoxelStatus.Completed, 3, empty);
        Assert.Equal(GridBoundedVoxelStatus.Completed,
            cell.TryGetPartitionBounded<Empty, Static, Dynamic>(id, 1, out used, out Empty found));
        Assert.Same(empty, found);
        Assert.Equal(1UL, used);
        Assert.True(world.TryRemoveGrid(id.GridIndex));
        Assert.False(world.TryGetScanCell(id, out _));
        Check(10, GridBoundedVoxelStatus.Stale, 0);
        cell = Register(world);
        Assert.False(world.TryGetScanCell(id, out _));
        Assert.False(cell.TryAddPartition(id, empty));
        Assert.True(cell.TryAddPartition(cell.WorldIndex, empty));
        Check(10, GridBoundedVoxelStatus.Stale, 0);
        Assert.False(cell.TryGetPartition<Empty>(id, out _));
        Assert.False(cell.TryRemovePartition<Empty>(id));
        id = cell.WorldIndex;
        world.Reset();
        cell = Register(world);
        Assert.False(world.TryGetScanCell(id, out _));
        Check(10, GridBoundedVoxelStatus.Stale, 0);
        Assert.False(empty.IsPartitioned);
    }

    [Fact]
    public void FailedAdd_ReleasesOnlyOriginalClaim_AndKeepsSelfReplacement()
    {
        using GridWorld world = new();
        ScanCell cell = Register(world);
        var id = cell.WorldIndex;
        var original = new Dynamic { Added = _ => throw new InvalidOperationException() };
        Assert.False(cell.TryAddPartition(id, original));
        Assert.False(cell.IsPartitioned);
        var replacement = new Dynamic();
        bool replaced = false;
        original.Added = parent =>
        {
            replaced = parent.TryRemovePartition<Dynamic>(id)
                && !parent.TryAddPartition(id, original) && parent.TryAddPartition(id, replacement);
            throw new InvalidOperationException();
        };
        original.Removed = _ => throw new InvalidOperationException();
        Assert.False(cell.TryAddPartition(id, original));
        Assert.True(replaced);
        Assert.True(cell.TryGetPartition(id, out Dynamic current));
        Assert.Same(replacement, current);
        Assert.True(cell.TryRemovePartition<Dynamic>(id));
        original.Added = null;
        Assert.True(cell.TryAddPartition(id, original));
        Assert.True(cell.TryRemovePartition<Dynamic>(id));
        Assert.False(original.IsPartitioned);
    }


    private sealed class TeardownVoxel(Action onRemove) : VoxelPartition
    {
        protected override void OnRemoveFromVoxel(Voxel voxel) => onRemove();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reset_RejectsEditsOnLaterGridBeforeRemovalCallbacks(bool obstacles)
    {
        using GridWorld world = new();
        var first = Register(world);
        var config = new GridConfiguration(new Vector3d(4, 0, 0), new Vector3d(5, 1, 1),
            new GridLayout(GridStorageKind.Sparse));
        Assert.True(world.TryAddGrid(config, new[] { default(VoxelIndex) }, out ushort slot));
        var later = world.ActiveGrids[slot];
        Assert.True(later.TryGetVoxel(default(VoxelIndex), out var resident));
        var existing = world.AllocateObstacleToken();
        var extra = world.AllocateObstacleToken();
        Assert.True(later.TryAddObstacle(resident, existing));

        // Reset detaches all grids before it drains the first one.
        Exception failure = null;
        bool called = false;
        Assert.True(first.TryAddPartition(first.WorldIndex, new Payload
        {
            Removed = parent =>
            {
                called = true;
                failure = Record.Exception(() =>
                {
                    Assert.True(later.TryGetVoxel(default(VoxelIndex), out var current));
                    Assert.Same(resident, current);
                    if (obstacles)
                    {
                        Assert.False(later.TryAddObstacle(resident, extra));
                        Assert.False(later.TryRemoveObstacle(resident, existing));
                    }
                    else
                    {
                        Assert.False(later.TryAddVoxel(new VoxelIndex(1, 0, 0), out _));
                        Assert.False(later.TryRemoveVoxel(default));
                    }
                });
            }
        }));

        world.Reset();

        Assert.True(called);
        Assert.Null(failure);
    }

    [Theory]
    [InlineData(GridStorageKind.Dense, false)]
    [InlineData(GridStorageKind.Dense, true)]
    [InlineData(GridStorageKind.Sparse, false)]
    [InlineData(GridStorageKind.Sparse, true)]
    public void ScanCellRemoval_HidesRetiredPhysicalStorage(GridStorageKind storage, bool reset)
    {
        using GridWorld world = new();
        using GridWorld other = new();
        var config = new GridConfiguration(Vector3d.Zero, Vector3d.One, new GridLayout(storage));
        VoxelIndex index = default;
        Assert.True(world.TryAddGrid(config, new[] { index }, out ushort slot));
        var grid = world.ActiveGrids[slot];
        Assert.True(grid.TryGetVoxel(index, out _));
        Assert.True(grid.TryGetScanCell(index, out var cell));
        var id = cell.WorldIndex;
        int calls = 0;
        Exception failure = null;
        var payload = new Payload();
        payload.Removed = parent =>
        {
            calls++;
            // Removal hooks report exceptions through the logger. Check the results after teardown.
            failure = Record.Exception(() =>
            {
                Assert.True(parent.TryGetPartition(id, out Payload found));
                Assert.Same(payload, found);
                // Previously released physical voxels may already belong to another world.
                Assert.True(other.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.One), out _));
                Assert.False(grid.TryGetVoxel(index, out _));
                Assert.False(grid.TryGetScanCell(index, out _));
                Assert.False(grid.TryGetClosestVoxel(Vector3d.Zero, out _));
                Assert.Empty(grid.EnumerateVoxels());
                Assert.Equal(0, grid.ConfiguredVoxelCount);
                Assert.False(grid.IsActive);
                Assert.False(grid.TryAddVoxel(index, out _));
                Assert.False(grid.TryRemoveVoxel(index));
            });
        };
        Assert.True(cell.TryAddPartition(id, payload));

        if (reset)
            world.Reset();
        else
            Assert.True(world.TryRemoveGrid(slot));

        Assert.Equal(1, calls);
        Assert.Null(failure);
        Assert.False(payload.IsPartitioned);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Detach_SealsAllCellsBeforeVoxelCallbacks_AndHidesRecycledParents(bool reset)
    {
        using GridWorld world = new();
        using GridWorld other = new();
        var grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, new Vector3d(8, 0, 0));
        Assert.True(grid.TryGetVoxel(default(VoxelIndex), out Voxel voxel));
        Assert.True(grid.TryGetScanCell(0, out ScanCell first));
        Assert.True(grid.TryGetScanCell(1, out ScanCell last));
        var id = last.WorldIndex;
        bool accepted = true, leaked = true, sawFirst = false;
        var order = new List<string>();
        Assert.True(voxel.TryAddPartition(new TeardownVoxel(() =>
        {
            order.Add("voxel");
            sawFirst = first.TryGetPartition<Static>(first.WorldIndex, out _);
            accepted = last.TryAddPartition(id, new Empty());
        })));
        Assert.True(first.TryAddPartition(first.WorldIndex, new Static { Removed = _ => order.Add("first") }));
        Assert.True(last.TryAddPartition(id, new Dynamic { Removed = _ =>
        {
            order.Add("last");
            Register(other);
            leaked = grid.TryGetScanCell(0, out _);
        }}));
        if (reset)
            world.Reset();
        else
            Assert.True(world.TryRemoveGrid(grid.GridIndex));
        Assert.Equal(new[] { "voxel", "first", "last" }, order);
        Assert.True(sawFirst);
        Assert.False(accepted);
        Assert.False(leaked);
    }



    [Fact]
    public void LastSparseVoxel_RetiresBeforeReentrantRecreation_AndDrainsReportingFailures()
    {
        using GridWorld world = new();
        var config = new GridConfiguration(Vector3d.Zero, Vector3d.One, new GridLayout(GridStorageKind.Sparse));
        var address = new VoxelIndex(0, 0, 0);
        Assert.True(world.TryAddGrid(config, new[] { address }, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.True(grid.TryGetScanCell(address, out ScanCell old));
        var id = old.WorldIndex;
        var order = new List<string>();
        var first = new Static();
        var second = new Empty();
        var last = new Dynamic();
        var replacement = new Dynamic();
        bool detached = false, visible = false, recreated = false;
        first.Removed = cell =>
        {
            order.Add("first");
            detached = !world.TryGetScanCell(id, out _) && !Monitor.IsEntered(world.ChangeSyncRoot)
                && !cell.TryRemovePartition<Dynamic>(id) && !cell.TryAddPartition(id, new Payload());
            throw new InvalidOperationException("first failure");
        };
        second.Removed = retired =>
        {
            order.Add("second");
            recreated = grid.TryAddVoxel(address, out _)
                && grid.TryGetScanCell(address, out ScanCell fresh)
                && fresh.TryAddPartition(fresh.WorldIndex, replacement);
        };
        last.Removed = cell =>
        {
            order.Add("last");
            visible = first.IsPartitioned && cell.TryGetPartition(id, out Static found) && found == first
                && cell.TryGetPartitionBounded(id, 3, out ulong work, out Empty retained)
                    == GridBoundedVoxelStatus.Completed && retained == second && work == 3;
        };
        Assert.True(old.TryAddPartition(id, first));
        Assert.True(old.TryAddPartition(id, second));
        Assert.True(old.TryAddPartition(id, last));
        var changes = new List<ulong>();
        world.OnChangeCommitted += info => changes.Add(info.ChangeSequence);
        ulong before = world.ChangeSequence;
        var failure = new InvalidOperationException("reporting failed");
        using (new DiagnosticCaptureScope())
        {
            GridForgeLogger.LogHandler = (_, _, _) => throw failure;
            Assert.Same(failure, Record.Exception(() => grid.TryRemoveVoxel(address)));
        }
        Assert.True(detached);
        Assert.True(visible);
        Assert.True(recreated);
        Assert.Equal(new[] { "first", "second", "last" }, order);
        Assert.Equal(new[] { before + 1, before + 2 }, changes);
        Assert.False(first.IsPartitioned || second.IsPartitioned || last.IsPartitioned);
        Assert.False(world.TryGetScanCell(id, out _));
        Assert.True(world.TryGetScanCell(replacement.WorldIndex, out ScanCell current));
        Assert.Equal(id.CellKey, current.CellKey);
        Assert.Equal(before + 2, current.WorldIndex.MaterializationSequence);
        Assert.False(current.TryRemovePartition<Dynamic>(id));
        Assert.True(current.TryGetPartition(current.WorldIndex, out Dynamic found));
        Assert.Same(replacement, found);
    }

    [Fact]
    public async Task BusyBulkHook_BoundedLookupCannotReportAbsence()
    {
        using GridWorld world = new();
        var cell = Register(world);
        var id = cell.WorldIndex;
        using var entered = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        using GridWorld other = new();
        ScanCell another = Register(other);
        var claimed = new Empty();
        Assert.True(another.TryAddPartition(another.WorldIndex, claimed));
        var payload = new Static { Removed = _ => { entered.Set(); finish.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken); } };
        Assert.True(cell.TryAddPartition(id, payload));
        Task<bool> removal = Task.Run(() => world.TryRemoveGrid(id.GridIndex));
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            // A reserved instance must be rejected before waiting on the other parent.
            Assert.False(await Task.Run(() => cell.TryAddPartition(id, claimed))
                .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            Assert.Equal(GridBoundedVoxelStatus.WorldNotReady,
                cell.TryGetPartitionBounded(id, 100, out ulong work, out Empty missing));
            Assert.Equal(0UL, work);
            Assert.Null(missing);
        }
        finally
        {
            finish.Set();
            Assert.True(await removal);
        }
    }

    [Fact]
    public async Task OverlappingHooks_PreventReuseOfPayloadAndParentUntilBothReturn()
    {
        using GridWorld world = new();
        using GridWorld other = new();
        var cell = Register(world);
        var target = Register(other);
        var id = cell.WorldIndex;
        using var adding = new ManualResetEventSlim();
        using var removing = new ManualResetEventSlim();
        using var finishAdd = new ManualResetEventSlim();
        using var finishRemoval = new ManualResetEventSlim();
        var payload = new Dynamic
        {
            Added = _ => { adding.Set(); finishAdd.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken); },
            Removed = _ => { removing.Set(); finishRemoval.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken); }
        };
        Task<bool> add = Task.Run(() => cell.TryAddPartition(id, payload));
        Task<bool> remove = null;
        try
        {
            Assert.True(adding.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            remove = Task.Run(() => cell.TryRemovePartition<Dynamic>(id));
            Assert.True(removing.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            Assert.False(payload.IsPartitioned);
            Assert.False(target.TryAddPartition(target.WorldIndex, payload));
            Assert.True(world.TryRemoveGrid(id.GridIndex));
            Assert.NotSame(cell, Register(world));
            finishAdd.Set();
            Assert.False(await add);
            Assert.False(target.TryAddPartition(target.WorldIndex, payload));
        }
        finally
        {
            finishAdd.Set();
            finishRemoval.Set();
            await add;
            if (remove != null)
                await remove;
        }
        Assert.True(await remove);
        payload.Added = payload.Removed = null;
        Assert.True(target.TryAddPartition(target.WorldIndex, payload));
    }

    [Fact]
    public void NeverPartitionedCell_BoundedAbsenceStillCostsOneUnit()
    {
        using GridWorld world = new();
        var unallocated = new ScanCell();
        Assert.False(unallocated.TryAddPartition(default, new Empty()));
        Assert.Null(unallocated.World);
        Assert.Equal(default, unallocated.WorldIndex);
        Pools.ScanCellPool.Clear();
        var cell = Register(world);
        var id = cell.WorldIndex;
        Assert.False(cell.IsPartitioned);
        Assert.False(cell.TryGetPartition<Empty>(id, out _));
        Assert.False(cell.TryRemovePartition<Empty>(id));
        Assert.Equal(GridBoundedVoxelStatus.WorkBudgetExceeded,
            cell.TryGetPartitionBounded(id, 0, out ulong work, out Empty missing));
        Assert.Equal(0UL, work);
        Assert.Null(missing);
        Assert.Equal(GridBoundedVoxelStatus.Completed,
            cell.TryGetPartitionBounded(id, 1, out work, out missing));
        Assert.Null(missing);
        Assert.Equal(1UL, work);
        Assert.True(world.TryRemoveGrid(id.GridIndex));
        Assert.Equal(GridBoundedVoxelStatus.Stale,
            cell.TryGetPartitionBounded(id, 1, out work, out missing));
        Assert.Null(missing);
        Assert.Equal(0UL, work);
    }


    [Fact]
    public void FinalSparseRemoval_KeepsOriginalIdentityWhenFirstHookRemovesAndReusesGrid()
    {
        using GridWorld world = new();
        using GridWorld other = new();
        var address = new VoxelIndex(0, 0, 0);
        GridConfiguration config = new(Vector3d.Zero, Vector3d.One, new GridLayout(GridStorageKind.Sparse));
        Assert.True(world.TryAddGrid(config, new[] { address }, out ushort slot));
        var grid = world.ActiveGrids[slot];
        Assert.True(grid.TryGetScanCell(address, out ScanCell cell));
        var id = cell.WorldIndex;
        bool removed = false, visible = false;
        var first = new Dynamic { Removed = _ =>
        {
            removed = world.TryRemoveGrid(slot);
            Register(other);
        }};
        var last = new Empty { Removed = owner =>
            visible = owner.World == world && owner.WorldIndex == id
                && owner.TryGetPartition(id, out Dynamic original) && original == first };
        Assert.True(cell.TryAddPartition(id, first));
        Assert.True(cell.TryAddPartition(id, last));
        Assert.True(grid.TryRemoveVoxel(address));
        Assert.True(removed);
        Assert.True(visible);
        Assert.False(world.TryGetScanCell(id, out _));
        Assert.False(other.TryGetScanCell(id, out _));
    }
}
