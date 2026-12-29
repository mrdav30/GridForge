using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public sealed class HexHorizontalAdmissionTests
{
    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void UnrepresentableQuantizedBasisIsRejectedEvenForASingleton(HexOrientation orientation)
    {
        GridConfiguration input = Configuration(Vector3d.Zero, Vector3d.Zero, new Fixed64(800_000_000), orientation);
        Assert.False(input.TryNormalize(out NormalizedGridConfiguration descriptor));
        Assert.Equal(default, descriptor);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void UnrepresentableRelativeSpanIsRejected(HexOrientation orientation)
    {
        Fixed64 low = new Fixed64(-1_500_000_000);
        Fixed64 high = new Fixed64(1_500_000_000);
        Fixed64 radius = new Fixed64(128);
        Assert.False(Configuration(Planar(low, Fixed64.Zero, orientation), Planar(high, Fixed64.Zero, orientation),
            radius, orientation).TryNormalize(out _));
        Assert.False(Configuration(Planar(Fixed64.Zero, low, orientation), Planar(Fixed64.Zero, high, orientation),
            radius, orientation).TryNormalize(out _));
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void ForwardOffsetsMustFitBeforeTranslationIntoNegativeOrigin(HexOrientation orientation)
    {
        Fixed64 low = new Fixed64(-1_500_000_000);
        Fixed64 high = new Fixed64(500_000_000);
        Fixed64 radius = new Fixed64(500_000_000);
        // The authored span fits. Its third outward cell exceeds Fixed64 on
        // either the width axis (~2.598 billion) or the row axis (2.25 billion).
        Assert.False(Configuration(Planar(low, Fixed64.Zero, orientation), Planar(high, Fixed64.Zero, orientation),
            radius, orientation).TryNormalize(out _));
        Assert.False(Configuration(Planar(Fixed64.Zero, low, orientation), Planar(Fixed64.Zero, high, orientation),
            radius, orientation).TryNormalize(out _));
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void TranslatedOutwardCenterIsRejectedBeforeWorldPublication(HexOrientation orientation)
    {
        Fixed64 origin = Fixed64.FromRaw(long.MaxValue - 20);
        Vector3d min = Planar(origin, Fixed64.Zero, orientation);
        Vector3d max = Planar(Fixed64.FromRaw(long.MaxValue - 4), Fixed64.Zero, orientation);
        // Radius 32 raw gives width 55 raw. The next center exceeds MaxValue by 35 raw units.
        GridConfiguration input = Configuration(min, max, Fixed64.FromRaw(32), orientation);
        Assert.False(input.TryNormalize(out NormalizedGridConfiguration descriptor));
        Assert.Equal(default, descriptor);

        using GridWorld world = new GridWorld();
        uint version = world.Version;
        int publications = 0;
        world.OnActiveGridAdded += _ => publications++;
        Assert.False(world.TryAddGrid(input, out ushort rejected));
        Assert.Equal(ushort.MaxValue, rejected);
        Assert.Empty(world.ActiveGrids);
        Assert.Empty(world.BoundsTracker);
        Assert.Equal(version, world.Version);
        Assert.Equal(0UL, world.ChangeSequence);
        Assert.Equal(0, publications);

        Assert.True(world.TryAddGrid(Configuration(min, min, Fixed64.FromRaw(32), orientation),
            new[] { new VoxelIndex(0, 0, 0) }, out ushort slot));
        Assert.Equal((ushort)0, slot);
        Assert.Equal(1L, world.ActiveGrids[slot].SpawnToken);
        Assert.True(world.TryGetVoxel(min, out Voxel originVoxel));
        Assert.Equal(min, originVoxel.WorldPosition);
        Assert.Equal(1, publications);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void OddWidthCentersRoundTripAtTranslatedCoordinateLimits(HexOrientation orientation)
    {
        // Radius 3 raw gives width 5 raw and row spacing 4 raw. At width index 2,
        // row 1 rounds 12.5 raw to 12 and row 3 rounds 17.5 raw to 18.
        Fixed64 widthOrigin = Fixed64.FromRaw(long.MaxValue - 18);
        Fixed64 rowOrigin = Fixed64.FromRaw(long.MinValue + 64);
        Vector3d min = Planar(widthOrigin, rowOrigin, orientation);
        Vector3d middle = Planar(Fixed64.FromRaw(long.MaxValue - 6), Fixed64.FromRaw(long.MinValue + 68), orientation);
        Vector3d max = Planar(Fixed64.MaxValue, Fixed64.FromRaw(long.MinValue + 76), orientation);
        VoxelIndex middleIndex = orientation == HexOrientation.PointyTop ? new VoxelIndex(2, 0, 1) : new VoxelIndex(1, 0, 2);
        VoxelIndex lastIndex = orientation == HexOrientation.PointyTop ? new VoxelIndex(2, 0, 3) : new VoxelIndex(3, 0, 2);
        GridConfiguration input = Configuration(min, max, Fixed64.FromRaw(3), orientation);

        Assert.True(input.TryNormalize(out NormalizedGridConfiguration descriptor));
        Assert.Equal(min, descriptor.Configuration.BoundsMin);
        Assert.Equal(max, descriptor.Configuration.BoundsMax);
        Assert.Equal(lastIndex.x + 1, descriptor.Width);
        Assert.Equal(lastIndex.z + 1, descriptor.Length);
        Assert.Equal(12, descriptor.AddressCount);
        Assert.True(descriptor.Configuration.TryNormalize(out NormalizedGridConfiguration repeated));
        Assert.Equal(descriptor.Key, repeated.Key);

        using GridWorld world = new GridWorld();
        Assert.True(world.TryAddGrid(input, new[] { middleIndex, lastIndex }, out _));
        Assert.True(world.TryGetVoxel(middle, out Voxel midVoxel));
        Assert.Equal(middleIndex, midVoxel.Index);
        Assert.Equal(middle, midVoxel.WorldPosition);
        Assert.True(world.TryGetVoxel(max, out Voxel lastVoxel));
        Assert.Equal(lastIndex, lastVoxel.Index);
        Assert.Equal(max, lastVoxel.WorldPosition);
    }

    private static GridConfiguration Configuration(Vector3d min, Vector3d max, Fixed64 radius, HexOrientation orientation) =>
        new GridConfiguration(min, max, topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: GridTopologyMetrics.Hex(radius, Fixed64.One, orientation),
            layout: new GridLayout(GridStorageKind.Sparse));

    private static Vector3d Planar(Fixed64 widthAxis, Fixed64 rowAxis, HexOrientation orientation) =>
        orientation == HexOrientation.FlatTop
            ? new Vector3d(rowAxis, Fixed64.Zero, widthAxis)
            : new Vector3d(widthAxis, Fixed64.Zero, rowAxis);
}
