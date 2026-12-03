using System;
using System.Threading;
using System.Threading.Tasks;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Spatial;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public sealed class VoxelPartitionOwnershipTests
{
    [Fact]
    public void AttachedPartitionRejectsAnotherWorldWithoutCallbacksAndCanMoveAfterRemoval()
    {
        using GridWorld firstWorld = GridWorldTestFactory.CreateWorld();
        using GridWorld secondWorld = GridWorldTestFactory.CreateWorld();
        Voxel first = AddVoxel(firstWorld);
        Voxel second = AddVoxel(secondWorld);
        var partition = new CallbackPartition();

        Assert.False(partition.IsPartitioned);
        Assert.True(first.TryAddPartition(partition));
        Assert.False(second.TryAddPartition(partition));
        Assert.True(partition.IsPartitioned);
        Assert.Equal(1, partition.AddCalls);
        Assert.Equal(0, partition.RemoveCalls);
        Assert.Equal(first.WorldIndex, partition.WorldIndex);
        Assert.Same(partition, first.GetPartitionOrDefault<CallbackPartition>());
        Assert.False(second.HasPartition<CallbackPartition>());

        Assert.True(first.TryRemovePartition<CallbackPartition>());
        Assert.False(partition.IsPartitioned);
        Assert.Equal(first.WorldIndex, partition.WorldIndex);
        Assert.Equal(1, partition.RemoveCalls);
        Assert.True(second.TryAddPartition(partition));
        Assert.Equal(second.WorldIndex, partition.WorldIndex);
        Assert.True(second.TryRemovePartition<CallbackPartition>());
        Assert.Equal(2, partition.RemoveCalls);
    }

    [Fact]
    public void DistinctEqualPartitionsCanAttachToVoxelsWithTheSameIndex()
    {
        var first = new Voxel();
        var second = new Voxel();
        var original = new EqualPartition();
        var independent = new EqualPartition();

        Assert.True(first.TryAddPartition(original));
        Assert.False(second.TryAddPartition(original));
        Assert.True(second.TryAddPartition(independent));
        Assert.Same(original, first.GetPartitionOrDefault<EqualPartition>());
        Assert.Same(independent, second.GetPartitionOrDefault<EqualPartition>());
        Assert.True(first.TryRemovePartition<EqualPartition>());
        Assert.True(second.TryRemovePartition<EqualPartition>());
        Assert.True(second.TryAddPartition(original));
        Assert.True(second.TryRemovePartition<EqualPartition>());
    }

    [Fact]
    public void ThrowingAddCallbackReleasesClaimAfterRejectingAnAlias()
    {
        var first = new Voxel();
        var second = new Voxel();
        var partition = new CallbackPartition();
        bool? added = null;
        partition.Add = () =>
        {
            partition.Add = null;
            added = second.TryAddPartition(partition);
            throw new InvalidOperationException("attachment failed");
        };

        Assert.False(first.TryAddPartition(partition));
        Assert.Equal(false, added);
        Assert.False(partition.IsPartitioned);
        Assert.False(first.HasPartition<CallbackPartition>());
        Assert.False(second.HasPartition<CallbackPartition>());
        Assert.True(second.TryAddPartition(partition));
        Assert.True(second.TryRemovePartition<CallbackPartition>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RemovalRetainsClaimThroughThrowingCallback(bool bulk)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Voxel first = AddVoxel(world);
        var second = new Voxel();
        var partition = new CallbackPartition();
        bool? published = null;
        bool? added = null;
        partition.Remove = () =>
        {
            partition.Remove = null;
            published = partition.IsPartitioned;
            added = second.TryAddPartition(partition);
            throw new InvalidOperationException("removal failed");
        };
        Assert.True(first.TryAddPartition(partition));

        if (bulk)
            Assert.True(world.TryRemoveGrid(first.WorldIndex.GridIndex));
        else
            Assert.True(first.TryRemovePartition<CallbackPartition>());

        Assert.Equal(bulk, published);
        Assert.Equal(false, added);
        Assert.False(partition.IsPartitioned);
        Assert.False(first.HasPartition<CallbackPartition>());
        Assert.False(second.HasPartition<CallbackPartition>());
        Assert.True(second.TryAddPartition(partition));
        Assert.True(second.TryRemovePartition<CallbackPartition>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DetachDuringAttachmentPreservesReplacementAndReleasesOriginal(bool throwAfterReplacement)
    {
        var first = new Voxel();
        var second = new Voxel();
        var partition = new CallbackPartition();
        var replacement = new CallbackPartition();
        bool? removed = null;
        bool? replaced = null;
        bool? added = null;
        partition.Add = () =>
        {
            partition.Add = null;
            removed = first.TryRemovePartition<CallbackPartition>();
            replaced = first.TryAddPartition(replacement);
            added = second.TryAddPartition(partition);
            if (throwAfterReplacement)
                throw new InvalidOperationException("replacement was published");
        };

        Assert.False(first.TryAddPartition(partition));
        Assert.Equal(true, removed);
        Assert.Equal(true, replaced);
        Assert.Equal(false, added);
        Assert.Same(replacement, first.GetPartitionOrDefault<CallbackPartition>());
        Assert.True(second.TryAddPartition(partition));
        Assert.True(first.TryRemovePartition<CallbackPartition>());
        Assert.True(second.TryRemovePartition<CallbackPartition>());
    }

    [Fact]
    public async Task ConcurrentRemovalWithdrawsPublicationBeforeItsCallbackReturns()
    {
        var first = new Voxel();
        var second = new Voxel();
        var partition = new CallbackPartition();
        using var removalStarted = new ManualResetEventSlim();
        using var finishRemoval = new ManualResetEventSlim();
        Task<bool> removal = null;
        bool removed = false;
        bool overlapped = false;
        partition.Remove = () =>
        {
            removalStarted.Set();
            finishRemoval.Wait();
        };
        partition.Add = () =>
        {
            removal = Task.Run(first.TryRemovePartition<CallbackPartition>);
            overlapped = removalStarted.Wait(TimeSpan.FromSeconds(10));
        };

        try
        {
            Assert.False(first.TryAddPartition(partition));
            Assert.True(overlapped);
            Assert.False(partition.IsPartitioned);
            Assert.False(first.HasPartition<CallbackPartition>());
            Assert.False(second.TryAddPartition(partition));
        }
        finally
        {
            finishRemoval.Set();
            if (removal != null)
                removed = await removal;
        }

        Assert.True(removed);
        partition.Add = null;
        partition.Remove = null;
        Assert.True(second.TryAddPartition(partition));
        Assert.True(second.TryRemovePartition<CallbackPartition>());
    }

    [Fact]
    public void BulkRemovalRetainsAllClaimsWhileLaterCallbacksCanStillObserveEarlierEntries()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Voxel first = AddVoxel(world);
        var second = new Voxel();
        var earlier = new TestPartition();
        var later = new CallbackPartition();
        bool? added = null;
        TestPartition observed = null;
        later.Remove = () =>
        {
            observed = first.GetPartitionOrDefault<TestPartition>();
            added = second.TryAddPartition(earlier);
        };
        Assert.True(first.TryAddPartition(earlier));
        Assert.True(first.TryAddPartition(later));

        Assert.True(world.TryRemoveGrid(first.WorldIndex.GridIndex));
        Assert.Same(earlier, observed);
        Assert.Equal(false, added);
        Assert.True(second.TryAddPartition(earlier));
        Assert.True(second.TryRemovePartition<TestPartition>());
    }

    private static Voxel AddVoxel(GridWorld world)
    {
        Assert.True(world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.Zero), out ushort slot));
        Assert.True(world.ActiveGrids[slot].TryGetVoxel(Vector3d.Zero, out Voxel voxel));
        return voxel;
    }

    private sealed class EqualPartition : VoxelPartition
    {
        public override bool Equals(object obj) => obj is EqualPartition;
        public override int GetHashCode() => 1;
    }

    private sealed class CallbackPartition : VoxelPartition
    {
        public int AddCalls { get; private set; }
        public int RemoveCalls { get; private set; }
        public Action Add { get; set; }
        public Action Remove { get; set; }

        protected override void OnAddToVoxel(Voxel voxel)
        {
            AddCalls++;
            Add?.Invoke();
        }

        protected override void OnRemoveFromVoxel(Voxel voxel)
        {
            RemoveCalls++;
            Remove?.Invoke();
        }
    }
}
