using System;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public sealed class GridWorldSelectionTests
{
    [Fact]
    public void AddressAliases_SelectTheWinningRegistrationBeforePresence()
    {
        using GridWorld world = new GridWorld();
        GridConfiguration row = new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 0));
        GridConfiguration sparse = new GridConfiguration(row.BoundsMin, row.BoundsMax, storageKind: GridStorageKind.Sparse);
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(row, "base", int.MinValue), out ushort low));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(sparse, "overlay", int.MaxValue), out ushort high));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(row, "equal", int.MaxValue), out ushort tied));
        Assert.True(world.TryGetGrid(Vector2d.Zero, out VoxelGrid selected));
        Assert.Equal(high, selected.GridIndex);
        Assert.False(world.TryGetGridAndVoxel(Vector3d.Zero, out selected, out Voxel missing));
        Assert.Equal(high, selected.GridIndex);
        Assert.Null(missing);
        Assert.True(world.TryGetClosestGrid(Vector3d.Zero, out VoxelGrid closest));
        Assert.Equal(low, closest.GridIndex);
        Assert.True(world.TryRemoveGrid(high));
        Assert.True(world.TryGetGridAndVoxel(Vector2d.Zero, out selected, out Voxel present));
        Assert.Equal(tied, selected.GridIndex);
        Assert.Equal(tied, present.GridIndex);
    }

    [Fact]
    public void NamedBaselinesAndCoveredCursor_CaptureCoincidentGenerationsIndependently()
    {
        using GridWorld world = new GridWorld();
        GridConfiguration geometry = new GridConfiguration(Vector3d.Zero, Vector3d.Zero);
        GridConfigurationKey key = geometry.ToGridKey();
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(geometry, "left"), out ushort left));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(geometry, "right"), out ushort right));
        Assert.False(world.TryCaptureNavigationBaseline(key, [], out _));
        Assert.False(world.TryCaptureNamedNavigationBaseline("LEFT", key, [], out _));
        Assert.False(world.TryCaptureNamedNavigationBaseline("left", default, [], out _));
        Assert.Throws<ArgumentNullException>(() => world.TryCaptureNamedNavigationBaseline(null, key, [], out _));
        GridCoveredAddressGeneration[] generations = new GridCoveredAddressGeneration[2];
        world.ExecuteNavigationMaintenanceSnapshot(() =>
        {
            foreach (string name in new[] { "left", "right" })
            {
                Assert.True(world.TryCaptureNamedNavigationBaseline(name, key, [new VoxelIndex(0, 0, 0)], out var baseline));
                generations[baseline.GridIndex] = new GridCoveredAddressGeneration(key, baseline.GridIndex,
                    baseline.GridSpawnToken, baseline.GridLastChangeSequence);
            }
        });
        var cursor = new GridCoveredAddressCursor(2);
        var output = new GridCoveredAddress[2];
        Assert.True(world.TryBeginCoveredAddresses(cursor, Vector3d.Zero, Vector3d.Zero, 2));
        Assert.Equal(GridCoveredAddressCursorStatus.Complete, world.AdvanceCoveredAddresses(cursor, generations, output,
            2, 2, 2, out _, out _, out _, out int count));
        Assert.Equal(2, count);
        Assert.Equal(left, output[0].GridIndex);
        Assert.Equal(right, output[1].GridIndex);

        Assert.True(world.TryRemoveGrid(right));
        Assert.True(world.TryBeginCoveredAddresses(cursor, Vector3d.Zero, Vector3d.Zero, 1));
        Assert.Equal(GridCoveredAddressCursorStatus.Stale, world.AdvanceCoveredAddresses(cursor, generations.AsSpan(1), output,
            1, 2, 2, out _, out _, out _, out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EffectiveRadius_UsesEachRegisteredAddressWithinSharedScanCell(bool planar)
    {
        using GridWorld world = new GridWorld();
        GridConfiguration lower = new GridConfiguration(Vector3d.Zero, new Vector3d(4, 1, 0));
        Assert.True(world.TryAddGrid(lower, out ushort low));
        Assert.True(world.TryGetGrid(low, out VoxelGrid grid));
        TestOccupant same = new TestOccupant(Vector3d.Zero);
        foreach (var index in new[] { new VoxelIndex(0, 0, 0), new VoxelIndex(4, 0, 0), new VoxelIndex(3, 1, 0) })
        {
            Assert.True(grid.TryGetVoxel(index, out Voxel voxel));
            Assert.True(grid.TryAddVoxelOccupant(voxel, same));
        }
        GridScanScratch scratch = new GridScanScratch();
        SwiftList<TestOccupant> matches = new SwiftList<TestOccupant>();
        void Scan()
        {
            if (planar)
                GridScanManager.ScanEffectiveRadiusInto(world, Vector2d.Zero, Fixed64.Zero, matches, scratch);
            else
                GridScanManager.ScanEffectiveRadiusInto(world, Vector3d.Zero, Fixed64.Zero, matches, scratch);
        }
        Scan();
        Assert.Equal(planar ? 2 : 3, matches.Count);
        Vector3d far = new Vector3d(4, 0, 0);
        GridConfiguration empty = new GridConfiguration(far, far, storageKind: GridStorageKind.Sparse);
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(empty, "mask", 1), out ushort high));
        Scan();
        Assert.Equal(planar ? 1 : 2, matches.Count);
        Assert.All(matches, occupant => Assert.Same(same, occupant));
        Assert.True(world.TryRemoveGrid(high));
        Scan();
        Assert.Equal(planar ? 2 : 3, matches.Count);
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(lower, "dense", 1), out _));
        Scan();
        Assert.Empty(matches);
        GridScanManager.ScanEffectiveRadiusInto(null, Vector3d.Zero, Fixed64.One, matches, scratch);
        Assert.Empty(matches);
        world.Reset(deactivate: true);
        Scan();
        Assert.Empty(matches);
    }
}
