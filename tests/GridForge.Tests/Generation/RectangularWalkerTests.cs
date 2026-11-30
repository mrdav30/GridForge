using System;
using System.Linq;
using System.Security.Cryptography;
using GridForge.Spatial;
using Xunit;

namespace GridForge.Generation.Tests;

public class RectangularWalkerTests
{
    [Theory]
    [InlineData(100000000L, 0, 0, 24, WalkerExits.None, 149, "9EC830BF369A53C48504F15F01FBEDDFD1469F25B64B3087D5BD5ADCD73CA9AF")]
    [InlineData(100000001L, 0, 0, 24, WalkerExits.None, 59, "2A72AC7CB05F6C95F572263D7E70EA9E7BE38B093B7C2C538B05CE50C23338A5")]
    [InlineData(100000000L, 16, 16, 64, WalkerExits.East, 83, "FE18738F07F0D4E35855F31223D413931E57AF84BBAA7B5DAE6E21229C047AEA")]
    [InlineData(100000001L, 16, 16, 64, WalkerExits.West, 150, "8CCC31CC43C64B4FD551788F2A63983CBBF57780001AB46DC3830B02C17D9138")]
    [InlineData(-100000001L, 16, 16, 64, WalkerExits.East, 97, "6068D90C9E01F2F3967F711586EC2D934E6BD79529D985C8D334365DC2F73EC4")]
    [InlineData(-100000000L, 16, 16, 64, WalkerExits.West, 95, "506AEA1199C91A782883223FE29A83D6B535875A9AA4CD9B583F059EC012B087")]
    public void VersionOne_ReplaysCanonicalFloorAtExactWorkLimit(long sector, int x, int z,
        int target, WalkerExits exits, int expectedSteps, string expectedHash)
    {
        Assert.Equal(1, RectangularWalker.AlgorithmVersion);
        AssertReplayAtExactLimit(sector, 32, 32, new VoxelIndex(x, 0, z), target, exits, expectedSteps, expectedHash);
    }

    [Theory]
    [InlineData(31, 33, 20709, "1DEDD624478B91AB8AA51D6F8DC54E3C8B981AABDF985A6FAD8771BBF31BDDA5")]
    [InlineData(32, 32, 20627, "BBDA732EF592B5459F5774CE7473EDCD89EF26B5C2347AC1EF094A6AF13D4857")]
    [InlineData(25, 41, 16900, "11DA760060461996AD7B504C218A8A709FEBF2B75AA83E34CF2D2C44B725F851")]
    public void NearFullFloor_ReplaysAcrossTheSmallRegionCutoff(int width, int length, int expectedSteps, string expectedHash)
    {
        // The final address is occupied in each domain. One other cell remains a hole.
        VoxelIndex start = new VoxelIndex(width - 1, 0, length - 1);
        AssertReplayAtExactLimit(100000000L, width, length, start, width * length - 1,
            WalkerExits.West | WalkerExits.East, expectedSteps, expectedHash);
    }

    [Fact]
    public void SmallRegion_ExhaustedWalkAllocatesNoManagedScratch()
    {
        VoxelIndex start = new VoxelIndex(16, 0, 16);
        const int budget = 82; // This floor completes on move 83.
        RectangularWalker.Generate(42, 100000000L, 32, 32, start, 64, budget, WalkerExits.East, out _, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        WalkerStatus status = RectangularWalker.Generate(42, 100000000L, 32, 32, start, 64, budget,
            WalkerExits.East, out VoxelIndex[] floor, out int steps);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(WalkerStatus.WorkLimitReached, status);
        Assert.Equal(budget, steps);
        Assert.Empty(floor);
        Assert.Equal(0L, allocated);
    }

    [Theory]
    [InlineData(65536, 1, 0, 65536, 65534, WalkerExits.East)]
    // From row 1,024 the exits at 255 and 424 cost 1,369 moves for 770 cells.
    // One random attempt remains. Reaching 772 cells requires at least two.
    [InlineData(1, 1025, 1024, 772, 1370, WalkerExits.West | WalkerExits.East)]
    // From row zero the exits are 959,766,659 and 1,531,825,746. The minimum is 3,107,250,305 moves.
    [InlineData(1, int.MaxValue, 0, int.MaxValue, 1, WalkerExits.West | WalkerExits.East)]
    public void GuaranteedSparseExhaustion_ChargesTheBudgetWithoutAllocatingFloorStorage(
        int width, int length, int startZ, int target, int budget, WalkerExits exits)
    {
        VoxelIndex start = new VoxelIndex(0, 0, startZ);
        RectangularWalker.Generate(42, 0, width, length, start, target, budget, exits, out _, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        WalkerStatus status = RectangularWalker.Generate(42, 0, width, length, start, target, budget,
            exits, out VoxelIndex[] floor, out int steps);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(WalkerStatus.WorkLimitReached, status);
        Assert.Equal(budget, steps);
        Assert.Empty(floor);
        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void FullStripEastExit_CompletesAtItsExactConnectorBudget()
    {
        const int width = 65536;
        Assert.Equal(WalkerStatus.Complete, RectangularWalker.Generate(42, 0, width, 1,
            default, width, width - 1, WalkerExits.East, out VoxelIndex[] floor, out int steps));
        Assert.Equal(width - 1, steps);
        Assert.Equal(Enumerable.Range(0, width).Select(x => new VoxelIndex(x, 0, 0)), floor);
    }

    [Fact]
    public void SparseOverlappingConnectors_CompleteAtExactCostAndCanExhaustDuringTheWalk()
    {
        VoxelIndex start = new VoxelIndex(0, 0, 1024);
        const WalkerExits both = WalkerExits.West | WalkerExits.East;
        Assert.Equal(WalkerStatus.Complete, RectangularWalker.Generate(42, 0, 1, 1025,
            start, 770, 1369, both, out VoxelIndex[] floor, out int steps));
        Assert.Equal(1369, steps);
        Assert.Equal(Enumerable.Range(255, 770).Select(z => new VoxelIndex(0, 0, z)), floor);

        // The two extra proposals meet the lower bound but cannot reach below row 255 from the start.
        Assert.Equal(WalkerStatus.WorkLimitReached, RectangularWalker.Generate(42, 0, 1, 1025,
            start, 772, 1371, both, out floor, out steps));
        Assert.Equal(1371, steps);
        Assert.Empty(floor);
    }

    [Theory]
    [InlineData(-1, WalkerStatus.InvalidSettings)]
    [InlineData(1, WalkerStatus.ExitDoesNotFit)]
    public void SparseOverlappingConnectors_ValidateBeforeChargingAnInsufficientBudget(int budget, WalkerStatus expected)
    {
        // Both exits need 770 unique cells, one more than the requested floor.
        Assert.Equal(expected, RectangularWalker.Generate(42, 0, 1, 1025, new VoxelIndex(0, 0, 1024),
            769, budget, WalkerExits.West | WalkerExits.East, out VoxelIndex[] floor, out int steps));
        Assert.Empty(floor);
        Assert.Equal(0, steps);
    }

    private static void AssertReplayAtExactLimit(long sector, int width, int length, VoxelIndex start, int target,
        WalkerExits exits, int expectedSteps, string expectedHash)
    {
        Assert.Equal(WalkerStatus.WorkLimitReached, RectangularWalker.Generate(42, sector, width, length,
            start, target, expectedSteps - 1, exits, out VoxelIndex[] incomplete, out int steps));
        Assert.Equal(expectedSteps - 1, steps);
        Assert.Empty(incomplete);

        Assert.Equal(WalkerStatus.Complete, RectangularWalker.Generate(42, sector, width, length,
            start, target, expectedSteps, exits, out VoxelIndex[] floor, out steps));
        Assert.Equal(expectedSteps, steps);
        Assert.Equal(target, floor.Length);
        Assert.Contains(start, floor);
        byte[] pairs = new byte[2 * target];
        for (int i = 0; i < target; i++)
        {
            VoxelIndex cell = floor[i];
            Assert.True(cell.IsAllocated);
            Assert.InRange(cell.x, 0, width - 1);
            Assert.Equal(0, cell.y);
            Assert.InRange(cell.z, 0, length - 1);
            if (i > 0)
                Assert.True(floor[i - 1].CompareTo(cell) < 0);
            pairs[2 * i] = (byte)cell.x;
            pairs[2 * i + 1] = (byte)cell.z;
        }
        Assert.Equal(expectedHash, Convert.ToHexString(SHA256.HashData(pairs)));
    }

    [Theory]
    [InlineData(0, 1, 0, 0, 0, 1, 0)]
    [InlineData(1, 0, 0, 0, 0, 1, 0)]
    [InlineData(46341, 46341, 0, 0, 0, 1, 0)]
    [InlineData(1, 1, -1, 0, 0, 1, 0)]
    [InlineData(1, 1, 1, 0, 0, 1, 0)]
    [InlineData(1, 1, 0, 1, 0, 1, 0)]
    [InlineData(1, 1, 0, 0, -1, 1, 0)]
    [InlineData(1, 1, 0, 0, 1, 1, 0)]
    [InlineData(1, 1, 0, 0, 0, 0, 0)]
    [InlineData(1, 1, 0, 0, 0, 2, 0)]
    [InlineData(1, 1, 0, 0, 0, 1, -1)]
    public void InvalidDomain_ReturnsNoWorkOrFloor(int width, int length, int x, int y, int z,
        int target, int limit)
    {
        Assert.Equal(WalkerStatus.InvalidSettings, RectangularWalker.Generate(0, 0, width, length,
            new VoxelIndex(x, y, z), target, limit, WalkerExits.None, out VoxelIndex[] floor, out int steps));
        Assert.Equal(0, steps);
        Assert.Empty(floor);
    }

    [Theory]
    [InlineData(long.MinValue, WalkerExits.West, WalkerStatus.InvalidSettings)]
    [InlineData(long.MaxValue, WalkerExits.East, WalkerStatus.InvalidSettings)]
    [InlineData(0L, (WalkerExits)4, WalkerStatus.InvalidSettings)]
    [InlineData(long.MinValue, WalkerExits.East, WalkerStatus.Complete)]
    [InlineData(long.MaxValue, WalkerExits.West, WalkerStatus.Complete)]
    [InlineData(0L, WalkerExits.West | WalkerExits.East, WalkerStatus.Complete)]
    public void SingleCell_RequiresNoMovesButValidatesOpenNeighbor(long sector, WalkerExits exits, WalkerStatus expected)
    {
        Assert.Equal(expected, RectangularWalker.Generate(0, sector, 1, 1, default, 1, 0, exits,
            out VoxelIndex[] floor, out int steps));
        Assert.Equal(0, steps);
        Assert.Equal(expected == WalkerStatus.Complete ? new[] { new VoxelIndex(0, 0, 0) } : Array.Empty<VoxelIndex>(), floor);
    }

    [Theory]
    [InlineData(22, 35, WalkerStatus.ExitDoesNotFit, 0)]
    [InlineData(23, 34, WalkerStatus.WorkLimitReached, 34)]
    [InlineData(23, 35, WalkerStatus.Complete, 35)]
    public void CoincidentConnectorPaths_ChargeRepeatedMovesAndCountUniqueFloor(
        int target, int limit, WalkerStatus expected, int expectedSteps)
    {
        // Feature 2 selects rows 9 and 18. Both routes start at 31 in this one-column grid.
        Assert.Equal(expected, RectangularWalker.Generate(42, 0, 1, 32, new VoxelIndex(0, 0, 31),
            target, limit, WalkerExits.West | WalkerExits.East, out VoxelIndex[] floor, out int steps));
        Assert.Equal(expectedSteps, steps);
        if (expected == WalkerStatus.Complete)
            Assert.Equal(Enumerable.Range(9, 23).Select(z => new VoxelIndex(0, 0, z)), floor);
        else
            Assert.Empty(floor);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    public void WestExit_RequiresBothLegsBeforePublishing(int limit)
    {
        // Start at (16,16), go south 15 cells to row 1 and west 16 cells to the edge.
        Assert.Equal(WalkerStatus.WorkLimitReached, RectangularWalker.Generate(42, 100000001L, 32, 32,
            new VoxelIndex(16, 0, 16), 32, limit, WalkerExits.West, out VoxelIndex[] floor, out int steps));
        Assert.Equal(limit, steps);
        Assert.Empty(floor);
    }

    [Fact]
    public void ZeroSeed_NonPowerOfTwoExitRowsProduceCallerOwnedResults()
    {
        VoxelIndex start = new VoxelIndex(2, 0, 3);
        VoxelIndex[] expected =
        {
            new VoxelIndex(0, 0, 3), new VoxelIndex(1, 0, 3), new VoxelIndex(2, 0, 2),
            new VoxelIndex(2, 0, 3), new VoxelIndex(3, 0, 2), new VoxelIndex(4, 0, 2)
        };
        const WalkerExits both = WalkerExits.West | WalkerExits.East;
        Assert.Equal(WalkerStatus.Complete, RectangularWalker.Generate(0, -1, 5, 7, start,
            6, 5, both, out VoxelIndex[] first, out int steps));
        Assert.Equal(5, steps);
        Assert.Equal(expected, first);
        Assert.Equal(WalkerStatus.Complete, RectangularWalker.Generate(0, -1, 5, 7, start,
            6, 5, both, out VoxelIndex[] second, out _));
        first[0] = default;
        Assert.Equal(expected, second);
    }

    [Fact]
    public void LongThinRegion_ChargesRejectedDirections()
    {
        // For this stream the first proposals are -Z, -Z, -X, +X from the origin.
        Assert.Equal(WalkerStatus.WorkLimitReached, RectangularWalker.Generate(0, -1, int.MaxValue, 1,
            default, 2, 3, WalkerExits.None, out VoxelIndex[] incomplete, out int steps));
        Assert.Equal(3, steps);
        Assert.Empty(incomplete);
        Assert.Equal(WalkerStatus.Complete, RectangularWalker.Generate(0, -1, int.MaxValue, 1,
            default, 2, 4, WalkerExits.None, out VoxelIndex[] complete, out steps));
        Assert.Equal(4, steps);
        Assert.Equal(new[] { new VoxelIndex(0, 0, 0), new VoxelIndex(1, 0, 0) }, complete);
        Assert.True(complete[0].IsAllocated);
    }
}
