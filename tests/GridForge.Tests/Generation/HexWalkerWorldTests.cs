using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;
using Xunit;

namespace GridForge.Generation.Tests;

[Collection("GridForgeCollection")]
public class HexWalkerWorldTests
{
    private static readonly VoxelIndex LowerStart = new VoxelIndex(2, 0, 4);
    private static readonly VoxelIndex UpperStart = new VoxelIndex(3, 0, 3);

    [Theory]
    [InlineData(HexOrientation.PointyTop, HexDirection.QPositive, 2, 58, 84)]
    [InlineData(HexOrientation.FlatTop, HexDirection.QPositive, 2, 58, 84)]
    [InlineData(HexOrientation.PointyTop, HexDirection.RPositive, 1, 70, 90)]
    [InlineData(HexOrientation.FlatTop, HexDirection.RPositive, 1, 70, 90)]
    public void IndependentInteriors_ConnectAcrossSharedAxialEdgeAndReload(
        HexOrientation orientation, HexDirection normal, int tangent, int lowerSteps, int upperSteps)
    {
        bool alongQ = normal == HexDirection.QPositive;
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, orientation);
        GridConfiguration chart = new GridConfiguration(new Vector3d(-32, 0, -32), new Vector3d(32, 0, 32),
            topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics);
        Assert.True(chart.TryNormalize(out NormalizedGridConfiguration lattice));

        // The two domains share their tangent extent, and have different depths along the seam normal.
        NormalizedGridConfiguration[] regions =
        {
            Region(lattice, metrics, 0, 0, 7, 9),
            alongQ ? Region(lattice, metrics, 7, 0, 5, 9) : Region(lattice, metrics, 0, 9, 7, 5)
        };

        foreach (bool upperFirst in new[] { false, true })
        {
            using GridWorld world = new GridWorld();
            VoxelGrid[] grids = new VoxelGrid[2];
            VoxelIndex[][] floors = new VoxelIndex[2][];
            foreach (int side in upperFirst ? new[] { 1, 0 } : new[] { 0, 1 })
            {
                Assert.Equal(WalkerStatus.Complete, GenerateAndRegister(world, regions[side], alongQ, side,
                    side == 0 ? lowerSteps : upperSteps, out grids[side], out floors[side]));
            }

            VerifyRoute(world, grids[0], grids[1], normal, tangent);
            Assert.True(grids[1].TryGetVoxel(UpperStart, out Voxel oldStart));
            WorldVoxelIndex oldHandle = oldStart.WorldIndex;
            Assert.True(world.TryRemoveGrid(grids[1].GridIndex));

            Assert.Equal(WalkerStatus.WorkLimitReached, GenerateAndRegister(world, regions[1], alongQ, 1,
                upperSteps - 1, out VoxelGrid incomplete, out VoxelIndex[] prefix));
            Assert.Null(incomplete);
            Assert.Empty(prefix);
            Assert.Same(grids[0], Assert.Single(world.ActiveGrids));

            Assert.Equal(WalkerStatus.Complete, GenerateAndRegister(world, regions[1], alongQ, 1,
                upperSteps, out grids[1], out VoxelIndex[] reloaded));
            Assert.Equal(floors[1], reloaded);
            Assert.False(world.TryGetVoxel(oldHandle, out _));
            VerifyRoute(world, grids[0], grids[1], normal, tangent);
        }
    }

    private static NormalizedGridConfiguration Region(NormalizedGridConfiguration lattice, GridTopologyMetrics metrics,
        int q, int r, int width, int length)
    {
        Assert.True(lattice.TryGetCellPrism(new VoxelIndex(q, 0, r), out GridCellPrism first));
        Assert.True(lattice.TryGetCellPrism(new VoxelIndex(q + width - 1, 0, r + length - 1), out GridCellPrism last));
        GridConfiguration config = new GridConfiguration(first.Center, last.Center,
            topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics,
            layout: new GridLayout(GridStorageKind.Sparse));
        Assert.True(config.TryNormalize(out NormalizedGridConfiguration region));
        Assert.Equal((width, 1, length), (region.Width, region.Height, region.Length));
        return region;
    }

    private static WalkerStatus GenerateAndRegister(GridWorld world, NormalizedGridConfiguration region, bool alongQ, int side,
        int budget, out VoxelGrid grid, out VoxelIndex[] floor)
    {
        HexWalkerExits exits = alongQ
            ? (side == 0 ? HexWalkerExits.QPositive : HexWalkerExits.QNegative)
            : (side == 0 ? HexWalkerExits.RPositive : HexWalkerExits.RNegative);
        WalkerStatus status = HexWalker.Generate(42, -17 + (alongQ ? side : 0), -9 + (alongQ ? 0 : side),
            region.Width, region.Length, side == 0 ? LowerStart : UpperStart, 24, budget, exits, out floor, out int steps);
        Assert.Equal(budget, steps);
        grid = null;
        if (status == WalkerStatus.Complete)
        {
            Assert.True(world.TryAddGrid(region.Configuration, floor, out ushort slot));
            grid = world.ActiveGrids[slot];
        }
        return status;
    }

    private static void VerifyRoute(GridWorld world, VoxelGrid lower, VoxelGrid upper,
        HexDirection normal, int tangent)
    {
        bool alongQ = normal == HexDirection.QPositive;
        VoxelIndex lowerOpening = alongQ ? new VoxelIndex(6, 0, tangent) : new VoxelIndex(tangent, 0, 8);
        VoxelIndex upperOpening = alongQ ? new VoxelIndex(0, 0, tangent) : new VoxelIndex(tangent, 0, 0);
        Assert.True(lower.TryGetVoxel(lowerOpening, out Voxel from));
        Assert.True(upper.TryGetVoxel(upperOpening, out Voxel to));
        Assert.True(from.TryGetNeighbor(lower, normal, out Voxel across));
        Assert.Same(to, across);
        Assert.True(to.TryGetNeighbor(upper, alongQ ? HexDirection.QNegative : HexDirection.RNegative, out Voxel back));
        Assert.Same(from, back);

        Assert.True(lower.TryGetVoxel(LowerStart, out Voxel start));
        Assert.True(upper.TryGetVoxel(UpperStart, out Voxel goal));
        SwiftHashSet<WorldVoxelIndex> visited = new SwiftHashSet<WorldVoxelIndex> { start.WorldIndex };
        SwiftQueue<Voxel> queue = new SwiftQueue<Voxel>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out Voxel current))
        {
            VoxelGrid owner = world.ActiveGrids[current.GridIndex];
            foreach (HexDirection direction in HexDirectionUtility.Planar)
            {
                if (current.TryGetNeighbor(owner, direction, out Voxel next) && visited.Add(next.WorldIndex))
                    queue.Enqueue(next);
            }
        }
        Assert.Equal(48, visited.Count);
        Assert.Contains(goal.WorldIndex, visited);
    }
}
