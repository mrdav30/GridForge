using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Spatial;
using GridForge.Utility;
using SwiftCollections;
using Xunit;

namespace GridForge.Generation.Tests;

[Collection("GridForgeCollection")]
public class RectangularWalkerWorldTests
{
    private static readonly VoxelIndex Interior = new VoxelIndex(16, 0, 16);
    private static readonly RectangularDirection[] Cardinal =
    {
        RectangularDirection.West, RectangularDirection.East, RectangularDirection.South, RectangularDirection.North
    };

    [Theory]
    [InlineData(100000000L, 1)]
    [InlineData(-100000001L, 24)]
    public void IndependentSparseGrids_KeepTheirSharedRouteAcrossLoadOrderFrameAndReload(long westSector, int exitRow)
    {
        foreach (bool eastFirst in new[] { false, true })
            foreach (int westX in new[] { 0, -32 })
            {
                using GridWorld world = new GridWorld();
                VoxelGrid[] grids = new VoxelGrid[2];
                VoxelIndex[][] floors = new VoxelIndex[2][];
                foreach (int side in eastFirst ? new[] { 1, 0 } : new[] { 0, 1 })
                    Assert.Equal(WalkerStatus.Complete, GenerateAndRegister(world, westSector, westX, side,
                        4096, out grids[side], out floors[side]));

                VerifyMaterializedRoute(world, grids[0], grids[1], exitRow);
                Assert.True(grids[1].TryGetVoxel(Interior, out Voxel oldInterior));
                WorldVoxelIndex oldHandle = oldInterior.WorldIndex;
                Assert.True(world.TryRemoveGrid(grids[1].GridIndex));
                Assert.False(world.TryGetVoxel(oldHandle, out _));

                Assert.Equal(WalkerStatus.WorkLimitReached, GenerateAndRegister(world, westSector, westX, 1,
                    1, out VoxelGrid incomplete, out VoxelIndex[] prefix));
                Assert.Null(incomplete);
                Assert.Empty(prefix);
                Assert.Same(grids[0], Assert.Single(world.ActiveGrids));

                Assert.Equal(WalkerStatus.Complete, GenerateAndRegister(world, westSector, westX, 1,
                    4096, out grids[1], out VoxelIndex[] reloaded));
                Assert.Equal(floors[1], reloaded);
                Assert.False(world.TryGetVoxel(oldHandle, out _));
                VerifyMaterializedRoute(world, grids[0], grids[1], exitRow);
            }
    }

    private static WalkerStatus GenerateAndRegister(GridWorld world, long westSector, int westX, int side,
        int budget, out VoxelGrid grid, out VoxelIndex[] floor)
    {
        WalkerExits exits = side == 0 ? WalkerExits.East : WalkerExits.West;
        WalkerStatus status = RectangularWalker.Generate(42, westSector + side, 32, 32,
            Interior, 64, budget, exits, out floor, out _);
        grid = null;
        if (status != WalkerStatus.Complete)
            return status;

        int offset = westX + side * 32;
        GridConfiguration config = new GridConfiguration(new Vector3d(offset, 0, 0), new Vector3d(offset + 31, 0, 31),
            layout: new GridLayout(GridStorageKind.Sparse));
        Assert.True(world.TryAddGrid(config, floor, out ushort slot));
        grid = world.ActiveGrids[slot];
        return status;
    }

    private static void VerifyMaterializedRoute(GridWorld world, VoxelGrid west, VoxelGrid east, int row)
    {
        Assert.True(west.TryGetVoxel(new VoxelIndex(31, 0, row), out Voxel leftExit));
        Assert.True(east.TryGetVoxel(new VoxelIndex(0, 0, row), out Voxel rightExit));
        Assert.True(leftExit.TryGetNeighbor(west, RectangularDirection.East, out Voxel across));
        Assert.Same(rightExit, across);
        Assert.True(rightExit.TryGetNeighbor(east, RectangularDirection.West, out across));
        Assert.Same(leftExit, across);

        SwiftList<Voxel> trace = new SwiftList<Voxel>();
        GridTracer.TraceLineInto(world, leftExit.WorldPosition, rightExit.WorldPosition, trace);
        Assert.Equal(2, trace.Count);
        Assert.Contains(leftExit, trace);
        Assert.Contains(rightExit, trace);

        Assert.True(west.TryGetVoxel(Interior, out Voxel start));
        Assert.True(east.TryGetVoxel(Interior, out Voxel goal));
        SwiftQueue<Voxel> queue = new SwiftQueue<Voxel>();
        SwiftHashSet<WorldVoxelIndex> visited = new SwiftHashSet<WorldVoxelIndex> { start.WorldIndex };
        queue.Enqueue(start);
        while (queue.TryDequeue(out Voxel current))
        {
            VoxelGrid owner = world.ActiveGrids[current.GridIndex];
            foreach (RectangularDirection direction in Cardinal)
            {
                if (current.TryGetNeighbor(owner, direction, out Voxel next) && visited.Add(next.WorldIndex))
                    queue.Enqueue(next);
            }
        }
        Assert.Equal(128, visited.Count);
        Assert.Contains(goal.WorldIndex, visited);
    }
}
