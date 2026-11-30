using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public class ManagerCoverageTests : IDisposable
{
    private readonly GridWorld _world;

    public ManagerCoverageTests()
    {
        _world = GridWorldTestFactory.CreateWorld();
    }

    public void Dispose()
    {
        _world.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void ObstacleManager_ShouldSupportPositionAndGlobalIndexOverloads()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(3, 0, 3)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Vector3d position = new(1, 0, 1);
        ObstacleToken firstToken = _world.AllocateObstacleToken();
        ObstacleToken secondToken = _world.AllocateObstacleToken();

        Assert.True(grid.TryGetVoxel(position, out Voxel voxel));
        Assert.True(grid.TryAddObstacle(position, firstToken));
        Assert.True(GridObstacleManager.TryAddObstacle(_world, voxel.WorldIndex, secondToken));
        Assert.Equal(2, voxel.ObstacleCount);

        Assert.True(grid.TryRemoveObstacle(position, firstToken));
        Assert.True(GridObstacleManager.TryRemoveObstacle(_world, voxel.WorldIndex, secondToken));
        Assert.False(voxel.IsBlocked);
        Assert.False(grid.TryRemoveObstacle(position, firstToken));
    }

    [Fact]
    public void ObstacleManager_ShouldSupportVector2dPositionOverloads()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(3, 2, 3)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Vector2d position = new(1, 1);
        ObstacleToken defaultLayerToken = _world.AllocateObstacleToken();
        ObstacleToken explicitLayerToken = _world.AllocateObstacleToken();

        Assert.True(grid.TryGetVoxel(position, out Voxel defaultLayerVoxel));
        Assert.True(grid.TryGetVoxel(position, (Fixed64)2, out Voxel explicitLayerVoxel));
        Assert.NotEqual(defaultLayerVoxel.WorldIndex, explicitLayerVoxel.WorldIndex);

        Assert.True(grid.TryAddObstacle(position, defaultLayerToken));
        Assert.True(grid.TryAddObstacle(position, (Fixed64)2, explicitLayerToken));

        Assert.True(defaultLayerVoxel.IsBlocked);
        Assert.True(explicitLayerVoxel.IsBlocked);
        Assert.Equal(1, defaultLayerVoxel.ObstacleCount);
        Assert.Equal(1, explicitLayerVoxel.ObstacleCount);

        Assert.True(grid.TryRemoveObstacle(position, defaultLayerToken));
        Assert.True(grid.TryRemoveObstacle(position, (Fixed64)2, explicitLayerToken));

        Assert.False(defaultLayerVoxel.IsBlocked);
        Assert.False(explicitLayerVoxel.IsBlocked);
        Assert.False(grid.TryAddObstacle(new Vector2d(99, 99), defaultLayerToken));
        Assert.False(grid.TryRemoveObstacle(position, (Fixed64)2, explicitLayerToken));
    }

    [Fact]
    public void OccupantManagerAndScanManager_ShouldSupportWrapperOverloads()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(4, 0, 4)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        TestOccupant occupant = new(new Vector3d(2, 0, 2), 7);

        Assert.True(GridOccupantManager.TryRegister(_world, occupant));
        Assert.True(grid.TryGetVoxel(occupant.Position, out Voxel voxel));
        Assert.True(GridOccupantManager.TryGetOccupancyTicket(_world, occupant, voxel.WorldIndex, out OccupantTicket ticket));
        Assert.True(GridScanManager.TryGetVoxelOccupant(_world, voxel.WorldIndex, ticket, out IVoxelOccupant registeredOccupant));
        Assert.Same(occupant, registeredOccupant);
        Assert.Single(GridScanManager.GetOccupants(_world, voxel.WorldIndex));
        Assert.Single(GridScanManager.GetVoxelOccupantsByType<TestOccupant>(_world, voxel.WorldIndex));
        Assert.Single(grid.GetVoxelOccupantsByType<TestOccupant>(voxel.Index));
        Assert.Single(grid.GetConditionalOccupants(voxel.Index, groupCondition: groupId => groupId == 7));
        Assert.True(grid.TryGetScanCell(voxel.Index, out ScanCell scanCell));
        Assert.True(scanCell.IsOccupied);

        TestOccupant secondOccupant = new(occupant.Position, 8);

        Assert.True(grid.TryAddVoxelOccupant(voxel.Index, secondOccupant));
        Assert.True(GridOccupantManager.TryRemoveVoxelOccupant(_world, voxel.WorldIndex, occupant));
        Assert.True(grid.TryRemoveVoxelOccupant(voxel.Index, secondOccupant));
        Assert.False(scanCell.IsOccupied);
    }

    [Fact]
    public void OccupantManagerAndScanRadius_ShouldSupportHexCoverageTicketsAndExactDistance()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
            new Fixed64(2),
            Fixed64.One,
            HexOrientation.PointyTop);
        GridConfiguration configuration = CreateHexConfiguration(metrics, new VoxelIndex(2, 0, 0), scanCellSize: 4);

        Assert.True(_world.TryAddGrid(configuration, out ushort gridIndex));

        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Vector3d scanCenter = grid.BoundsMin;
        TestOccupant insideRadius = new(
            grid.BoundsMin + HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(1, 0, 0), metrics),
            6);
        TestOccupant outsideRadiusSameScanCell = new(
            grid.BoundsMin + HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(2, 0, 0), metrics),
            6);

        Assert.True(GridOccupantManager.TryRegister(_world, insideRadius));
        Assert.True(GridOccupantManager.TryRegister(_world, outsideRadiusSameScanCell));
        Assert.True(grid.TryGetVoxel(insideRadius.Position, out Voxel insideVoxel));
        Assert.True(GridOccupantManager.TryGetOccupancyTicket(
            _world,
            insideRadius,
            insideVoxel.WorldIndex,
            out OccupantTicket ticket));
        Assert.True(GridScanManager.TryGetVoxelOccupant(
            _world,
            insideVoxel.WorldIndex,
            ticket,
            out IVoxelOccupant ticketOccupant));

        IVoxelOccupant[] results = GridScanManager.ScanRadius(
                _world,
                scanCenter,
                new Fixed64(4),
                groupCondition: groupId => groupId == 6)
            .ToArray();

        Assert.Same(insideRadius, ticketOccupant);
        Assert.Contains(insideRadius, results);
        Assert.DoesNotContain(outsideRadiusSameScanCell, results);

        Assert.True(GridOccupantManager.TryDeregister(_world, insideRadius));
        Assert.False(GridOccupantManager.TryGetOccupancyTicket(_world, insideRadius, insideVoxel.WorldIndex, out _));
    }

    [Fact]
    public void SparseGrid_ShouldRejectMissingOccupantRegistrationAndScanConfiguredCellsOnly()
    {
        GridConfiguration config = CreateSparseConfig(
            new Vector3d(0, 0, 0),
            new Vector3d(4, 0, 4),
            scanCellSize: 2);
        VoxelIndex[] configuredVoxels =
        {
            new(1, 0, 1),
            new(4, 0, 4),
        };

        Assert.True(_world.TryAddGrid(config, configuredVoxels, out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        TestOccupant missingOccupant = new(new Vector3d(2, 0, 2), 1);
        TestOccupant configuredOccupant = new(new Vector3d(1, 0, 1), 2);

        Assert.False(GridOccupantManager.TryRegister(_world, missingOccupant));
        Assert.True(GridOccupantManager.TryRegister(_world, configuredOccupant));
        Assert.True(grid.TryGetVoxel(configuredOccupant.Position, out Voxel configuredVoxel));
        Assert.True(GridOccupantManager.TryGetOccupancyTicket(
            _world,
            configuredOccupant,
            configuredVoxel.WorldIndex,
            out _));

        IVoxelOccupant[] results = GridScanManager.ScanRadius(
            _world,
            new Vector3d(2, 0, 2),
            (Fixed64)4)
            .ToArray();

        Assert.Single(results);
        Assert.Same(configuredOccupant, results[0]);
        Assert.Empty(GridOccupantManager.GetOccupiedIndices(_world, missingOccupant));
    }

    [Fact]
    public void SparseHexGrid_ShouldRejectMissingOccupantRegistrationAndScanConfiguredCellsOnly()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
            new Fixed64(2),
            Fixed64.One,
            HexOrientation.PointyTop);
        GridConfiguration config = CreateSparseHexConfiguration(metrics, new VoxelIndex(2, 0, 0), scanCellSize: 4);
        VoxelIndex insideIndex = new(1, 0, 0);
        VoxelIndex outsideIndex = new(2, 0, 0);

        Assert.True(_world.TryAddGrid(config, new[] { insideIndex, outsideIndex }, out ushort gridIndex));

        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        TestOccupant missingOccupant = new(grid.BoundsMin, 5);
        TestOccupant insideRadius = new(
            grid.BoundsMin + HexCoordinateUtility.AxialToWorldOffset(insideIndex, metrics),
            6);
        TestOccupant outsideRadiusSameScanCell = new(
            grid.BoundsMin + HexCoordinateUtility.AxialToWorldOffset(outsideIndex, metrics),
            6);

        Assert.False(GridOccupantManager.TryRegister(_world, missingOccupant));
        Assert.True(GridOccupantManager.TryRegister(_world, insideRadius));
        Assert.True(GridOccupantManager.TryRegister(_world, outsideRadiusSameScanCell));
        Assert.True(grid.TryGetVoxel(insideRadius.Position, out Voxel insideVoxel));
        Assert.True(GridOccupantManager.TryGetOccupancyTicket(
            _world,
            insideRadius,
            insideVoxel.WorldIndex,
            out OccupantTicket ticket));
        Assert.True(GridScanManager.TryGetVoxelOccupant(
            _world,
            insideVoxel.WorldIndex,
            ticket,
            out IVoxelOccupant ticketOccupant));

        IVoxelOccupant[] results = GridScanManager.ScanRadius(
                _world,
                grid.BoundsMin,
                new Fixed64(4),
                groupCondition: groupId => groupId == 6)
            .ToArray();

        Assert.Same(insideRadius, ticketOccupant);
        Assert.Contains(insideRadius, results);
        Assert.DoesNotContain(outsideRadiusSameScanCell, results);
        Assert.Empty(GridOccupantManager.GetOccupiedIndices(_world, missingOccupant));

        Assert.True(GridOccupantManager.TryDeregister(_world, insideRadius));
        Assert.False(GridOccupantManager.TryGetOccupancyTicket(_world, insideRadius, insideVoxel.WorldIndex, out _));
    }

    [Fact]
    public void ScanManager_ShouldSupportOccupantConditionWithoutGroupFilter()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(4, 0, 4)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Vector3d position = new(2, 0, 2);
        TestOccupant targetOccupant = new(position, 1);
        TestOccupant otherOccupant = new(position, 2);

        Assert.True(grid.TryAddVoxelOccupant(targetOccupant));
        Assert.True(grid.TryAddVoxelOccupant(otherOccupant));
        Assert.True(grid.TryGetVoxel(position, out Voxel voxel));

        IVoxelOccupant[] byGlobalIndex = GridScanManager.GetConditionalOccupants(_world,
            voxel.WorldIndex,
            occupantCondition: occupant => ReferenceEquals(occupant, targetOccupant))
            .ToArray();
        IVoxelOccupant[] byVoxelIndex = grid.GetConditionalOccupants(
            voxel.Index,
            occupantCondition: occupant => ReferenceEquals(occupant, targetOccupant))
            .ToArray();
        IVoxelOccupant[] byVoxel = grid.GetConditionalOccupants(
            voxel,
            occupantCondition: occupant => ReferenceEquals(occupant, targetOccupant))
            .ToArray();

        Assert.Single(byGlobalIndex);
        Assert.Single(byVoxelIndex);
        Assert.Single(byVoxel);
        Assert.Same(targetOccupant, byGlobalIndex[0]);
        Assert.Same(targetOccupant, byVoxelIndex[0]);
        Assert.Same(targetOccupant, byVoxel[0]);
    }

    [Fact]
    public void ScanManager_ShouldSupportGroupConditionWithoutOccupantFilter()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(4, 0, 4)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Vector3d position = new(2, 0, 2);
        TestOccupant firstOccupant = new(position, 1);
        TestOccupant secondOccupant = new(position, 2);

        Assert.True(grid.TryAddVoxelOccupant(firstOccupant));
        Assert.True(grid.TryAddVoxelOccupant(secondOccupant));
        Assert.True(grid.TryGetVoxel(position, out Voxel voxel));

        IVoxelOccupant[] groupMatches = GridScanManager.GetConditionalOccupants(_world,
            voxel.WorldIndex,
            groupCondition: groupId => groupId == 2)
            .ToArray();

        Assert.Single(groupMatches);
        Assert.Same(secondOccupant, groupMatches[0]);
    }

    [Fact]
    public void ScanManager_TryGetVoxelOccupant_ShouldReturnFalseForInvalidIndices()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(4, 0, 4)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];

        WorldVoxelIndex missingGridIndex = new(int.MaxValue, ushort.MaxValue, 0, new VoxelIndex(0, 0, 0));

        Assert.False(GridScanManager.TryGetVoxelOccupant(_world, missingGridIndex, default, out IVoxelOccupant missingGlobalOccupant));
        Assert.Null(missingGlobalOccupant);

        Assert.False(grid.TryGetVoxelOccupant(new VoxelIndex(-1, 0, 0), default, out IVoxelOccupant missingLocalOccupant));
        Assert.Null(missingLocalOccupant);
    }

    [Fact]
    public void ManagerNotifications_ShouldSwallowSubscriberExceptions()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(3, 0, 3)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Vector3d position = new(1, 0, 1);
        ObstacleToken obstacleToken = _world.AllocateObstacleToken();
        ObstacleToken secondObstacleToken = _world.AllocateObstacleToken();
        TestOccupant occupant = new(position);
        int obstacleManagerAddedNotifications = 0;
        int obstacleManagerRemovedNotifications = 0;
        int obstacleManagerClearedNotifications = 0;
        int obstacleVoxelAddedNotifications = 0;
        int obstacleVoxelRemovedNotifications = 0;
        int obstacleVoxelClearedNotifications = 0;
        int occupantManagerAddedNotifications = 0;
        int occupantManagerRemovedNotifications = 0;
        int occupantVoxelAddedNotifications = 0;
        int occupantVoxelRemovedNotifications = 0;
        Action<ObstacleEventInfo> throwingObstacleAddedHandler = (_) => throw new InvalidOperationException("obstacle add event");
        Action<ObstacleEventInfo> recordingObstacleAddedHandler = (_) => obstacleManagerAddedNotifications++;
        Action<ObstacleEventInfo> throwingObstacleRemovedHandler = (_) => throw new InvalidOperationException("obstacle remove event");
        Action<ObstacleEventInfo> recordingObstacleRemovedHandler = (_) => obstacleManagerRemovedNotifications++;
        Action<ObstacleClearEventInfo> throwingObstacleClearHandler = (_) => throw new InvalidOperationException("obstacle clear event");
        Action<ObstacleClearEventInfo> recordingObstacleClearHandler = (_) => obstacleManagerClearedNotifications++;
        Action<OccupantEventInfo> throwingOccupantAddedHandler = (_) => throw new InvalidOperationException("occupant add event");
        Action<OccupantEventInfo> recordingOccupantAddedHandler = (_) => occupantManagerAddedNotifications++;
        Action<OccupantEventInfo> throwingOccupantRemovedHandler = (_) => throw new InvalidOperationException("occupant remove event");
        Action<OccupantEventInfo> recordingOccupantRemovedHandler = (_) => occupantManagerRemovedNotifications++;
        Action<ObstacleEventInfo> throwingVoxelObstacleAddedHandler = (_) => throw new InvalidOperationException("voxel obstacle add event");
        Action<ObstacleEventInfo> recordingVoxelObstacleAddedHandler = (_) => obstacleVoxelAddedNotifications++;
        Action<ObstacleEventInfo> throwingVoxelObstacleRemovedHandler = (_) => throw new InvalidOperationException("voxel obstacle remove event");
        Action<ObstacleEventInfo> recordingVoxelObstacleRemovedHandler = (_) => obstacleVoxelRemovedNotifications++;
        Action<ObstacleClearEventInfo> throwingVoxelObstacleClearHandler = (_) => throw new InvalidOperationException("voxel obstacle clear event");
        Action<ObstacleClearEventInfo> recordingVoxelObstacleClearHandler = (_) => obstacleVoxelClearedNotifications++;
        Action<OccupantEventInfo> throwingVoxelOccupantAddedHandler = (_) => throw new InvalidOperationException("voxel occupant add event");
        Action<OccupantEventInfo> recordingVoxelOccupantAddedHandler = (_) => occupantVoxelAddedNotifications++;
        Action<OccupantEventInfo> throwingVoxelOccupantRemovedHandler = (_) => throw new InvalidOperationException("voxel occupant remove event");
        Action<OccupantEventInfo> recordingVoxelOccupantRemovedHandler = (_) => occupantVoxelRemovedNotifications++;

        Assert.True(grid.TryGetVoxel(position, out Voxel voxel));

        try
        {
            GridObstacleManager.OnObstacleAdded += throwingObstacleAddedHandler;
            GridObstacleManager.OnObstacleAdded += recordingObstacleAddedHandler;
            GridObstacleManager.OnObstacleRemoved += throwingObstacleRemovedHandler;
            GridObstacleManager.OnObstacleRemoved += recordingObstacleRemovedHandler;
            GridObstacleManager.OnObstaclesCleared += throwingObstacleClearHandler;
            GridObstacleManager.OnObstaclesCleared += recordingObstacleClearHandler;
            voxel.OnObstacleAdded += throwingVoxelObstacleAddedHandler;
            voxel.OnObstacleAdded += recordingVoxelObstacleAddedHandler;
            voxel.OnObstacleRemoved += throwingVoxelObstacleRemovedHandler;
            voxel.OnObstacleRemoved += recordingVoxelObstacleRemovedHandler;
            voxel.OnObstaclesCleared += throwingVoxelObstacleClearHandler;
            voxel.OnObstaclesCleared += recordingVoxelObstacleClearHandler;

            Assert.True(grid.TryAddObstacle(voxel, obstacleToken));
            grid.ClearObstacles(voxel);
            Assert.True(grid.TryAddObstacle(voxel, secondObstacleToken));
            Assert.True(grid.TryRemoveObstacle(voxel, secondObstacleToken));

            GridOccupantManager.OnOccupantAdded += throwingOccupantAddedHandler;
            GridOccupantManager.OnOccupantAdded += recordingOccupantAddedHandler;
            GridOccupantManager.OnOccupantRemoved += throwingOccupantRemovedHandler;
            GridOccupantManager.OnOccupantRemoved += recordingOccupantRemovedHandler;
            voxel.OnOccupantAdded += throwingVoxelOccupantAddedHandler;
            voxel.OnOccupantAdded += recordingVoxelOccupantAddedHandler;
            voxel.OnOccupantRemoved += throwingVoxelOccupantRemovedHandler;
            voxel.OnOccupantRemoved += recordingVoxelOccupantRemovedHandler;

            Assert.True(grid.TryAddVoxelOccupant(voxel, occupant));
            Assert.True(grid.TryRemoveVoxelOccupant(voxel, occupant));
        }
        finally
        {
            GridObstacleManager.OnObstacleAdded -= throwingObstacleAddedHandler;
            GridObstacleManager.OnObstacleAdded -= recordingObstacleAddedHandler;
            GridObstacleManager.OnObstacleRemoved -= throwingObstacleRemovedHandler;
            GridObstacleManager.OnObstacleRemoved -= recordingObstacleRemovedHandler;
            GridObstacleManager.OnObstaclesCleared -= throwingObstacleClearHandler;
            GridObstacleManager.OnObstaclesCleared -= recordingObstacleClearHandler;
            GridOccupantManager.OnOccupantAdded -= throwingOccupantAddedHandler;
            GridOccupantManager.OnOccupantAdded -= recordingOccupantAddedHandler;
            GridOccupantManager.OnOccupantRemoved -= throwingOccupantRemovedHandler;
            GridOccupantManager.OnOccupantRemoved -= recordingOccupantRemovedHandler;
            voxel.OnObstacleAdded -= throwingVoxelObstacleAddedHandler;
            voxel.OnObstacleAdded -= recordingVoxelObstacleAddedHandler;
            voxel.OnObstacleRemoved -= throwingVoxelObstacleRemovedHandler;
            voxel.OnObstacleRemoved -= recordingVoxelObstacleRemovedHandler;
            voxel.OnObstaclesCleared -= throwingVoxelObstacleClearHandler;
            voxel.OnObstaclesCleared -= recordingVoxelObstacleClearHandler;
            voxel.OnOccupantAdded -= throwingVoxelOccupantAddedHandler;
            voxel.OnOccupantAdded -= recordingVoxelOccupantAddedHandler;
            voxel.OnOccupantRemoved -= throwingVoxelOccupantRemovedHandler;
            voxel.OnOccupantRemoved -= recordingVoxelOccupantRemovedHandler;
        }

        Assert.Equal(2, obstacleManagerAddedNotifications);
        Assert.Equal(1, obstacleManagerRemovedNotifications);
        Assert.Equal(1, obstacleManagerClearedNotifications);
        Assert.Equal(2, obstacleVoxelAddedNotifications);
        Assert.Equal(1, obstacleVoxelRemovedNotifications);
        Assert.Equal(1, obstacleVoxelClearedNotifications);
        Assert.Equal(1, occupantManagerAddedNotifications);
        Assert.Equal(1, occupantManagerRemovedNotifications);
        Assert.Equal(1, occupantVoxelAddedNotifications);
        Assert.Equal(1, occupantVoxelRemovedNotifications);
    }

    [Fact]
    public void SplitManagerNotifications_ShouldExposeStrongPayloads()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(3, 0, 3)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Vector3d position = new(1, 0, 1);
        ObstacleToken firstToken = _world.AllocateObstacleToken();
        ObstacleToken secondToken = _world.AllocateObstacleToken();
        TestOccupant occupant = new(position, 9);

        Assert.True(grid.TryGetVoxel(position, out Voxel voxel));

        ObstacleEventInfo addedObstacle = default;
        ObstacleClearEventInfo clearedObstacle = default;
        OccupantEventInfo addedOccupant = default;
        OccupantEventInfo removedOccupant = default;

        void HandleObstacleAdded(ObstacleEventInfo eventInfo) => addedObstacle = eventInfo;
        void HandleObstaclesCleared(ObstacleClearEventInfo eventInfo) => clearedObstacle = eventInfo;
        void HandleOccupantAdded(OccupantEventInfo eventInfo) => addedOccupant = eventInfo;
        void HandleOccupantRemoved(OccupantEventInfo eventInfo) => removedOccupant = eventInfo;

        GridObstacleManager.OnObstacleAdded += HandleObstacleAdded;
        GridObstacleManager.OnObstaclesCleared += HandleObstaclesCleared;
        GridOccupantManager.OnOccupantAdded += HandleOccupantAdded;
        GridOccupantManager.OnOccupantRemoved += HandleOccupantRemoved;

        try
        {
            Assert.True(grid.TryAddObstacle(voxel, firstToken));
            Assert.True(grid.TryAddObstacle(voxel, secondToken));
            grid.ClearObstacles(voxel);

            Assert.True(grid.TryAddVoxelOccupant(voxel, occupant));
            Assert.True(grid.TryRemoveVoxelOccupant(voxel, occupant));
        }
        finally
        {
            GridObstacleManager.OnObstacleAdded -= HandleObstacleAdded;
            GridObstacleManager.OnObstaclesCleared -= HandleObstaclesCleared;
            GridOccupantManager.OnOccupantAdded -= HandleOccupantAdded;
            GridOccupantManager.OnOccupantRemoved -= HandleOccupantRemoved;
        }

        Assert.Equal(voxel.WorldIndex, addedObstacle.VoxelIndex);
        Assert.Equal(secondToken, addedObstacle.ObstacleToken);
        Assert.Equal(2, addedObstacle.ObstacleCount);
        Assert.True(addedObstacle.GridVersion >= 1);

        Assert.Equal(voxel.WorldIndex, clearedObstacle.VoxelIndex);
        Assert.Equal(2, clearedObstacle.ClearedObstacleCount);
        Assert.True(clearedObstacle.GridVersion >= addedObstacle.GridVersion);

        Assert.Equal(voxel.WorldIndex, addedOccupant.VoxelIndex);
        Assert.Same(occupant, addedOccupant.Occupant);
        Assert.Equal(1, addedOccupant.OccupantCount);
        Assert.True(addedOccupant.Ticket.IsValid);

        Assert.Equal(voxel.WorldIndex, removedOccupant.VoxelIndex);
        Assert.Same(occupant, removedOccupant.Occupant);
        Assert.Equal(addedOccupant.Ticket, removedOccupant.Ticket);
        Assert.Equal(0, removedOccupant.OccupantCount);
    }

    [Fact]
    public void GridOccupantManager_ShouldRejectNullOrDuplicateOccupants()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(3, 0, 3)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        TestOccupant occupant = new(new Vector3d(1, 0, 1));

        Assert.True(grid.TryGetVoxel(occupant.Position, out Voxel voxel));
        Assert.False(grid.TryAddVoxelOccupant((IVoxelOccupant)null));
        Assert.False(grid.TryAddVoxelOccupant(voxel, (IVoxelOccupant)null));
        Assert.True(grid.TryAddVoxelOccupant(occupant));
        Assert.False(GridOccupantManager.TryAddVoxelOccupant(_world, GridOccupantManager.GetOccupiedIndices(_world, occupant).Single(), occupant));
        Assert.False(grid.TryRemoveVoxelOccupant((IVoxelOccupant)null));
        Assert.False(grid.TryRemoveVoxelOccupant(voxel, (IVoxelOccupant)null));
        Assert.True(GridOccupantManager.TryDeregister(_world, occupant));
    }

    [Fact]
    public void GridOccupantManager_ShouldDeregisterTrackedOccupants_WhenPositionChanges()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(4, 0, 4)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        TestOccupant occupant = new(new Vector3d(2, 0, 2), 6);

        Assert.True(GridOccupantManager.TryRegister(_world, occupant));
        Assert.True(grid.TryGetVoxel(new Vector3d(2, 0, 2), out Voxel voxel));
        Assert.True(GridOccupantManager.TryGetOccupancyTicket(_world, occupant, voxel.WorldIndex, out OccupantTicket ticket));

        occupant.Position = new Vector3d(99, 0, 99);

        Assert.True(GridOccupantManager.TryDeregister(_world, occupant));
        Assert.Empty(GridOccupantManager.GetOccupiedIndices(_world, occupant));
        Assert.False(grid.TryGetVoxelOccupant(voxel, ticket, out _));
    }

    [Fact]
    public void GridObstacleManager_ShouldReturnFalseForInvalidOrNonBlockableRequests()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(3, 0, 3)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Vector3d position = new(1, 0, 1);
        ObstacleToken validToken = _world.AllocateObstacleToken();
        ObstacleToken missingToken = _world.AllocateObstacleToken();
        WorldVoxelIndex missingIndex = new(int.MaxValue, ushort.MaxValue, 0, new VoxelIndex(0, 0, 0));
        TestOccupant occupant = new(position);

        Assert.True(grid.TryGetVoxel(position, out Voxel occupiedVoxel));
        Assert.True(grid.TryGetVoxel(new Vector3d(0, 0, 0), out Voxel emptyVoxel));

        Assert.False(GridObstacleManager.TryAddObstacle(_world, missingIndex, validToken));
        Assert.False(grid.TryAddObstacle(emptyVoxel, default));
        Assert.False(grid.TryAddObstacle(new Vector3d(99, 0, 99), validToken));
        Assert.False(grid.TryRemoveObstacle(new Vector3d(99, 0, 99), validToken));
        Assert.False(grid.TryRemoveObstacle(emptyVoxel, validToken));

        Assert.True(grid.TryAddVoxelOccupant(occupiedVoxel, occupant));
        Assert.False(grid.TryAddObstacle(occupiedVoxel, validToken));
        Assert.True(grid.TryRemoveVoxelOccupant(occupiedVoxel, occupant));

        Assert.True(grid.TryAddObstacle(occupiedVoxel, validToken));
        Assert.False(grid.TryRemoveObstacle(occupiedVoxel, default));
        Assert.False(grid.TryRemoveObstacle(occupiedVoxel, missingToken));

        int obstacleCountBeforeNoOpClear = grid.ObstacleCount;
        grid.ClearObstacles(emptyVoxel);

        Assert.Equal(obstacleCountBeforeNoOpClear, grid.ObstacleCount);
        Assert.True(grid.TryRemoveObstacle(occupiedVoxel, validToken));
    }

    [Fact]
    public void DetachedGridReference_ShouldNotMutateVoxelOwnedByAnotherWorld()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, Vector3d.Zero),
            out ushort activeGridIndex));
        VoxelGrid activeGrid = _world.ActiveGrids[activeGridIndex];
        Assert.True(activeGrid.TryGetVoxel(Vector3d.Zero, out Voxel activeVoxel));
        ObstacleToken token = _world.AllocateObstacleToken();
        Assert.True(activeGrid.TryAddObstacle(activeVoxel, token));

        using GridWorld detachedWorld = GridWorldTestFactory.CreateWorld();
        Assert.True(detachedWorld.TryAddGrid(
            new GridConfiguration(new Vector3d(10, 0, 0), new Vector3d(10, 0, 0)),
            out ushort detachedIndex));
        VoxelGrid detachedGrid = detachedWorld.ActiveGrids[detachedIndex];
        Assert.True(detachedWorld.TryRemoveGrid(detachedIndex));

        Assert.False(detachedGrid.TryAddObstacle(activeVoxel, token));
        Assert.False(detachedGrid.TryRemoveObstacle(activeVoxel, token));
        detachedGrid.ClearObstacles(activeVoxel);

        Assert.True(activeVoxel.IsBlocked);
        Assert.Equal(1, activeVoxel.ObstacleCount);
        Assert.Equal(1, activeGrid.ObstacleCount);
    }

    [Fact]
    public void ExactObstacleDelivery_ShouldNotNotifyAStaleTargetVoxel()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(1, 0, 0)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Assert.True(grid.TryGetVoxel(Vector3d.Zero, out Voxel target));
        Assert.True(grid.TryGetVoxel(new Vector3d(1, 0, 0), out Voxel actual));
        ObstacleToken token = _world.AllocateObstacleToken();
        int globalAdded = 0;
        int globalRemoved = 0;
        int targetAdded = 0;
        int targetRemoved = 0;
        void HandleGlobalAdded(ObstacleEventInfo _) => globalAdded++;
        void HandleGlobalRemoved(ObstacleEventInfo _) => globalRemoved++;
        void HandleTargetAdded(ObstacleEventInfo _) => targetAdded++;
        void HandleTargetRemoved(ObstacleEventInfo _) => targetRemoved++;
        var eventInfo = new ObstacleEventInfo(actual.WorldIndex, token, 1, grid.Version);

        GridObstacleManager.OnObstacleAdded += HandleGlobalAdded;
        GridObstacleManager.OnObstacleRemoved += HandleGlobalRemoved;
        target.OnObstacleAdded += HandleTargetAdded;
        target.OnObstacleRemoved += HandleTargetRemoved;
        try
        {
            GridChangePublication publication = default;
            GridObstacleManager.NotifyCommittedExact(_world, new GridCommittedChange(
                default,
                GridExactChangeKind.ObstacleAdded,
                eventInfo,
                target), ref publication);
            publication.ThrowIfFailed();
            GridObstacleManager.NotifyCommittedExact(_world, new GridCommittedChange(
                default,
                GridExactChangeKind.ObstacleRemoved,
                eventInfo,
                target), ref publication);
            publication.ThrowIfFailed();
        }
        finally
        {
            GridObstacleManager.OnObstacleAdded -= HandleGlobalAdded;
            GridObstacleManager.OnObstacleRemoved -= HandleGlobalRemoved;
            target.OnObstacleAdded -= HandleTargetAdded;
            target.OnObstacleRemoved -= HandleTargetRemoved;
        }

        Assert.Equal(1, globalAdded);
        Assert.Equal(1, globalRemoved);
        Assert.Equal(0, targetAdded);
        Assert.Equal(0, targetRemoved);
    }

    [Fact]
    public void GridObstacleManager_ShouldRecheckCapacityAfterWaitingForObstacleLock()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, Vector3d.Zero),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Assert.True(grid.TryGetVoxel(Vector3d.Zero, out Voxel voxel));

        for (int i = 0; i < GridObstacleManager.MaxObstacleCount - 1; i++)
            Assert.True(grid.TryAddObstacle(voxel, _world.AllocateObstacleToken()));

        ObstacleToken finalToken = _world.AllocateObstacleToken();
        ObstacleToken racingToken = _world.AllocateObstacleToken();
        bool racingAddResult = true;
        Thread racingThread = new(() =>
        {
            racingAddResult = grid.TryAddObstacle(voxel, racingToken);
        });

        bool waitingForLock;
        bool finalAddResult = false;
        Monitor.Enter(grid.ObstacleSyncRoot);
        try
        {
            racingThread.Start();
            waitingForLock = SpinWait.SpinUntil(
                () => (racingThread.ThreadState & ThreadState.WaitSleepJoin) != 0,
                TimeSpan.FromSeconds(5));

            if (waitingForLock)
                finalAddResult = grid.TryAddObstacle(voxel, finalToken);
        }
        finally
        {
            Monitor.Exit(grid.ObstacleSyncRoot);
        }

        Assert.True(racingThread.Join(TimeSpan.FromSeconds(5)));
        Assert.True(waitingForLock);
        Assert.True(finalAddResult);
        Assert.False(racingAddResult);
        Assert.Equal(GridObstacleManager.MaxObstacleCount, voxel.ObstacleCount);
        Assert.Equal(GridObstacleManager.MaxObstacleCount, grid.ObstacleCount);
    }

    [Fact]
    public void DiagnosticsEnabled_ShouldLogObstacleAndOccupantGuardPaths()
    {
        using DiagnosticCaptureScope diagnostics = new();

        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(3, 0, 3)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Vector3d position = new(1, 0, 1);
        ObstacleToken token = _world.AllocateObstacleToken();
        TestOccupant occupant = new(position, 1);
        TestOccupant staleOccupant = new(position, 2);
        Guid sharedId = Guid.NewGuid();
        SharedIdOccupant primaryOccupant = new(sharedId, position, 3);
        SharedIdOccupant collidingOccupant = new(sharedId, position, 4);

        Assert.True(grid.TryGetVoxel(position, out Voxel voxel));
        Assert.False(grid.TryRemoveObstacle(voxel, token));

        Assert.True(grid.TryAddVoxelOccupant(voxel, occupant));
        WorldVoxelIndex occupiedIndex = GridOccupantManager.GetOccupiedIndices(_world, occupant).Single();
        Assert.False(GridOccupantManager.TryAddVoxelOccupant(_world, occupiedIndex, occupant));
        Assert.True(grid.TryRemoveVoxelOccupant(voxel, occupant));

        Assert.False(grid.TryRemoveVoxelOccupant(voxel, staleOccupant));

        Assert.True(grid.TryAddVoxelOccupant(voxel, primaryOccupant));
        Assert.False(grid.TryAddVoxelOccupant(voxel, collidingOccupant));

        Assert.Contains(diagnostics.Messages, message => message.Message.Contains("No obstacle to remove"));
        Assert.Contains(diagnostics.Messages, message => message.Message.Contains("already registered"));
        Assert.Contains(diagnostics.Messages, message => message.Message.Contains("unused active scan cells"));
        Assert.Contains(diagnostics.Messages, message => message.Message.Contains("is not registered"));
        Assert.Contains(diagnostics.Messages, message => message.Message.Contains("id collision"));
    }

    [Fact]
    public void GridOccupantManagerAndScanManager_ShouldHandleUnavailableOrEmptyInputs()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(4, 0, 4)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Vector3d emptyPosition = new(0, 0, 0);
        TestOccupant outsideOccupant = new(new Vector3d(99, 0, 99), 2);
        TestOccupant localOccupant = new(new Vector3d(1, 0, 1), 3);
        WorldVoxelIndex missingGlobalIndex = new(int.MaxValue, ushort.MaxValue, 0, new VoxelIndex(0, 0, 0));

        Assert.True(grid.TryGetVoxel(emptyPosition, out Voxel emptyVoxel));
        Assert.True(grid.TryAddVoxelOccupant(localOccupant));
        Assert.True(grid.TryGetVoxel(localOccupant.Position, out Voxel occupiedVoxel));
        Assert.True(GridOccupantManager.TryGetOccupancyTicket(_world, localOccupant, occupiedVoxel.WorldIndex, out OccupantTicket localTicket));

        Assert.False(GridOccupantManager.TryRegister(_world, outsideOccupant));
        Assert.False(GridOccupantManager.TryDeregister(_world, outsideOccupant));
        Assert.False(grid.TryAddVoxelOccupant(new VoxelIndex(-1, 0, 0), new TestOccupant(emptyPosition)));
        Assert.False(GridOccupantManager.TryAddVoxelOccupant(_world, missingGlobalIndex, new TestOccupant(emptyPosition)));
        Assert.False(GridOccupantManager.TryRemoveVoxelOccupant(_world, missingGlobalIndex, new TestOccupant(emptyPosition)));
        Assert.False(grid.TryRemoveVoxelOccupant(new VoxelIndex(-1, 0, 0), new TestOccupant(emptyPosition)));

        Assert.Empty(GridScanManager.ScanRadius<TestOccupant>(_world, new Vector3d(99, 0, 99), (Fixed64)1).ToArray());
        Assert.Empty(GridScanManager.GetVoxelOccupantsByType<TestOccupant>((GridWorld)null, default));
        Assert.Empty(GridScanManager.GetOccupants((GridWorld)null, default));
        Assert.Empty(GridScanManager.GetConditionalOccupants((GridWorld)null, default));
        Assert.Empty(GridScanManager.GetVoxelOccupantsByType<TestOccupant>(_world, missingGlobalIndex));
        Assert.Empty(grid.GetVoxelOccupantsByType<TestOccupant>(new Vector3d(99, 0, 99)));
        Assert.Empty(grid.GetVoxelOccupantsByType<TestOccupant>(new VoxelIndex(-1, 0, 0)));
        Assert.Empty(grid.GetVoxelOccupantsByType<TestOccupant>((Voxel)null));

        Assert.False(grid.TryGetVoxelOccupant(emptyVoxel, default, out IVoxelOccupant missingOccupant));
        Assert.Null(missingOccupant);
        Assert.Empty(grid.GetConditionalOccupants(emptyVoxel));
        Assert.False(grid.TryGetVoxelOccupant(new Vector3d(99, 0, 99), default, out IVoxelOccupant missingPositionOccupant));
        Assert.Null(missingPositionOccupant);
        Assert.True(grid.TryGetVoxelOccupant(localOccupant.Position, localTicket, out IVoxelOccupant byPositionOccupant));
        Assert.Same(localOccupant, byPositionOccupant);
        Assert.True(grid.TryGetVoxelOccupant(occupiedVoxel.Index, localTicket, out IVoxelOccupant byIndexOccupant));
        Assert.Same(localOccupant, byIndexOccupant);
        Assert.Empty(GridScanManager.GetOccupants(_world, missingGlobalIndex));
        Assert.Empty(grid.GetOccupants(new Vector3d(99, 0, 99)));
        Assert.Empty(grid.GetOccupants(new VoxelIndex(-1, 0, 0)));

        Assert.Empty(GridScanManager.GetConditionalOccupants(_world, missingGlobalIndex));
        Assert.Empty(grid.GetConditionalOccupants(new Vector3d(99, 0, 99)));
        Assert.Empty(grid.GetConditionalOccupants(new VoxelIndex(-1, 0, 0)));
        Assert.Empty(grid.GetConditionalOccupants((Voxel)null));
    }

    [Fact]
    public void ScanManager_ShouldReturnEmptyWhenVoxelOccupancyStateIsStale()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(1, 0, 1)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Assert.True(grid.TryGetVoxel(new Vector3d(0, 0, 0), out Voxel voxel));

        voxel.OccupantCount = 1;

        Assert.Empty(grid.GetOccupants(voxel));
        Assert.Empty(grid.GetConditionalOccupants(voxel));

        voxel.OccupantCount = 0;

        Voxel staleScanCellVoxel = new();
        staleScanCellVoxel.Initialize(
            new WorldVoxelIndex(_world.SpawnToken, grid.GridIndex, grid.SpawnToken, new VoxelIndex(0, 0, 0)),
            Vector3d.Zero,
            scanCellKey: int.MaxValue,
            isBoundaryVoxel: false,
            grid.Version);
        staleScanCellVoxel.OccupantCount = 1;

        try
        {
            Assert.Empty(grid.GetOccupants(staleScanCellVoxel));
            Assert.Empty(grid.GetConditionalOccupants(staleScanCellVoxel));
        }
        finally
        {
            staleScanCellVoxel.Reset(grid);
        }
    }

    [Fact]
    public void ScanRadiusIntoOverloads_ShouldValidateInputsAndUseScratchAndTypedPaths()
    {
        _world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(8, 2, 8), scanCellSize: 2),
            out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        TestOccupant targetOccupant = new(new Vector3d(1, 0, 1), 1);
        SharedIdOccupant alternateOccupant = new(Guid.NewGuid(), new Vector3d(1, 0, 1), 1);
        TestOccupant filteredGroupOccupant = new(new Vector3d(2, 0, 2), 2);
        TestOccupant outsideRadiusOccupant = new(new Vector3d(8, 0, 8), 1);
        TestOccupant otherLayerOccupant = new(new Vector3d(1, 1, 1), 1);
        SwiftList<IVoxelOccupant> untypedResults = new();
        SwiftList<TestOccupant> typedResults = new();
        GridScanScratch scratch = new();

        Assert.True(grid.TryAddVoxelOccupant(targetOccupant));
        Assert.True(grid.TryAddVoxelOccupant(alternateOccupant));
        Assert.True(grid.TryAddVoxelOccupant(filteredGroupOccupant));
        Assert.True(grid.TryAddVoxelOccupant(outsideRadiusOccupant));

        Assert.Empty(GridScanManager.ScanRadius(null, Vector3d.Zero, Fixed64.One).ToArray());
        Assert.Empty(GridScanManager.ScanRadius(null, Vector2d.Zero, Fixed64.One).ToArray());
        Assert.Throws<ArgumentNullException>(() => GridScanManager.ScanRadiusInto(
            _world,
            Vector3d.Zero,
            Fixed64.One,
            (SwiftList<IVoxelOccupant>)null));
        Assert.Throws<ArgumentNullException>(() => GridScanManager.ScanRadiusInto(
            _world,
            Vector3d.Zero,
            Fixed64.One,
            (SwiftList<IVoxelOccupant>)null,
            scratch));
        Assert.Throws<ArgumentNullException>(() => GridScanManager.ScanRadiusInto(
            _world,
            Vector3d.Zero,
            Fixed64.One,
            untypedResults,
            (GridScanScratch)null));
        Assert.Throws<ArgumentNullException>(() => GridScanManager.ScanRadiusInto(
            _world,
            Vector2d.Zero,
            Fixed64.One,
            (SwiftList<IVoxelOccupant>)null));
        Assert.Throws<ArgumentNullException>(() => GridScanManager.ScanRadiusInto(
            _world,
            Vector2d.Zero,
            Fixed64.One,
            untypedResults,
            (GridScanScratch)null));
        Assert.Throws<ArgumentNullException>(() => GridScanManager.ScanRadiusInto<TestOccupant>(
            _world,
            Vector3d.Zero,
            Fixed64.One,
            (SwiftList<TestOccupant>)null));
        Assert.Throws<ArgumentNullException>(() => GridScanManager.ScanRadiusInto<TestOccupant>(
            _world,
            Vector3d.Zero,
            Fixed64.One,
            (SwiftList<TestOccupant>)null,
            scratch));
        Assert.Throws<ArgumentNullException>(() => GridScanManager.ScanRadiusInto(
            _world,
            Vector3d.Zero,
            Fixed64.One,
            typedResults,
            (GridScanScratch)null));
        Assert.Throws<ArgumentNullException>(() => GridScanManager.ScanRadiusInto<TestOccupant>(
            _world,
            Vector2d.Zero,
            Fixed64.One,
            (SwiftList<TestOccupant>)null));
        Assert.Throws<ArgumentNullException>(() => GridScanManager.ScanRadiusInto<TestOccupant>(
            _world,
            Vector2d.Zero,
            Fixed64.One,
            typedResults,
            (GridScanScratch)null));

        GridScanManager.ScanRadiusInto(
            _world,
            Vector3d.Zero,
            (Fixed64)3,
            untypedResults,
            scratch,
            occupantCondition: occupant => !ReferenceEquals(occupant, alternateOccupant),
            groupCondition: groupId => groupId == 1);

        Assert.Single(untypedResults);
        Assert.Same(targetOccupant, untypedResults[0]);

        GridScanManager.ScanRadiusInto<TestOccupant>(
            _world,
            Vector3d.Zero,
            (Fixed64)3,
            typedResults,
            occupantCondition: occupant => !ReferenceEquals(occupant, filteredGroupOccupant),
            groupCondition: groupId => groupId == 1);

        Assert.Single(typedResults);
        Assert.Same(targetOccupant, typedResults[0]);

        Assert.True(grid.TryAddVoxelOccupant(otherLayerOccupant));

        GridScanManager.ScanRadiusInto(
            _world,
            Vector2d.Zero,
            (Fixed64)3,
            untypedResults,
            scratch,
            occupantCondition: occupant => !ReferenceEquals(occupant, alternateOccupant),
            groupCondition: groupId => groupId == 1);

        Assert.Single(untypedResults);
        Assert.Same(targetOccupant, untypedResults[0]);

        TestOccupant[] typedEnumerable = GridScanManager.ScanRadius<TestOccupant>(
                _world,
                Vector2d.Zero,
                (Fixed64)3,
                occupantCondition: occupant => !ReferenceEquals(occupant, filteredGroupOccupant),
                groupCondition: groupId => groupId == 1)
            .ToArray();

        Assert.Single(typedEnumerable);
        Assert.Same(targetOccupant, typedEnumerable[0]);

        GridScanManager.ScanRadiusInto<TestOccupant>(
            _world,
            Vector2d.Zero,
            (Fixed64)3,
            typedResults,
            layerY: Fixed64.Zero,
            occupantCondition: occupant => !ReferenceEquals(occupant, filteredGroupOccupant),
            groupCondition: groupId => groupId == 1);

        Assert.Single(typedResults);
        Assert.Same(targetOccupant, typedResults[0]);

        GridScanManager.ScanRadiusInto<TestOccupant>(
            _world,
            Vector2d.Zero,
            (Fixed64)3,
            typedResults,
            scratch,
            layerY: Fixed64.Zero,
            occupantCondition: occupant => !ReferenceEquals(occupant, filteredGroupOccupant),
            groupCondition: groupId => groupId == 1);

        Assert.Single(typedResults);
        Assert.Same(targetOccupant, typedResults[0]);

        GridScanManager.ScanRadiusInto(
            _world,
            Vector2d.Zero,
            (Fixed64)3,
            untypedResults,
            layerY: (Fixed64)9);
        Assert.Empty(untypedResults);

        GridScanManager.ScanRadiusInto<TestOccupant>(
            _world,
            Vector2d.Zero,
            (Fixed64)3,
            typedResults,
            layerY: (Fixed64)9);
        Assert.Empty(typedResults);

        GridWorld inactiveWorld = GridWorldTestFactory.CreateWorld();
        inactiveWorld.Dispose();
        untypedResults.Add(targetOccupant);
        typedResults.Add(targetOccupant);

        GridScanManager.ScanRadiusInto(null, Vector3d.Zero, Fixed64.One, untypedResults);
        GridScanManager.ScanRadiusInto<TestOccupant>(null, Vector3d.Zero, Fixed64.One, typedResults);
        Assert.Empty(untypedResults);
        Assert.Empty(typedResults);

        untypedResults.Add(targetOccupant);
        typedResults.Add(targetOccupant);

        GridScanManager.ScanRadiusInto(null, Vector3d.Zero, Fixed64.One, untypedResults, scratch);
        GridScanManager.ScanRadiusInto<TestOccupant>(null, Vector3d.Zero, Fixed64.One, typedResults, scratch);
        Assert.Empty(untypedResults);
        Assert.Empty(typedResults);

        untypedResults.Add(targetOccupant);
        typedResults.Add(targetOccupant);

        GridScanManager.ScanRadiusInto(null, Vector2d.Zero, Fixed64.One, untypedResults);
        GridScanManager.ScanRadiusInto<TestOccupant>(null, Vector2d.Zero, Fixed64.One, typedResults);
        Assert.Empty(untypedResults);
        Assert.Empty(typedResults);

        untypedResults.Add(targetOccupant);
        typedResults.Add(targetOccupant);

        GridScanManager.ScanRadiusInto(null, Vector2d.Zero, Fixed64.One, untypedResults, scratch);
        GridScanManager.ScanRadiusInto<TestOccupant>(null, Vector2d.Zero, Fixed64.One, typedResults, scratch);
        Assert.Empty(untypedResults);
        Assert.Empty(typedResults);

        untypedResults.Add(targetOccupant);
        typedResults.Add(targetOccupant);

        GridScanManager.ScanRadiusInto(inactiveWorld, Vector3d.Zero, Fixed64.One, untypedResults, scratch);
        GridScanManager.ScanRadiusInto<TestOccupant>(inactiveWorld, Vector3d.Zero, Fixed64.One, typedResults);

        Assert.Empty(untypedResults);
        Assert.Empty(typedResults);

        untypedResults.Add(targetOccupant);
        typedResults.Add(targetOccupant);

        GridScanManager.ScanRadiusInto(inactiveWorld, Vector3d.Zero, Fixed64.One, untypedResults);
        GridScanManager.ScanRadiusInto<TestOccupant>(inactiveWorld, Vector3d.Zero, Fixed64.One, typedResults, scratch);

        Assert.Empty(untypedResults);
        Assert.Empty(typedResults);

        untypedResults.Add(targetOccupant);
        typedResults.Add(targetOccupant);

        GridScanManager.ScanRadiusInto(inactiveWorld, Vector2d.Zero, Fixed64.One, untypedResults, scratch);
        GridScanManager.ScanRadiusInto<TestOccupant>(inactiveWorld, Vector2d.Zero, Fixed64.One, typedResults);

        Assert.Empty(untypedResults);
        Assert.Empty(typedResults);

        untypedResults.Add(targetOccupant);
        typedResults.Add(targetOccupant);

        GridScanManager.ScanRadiusInto(inactiveWorld, Vector2d.Zero, Fixed64.One, untypedResults);
        GridScanManager.ScanRadiusInto<TestOccupant>(inactiveWorld, Vector2d.Zero, Fixed64.One, typedResults, scratch);

        Assert.Empty(untypedResults);
        Assert.Empty(typedResults);
    }

    [Fact]
    public void GridOccupantManager_ShouldRejectUnavailableVoxelState()
    {
        _world.TryAddGrid(new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(3, 0, 3)), out ushort gridIndex);
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Vector3d position = new(1, 0, 1);
        ObstacleToken obstacleToken = _world.AllocateObstacleToken();
        TestOccupant blockedOccupant = new(position, 4);
        TestOccupant staleOccupant = new(position, 5);

        Assert.True(grid.TryGetVoxel(position, out Voxel voxel));
        Assert.True(grid.TryAddObstacle(voxel, obstacleToken));
        Assert.False(grid.TryAddVoxelOccupant(voxel, blockedOccupant));

        Assert.True(grid.TryRemoveObstacle(voxel, obstacleToken));
        Assert.False(grid.TryRemoveVoxelOccupant(voxel, staleOccupant));
    }

    [Fact]
    public void GridOccupantManager_ShouldHandleRegistryCollisionNullQueriesAndDeterministicOrdering()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(2, 0, 2)),
            out ushort firstIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(10, 0, 10), new Vector3d(12, 0, 12)),
            out ushort secondIndex));

        VoxelGrid firstGrid = _world.ActiveGrids[firstIndex];
        VoxelGrid secondGrid = _world.ActiveGrids[secondIndex];
        Guid sharedId = Guid.NewGuid();
        SharedIdOccupant primaryOccupant = new(sharedId, new Vector3d(0, 0, 0));
        SharedIdOccupant collidingOccupant = new(sharedId, new Vector3d(0, 0, 0));
        TestOccupant missingOccupant = new(new Vector3d(99, 0, 99));

        Assert.False(GridOccupantManager.TryGetOccupancyTicket(null!, primaryOccupant, default, out OccupantTicket nullWorldTicket));
        Assert.Equal(default, nullWorldTicket);
        Assert.Empty(GridOccupantManager.GetOccupiedIndices(null!, primaryOccupant));
        Assert.False(GridOccupantManager.TryGetOccupancyTicket(_world, null, default, out OccupantTicket nullTicket));
        Assert.Equal(default, nullTicket);

        Assert.True(firstGrid.TryGetVoxel(new Vector3d(0, 0, 1), out Voxel firstVoxel));
        Assert.True(firstGrid.TryGetVoxel(new Vector3d(1, 0, 0), out Voxel secondVoxel));
        Assert.True(secondGrid.TryGetVoxel(new Vector3d(10, 0, 10), out Voxel thirdVoxel));
        Assert.True(firstGrid.TryAddVoxelOccupant(secondVoxel, primaryOccupant));
        Assert.True(secondGrid.TryAddVoxelOccupant(thirdVoxel, primaryOccupant));
        Assert.True(firstGrid.TryAddVoxelOccupant(firstVoxel, primaryOccupant));

        Assert.False(GridOccupantManager.TryGetOccupancyTicket(_world,
            missingOccupant, firstVoxel.WorldIndex, out OccupantTicket missingTicket));
        Assert.Equal(default, missingTicket);

        Assert.False(firstGrid.TryAddVoxelOccupant(firstVoxel, collidingOccupant));
        Assert.False(GridOccupantManager.TryGetOccupancyTicket(_world,
            collidingOccupant, firstVoxel.WorldIndex, out OccupantTicket collisionTicket));
        Assert.Equal(default, collisionTicket);

        WorldVoxelIndex[] trackedIndices = GridOccupantManager.GetOccupiedIndices(_world, primaryOccupant).ToArray();

        Assert.Equal(
            new[]
            {
                firstVoxel.WorldIndex,
                secondVoxel.WorldIndex,
                thirdVoxel.WorldIndex,
            },
            trackedIndices);

        Assert.True(GridOccupantManager.TryGetOccupancyTicket(_world, primaryOccupant, firstVoxel.WorldIndex, out _));

        using GridWorld freshWorld = GridWorldTestFactory.CreateWorld();
        Assert.False(GridOccupantManager.TryGetOccupancyTicket(
            freshWorld,
            primaryOccupant,
            firstVoxel.WorldIndex,
            out OccupantTicket freshWorldTicket));
        Assert.Equal(default, freshWorldTicket);
        Assert.Empty(GridOccupantManager.GetOccupiedIndices(freshWorld, primaryOccupant));
    }

    [Fact]
    public void GridOccupantManager_ShouldFilterSnapshotsAndForgetStaleTrackedEntries()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(1, 0, 1)),
            out ushort firstIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(10, 0, 10), new Vector3d(11, 0, 11)),
            out ushort secondIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(20, 0, 20), new Vector3d(21, 0, 21)),
            out ushort unrelatedIndex));

        VoxelGrid firstGrid = _world.ActiveGrids[firstIndex];
        VoxelGrid secondGrid = _world.ActiveGrids[secondIndex];
        VoxelGrid unrelatedGrid = _world.ActiveGrids[unrelatedIndex];
        TestOccupant occupant = new(new Vector3d(0, 0, 0), 9);

        Assert.True(firstGrid.TryGetVoxel(new Vector3d(0, 0, 0), out Voxel firstVoxel));
        Assert.True(secondGrid.TryGetVoxel(new Vector3d(10, 0, 10), out Voxel secondVoxel));
        Assert.True(firstGrid.TryAddVoxelOccupant(firstVoxel, occupant));
        Assert.True(secondGrid.TryAddVoxelOccupant(secondVoxel, occupant));

        Assert.False(unrelatedGrid.TryRemoveVoxelOccupant(occupant));
        Assert.True(firstGrid.TryRemoveVoxelOccupant(occupant));

        WorldVoxelIndex[] remainingIndices = GridOccupantManager.GetOccupiedIndices(_world, occupant).ToArray();
        Assert.Single(remainingIndices);
        Assert.Equal(secondVoxel.WorldIndex, remainingIndices[0]);

        Assert.True(InvokeTryTrackOccupancy(
            firstGrid.World!,
            occupant,
            new WorldVoxelIndex(int.MaxValue, ushort.MaxValue, 0, new VoxelIndex(0, 0, 0)),
            new OccupantTicket(77, 1)));

        Assert.True(GridOccupantManager.TryDeregister(_world, occupant));
        Assert.Empty(GridOccupantManager.GetOccupiedIndices(_world, occupant));
    }

    [Fact]
    public void GridOccupantManager_ShouldHandleTrackedEntriesThatNoLongerMatchVoxelState()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(2, 0, 2)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        TestOccupant unavailableVoxelOccupant = new(new Vector3d(0, 0, 0), 1);
        TestOccupant staleGridOccupant = new(new Vector3d(0, 0, 0), 2);
        TestOccupant staleSpawnOccupant = new(new Vector3d(0, 0, 0), 3);

        Assert.True(grid.TryGetVoxel(new Vector3d(0, 0, 0), out Voxel voxel));

        Assert.True(InvokeTryTrackOccupancy(
            grid.World!,
            unavailableVoxelOccupant,
            voxel.WorldIndex,
            new OccupantTicket(123, 1)));
        Assert.False(grid.TryRemoveVoxelOccupant(voxel, unavailableVoxelOccupant));
        Assert.True(GridOccupantManager.ForgetTrackedOccupancy(grid.World!, unavailableVoxelOccupant, voxel.WorldIndex));
        Assert.False(GridOccupantManager.ForgetTrackedOccupancy(grid.World!, unavailableVoxelOccupant, voxel.WorldIndex));
        Assert.False(GridOccupantManager.ForgetTrackedOccupancy(grid.World!, null, voxel.WorldIndex));

        WorldVoxelIndex staleLocalIndex = new(
            grid.World!.SpawnToken,
            grid.GridIndex,
            grid.SpawnToken,
            new VoxelIndex(99, 0, 99));
        Assert.True(InvokeTryTrackOccupancy(
            grid.World!,
            staleGridOccupant,
            staleLocalIndex,
            new OccupantTicket(321, 2)));
        Assert.True(InvokeTryTrackOccupancy(
            grid.World!,
            staleSpawnOccupant,
            new WorldVoxelIndex(grid.World!.SpawnToken, grid.GridIndex, grid.SpawnToken + 1, voxel.Index),
            new OccupantTicket(222, 3)));

        Assert.True(grid.TryRemoveVoxelOccupant(staleGridOccupant));
        Assert.True(grid.TryRemoveVoxelOccupant(staleSpawnOccupant));
        Assert.Empty(GridOccupantManager.GetOccupiedIndices(_world, staleGridOccupant));
        Assert.Empty(GridOccupantManager.GetOccupiedIndices(_world, staleSpawnOccupant));
    }

    [Fact]
    public void GridOccupantManager_ShouldHandleNullWorldDetachedGridAndOccupiedScanCellRelease()
    {
        TestOccupant detachedOccupant = new(Vector3d.Zero, 20);

        GridOccupantManager.ForgetTrackedOccupancy(null, detachedOccupant, default);
        Assert.False(new VoxelGrid().TryRemoveVoxelOccupant(detachedOccupant));

        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(1, 0, 0), scanCellSize: 1),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        TestOccupant firstOccupant = new(new Vector3d(0, 0, 0), 21);
        TestOccupant secondOccupant = new(new Vector3d(1, 0, 0), 22);
        TestOccupant staleTrackedOccupant = new(new Vector3d(0, 0, 0), 23);

        Assert.True(grid.TryAddVoxelOccupant(firstOccupant));
        Assert.True(grid.TryAddVoxelOccupant(secondOccupant));
        Assert.True(grid.TryGetVoxel(firstOccupant.Position, out Voxel firstVoxel));
        Assert.False(grid.TryRemoveVoxelOccupant(firstVoxel, new TestOccupant(firstOccupant.Position, 24)));
        Assert.True(InvokeTryTrackOccupancy(
            grid.World!,
            staleTrackedOccupant,
            firstVoxel.WorldIndex,
            new OccupantTicket(12345, 4)));
        Assert.False(InvokeTryTrackOccupancy(
            grid.World!,
            staleTrackedOccupant,
            firstVoxel.WorldIndex,
            new OccupantTicket(12346, 5)));
        Assert.False(grid.TryRemoveVoxelOccupant(firstVoxel, staleTrackedOccupant));
        Assert.False(GridOccupantManager.ForgetTrackedOccupancy(
            grid.World!,
            staleTrackedOccupant,
            new WorldVoxelIndex(grid.World!.SpawnToken, grid.GridIndex, grid.SpawnToken, new VoxelIndex(99, 0, 99))));
        Assert.True(GridOccupantManager.ForgetTrackedOccupancy(grid.World!, staleTrackedOccupant, firstVoxel.WorldIndex));
        Assert.True(grid.TryRemoveVoxelOccupant(firstOccupant));
        Assert.True(grid.IsOccupied);
        Assert.NotNull(grid.ActiveScanCells);
        Assert.True(grid.TryRemoveVoxelOccupant(secondOccupant));
        Assert.False(grid.IsOccupied);
        Assert.Null(grid.ActiveScanCells);
    }

    [Fact]
    public void GridOccupantManager_TrackedOccupancyComparer_ShouldSortAcrossEveryKey()
    {
        WorldVoxelIndex origin = new(1, 1, 10, new VoxelIndex(0, 0, 0));

        Assert.True(CompareTrackedOccupancies(
            origin,
            new OccupantTicket(1, 1),
            new WorldVoxelIndex(2, 1, 10, new VoxelIndex(0, 0, 0)),
            new OccupantTicket(1, 1)) < 0);
        Assert.True(CompareTrackedOccupancies(
            origin,
            new OccupantTicket(1, 1),
            new WorldVoxelIndex(1, 2, 10, new VoxelIndex(0, 0, 0)),
            new OccupantTicket(1, 1)) < 0);
        Assert.True(CompareTrackedOccupancies(
            origin,
            new OccupantTicket(1, 1),
            new WorldVoxelIndex(1, 1, 10, new VoxelIndex(1, 0, 0)),
            new OccupantTicket(1, 1)) < 0);
        Assert.True(CompareTrackedOccupancies(
            origin,
            new OccupantTicket(1, 1),
            new WorldVoxelIndex(1, 1, 10, new VoxelIndex(0, 1, 0)),
            new OccupantTicket(1, 1)) < 0);
        Assert.True(CompareTrackedOccupancies(
            origin,
            new OccupantTicket(1, 1),
            new WorldVoxelIndex(1, 1, 10, new VoxelIndex(0, 0, 1)),
            new OccupantTicket(1, 1)) < 0);
        Assert.True(CompareTrackedOccupancies(
            origin,
            new OccupantTicket(1, 1),
            new WorldVoxelIndex(1, 1, 11, new VoxelIndex(0, 0, 0)),
            new OccupantTicket(1, 1)) < 0);
        Assert.True(CompareTrackedOccupancies(
            origin,
            new OccupantTicket(1, 1),
            new WorldVoxelIndex(1, 1, 10, new VoxelIndex(0, 0, 0)),
            new OccupantTicket(2, 1)) < 0);
        Assert.True(CompareTrackedOccupancies(
            origin,
            new OccupantTicket(1, 1),
            origin,
            new OccupantTicket(1, 2)) < 0);
        Assert.Equal(
            0,
            CompareTrackedOccupancies(
                origin,
                new OccupantTicket(3, 3),
                origin,
                new OccupantTicket(3, 3)));
    }

    private static bool InvokeTryTrackOccupancy(
        GridWorld world,
        IVoxelOccupant occupant,
        WorldVoxelIndex index,
        OccupantTicket ticket)
    {
        MethodInfo method = typeof(GridOccupantManager).GetMethod(
            "TryTrackOccupancy",
            BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not find GridOccupantManager.TryTrackOccupancy.");

        return (bool)method.Invoke(null, new object[] { world, occupant.GlobalId, occupant, index, ticket, null });
    }

    private static int CompareTrackedOccupancies(
        WorldVoxelIndex leftIndex,
        OccupantTicket leftTicket,
        WorldVoxelIndex rightIndex,
        OccupantTicket rightTicket)
    {
        Type trackedOccupancyType = typeof(GridOccupantManager).GetNestedType(
            "TrackedOccupancy",
            BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not find GridOccupantManager.TrackedOccupancy.");
        MethodInfo compareMethod = typeof(GridOccupantManager).GetMethod(
            "CompareTrackedOccupancies",
            BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not find GridOccupantManager.CompareTrackedOccupancies.");

        object left = Activator.CreateInstance(
            trackedOccupancyType,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
            binder: null,
            args: new object[] { leftIndex, leftTicket },
            culture: null);
        object right = Activator.CreateInstance(
            trackedOccupancyType,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
            binder: null,
            args: new object[] { rightIndex, rightTicket },
            culture: null);

        return (int)compareMethod.Invoke(null, new[] { left, right });
    }

    private static GridConfiguration CreateSparseConfig(Vector3d min, Vector3d max, int scanCellSize) =>
        new(min, max, scanCellSize, storageKind: GridStorageKind.Sparse);

    private static GridConfiguration CreateSparseHexConfiguration(
        GridTopologyMetrics metrics,
        VoxelIndex maxIndex,
        int scanCellSize = GridConfiguration.DefaultScanCellSize)
    {
        Vector3d boundsMax = HexCoordinateUtility.AxialToWorldOffset(maxIndex, metrics);
        return new GridConfiguration(
            Vector3d.Zero,
            boundsMax,
            scanCellSize,
            topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: metrics,
            storageKind: GridStorageKind.Sparse);
    }

    private static GridConfiguration CreateHexConfiguration(
        GridTopologyMetrics metrics,
        VoxelIndex maxIndex,
        int scanCellSize = GridConfiguration.DefaultScanCellSize)
    {
        Vector3d boundsMax = HexCoordinateUtility.AxialToWorldOffset(maxIndex, metrics);
        return new GridConfiguration(
            Vector3d.Zero,
            boundsMax,
            scanCellSize,
            topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: metrics);
    }

    private sealed class SharedIdOccupant : IVoxelOccupant
    {
        public Guid GlobalId { get; }

        public byte OccupantGroupId { get; }

        public Vector3d Position { get; set; }

        public SharedIdOccupant(Guid globalId, Vector3d position, byte occupantGroupId = byte.MaxValue)
        {
            GlobalId = globalId;
            Position = position;
            OccupantGroupId = occupantGroupId;
        }
    }
}
