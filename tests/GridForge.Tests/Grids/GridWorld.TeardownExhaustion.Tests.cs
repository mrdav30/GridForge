using System;
using System.Collections.Generic;
using System.Threading;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Spatial;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public sealed class GridWorldTeardownExhaustionTests
{
    [Fact]
    public void ResetWithoutObserversAtExhaustionPreservesTheWorld()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        GridWorldTestFactory.SeedPublishedSequence(world, ulong.MaxValue);

        Assert.Throws<OverflowException>(() => world.Reset());
        Assert.Same(grid, Assert.Single(world.ActiveGrids));
        Assert.Equal(GridBoundedVoxelStatus.Completed, world.CheckBoundedVoxelSnapshot(ulong.MaxValue));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Teardown_ShouldRejectBeforeMutationWhenOnlyOneOfTwoStampsFits(bool remove)
    {
        GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        Assert.True(grid.TryAddObstacle(Vector3d.Zero, world.AllocateObstacleToken()));
        uint worldVersion = world.Version;
        uint gridVersion = grid.Version;
        ulong lastGridChange = grid.LastChangeSequence;
        int resetCalls = 0;
        List<GridEventInfo> changes = new();
        world.OnReset += () => resetCalls++;
        world.OnChangeCommitted += changes.Add;
        GridWorldTestFactory.SeedPublishedSequence(world, ulong.MaxValue - 1);

        Assert.Throws<OverflowException>(() =>
        {
            if (remove)
                world.TryRemoveGrid(grid.GridIndex);
            else
                world.Reset();
        });

        Assert.Equal(0, resetCalls);
        Assert.Empty(changes);
        Assert.True(world.TryGetGrid(Vector3d.Zero, out VoxelGrid retained));
        Assert.Same(grid, retained);
        Assert.Equal(1, grid.ObstacleCount);
        Assert.Equal(worldVersion, world.Version);
        Assert.Equal(gridVersion, grid.Version);
        Assert.Equal(lastGridChange, grid.LastChangeSequence);
        Assert.Equal(ulong.MaxValue - 1, world.ChangeSequence);
        Assert.Equal(GridBoundedVoxelStatus.Completed, world.CheckBoundedVoxelSnapshot(world.ChangeSequence));
        world.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Teardown_ShouldSpendOneStampPerBlockedVoxelEvenWhenTokensStack(bool remove)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        Assert.True(grid.TryAddObstacle(Vector3d.Zero, world.AllocateObstacleToken()));
        Assert.True(grid.TryAddObstacle(Vector3d.Zero, world.AllocateObstacleToken()));
        List<GridEventInfo> changes = new();
        world.OnChangeCommitted += changes.Add;
        GridWorldTestFactory.SeedPublishedSequence(world, ulong.MaxValue - 2);

        if (remove)
            Assert.True(world.TryRemoveGrid(grid.GridIndex));
        else
            world.Reset();

        Assert.Collection(changes,
            first =>
            {
                Assert.Equal(remove ? GridEventKind.GridRemoved : GridEventKind.ObstaclesCleared, first.ChangeKind);
                Assert.Equal(ulong.MaxValue - 1, first.ChangeSequence);
            },
            last =>
            {
                Assert.Equal(remove ? GridEventKind.ObstaclesCleared : GridEventKind.WorldReset, last.ChangeKind);
                Assert.Equal(ulong.MaxValue, last.ChangeSequence);
            });
        Assert.Equal(GridBoundedVoxelStatus.Completed, world.CheckBoundedVoxelSnapshot(ulong.MaxValue));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TerminalDeactivation_ShouldReleaseStateAndNotifyResetWithoutPublishingAPartialTeardown(bool dispose)
    {
        GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        Assert.True(grid.TryAddObstacle(Vector3d.Zero, world.AllocateObstacleToken()));
        int resetCalls = 0;
        int committedCalls = 0;
        world.OnReset += () => resetCalls++;
        world.OnChangeCommitted += _ => committedCalls++;
        GridWorldTestFactory.SeedPublishedSequence(world, ulong.MaxValue);

        if (dispose)
            world.Dispose();
        else
            world.Reset(deactivate: true);
        world.Dispose();

        Assert.Equal(1, resetCalls);
        Assert.Equal(0, committedCalls);
        Assert.False(world.IsActive);
        Assert.Equal(0, world.SpawnToken);
        Assert.False(grid.IsActive);
        Assert.Empty(world.ActiveGrids);
        Assert.Equal(ulong.MaxValue, world.ChangeSequence);
    }

    [Fact]
    public void AdmittedReset_ShouldKeepItsMarkerWhenAnObserverSpendsTheRemainingHeadroom()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid first = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        VoxelGrid later = GridWorldTestFactory.AddGrid(world, Vector3d.One, Vector3d.One);
        Assert.True(first.TryGetVoxel(Vector3d.Zero, out Voxel firstVoxel));
        Assert.True(later.TryGetVoxel(Vector3d.One, out Voxel laterVoxel));
        Assert.True(later.TryAddObstacle(laterVoxel, world.AllocateObstacleToken()));
        bool clearedLater = true;
        Assert.True(firstVoxel.TryAddPartition(new OnRemovePartition(_ =>
        {
            later.ClearObstacles(laterVoxel);
            clearedLater = !laterVoxel.IsBlocked;
        })));
        GridWorldTestFactory.SeedPublishedSequence(world, ulong.MaxValue - 2);
        List<GridEventKind> events = new();
        world.OnChangeCommitted += change => events.Add(change.ChangeKind);
        bool added = false;
        Action addObstacle = () => added = first.TryAddObstacle(firstVoxel, world.AllocateObstacleToken());
        world.OnReset += addObstacle;

        world.Reset();

        world.OnReset -= addObstacle;
        Assert.True(added);
        Assert.False(clearedLater);
        Assert.Equal(new[] { GridEventKind.ObstacleAdded, GridEventKind.WorldReset }, events);
        Assert.Empty(world.ActiveGrids);
        Assert.Equal(GridBoundedVoxelStatus.Completed, world.CheckBoundedVoxelSnapshot(ulong.MaxValue));
    }

    [Fact]
    public void NestedOrdinaryReset_ShouldDeliverEveryPreTeardownNotification()
    {
        GridWorld world = GridWorldTestFactory.CreateWorld();
        GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        List<string> calls = new();
        bool resetAgain = true;
        world.OnReset += () =>
        {
            calls.Add($"A{world.ActiveGrids.Count}");
            if (resetAgain)
            {
                resetAgain = false;
                world.Reset();
            }
        };
        world.OnReset += () => calls.Add($"B{world.ActiveGrids.Count}");
        world.OnChangeCommitted += change => calls.Add(change.ChangeKind.ToString());
        world.Reset();

        Assert.Equal(new[] { "A1", "A1", "B1", "WorldReset", "B0", "WorldReset" }, calls);
        world.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResetObserverCanDisposeWorldBeforeTheOriginalResetResumes(bool terminal)
    {
        GridWorld world = GridWorldTestFactory.CreateWorld();
        GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        List<string> calls = new();
        bool once = false;
        world.OnReset += () =>
        {
            calls.Add($"A{world.ActiveGrids.Count}");
            if (!once)
            {
                once = true;
                world.Dispose();
            }
        };
        world.OnReset += () => calls.Add($"B{world.ActiveGrids.Count}");
        world.OnChangeCommitted += change => calls.Add(change.ChangeKind.ToString());
        if (terminal)
            GridWorldTestFactory.SeedPublishedSequence(world, ulong.MaxValue - 1);

        world.Reset();

        Assert.Equal(terminal
            ? new[] { "A1", "A1", "B1", "B0" }
            : new[] { "A1", "A1", "B1", "WorldReset", "B0" }, calls);
        Assert.Empty(world.ActiveGrids);
        Assert.False(world.IsActive);
        Assert.Equal(0, world.SpawnToken);
        world.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecursiveDisposeDuringDeactivationReleasesLockAfterPreTeardownObserversReturn(bool dispose)
    {
        GridWorld world = GridWorldTestFactory.CreateWorld();
        GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        GridConfiguration another = new(Vector3d.One, Vector3d.One);
        int calls = 0;
        bool added = false;
        int gridsSeen = 0;
        world.OnReset += () =>
        {
            calls++;
            world.Reset(deactivate: true);
            world.Dispose();
            added = world.TryAddGrid(another, out _);
        };
        world.OnReset += () => gridsSeen = world.ActiveGrids.Count;

        if (dispose)
            world.Dispose();
        else
            world.Reset(deactivate: true);

        Assert.Equal(1, calls);
        Assert.True(added);
        Assert.Equal(2, gridsSeen);
        Assert.False(world.IsActive);
        Assert.Empty(world.ActiveGrids);
        Assert.Throws<ObjectDisposedException>(world.EnterReadLock);
        Assert.False(world.TryAddGrid(another, out _));
        world.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DetachedObstacleClearKeepsItsReservedStampAcrossPartitionCallbacks(bool dispose)
    {
        GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelIndex present = new VoxelIndex(1, 0, 0);
        GridConfiguration sparse = new GridConfiguration(Vector3d.Zero, new Vector3d(65, 0, 0),
            storageKind: GridStorageKind.Sparse);
        Assert.True(world.TryAddGrid(sparse, new[] { default(VoxelIndex), present }, out ushort slot));
        VoxelGrid first = world.ActiveGrids[slot];
        VoxelGrid live = GridWorldTestFactory.AddGrid(world, Vector3d.One, Vector3d.One);
        Assert.True(first.TryGetVoxel(Vector3d.Zero, out Voxel firstVoxel));
        ObstacleToken token = world.AllocateObstacleToken();
        Assert.True(first.TryAddObstacle(firstVoxel, token));
        WorldVoxelIndex identity = firstVoxel.WorldIndex;
        bool detachedAdd = true;
        bool detachedRemove = true;
        bool addedSparseCell = true;
        bool removedSparseCell = true;
        bool liveRejected = false;
        Assert.True(firstVoxel.TryAddPartition(new OnRemovePartition(_ =>
        {
            detachedAdd = first.TryAddObstacle(firstVoxel, world.AllocateObstacleToken());
            detachedRemove = first.TryRemoveObstacle(firstVoxel, token);
            try
            {
                live.TryAddObstacle(Vector3d.One, token);
            }
            catch (OverflowException)
            {
                liveRejected = true;
            }
            if (dispose)
                world.Dispose();
            addedSparseCell = first.TryAddVoxel(new VoxelIndex(64, 0, 0), out _);
            removedSparseCell = first.TryRemoveVoxel(present);
        })));
        GridWorldTestFactory.SeedPublishedSequence(world, ulong.MaxValue - 2);
        List<ObstacleClearEventInfo> clears = new();
        GridObstacleManager.OnObstaclesCleared += clears.Add;
        try
        {
            Assert.True(world.TryRemoveGrid(first.GridIndex));
        }
        finally
        {
            GridObstacleManager.OnObstaclesCleared -= clears.Add;
        }

        Assert.False(detachedAdd);
        Assert.False(detachedRemove);
        Assert.False(addedSparseCell);
        Assert.False(removedSparseCell);
        Assert.True(liveRejected);
        ObstacleClearEventInfo clear = Assert.Single(clears);
        Assert.Equal(identity, clear.VoxelIndex);
        Assert.Equal(ulong.MaxValue, clear.ChangeSequence);
        Assert.Equal(!dispose, world.IsActive);
        world.Dispose();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void PartitionDiagnosticFailureFinishesTeardownBeforeRethrow(bool deactivate, bool dispose)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        string[] names = { "prefix", "fault", "suffix" };
        WorldVoxelIndex[] addresses = new WorldVoxelIndex[names.Length];
        List<WorldVoxelIndex> removals = new List<WorldVoxelIndex>();
        for (int i = 0; i < names.Length; i++)
        {
            Vector3d position = new Vector3d(32 * i, 0, 0);
            Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(
                new GridConfiguration(position, position), names[i]), out ushort slot));
            VoxelGrid grid = world.ActiveGrids[slot];
            Assert.True(grid.TryGetVoxel(position, out Voxel voxel));
            addresses[i] = voxel.WorldIndex;
            Assert.True(voxel.TryAddPartition(new OnRemovePartition(current =>
            {
                removals.Add(current.WorldIndex);
                if (current.WorldIndex == addresses[1])
                    throw new InvalidOperationException("partition removal failed");
            })));
            Assert.True(grid.TryAddObstacle(voxel, world.AllocateObstacleToken()));
        }

        ulong before = world.ChangeSequence;
        long token = world.SpawnToken;
        List<GridEventInfo> committed = new List<GridEventInfo>();
        world.OnChangeCommitted += committed.Add;
        InvalidOperationException sinkFailure = new InvalidOperationException("diagnostic sink failed");
        using (DiagnosticCaptureScope diagnostics = new DiagnosticCaptureScope())
        {
            GridForgeLogger.LogHandler = (_, _, _) => throw sinkFailure;
            Exception failure = Record.Exception(() =>
            {
                if (dispose)
                    world.Dispose();
                else
                    world.Reset(deactivate);
            });
            Assert.Same(sinkFailure, failure);
        }

        Assert.Equal(addresses, removals);
        Assert.Empty(world.ActiveGrids);
        Assert.Empty(world.BoundsTracker);
        Assert.Equal(!deactivate, world.IsActive);
        Assert.Equal(deactivate ? 0 : token, world.SpawnToken);
        Assert.Equal(before + 4, world.ChangeSequence);
        Assert.Equal(4, committed.Count);
        for (int i = 0; i < addresses.Length; i++)
        {
            Assert.Equal(GridEventKind.ObstaclesCleared, committed[i].ChangeKind);
            Assert.Equal(addresses[i].GridSpawnToken, committed[i].GridSpawnToken);
            Assert.Equal(before + (uint)i + 1, committed[i].ChangeSequence);
            Assert.False(world.TryGetNamedGrid(names[i], out _));
            Assert.False(world.TryGetGrid(addresses[i], out _));
            Assert.False(world.TryGetGrid(new Vector3d(32 * i, 0, 0), out _));
        }
        Assert.Equal(GridEventKind.WorldReset, committed[3].ChangeKind);
        Assert.Equal(world.ChangeSequence, committed[3].ChangeSequence);

        if (deactivate)
        {
            world.Dispose();
            Assert.Throws<ObjectDisposedException>(world.EnterReadLock);
            Assert.Equal(4, committed.Count);
            return;
        }

        Assert.Equal(GridBoundedVoxelStatus.Completed, world.CheckBoundedVoxelSnapshot(world.ChangeSequence));
        for (int i = 0; i < names.Length; i++)
        {
            Vector3d position = new Vector3d(32 * i, 0, 0);
            Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(
                new GridConfiguration(position, position), names[i]), out ushort slot));
            Assert.True(world.TryGetGrid(position, out VoxelGrid replacement));
            Assert.Equal(slot, replacement.GridIndex);
            Assert.False(world.TryGetGrid(addresses[i], out _));
        }
        world.Reset();
        Assert.Equal(addresses, removals);
        Assert.Empty(world.ActiveGrids);
    }

    [Fact]
    public void PreResetDiagnosticFailureKeepsReservedMarkerAndDeliversRemainingCallbacks()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        GridWorldTestFactory.SeedPublishedSequence(world, ulong.MaxValue - 2);
        Action reject = () => throw new InvalidOperationException("reset observer failed");
        bool added = false;
        Action spendLastFreeStamp = () => added = grid.TryAddObstacle(Vector3d.Zero, world.AllocateObstacleToken());
        world.OnReset += reject;
        world.OnReset += spendLastFreeStamp;
        List<GridEventInfo> committed = new List<GridEventInfo>();
        Action<GridEventInfo> rejectMarker = info =>
        {
            if (info.ChangeKind == GridEventKind.WorldReset)
                throw new InvalidOperationException("reset marker observer failed");
        };
        world.OnChangeCommitted += rejectMarker;
        world.OnChangeCommitted += committed.Add;
        var first = new InvalidOperationException("pre-reset diagnostic failed");
        var later = new InvalidOperationException("publication diagnostic failed");
        List<string> reports = new List<string>();
        try
        {
            using DiagnosticCaptureScope diagnostics = new DiagnosticCaptureScope();
            GridForgeLogger.LogHandler = (_, message, _) =>
            {
                reports.Add(message);
                throw reports.Count == 1 ? first : later;
            };
            Assert.Same(first, Record.Exception(() => world.Reset()));
        }
        finally
        {
            world.OnReset -= reject;
            world.OnReset -= spendLastFreeStamp;
            world.OnChangeCommitted -= rejectMarker;
        }

        Assert.True(added);
        Assert.Equal(2, reports.Count);
        Assert.Contains("reset observer failed", reports[0]);
        Assert.Contains("reset marker observer failed", reports[1]);
        Assert.Collection(committed,
            info => Assert.Equal(GridEventKind.ObstacleAdded, info.ChangeKind),
            info => Assert.Equal(GridEventKind.WorldReset, info.ChangeKind));
        Assert.Equal(ulong.MaxValue, committed[1].ChangeSequence);
        Assert.Equal(GridBoundedVoxelStatus.Completed, world.CheckBoundedVoxelSnapshot(ulong.MaxValue));
        Assert.Empty(world.ActiveGrids);
    }

    [Fact]
    public void FailedDisposeInPartitionTeardownAllowsIndependentSubsequentDeactivation()
    {
        GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        Assert.True(grid.TryGetVoxel(Vector3d.Zero, out Voxel voxel));
        Exception failure = null;
        Assert.True(voxel.TryAddPartition(new OnRemovePartition(_ =>
            failure = Record.Exception(world.Dispose))));

        world.Reset();

        // This partition runs while ordinary reset owns the world write lock.
        Assert.IsType<LockRecursionException>(failure);
        Assert.True(world.IsActive);
        Assert.True(world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.Zero), out _));
        world.Reset(deactivate: true);
        Assert.False(world.IsActive);
        world.EnterReadLock();
        world.ExitReadLock();
        world.Dispose();
        Assert.Throws<ObjectDisposedException>(world.EnterReadLock);
    }

    [Fact]
    public void RemovalPreservesTheSlotReusedByItsPartitionCallback()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid first = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        VoxelGrid retiring = GridWorldTestFactory.AddGrid(world, Vector3d.One, Vector3d.One);
        Assert.Equal((ushort)0, first.GridIndex);
        ushort retiringSlot = retiring.GridIndex;
        Assert.Equal((ushort)1, retiringSlot);
        Assert.True(world.TryRemoveGrid(first.GridIndex));
        Assert.True(retiring.TryGetVoxel(Vector3d.One, out Voxel voxel));
        WorldVoxelIndex oldAddress = voxel.WorldIndex;
        VoxelGrid replacement = null;
        Assert.True(voxel.TryAddPartition(new OnRemovePartition(_ =>
            replacement = GridWorldTestFactory.AddGrid(world, Vector3d.One, Vector3d.One))));

        Assert.True(world.TryRemoveGrid(retiringSlot));

        Assert.Same(replacement, Assert.Single(world.ActiveGrids));
        Assert.Equal(retiringSlot, replacement.GridIndex);
        Assert.True(replacement.TryGetVoxel(Vector3d.One, out Voxel fresh));
        Assert.False(world.TryGetGrid(oldAddress, out _));
        Assert.True(world.TryGetGrid(fresh.WorldIndex, out VoxelGrid resolved));
        Assert.Same(replacement, resolved);
    }

    [Fact]
    public void PublicationHandoff_ShouldRejectSnapshotInPartitionCleanupBeforeDrainingRemoval()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        Assert.True(grid.TryGetVoxel(Vector3d.Zero, out Voxel voxel));
        Exception callbackFailure = null;
        Assert.True(voxel.TryAddPartition(new OnRemovePartition(_ =>
            callbackFailure = Record.Exception(() => world.ExecuteNavigationMaintenanceSnapshot(() => { })))));

        ulong published = 0;
        world.OnChangeCommitted += info => published = info.ChangeSequence;
        ulong afterRemoval = world.ChangeSequence + 1;
        Exception removalFailure = null;
        Thread publisher = new Thread(() =>
        {
            removalFailure = Record.Exception(() =>
            {
                Assert.True(world.TryRemoveGrid(grid.GridIndex));
                world.ExecuteNavigationMaintenanceSnapshot(() => Assert.Equal(afterRemoval, world.ChangeSequence));
            });
        }) { IsBackground = true };

        publisher.Start();
        if (!publisher.Join(TimeSpan.FromSeconds(5)))
        {
            publisher.Interrupt();
            Assert.True(publisher.Join(TimeSpan.FromSeconds(5)), "Publisher did not exit its interrupted wait.");
        }

        Assert.Null(removalFailure);
        Assert.IsType<InvalidOperationException>(callbackFailure);
        Assert.Equal(afterRemoval, published);
    }

    [Fact]
    public void DetachedObstacleClearCanTakeOverPublicationAndDeferFailureUntilAllCellsAreReleased()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        using DiagnosticCaptureScope diagnostics = new DiagnosticCaptureScope();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, new Vector3d(1, 0, 0));
        Assert.True(grid.TryGetVoxel(default(VoxelIndex), out Voxel first));
        Assert.True(grid.TryGetVoxel(new VoxelIndex(1, 0, 0), out Voxel second));
        ObstacleToken obstacle = world.AllocateObstacleToken();
        Assert.True(grid.TryAddObstacle(first, obstacle));
        Assert.True(grid.TryAddObstacle(second, obstacle));
        ulong before = world.ChangeSequence;
        using ManualResetEventSlim publishing = new ManualResetEventSlim();
        using ManualResetEventSlim releasePublisher = new ManualResetEventSlim();
        TimeSpan timeout = TimeSpan.FromSeconds(5);
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        var sinkFailure = new InvalidOperationException("first clear diagnostic failed");
        int reports = 0;
        GridForgeLogger.LogHandler = (_, _, _) =>
            throw (++reports == 1 ? sinkFailure : new InvalidOperationException("later diagnostic failed"));
        List<GridEventInfo> committed = new List<GridEventInfo>();
        world.OnChangeCommitted += info =>
        {
            committed.Add(info);
            if (info.ChangeKind == GridEventKind.GridAdded)
            {
                publishing.Set();
                if (!releasePublisher.Wait(timeout, cancellation))
                    throw new TimeoutException("Removal did not reach the first partition.");
            }
            if (info.ChangeKind == GridEventKind.ObstaclesCleared)
                throw new InvalidOperationException("clear observer failed");
        };
        Exception publisherFailure = null;
        Thread publisher = new Thread(() => publisherFailure = Record.Exception(() =>
            GridWorldTestFactory.AddGrid(world, Vector3d.One, Vector3d.One))) { IsBackground = true };
        bool tookOver = false;
        bool secondDetached = false;
        Assert.True(first.TryAddPartition(new OnRemovePartition(_ =>
        {
            // The prior publisher drains GridRemoved and returns before this voxel clears.
            releasePublisher.Set();
            tookOver = publisher.Join(timeout);
        })));
        Assert.True(second.TryAddPartition(new OnRemovePartition(_ => secondDetached = true)));
        publisher.Start();
        try
        {
            Assert.True(publishing.Wait(timeout, cancellation));
            Assert.Same(sinkFailure, Record.Exception(() => world.TryRemoveGrid(grid.GridIndex)));
        }
        finally
        {
            releasePublisher.Set();
            Assert.True(publisher.Join(timeout));
        }

        Assert.Null(publisherFailure);
        Assert.True(tookOver);
        Assert.True(secondDetached);
        Assert.Equal(2, reports);
        Assert.Collection(committed,
            info => Assert.Equal(GridEventKind.GridAdded, info.ChangeKind),
            info => Assert.Equal(GridEventKind.GridRemoved, info.ChangeKind),
            info => Assert.Equal(default(VoxelIndex), info.VoxelIndex),
            info => Assert.Equal(new VoxelIndex(1, 0, 0), info.VoxelIndex));
        Assert.Equal(before + 4, world.ChangeSequence);
        Assert.Equal(GridBoundedVoxelStatus.Completed, world.CheckBoundedVoxelSnapshot(before + 4));
    }

    [Fact]
    public void PartitionCleanupKeepsOriginalMembershipVisibleAndVisitsEachPartitionOnce()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        Assert.True(grid.TryGetVoxel(Vector3d.Zero, out Voxel voxel));
        List<int> calls = new List<int>();
        bool inspected = false;
        bool added = true;
        bool removed = true;
        var last = new ThirdRemovalPartition(_ => calls.Add(3));
        Assert.True(voxel.TryAddPartition(new OnRemovePartition(current =>
        {
            calls.Add(1);
            inspected = current.TryGetPartition(out ThirdRemovalPartition found) && ReferenceEquals(found, last);
            removed = current.TryRemovePartition<ThirdRemovalPartition>();
            added = current.TryAddPartition(new TestPartition());
        })));
        Assert.True(voxel.TryAddPartition(new SecondRemovalPartition(_ => calls.Add(2))));
        Assert.True(voxel.TryAddPartition(last));

        world.Reset();

        Assert.True(inspected);
        Assert.False(removed);
        Assert.False(added);
        Assert.Equal(new[] { 1, 2, 3 }, calls);
    }

    [Fact]
    public void ResetDetachesAllRegistrationsBeforePartitionCallbacksCanRentFromAnotherWorld()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        using GridWorld other = GridWorldTestFactory.CreateWorld();
        VoxelGrid prefix = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        Vector3d middle = new Vector3d(32, 0, 0);
        var middleConfig = new GridConfiguration(middle, middle, storageKind: GridStorageKind.Sparse);
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(middleConfig, "middle"),
            new[] { default(VoxelIndex) }, out ushort middleSlot));
        Assert.True(world.ActiveGrids[middleSlot].TryGetVoxel(middle, out Voxel voxel));
        Vector3d far = new Vector3d(64, 0, 0);
        VoxelGrid suffix = GridWorldTestFactory.AddGrid(world, far, far);
        ushort prefixSlot = prefix.GridIndex;
        ushort suffixSlot = suffix.GridIndex;
        string suffixName = suffix.Name;
        VoxelGrid foreign = null;
        Exception observation = null;
        Assert.True(voxel.TryAddPartition(new OnRemovePartition(current =>
        {
            observation = Record.Exception(() =>
            {
                foreign = GridWorldTestFactory.AddGrid(other, Vector3d.One, Vector3d.One);
                Assert.False(world.TryGetGrid(prefixSlot, out VoxelGrid exposedPrefix));
                Assert.NotSame(foreign, exposedPrefix);
                Assert.False(world.TryGetGrid(middleSlot, out _));
                Assert.False(world.TryGetGrid(suffixSlot, out _));
                Assert.False(world.TryGetNamedGrid(suffixName, out _));
                Assert.False(world.TryGetGrid(far, out _));
                Assert.Empty(world.BoundsTracker);
            });
        })));

        world.Reset();

        Assert.Null(observation);
        Assert.NotNull(foreign);
        Assert.True(other.TryGetGrid(Vector3d.One, out VoxelGrid retained));
        Assert.Same(foreign, retained);
        Assert.Empty(world.ActiveGrids);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ForeignVoxelRentalCannotHideTheLastBlockedCellOfARetiringSparseBlock(bool reset)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        using GridWorld other = GridWorldTestFactory.CreateWorld();
        var sparse = new GridConfiguration(Vector3d.Zero, new Vector3d(15, 0, 0), storageKind: GridStorageKind.Sparse);
        VoxelIndex last = new VoxelIndex(2, 0, 0);
        Assert.True(world.TryAddGrid(sparse, new[] { default(VoxelIndex), new VoxelIndex(1, 0, 0), last }, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.True(grid.TryGetVoxel(last, out Voxel target));
        Assert.True(grid.TryAddObstacle(target, world.AllocateObstacleToken()));
        WorldVoxelIndex blocked = target.WorldIndex;
        VoxelIndex foreignIndex = new VoxelIndex(9, 0, 0);
        bool foreignAdded = false;
        bool foundTarget = false;
        Assert.True(target.TryAddPartition(new OnRemovePartition(current =>
        {
            foreignAdded = other.TryAddGrid(sparse, new[] { foreignIndex }, out _);
            foundTarget = grid.TryGetVoxel(last, out Voxel found) && ReferenceEquals(current, found);
        })));

        List<GridEventInfo> committed = new List<GridEventInfo>();
        world.OnChangeCommitted += committed.Add;
        ulong before = world.ChangeSequence;
        if (reset)
            world.Reset();
        else
            Assert.True(world.TryRemoveGrid(slot));

        Assert.True(foreignAdded);
        Assert.True(Assert.Single(other.ActiveGrids).TryGetVoxel(foreignIndex, out Voxel foreign));
        Assert.Equal(other.SpawnToken, foreign.WorldIndex.WorldSpawnToken);
        Assert.True(foundTarget);
        Assert.Equal(2, committed.Count);
        Assert.Equal(reset ? GridEventKind.WorldReset : GridEventKind.GridRemoved, committed[reset ? 1 : 0].ChangeKind);
        GridEventInfo clear = committed[reset ? 0 : 1];
        Assert.Equal(GridEventKind.ObstaclesCleared, clear.ChangeKind);
        Assert.Equal(blocked.GridSpawnToken, clear.GridSpawnToken);
        Assert.Equal(last, clear.VoxelIndex);
        Assert.Equal(before + 2, world.ChangeSequence);
        Assert.Equal(GridBoundedVoxelStatus.Completed, world.CheckBoundedVoxelSnapshot(before + 2));
    }

    [Fact]
    public void PublicationHandoff_ShouldPublishRemovalWhenPartitionCleanupDiagnosticsThrow()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration sparse = new GridConfiguration(Vector3d.Zero, new Vector3d(65, 0, 0),
            storageKind: GridStorageKind.Sparse);
        VoxelIndex present = new VoxelIndex(1, 0, 0);
        Assert.True(world.TryAddGrid(sparse, new[] { default(VoxelIndex), present }, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.True(grid.TryGetVoxel(Vector3d.Zero, out Voxel voxel));
        WorldVoxelIndex released = voxel.WorldIndex;
        Assert.True(grid.TryAddObstacle(voxel, world.AllocateObstacleToken()));
        bool added = true;
        bool removed = true;
        Assert.True(voxel.TryAddPartition(new OnRemovePartition(current =>
        {
            added = grid.TryAddVoxel(new VoxelIndex(64, 0, 0), out _);
            removed = grid.TryRemoveVoxel(present);
            throw new InvalidOperationException("partition cleanup failed");
        })));
        GridWorldTestFactory.SeedPublishedSequence(world, ulong.MaxValue - 3);
        List<GridEventInfo> committed = new List<GridEventInfo>();
        world.OnChangeCommitted += committed.Add;
        using (DiagnosticCaptureScope diagnostics = new DiagnosticCaptureScope())
        {
            InvalidOperationException sinkFailure = new InvalidOperationException("partition diagnostic failed");
            GridForgeLogger.LogHandler = (_, _, _) => throw sinkFailure;
            Assert.Same(sinkFailure, Record.Exception(() => world.TryRemoveGrid(slot)));
        }

        Assert.False(added);
        Assert.False(removed);
        Assert.Collection(committed,
            info => Assert.Equal(GridEventKind.GridRemoved, info.ChangeKind),
            info => Assert.Equal(GridEventKind.ObstaclesCleared, info.ChangeKind));
        Assert.Equal(ulong.MaxValue - 1, committed[1].ChangeSequence);
        Assert.Equal(GridBoundedVoxelStatus.Completed, world.CheckBoundedVoxelSnapshot(ulong.MaxValue - 1));
        Assert.False(world.TryGetGrid(released, out _));
        Assert.True(world.TryAddGrid(sparse, new[] { default(VoxelIndex) }, out ushort next));
        Assert.True(world.ActiveGrids[next].TryGetVoxel(Vector3d.Zero, out Voxel fresh));
        Assert.NotEqual(released, fresh.WorldIndex);
        Assert.False(fresh.IsBlocked);
        Assert.False(fresh.IsPartioned);
        Assert.Equal(GridEventKind.GridAdded, committed[2].ChangeKind);
        Assert.Equal(ulong.MaxValue, committed[2].ChangeSequence);
    }

    private sealed class SecondRemovalPartition(Action<Voxel> removed) : OnRemovePartition(removed) { }

    private sealed class ThirdRemovalPartition(Action<Voxel> removed) : OnRemovePartition(removed) { }

    private class OnRemovePartition(Action<Voxel> removed) : IVoxelPartition
    {
        public WorldVoxelIndex WorldIndex { get; private set; }
        public void SetParentIndex(WorldVoxelIndex worldIndex) => WorldIndex = worldIndex;
        public void OnAddToVoxel(Voxel voxel) { }
        public void OnRemoveFromVoxel(Voxel voxel) => removed(voxel);
    }
}
