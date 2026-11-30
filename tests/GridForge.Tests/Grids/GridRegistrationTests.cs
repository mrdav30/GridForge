using System;
using System.Globalization;
using System.Text.Json;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Spatial;
using Xunit;
#if !GRIDFORGE_DISABLE_MEMORYPACK
using MemoryPack;
#endif

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public class GridRegistrationTests
{
    private static readonly GridConfiguration Row = new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 0));
    private const string RowName = "gf1/0/0/0/8589934592/0/0/0/0/4294967296/4294967296/4294967296/1/0";

    [Fact]
    public void DerivedNamesUseNormalizedKeyAndSignedPriority()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-EG");
            GridConfiguration unsnapped = new GridConfiguration(
                Vector3d.FromDouble(0.25, 0, 0), Vector3d.FromDouble(1.75, 0, 0));
            Assert.True(world.TryAddGrid(unsnapped, out ushort slot));
            Assert.True(world.TryGetNamedGrid(RowName, out VoxelGrid grid));
            Assert.Equal(slot, grid.GridIndex);
            Assert.Equal(RowName, grid.Name);
            Assert.Equal(0, grid.Priority);

            GridConfiguration sparse = new GridConfiguration(Row.BoundsMin, Row.BoundsMax, 16, storageKind: GridStorageKind.Sparse);
            Assert.False(world.TryAddGrid(sparse, new[] { new VoxelIndex(1, 0, 0) }, out ushort existing));
            Assert.Equal(slot, existing);
            Assert.False(world.TryRegisterGrid(new GridRegistrationDefinition(sparse, RowName, 100), out existing));
            Assert.Equal(slot, existing);
            Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(sparse, priority: int.MinValue),
                new bool[3, 1, 1], out ushort sparseSlot));
            string sparseName = RowName.Substring(0, RowName.Length - 1) + "-2147483648";
            Assert.True(world.TryGetNamedGrid(sparseName, out VoxelGrid overlay));
            Assert.Equal(sparseSlot, overlay.GridIndex);
            Assert.Equal(int.MinValue, overlay.Priority);
            Assert.False(overlay.TryGetVoxel(1, 0, 0, out _));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void SharedGeometryHasOneLegacyBindingOnlyWhileUnique()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfigurationKey key = Row.ToGridKey();
        GridEventInfo[] events = new GridEventInfo[8];
        int count = 0;
        bool[] matched = new bool[8];
        world.OnChangeCommitted += info =>
        {
            events[count] = info;
            matched[count++] = world.TryGetNamedGrid(info.Name, out VoxelGrid grid)
                && info.GridSpawnToken == grid.SpawnToken;
        };
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(Row, "A", int.MinValue), out ushort a));
        Assert.Equal(a, world.BoundsTracker[key]);
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(Row, "a", int.MaxValue), out ushort b));
        Assert.False(world.BoundsTracker.ContainsKey(key));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(Row, " A ", 1), out ushort c));
        Assert.False(world.BoundsTracker.ContainsKey(key));
        Assert.False(world.TryCaptureNavigationBaseline(key, Array.Empty<VoxelIndex>(), out _));
        Assert.True(world.TryGetNamedGrid("A", out VoxelGrid lower));
        Assert.True(lower.TryGetVoxel(1, 0, 0, out Voxel voxel));
        WorldVoxelIndex oldIdentity = voxel.WorldIndex;
        Assert.False(world.TryRegisterGrid(new GridRegistrationDefinition(Row, "A", 4), out ushort existing));
        Assert.Equal(a, existing);
        Assert.Equal(3UL, world.ChangeSequence);

        Assert.True(world.TryRemoveGrid(a));
        Assert.Null(lower.Name);
        Assert.Equal(0, lower.Priority);
        Assert.False(world.BoundsTracker.ContainsKey(key));
        Assert.False(world.TryGetNamedGrid("A", out _));
        Assert.True(world.TryRemoveGrid(c));
        Assert.Equal(b, world.BoundsTracker[key]);
        Assert.True(world.TryCaptureNavigationBaseline(key, Array.Empty<VoxelIndex>(), out var baseline));
        Assert.Equal(b, baseline.GridIndex);
        Assert.True(world.TryRemoveGrid(b));
        Assert.False(world.BoundsTracker.ContainsKey(key));
        Assert.False(world.TryRegisterGrid(new GridRegistrationDefinition(default, "A"), out ushort rejected));
        Assert.Equal(ushort.MaxValue, rejected);
        Assert.False(world.TryGetNamedGrid("A", out _));
        Assert.Equal(6UL, world.ChangeSequence);

        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(Row, "A", 12), out _));
        Assert.False(world.TryGetGrid(oldIdentity, out _));
        Assert.False(world.TryGetNamedGrid(null, out VoxelGrid missing));
        Assert.Null(missing);
        world.Reset(deactivate: true);
        Assert.False(world.TryGetNamedGrid("A", out _));
        Assert.Empty(world.BoundsTracker);
        Assert.Equal(new[] { "A", "a", " A ", "A", " A ", "a", "A", null },
            Array.ConvertAll(events, e => e.Name));
        Assert.Equal(new[] { int.MinValue, int.MaxValue, 1, int.MinValue, 1, int.MaxValue, 12, 0 },
            Array.ConvertAll(events, e => e.Priority));
        Assert.Equal(new[] { true, true, true, false, false, false, true, false }, matched);
    }

    [Fact]
    public void InterruptedResetRetainsNamesForSurvivorsAndCanBeRetried()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(Row, "released"), out _));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(Row, "fault"), out ushort faultSlot));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(Row, "survivor"), out ushort survivorSlot));
        Assert.True(world.TryGetNamedGrid("fault", out VoxelGrid grid));
        Assert.True(grid.TryGetVoxel(0, 0, 0, out Voxel voxel));
        Assert.True(voxel.TryAddPartition(new ThrowOnRemovePartition()));

        using (DiagnosticCaptureScope diagnostics = new DiagnosticCaptureScope())
        {
            InvalidOperationException failure = new InvalidOperationException("diagnostic sink failed");
            GridForgeLogger.LogHandler = (_, _, _) => throw failure;
            Assert.Same(failure, Record.Exception(() => world.Reset()));
        }
        Assert.False(world.TryGetNamedGrid("released", out _));
        Assert.True(world.TryGetNamedGrid("fault", out VoxelGrid fault));
        Assert.Equal(faultSlot, fault.GridIndex);
        Assert.True(world.TryGetNamedGrid("survivor", out VoxelGrid survivor));
        Assert.Equal(survivorSlot, survivor.GridIndex);
        Assert.False(world.TryRegisterGrid(new GridRegistrationDefinition(Row, "survivor"), out ushort existing));
        Assert.Equal(survivorSlot, existing);
        Assert.False(world.BoundsTracker.ContainsKey(Row.ToGridKey()));
        world.Reset();
        Assert.Empty(world.ActiveGrids);
        Assert.False(world.TryGetNamedGrid("survivor", out _));
    }

    [Fact]
    public void ReentrantSameNameReplacementPreservesTheRemovedRegistrationSnapshot()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(Row, "floor", -1), out ushort original));
        Assert.True(world.TryGetGrid(original, out VoxelGrid grid));
        long oldToken = grid.SpawnToken;
        bool added = false;
        world.OnActiveGridRemoved += info =>
            added = world.TryRegisterGrid(new GridRegistrationDefinition(Row, "floor", 20), out _);
        GridEventInfo removed = default;
        GridEventInfo replacement = default;
        world.OnChangeCommitted += info =>
        {
            if (info.ChangeKind == GridEventKind.GridRemoved)
                removed = info;
            if (info.ChangeKind == GridEventKind.GridAdded)
                replacement = info;
        };

        Assert.True(world.TryRemoveGrid(original));
        Assert.True(added);
        Assert.Equal("floor", removed.Name);
        Assert.Equal(-1, removed.Priority);
        Assert.Equal(oldToken, removed.GridSpawnToken);
        Assert.Equal("floor", replacement.Name);
        Assert.Equal(20, replacement.Priority);
        Assert.True(world.TryGetNamedGrid("floor", out VoxelGrid current));
        Assert.Equal(current.SpawnToken, replacement.GridSpawnToken);
        Assert.NotEqual(oldToken, current.SpawnToken);
        Assert.Equal(removed.ChangeSequence + 1, replacement.ChangeSequence);
    }

    [Fact]
    public void AmbiguityCanRecurAfterCollapseAndResetClearsSharedGroups()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridRegistrationDefinition a = new GridRegistrationDefinition(Row, "lower");
        GridRegistrationDefinition b = new GridRegistrationDefinition(Row, "upper");
        Assert.True(world.TryRegisterGrid(a, out ushort lower));
        Assert.True(world.TryRegisterGrid(b, out ushort overlay));
        Assert.True(world.TryRemoveGrid(overlay));
        Assert.Equal(lower, world.BoundsTracker[Row.ToGridKey()]);
        Assert.True(world.TryRegisterGrid(b, out _));
        Assert.False(world.BoundsTracker.ContainsKey(Row.ToGridKey()));
        world.Reset();
        Assert.False(world.TryGetNamedGrid("upper", out _));
        Assert.True(world.TryRegisterGrid(a, out ushort fresh));
        Assert.Equal(fresh, world.BoundsTracker[Row.ToGridKey()]);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t")]
    public void InvalidExplicitNamesNeverAcquireASlot(string name)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Assert.False(world.TryRegisterGrid(new GridRegistrationDefinition(Row, name), out ushort slot));
        Assert.Equal(ushort.MaxValue, slot);
        Assert.Equal(0UL, world.ChangeSequence);
    }

    [Fact]
    public void FailedSparseReplacementKeepsNamedResidentAndSequence()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration sparse = new GridConfiguration(Row.BoundsMin, Row.BoundsMax, storageKind: GridStorageKind.Sparse);
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(sparse, "old"), new[] { new VoxelIndex(1, 0, 0) }, out _));
        ulong sequence = world.ChangeSequence;
        Assert.False(world.TryRegisterGrid(new GridRegistrationDefinition(sparse, "new"), new bool[1, 1, 1], out ushort slot));
        Assert.Equal(ushort.MaxValue, slot);
        Assert.False(world.TryGetNamedGrid("new", out _));
        Assert.True(world.TryGetNamedGrid("old", out VoxelGrid grid));
        Assert.True(grid.TryGetVoxel(1, 0, 0, out _));
        Assert.Equal(sequence, world.ChangeSequence);
    }

    [Fact]
    public void DefinitionWireRoundTripsAndAdmissionRejectsUnknownVersions()
    {
        GridRegistrationDefinition authored = new GridRegistrationDefinition(Row, " A ", int.MinValue);
        void Check(GridRegistrationDefinition restored)
        {
            Assert.Equal(1, restored.Version);
            Assert.Equal(Row, restored.Configuration);
            Assert.Equal(" A ", restored.Name);
            Assert.Equal(int.MinValue, restored.Priority);
        }

        Check(JsonSerializer.Deserialize<GridRegistrationDefinition>(JsonSerializer.Serialize(authored)));
#if !GRIDFORGE_DISABLE_MEMORYPACK
        Check(MemoryPackSerializer.Deserialize<GridRegistrationDefinition>(MemoryPackSerializer.Serialize(authored)));
#endif
        string geometry = JsonSerializer.Serialize(Row);
        GridRegistrationDefinition omitted = JsonSerializer.Deserialize<GridRegistrationDefinition>(
            "{\"Version\":1,\"Configuration\":" + geometry + "}");
        Assert.Null(omitted.Name);
        Assert.Equal(0, omitted.Priority);

        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Assert.True(world.TryRegisterGrid(omitted, out _));
        GridRegistrationDefinition future = JsonSerializer.Deserialize<GridRegistrationDefinition>(
            "{\"Version\":2,\"Configuration\":" + geometry + "}");
        Assert.Equal(2, future.Version);
        Assert.False(world.TryRegisterGrid(future, out ushort rejected));
        Assert.Equal(ushort.MaxValue, rejected);
        Assert.Equal(1UL, world.ChangeSequence);
    }
}
