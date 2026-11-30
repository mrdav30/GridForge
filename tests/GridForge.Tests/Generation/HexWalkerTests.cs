using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using FixedMathSharp.Random;
using GridForge.Spatial;
using Xunit;

namespace GridForge.Generation.Tests;

public class HexWalkerTests
{
    private const HexWalkerExits All = HexWalkerExits.QNegative | HexWalkerExits.QPositive |
        HexWalkerExits.RNegative | HexWalkerExits.RPositive;

    [Theory]
    [InlineData(42, -17L, -9L, 7, 9, 2, 4, 24, HexWalkerExits.QPositive, 58, "CE5F0481423216B243652D944B443171CA941A8922A98EA2F873E0E4C26CB0DF")]
    [InlineData(42, -17L, -9L, 7, 9, 2, 4, 24, HexWalkerExits.RPositive, 70, "527DCB8583586FA3C6843BA3016DDB349E0F2A3AB1223664F4B6C370AF39EDAF")]
    [InlineData(42, -16L, -9L, 5, 9, 3, 3, 24, HexWalkerExits.QNegative, 84, "3AEBA31BF75EF014E63ABDDFF1F2B25E4F9DD761F04016A2BF057EDF96FD4E2C")]
    [InlineData(42, -17L, -8L, 7, 5, 3, 3, 24, HexWalkerExits.RNegative, 90, "E03CF856A8894E12A866062D474EA43E0B02CFCBBD98A35B367BF3906808780E")]
    [InlineData(0, 0L, 0L, 5, 7, 2, 3, 24, All, 97, "12D29C693CFAED1D58C2AF67646C3D54B65F513EF42A38E154F4A900091669D6")]
    [InlineData(42, 17L, 9L, 7, 9, 2, 4, 24, All, 32, "9585793568845D5ED1EBB7353D7FE726E2D322E67C45DC338298EBB951CE83B7")]
    [InlineData(0, -4294967297L, 4294967298L, 33, 32, 6, 6, 96, All, 134, "376F6A3445E4CFCAD16DB420915BA09117684D29E68F79F94BA360C22F57227E")]
    [InlineData(0, 0L, 0L, 1, 32, 0, 31, 32, All, 62, "DD83948A42335312AB341CC2E35296E266214489C6627C0E099F8D1332141727")]
    [InlineData(42, 0L, 0L, 32, 1, 31, 0, 32, All, 65, "8154BEA603314AEC508426931571891E80333203A1C4707EA52A6FE6B8F62F89")]
    [InlineData(0, 0L, 0L, 3, 3, 1, 1, 6, HexWalkerExits.None, 19, "563CC03592161166D9C99D9ED85466245E955A32A720A9C44441E7E1DFA0648D")]
    public void VersionOne_ReplaysOrderedFloorAtExactBudget(int seed, long sectorQ, long sectorR, int width,
        int length, int q, int r, int target, HexWalkerExits exits, int expectedSteps, string expectedHash)
    {
        Assert.Equal(1, HexWalker.AlgorithmVersion);
        VoxelIndex start = new VoxelIndex(q, 0, r);
        Assert.Equal(WalkerStatus.WorkLimitReached, HexWalker.Generate((ulong)seed, sectorQ, sectorR, width, length,
            start, target, expectedSteps - 1, exits, out VoxelIndex[] floor, out int steps));
        Assert.Equal(expectedSteps - 1, steps);
        Assert.Empty(floor);

        Assert.Equal(WalkerStatus.Complete, HexWalker.Generate((ulong)seed, sectorQ, sectorR, width, length,
            start, target, expectedSteps, exits, out floor, out steps));
        Assert.Equal(expectedSteps, steps);
        Assert.Equal(target, floor.Length);
        byte[] bytes = new byte[12 * target];
        for (int i = 0; i < floor.Length; i++)
        {
            VoxelIndex cell = floor[i];
            Assert.True(cell.IsAllocated);
            Assert.Equal(0, cell.y);
            Assert.InRange(cell.x, 0, width - 1);
            Assert.InRange(cell.z, 0, length - 1);
            if (i > 0)
                Assert.True(floor[i - 1].CompareTo(cell) < 0);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 12), cell.x);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 12 + 4), cell.y);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 12 + 8), cell.z);
        }
        Assert.Equal(expectedHash, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    [Theory]
    [InlineData(long.MinValue, 0L, HexWalkerExits.QNegative, WalkerStatus.InvalidSettings)]
    [InlineData(long.MaxValue, 0L, HexWalkerExits.QPositive, WalkerStatus.InvalidSettings)]
    [InlineData(0L, long.MinValue, HexWalkerExits.RNegative, WalkerStatus.InvalidSettings)]
    [InlineData(0L, long.MaxValue, HexWalkerExits.RPositive, WalkerStatus.InvalidSettings)]
    [InlineData(0L, 0L, (HexWalkerExits)16, WalkerStatus.InvalidSettings)]
    [InlineData(long.MinValue, long.MaxValue, HexWalkerExits.QPositive | HexWalkerExits.RNegative, WalkerStatus.Complete)]
    [InlineData(long.MaxValue, long.MinValue, HexWalkerExits.QNegative | HexWalkerExits.RPositive, WalkerStatus.Complete)]
    public void SingletonAtSignedLimits_ValidatesEachRequestedNeighbor(long q, long r, HexWalkerExits exits, WalkerStatus status)
    {
        Assert.Equal(status, HexWalker.Generate(0, q, r, 1, 1, default, 1, 0, exits, out VoxelIndex[] floor, out int steps));
        Assert.Equal(0, steps);
        if (status == WalkerStatus.Complete)
            Assert.True(Assert.Single(floor).IsAllocated);
        else
            Assert.Empty(floor);
    }

    [Theory]
    [InlineData(0, 7, 0, 0, 1, 0)]
    [InlineData(int.MaxValue, 2, 0, 0, 1, 0)]
    [InlineData(2, 3, 0, 1, 1, 0)]
    [InlineData(2, 3, -1, 0, 1, 0)]
    [InlineData(2, 3, 0, 0, 7, 0)]
    [InlineData(2, 3, 0, 0, 1, -1)]
    public void InvalidSettings_DoNoWork(int width, int length, int q, int layer, int target, int budget)
    {
        Assert.Equal(WalkerStatus.InvalidSettings, HexWalker.Generate(42, 0, 0, width, length,
            new VoxelIndex(q, layer, 0), target, budget, All, out VoxelIndex[] floor, out int steps));
        Assert.Equal(0, steps);
        Assert.Empty(floor);
    }

    [Theory]
    [InlineData(15, 0, WalkerStatus.ExitDoesNotFit, 0)]
    [InlineData(16, 22, WalkerStatus.WorkLimitReached, 22)]
    [InlineData(16, 23, WalkerStatus.Complete, 23)]
    public void CoincidentCornerExits_CountTheUnionAndChargeBothRoutes(int target, int budget,
        WalkerStatus expected, int expectedSteps)
    {
        // Q- and R- both require (0,0). Four routes from (2,4) visit 16 cells in 23 moves.
        Assert.Equal(expected, HexWalker.Generate(42, 17, 9, 7, 9, new VoxelIndex(2, 0, 4), target, budget,
            All, out VoxelIndex[] floor, out int steps));
        Assert.Equal(expectedSteps, steps);
        Assert.Equal(expected == WalkerStatus.Complete ? target : 0, floor.Length);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 0)]
    [InlineData(2, 0, 0)]
    [InlineData(3, 0, 0)]
    [InlineData(4, -1, 1)]
    [InlineData(5, 0, 1)]
    [InlineData(6, 1, 0)]
    [InlineData(7, 1, -1)]
    [InlineData(8, 0, -1)]
    [InlineData(9, -1, 0)]
    public void RawWord_UsesTheVersionedSixDirectionOrder(int word, int q, int r) =>
        Assert.Equal(new VoxelIndex(q, 0, r), HexWalkerMove.FromWord(new VoxelIndex(0, 0, 0), (ulong)word));

    [Theory]
    [InlineData(1, WalkerStatus.WorkLimitReached)]
    [InlineData(2, WalkerStatus.Complete)]
    public void RejectionAtBudgetBoundary_ConsumesExactlyOneWord(int budget, WalkerStatus expected)
    {
        Assert.Equal(expected, PlanarWalker.Generate(3, 1, new VoxelIndex(1, 0, 0), 2, budget,
            ReadOnlySpan<VoxelIndex>.Empty, 1, 0L, new RejectedThenEast(), out VoxelIndex[] floor, out int steps));
        Assert.Equal(budget, steps);
        Assert.Equal(expected == WalkerStatus.Complete ? new[] { new VoxelIndex(1, 0, 0), new VoxelIndex(2, 0, 0) }
            : Array.Empty<VoxelIndex>(), floor);
    }

    private struct RejectedThenEast : IPlanarWalkerMove
    {
        private int _draws;
        public DeterministicRandom CreateRandom() => default;
        public VoxelIndex Next(VoxelIndex position, ref DeterministicRandom random) => HexWalkerMove.FromWord(position, _draws++ == 0 ? 3UL : 6UL);
    }

    [Fact]
    public void HugeSparseStrip_RejectsUnderfilledCorridorAndChargesShortBudgetWithoutScratch()
    {
        const int width = int.MaxValue;
        Assert.Equal(WalkerStatus.ExitDoesNotFit, HexWalker.Generate(0, 0, 0, width, 1, default, 2, 1,
            HexWalkerExits.QPositive, out _, out int steps));
        Assert.Equal(0, steps);
        HexWalker.Generate(0, 0, 0, width, 1, default, width, 1, All, out _, out _);
        long before = GC.GetAllocatedBytesForCurrentThread();
        WalkerStatus status = HexWalker.Generate(0, 0, 0, width, 1, default, width, 1, All,
            out VoxelIndex[] floor, out steps);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(WalkerStatus.WorkLimitReached, status);
        Assert.Empty(floor);
        Assert.Equal(1, steps);
        Assert.Equal(0L, bytes);
    }

    [Fact]
    public void Regenerating_ReturnsIndependentArrays()
    {
        HexWalker.Generate(0, 0, 0, 3, 3, new VoxelIndex(1, 0, 1), 6, 19, HexWalkerExits.None, out VoxelIndex[] first, out _);
        HexWalker.Generate(0, 0, 0, 3, 3, new VoxelIndex(1, 0, 1), 6, 19, HexWalkerExits.None, out VoxelIndex[] second, out _);
        Assert.NotSame(first, second);
        VoxelIndex saved = second[0];
        first[0] = default;
        Assert.True(saved.IsAllocated);
        Assert.True(second[0].IsAllocated);
        Assert.Equal(saved, second[0]);
    }
}
