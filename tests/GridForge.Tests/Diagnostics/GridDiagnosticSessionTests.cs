using System;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Grids.Tests;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;
using Xunit;

namespace GridForge.Diagnostics.Tests;

[Collection("GridForgeCollection")]
public class GridDiagnosticSessionTests
{
    [Fact]
    public void GridDiagnosticChange_ShouldImplementComparisonEqualityAndHashContracts()
    {
        WorldVoxelIndex cellIndex = new(1, 2, 3, new VoxelIndex(4, 5, 6));
        GridDiagnosticChange baseline = new(
            GridDiagnosticChangeKind.GridChanged,
            1,
            2,
            3,
            default,
            new VoxelIndex(4, 5, 6),
            new Vector3d(1, 2, 3),
            new Vector3d(4, 5, 6));
        GridDiagnosticChange equal = baseline;

        Assert.Equal(0, baseline.CompareTo(equal));
        Assert.True(baseline.Equals(equal));
        Assert.True(baseline.Equals((object)equal));
        Assert.False(baseline.Equals(null));
        Assert.False(baseline.Equals("not a change"));
        Assert.Equal(baseline.GetHashCode(), equal.GetHashCode());

        GridDiagnosticChange Variant(
            GridDiagnosticChangeKind? kind = null,
            long? worldSpawnToken = null,
            ushort? gridIndex = null,
            long? gridSpawnToken = null,
            WorldVoxelIndex? worldIndex = null,
            VoxelIndex? voxelIndex = null,
            Vector3d? boundsMin = null,
            Vector3d? boundsMax = null) => new(
                kind ?? baseline.Kind,
                worldSpawnToken ?? baseline.WorldSpawnToken,
                gridIndex ?? baseline.GridIndex,
                gridSpawnToken ?? baseline.GridSpawnToken,
                worldIndex ?? baseline.WorldIndex,
                voxelIndex ?? baseline.VoxelIndex,
                boundsMin ?? baseline.BoundsMin,
                boundsMax ?? baseline.BoundsMax);

        static void AssertComparisonDiffers(GridDiagnosticChange left, GridDiagnosticChange right)
        {
            int forward = left.CompareTo(right);
            int reverse = right.CompareTo(left);
            Assert.NotEqual(0, forward);
            Assert.Equal(-Math.Sign(forward), Math.Sign(reverse));
            Assert.False(left.Equals(right));
        }

        GridDiagnosticChange world = new(GridDiagnosticChangeKind.WorldReset, 1, ushort.MaxValue, 0, default, default, default, default);
        GridDiagnosticChange cell = new(GridDiagnosticChangeKind.OccupantChanged, 1, 2, 3, cellIndex, cellIndex.VoxelIndex, default, default);
        GridDiagnosticChange range = new(GridDiagnosticChangeKind.SparseAddressChanged, 1, 2, 3, default, new VoxelIndex(1, 0, 1), default, default);
        Assert.True(world.CompareTo(baseline) < 0);
        Assert.True(baseline.CompareTo(cell) < 0);
        Assert.True(cell.CompareTo(range) < 0);

        AssertComparisonDiffers(baseline, Variant(worldSpawnToken: 2));
        AssertComparisonDiffers(baseline, Variant(gridIndex: 3));
        AssertComparisonDiffers(baseline, Variant(gridSpawnToken: 4));
        AssertComparisonDiffers(baseline, Variant(voxelIndex: new VoxelIndex(5, 5, 6)));
        AssertComparisonDiffers(baseline, Variant(boundsMin: new Vector3d(2, 2, 3)));
        AssertComparisonDiffers(baseline, Variant(boundsMin: new Vector3d(1, 3, 3)));
        AssertComparisonDiffers(baseline, Variant(boundsMin: new Vector3d(1, 2, 4)));
        AssertComparisonDiffers(baseline, Variant(boundsMax: new Vector3d(5, 5, 6)));
        AssertComparisonDiffers(baseline, Variant(boundsMax: new Vector3d(4, 6, 6)));
        AssertComparisonDiffers(baseline, Variant(boundsMax: new Vector3d(4, 5, 7)));
        AssertComparisonDiffers(baseline, Variant(kind: GridDiagnosticChangeKind.GridAdded));
        Assert.False(baseline.Equals(Variant(worldIndex: cellIndex)));
    }

    [Fact]
    public void Session_ShouldCaptureGridAddRemoveAndResetChanges()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        using GridDiagnosticSession session = new(world);
        SwiftList<GridDiagnosticChange> changes = new();

        VoxelGrid grid = GridWorldTestFactory.AddGrid(
            world,
            new Vector3d(0, 0, 0),
            new Vector3d(1, 0, 1));

        Assert.Equal(1, session.GetDirtyChangesInto(changes));
        AssertGridChange(changes[0], grid, GridDiagnosticChangeKind.GridAdded);

        long removedWorldToken = world.SpawnToken;
        ushort removedGridIndex = grid.GridIndex;
        long removedGridSpawnToken = grid.SpawnToken;
        Vector3d removedBoundsMin = grid.BoundsMin;
        Vector3d removedBoundsMax = grid.BoundsMax;
        session.ClearDirtyChanges();
        Assert.True(world.TryRemoveGrid(grid.GridIndex));

        Assert.Equal(1, session.GetDirtyChangesInto(changes));
        AssertGridChange(
            changes[0],
            removedWorldToken,
            removedGridIndex,
            removedGridSpawnToken,
            removedBoundsMin,
            removedBoundsMax,
            GridDiagnosticChangeKind.GridRemoved);

        VoxelGrid resetGrid = GridWorldTestFactory.AddGrid(
            world,
            new Vector3d(4, 0, 0),
            new Vector3d(4, 0, 0));
        session.ClearDirtyChanges();

        world.Reset();

        Assert.Equal(1, session.GetDirtyChangesInto(changes));
        GridDiagnosticChange resetChange = changes[0];
        Assert.True((resetChange.Kind & GridDiagnosticChangeKind.WorldReset) != 0);
        Assert.Equal(world.SpawnToken, resetChange.WorldSpawnToken);
        Assert.Equal(ushort.MaxValue, resetChange.GridIndex);
        Assert.Equal(default, resetChange.WorldIndex);
        Assert.False(world.ActiveGrids.IsAllocated(resetGrid.GridIndex));
    }

    [Fact]
    public void Session_WorldReset_ShouldSupersedePendingChanges()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        using GridDiagnosticSession session = new(world);
        VoxelGrid grid = GridWorldTestFactory.AddGrid(
            world,
            new Vector3d(0, 0, 0),
            new Vector3d(0, 0, 0));
        Assert.True(grid.TryGetVoxel(new VoxelIndex(0, 0, 0), out Voxel voxel));
        Assert.True(grid.TryAddObstacle(voxel, world.AllocateObstacleToken()));
        SwiftList<GridDiagnosticChange> changes = new();

        world.Reset();

        Assert.Equal(1, session.GetDirtyChangesInto(changes));
        Assert.True((changes[0].Kind & GridDiagnosticChangeKind.WorldReset) != 0);
    }

    [Fact]
    public void Session_ShouldCaptureObstacleCellChangesAndBroadGridChange()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(
            world,
            new Vector3d(0, 0, 0),
            new Vector3d(1, 0, 1));
        Assert.True(grid.TryGetVoxel(new VoxelIndex(0, 0, 0), out Voxel voxel));
        using GridDiagnosticSession session = new(world);
        ObstacleToken obstacleToken = world.AllocateObstacleToken();
        SwiftList<GridDiagnosticChange> changes = new();

        Assert.True(grid.TryAddObstacle(voxel, obstacleToken));
        Assert.True(grid.TryRemoveObstacle(voxel, obstacleToken));

        session.GetDirtyChangesInto(changes);

        GridDiagnosticChange cellChange = Assert.Single(changes, change => change.WorldIndex == voxel.WorldIndex);
        Assert.True((cellChange.Kind & GridDiagnosticChangeKind.ObstacleChanged) != 0);
        Assert.Equal(voxel.Index, cellChange.VoxelIndex);

        GridDiagnosticChange gridChange = Assert.Single(changes, change => change.WorldIndex == default);
        AssertGridChange(gridChange, grid, GridDiagnosticChangeKind.GridChanged);
    }

    [Fact]
    public void Session_ShouldCaptureOccupantChangesWithoutGridVersionEventsAndSortCells()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(
            world,
            new Vector3d(0, 0, 0),
            new Vector3d(1, 0, 0));
        Assert.True(grid.TryGetVoxel(new VoxelIndex(0, 0, 0), out Voxel firstVoxel));
        Assert.True(grid.TryGetVoxel(new VoxelIndex(1, 0, 0), out Voxel secondVoxel));
        using GridDiagnosticSession session = new(world);
        TestOccupant firstOccupant = new(firstVoxel.WorldPosition);
        TestOccupant secondOccupant = new(secondVoxel.WorldPosition);
        SwiftList<GridDiagnosticChange> changes = new();

        Assert.True(grid.TryAddVoxelOccupant(secondVoxel, secondOccupant));
        Assert.True(grid.TryRemoveVoxelOccupant(secondVoxel, secondOccupant));
        Assert.True(grid.TryAddVoxelOccupant(firstVoxel, firstOccupant));

        Assert.Equal(2, session.GetDirtyChangesInto(changes));
        Assert.Equal(firstVoxel.WorldIndex, changes[0].WorldIndex);
        Assert.Equal(secondVoxel.WorldIndex, changes[1].WorldIndex);
        Assert.All(changes, change =>
        {
            Assert.True((change.Kind & GridDiagnosticChangeKind.OccupantChanged) != 0);
            Assert.True((change.Kind & GridDiagnosticChangeKind.GridChanged) == 0);
        });
    }

    [Fact]
    public void Session_ShouldCaptureSparseVoxelMutationAndAddressRangeChanges()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = AddSparseGrid(world);
        using GridDiagnosticSession session = new(world);
        VoxelIndex index = new(1, 0, 1);
        SwiftList<GridDiagnosticChange> changes = new();

        Assert.True(grid.TryAddVoxel(index, out Voxel addedVoxel));

        session.GetDirtyChangesInto(changes);

        GridDiagnosticChange addCellChange = Assert.Single(changes, change => change.WorldIndex == addedVoxel.WorldIndex);
        Assert.True((addCellChange.Kind & GridDiagnosticChangeKind.SparseVoxelAdded) != 0);

        GridDiagnosticChange addRangeChange = Assert.Single(changes, change => (change.Kind & GridDiagnosticChangeKind.SparseAddressChanged) != 0);
        AssertAddressRangeChange(addRangeChange, grid, index, addedVoxel.WorldPosition);

        session.ClearDirtyChanges();
        Assert.True(grid.TryRemoveVoxel(index));

        session.GetDirtyChangesInto(changes);

        GridDiagnosticChange removeCellChange = Assert.Single(changes, change => change.VoxelIndex == index && (change.Kind & GridDiagnosticChangeKind.SparseVoxelRemoved) != 0);
        Assert.Equal(new WorldVoxelIndex(world.SpawnToken, grid.GridIndex, grid.SpawnToken, index), removeCellChange.WorldIndex);

        GridDiagnosticChange removeRangeChange = Assert.Single(changes, change => (change.Kind & GridDiagnosticChangeKind.SparseAddressChanged) != 0);
        AssertAddressRangeChange(removeRangeChange, grid, index, new Vector3d(1, 0, 1));
    }

    [Fact]
    public void SessionCoalescesExactKindsAndPreservesSparseCellBoundsAtTheSameAddress()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = AddSparseGrid(world);
        using GridDiagnosticSession session = new(world);
        VoxelIndex index = new(1, 0, 1);
        Assert.True(grid.TryAddVoxel(index, out Voxel voxel));
        TestOccupant occupant = new(voxel.WorldPosition);
        Assert.True(grid.TryAddVoxelOccupant(voxel, occupant));
        Assert.True(grid.TryRemoveVoxelOccupant(voxel, occupant));
        Assert.True(grid.TryAddObstacle(voxel, world.AllocateObstacleToken()));

        SwiftList<GridDiagnosticChange> changes = new();
        Assert.Equal(4, session.GetDirtyChangesInto(changes));
        GridDiagnosticChange exact = Assert.Single(changes, c => c.Kind ==
            (GridDiagnosticChangeKind.OccupantChanged | GridDiagnosticChangeKind.ObstacleChanged));
        GridDiagnosticChange materialized = Assert.Single(changes, c => c.Kind == GridDiagnosticChangeKind.SparseVoxelAdded);
        Assert.Equal(voxel.WorldIndex, exact.WorldIndex);
        Assert.Equal(exact.WorldIndex, materialized.WorldIndex);
        Assert.NotEqual(exact.BoundsMin, materialized.BoundsMin);
        Assert.Contains(changes, c => c.Kind == GridDiagnosticChangeKind.SparseAddressChanged);
        Assert.Contains(changes, c => c.Kind == GridDiagnosticChangeKind.GridChanged);
    }

    [Fact]
    public void Session_ShouldIgnoreCapturedGridChangeAfterEarlierCallbackDisposesIt()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = AddSparseGrid(world);
        GridDiagnosticSession session = null!;
        world.OnActiveGridChange += _ => session.Dispose();
        session = new GridDiagnosticSession(world);
        SwiftList<GridDiagnosticChange> changes = new();

        Assert.True(grid.TryAddVoxel(new VoxelIndex(1, 0, 1), out _));

        Assert.Equal(0, session.GetDirtyChangesInto(changes));
        Assert.Empty(changes);
    }

    [Fact]
    public void Session_ShouldIgnoreCapturedLifecycleEventsAfterEarlierCallbacksDisposeIt()
    {
        SwiftList<GridDiagnosticChange> changes = new();

        using GridWorld addWorld = GridWorldTestFactory.CreateWorld();
        GridDiagnosticSession addSession = null!;
        addWorld.OnActiveGridAdded += _ => addSession.Dispose();
        addSession = new GridDiagnosticSession(addWorld);
        GridWorldTestFactory.AddGrid(addWorld, Vector3d.Zero, Vector3d.Zero);
        Assert.Equal(0, addSession.GetDirtyChangesInto(changes));

        using GridWorld removeWorld = GridWorldTestFactory.CreateWorld();
        VoxelGrid removeGrid = GridWorldTestFactory.AddGrid(removeWorld, Vector3d.Zero, Vector3d.Zero);
        GridDiagnosticSession removeSession = null!;
        removeWorld.OnActiveGridRemoved += _ => removeSession.Dispose();
        removeSession = new GridDiagnosticSession(removeWorld);
        Assert.True(removeWorld.TryRemoveGrid(removeGrid.GridIndex));
        Assert.Equal(0, removeSession.GetDirtyChangesInto(changes));

        using GridWorld resetWorld = GridWorldTestFactory.CreateWorld();
        GridWorldTestFactory.AddGrid(resetWorld, Vector3d.Zero, Vector3d.Zero);
        GridDiagnosticSession resetSession = null!;
        resetWorld.OnReset += () => resetSession.Dispose();
        resetSession = new GridDiagnosticSession(resetWorld);
        resetWorld.Reset();
        Assert.Equal(0, resetSession.GetDirtyChangesInto(changes));
    }

    [Fact]
    public void Session_ShouldIgnoreCapturedObstacleEventAfterEarlierCallbackDisposesIt()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, new Vector3d(0, 0, 0), new Vector3d(0, 0, 0));
        Assert.True(grid.TryGetVoxel(new VoxelIndex(0, 0, 0), out Voxel voxel));
        GridDiagnosticSession session = null!;
        Action<ObstacleEventInfo> disposeHandler = _ => session.Dispose();
        GridObstacleManager.OnObstacleAdded += disposeHandler;
        session = new GridDiagnosticSession(world);
        SwiftList<GridDiagnosticChange> changes = new();

        try
        {
            Assert.True(grid.TryAddObstacle(voxel, world.AllocateObstacleToken()));
        }
        finally
        {
            GridObstacleManager.OnObstacleAdded -= disposeHandler;
        }

        Assert.Equal(0, session.GetDirtyChangesInto(changes));
        Assert.Empty(changes);
    }

    [Fact]
    public void Session_ShouldIgnoreCapturedSparseChangeAfterEarlierCallbackRemovesGrid()
    {
        using DiagnosticCaptureScope diagnostics = new();
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = AddSparseGrid(world);
        bool removed = false;
        world.OnActiveGridChange += eventInfo => removed = world.TryRemoveGrid(eventInfo.GridIndex);
        using GridDiagnosticSession session = new(world);
        SwiftList<GridDiagnosticChange> changes = new();

        Assert.True(grid.TryAddVoxel(new VoxelIndex(1, 0, 1), out _));

        Assert.True(removed);
        session.GetDirtyChangesInto(changes);
        GridDiagnosticChange change = Assert.Single(changes);
        Assert.Equal(GridDiagnosticChangeKind.GridRemoved, change.Kind);
        Assert.DoesNotContain(diagnostics.Messages, message => message.Message.Contains("change notification error"));
    }

    [Fact]
    public void Session_ShouldIgnoreEventsFromOtherWorlds()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid localGrid = GridWorldTestFactory.AddGrid(world, new Vector3d(0, 0, 0), new Vector3d(0, 0, 0));
        using GridDiagnosticSession session = new(world);
        using GridWorld otherWorld = GridWorldTestFactory.CreateWorld();
        VoxelGrid otherGrid = GridWorldTestFactory.AddGrid(otherWorld, new Vector3d(10, 0, 0), new Vector3d(10, 0, 0));
        Assert.True(otherGrid.TryGetVoxel(new VoxelIndex(0, 0, 0), out Voxel otherVoxel));
        SwiftList<GridDiagnosticChange> changes = new();

        ObstacleToken otherObstacle = otherWorld.AllocateObstacleToken();
        Assert.True(otherGrid.TryAddObstacle(otherVoxel, otherObstacle));
        Assert.True(otherGrid.TryRemoveObstacle(otherVoxel, otherObstacle));
        Assert.True(otherGrid.TryAddVoxelOccupant(otherVoxel, new TestOccupant(otherVoxel.WorldPosition)));

        Assert.Equal(0, session.GetDirtyChangesInto(changes));
        Assert.Empty(changes);
        Assert.True(localGrid.IsActive);
    }

    [Fact]
    public void Session_ShouldValidateConstructionCaptureBulkObstacleClearAndDisposeIdempotently()
    {
        Assert.Throws<ArgumentNullException>(() => new GridDiagnosticSession(null!));
        using GridWorld inactiveWorld = new();
        inactiveWorld.Dispose();
        Assert.Throws<InvalidOperationException>(() => new GridDiagnosticSession(inactiveWorld));

        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, new Vector3d(0, 0, 0), new Vector3d(0, 0, 0));
        Assert.True(grid.TryGetVoxel(new VoxelIndex(0, 0, 0), out Voxel voxel));
        using GridDiagnosticSession session = new(world);
        SwiftList<GridDiagnosticChange> changes = new();

        Assert.True(GridObstacleManager.TryAddObstacle(world, voxel.WorldIndex, world.AllocateObstacleToken()));
        grid.ClearObstacles(voxel);

        session.GetDirtyChangesInto(changes);
        Assert.Contains(changes, change =>
            change.Kind == GridDiagnosticChangeKind.ObstacleChanged
            && change.WorldIndex.Equals(voxel.WorldIndex));

        session.Dispose();
        session.Dispose();
    }

    [Fact]
    public void Session_Dispose_ShouldPreventFurtherDirtyCaptures()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, new Vector3d(0, 0, 0), new Vector3d(0, 0, 0));
        Assert.True(grid.TryGetVoxel(new VoxelIndex(0, 0, 0), out Voxel voxel));
        GridDiagnosticSession session = new(world);
        SwiftList<GridDiagnosticChange> changes = new();

        session.Dispose();
        Assert.True(grid.TryAddObstacle(voxel, world.AllocateObstacleToken()));

        Assert.Equal(0, session.GetDirtyChangesInto(changes));
        Assert.Empty(changes);
    }

    private static VoxelGrid AddSparseGrid(GridWorld world)
    {
        GridConfiguration configuration = new(
            new Vector3d(0, 0, 0),
            new Vector3d(2, 0, 2),
            topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.One),
            layout: new GridLayout(GridStorageKind.Sparse));

        Assert.True(world.TryAddGrid(configuration, new[] { new VoxelIndex(0, 0, 0) }, out ushort gridIndex));
        return world.ActiveGrids[gridIndex];
    }

    private static void AssertGridChange(
        GridDiagnosticChange change,
        VoxelGrid grid,
        GridDiagnosticChangeKind expectedKind) =>
        AssertGridChange(
            change,
            grid.World!.SpawnToken,
            grid.GridIndex,
            grid.SpawnToken,
            grid.BoundsMin,
            grid.BoundsMax,
            expectedKind);

    private static void AssertGridChange(
        GridDiagnosticChange change,
        long expectedWorldSpawnToken,
        ushort expectedGridIndex,
        long expectedGridSpawnToken,
        Vector3d expectedBoundsMin,
        Vector3d expectedBoundsMax,
        GridDiagnosticChangeKind expectedKind)
    {
        Assert.True((change.Kind & expectedKind) != 0);
        Assert.Equal(expectedWorldSpawnToken, change.WorldSpawnToken);
        Assert.Equal(expectedGridIndex, change.GridIndex);
        Assert.Equal(expectedGridSpawnToken, change.GridSpawnToken);
        Assert.Equal(default, change.WorldIndex);
        Assert.Equal(expectedBoundsMin, change.BoundsMin);
        Assert.Equal(expectedBoundsMax, change.BoundsMax);
    }

    private static void AssertAddressRangeChange(
        GridDiagnosticChange change,
        VoxelGrid grid,
        VoxelIndex expectedIndex,
        Vector3d expectedCenter)
    {
        Assert.True((change.Kind & GridDiagnosticChangeKind.SparseAddressChanged) != 0);
        Assert.Equal(grid.World!.SpawnToken, change.WorldSpawnToken);
        Assert.Equal(grid.GridIndex, change.GridIndex);
        Assert.Equal(grid.SpawnToken, change.GridSpawnToken);
        Assert.Equal(expectedIndex, change.VoxelIndex);
        Assert.Equal(default, change.WorldIndex);
        Assert.True(change.BoundsMin.X < expectedCenter.X);
        Assert.True(change.BoundsMin.Y < expectedCenter.Y);
        Assert.True(change.BoundsMin.Z < expectedCenter.Z);
        Assert.True(change.BoundsMax.X > expectedCenter.X);
        Assert.True(change.BoundsMax.Y > expectedCenter.Y);
        Assert.True(change.BoundsMax.Z > expectedCenter.Z);
    }
}
