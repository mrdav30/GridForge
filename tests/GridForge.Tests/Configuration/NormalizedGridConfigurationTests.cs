using System;
using System.Runtime.InteropServices;
using Chronicler.Diagnostics;
using FixedMathSharp;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using Xunit;
#if !GRIDFORGE_DISABLE_MEMORYPACK
using MemoryPack;
#endif

namespace GridForge.Configuration.Tests;

[Collection("GridForgeCollection")]
public class NormalizedGridConfigurationTests
{
    [Fact]
    public void RectangularAdmission_RestoredReversedComponent_OrdersBeforeSnapping()
    {
        Vector3d first = Vector3d.FromDouble(2.25, 0.25, 0);
        Vector3d second = Vector3d.FromDouble(0.25, 1.25, 0);
        GridConfiguration authored = new(first, second);
        // An unmanaged configuration payload can preserve corners that bypassed the constructor.
#if GRIDFORGE_DISABLE_MEMORYPACK
        byte[] bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in authored, 1)).ToArray();
#else
        byte[] bytes = MemoryPackSerializer.Serialize(authored);
#endif
        MemoryMarshal.Write(bytes.AsSpan((int)Marshal.OffsetOf<GridConfiguration>(nameof(GridConfiguration.BoundsMin))), in first);
        MemoryMarshal.Write(bytes.AsSpan((int)Marshal.OffsetOf<GridConfiguration>(nameof(GridConfiguration.BoundsMax))), in second);
#if GRIDFORGE_DISABLE_MEMORYPACK
        GridConfiguration restored = MemoryMarshal.Read<GridConfiguration>(bytes);
#else
        GridConfiguration restored = MemoryPackSerializer.Deserialize<GridConfiguration>(bytes);
#endif
        Assert.Equal(first, restored.BoundsMin);
        Assert.Equal(second, restored.BoundsMax);
        Assert.True(restored.TryNormalize(out NormalizedGridConfiguration descriptor));
        Assert.Equal(Vector3d.Zero, descriptor.Configuration.BoundsMin);
        Assert.Equal(new Vector3d(3, 2, 0), descriptor.Configuration.BoundsMax);
        Assert.Equal(12, descriptor.AddressCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void RectangularAdmission_RejectsUnrepresentableCenterSpan(int axis)
    {
        Vector3d min = Vector3d.Zero;
        Vector3d max = Vector3d.Zero;
        min[axis] = new Fixed64(-1_500_000_000);
        max[axis] = new Fixed64(1_500_000_000);
        GridConfiguration input = new(min, max, topologyMetrics: GridTopologyMetrics.Rectangular(new Fixed64(128)));

        Assert.False(input.TryNormalize(out NormalizedGridConfiguration descriptor));
        Assert.Equal(default, descriptor);
    }

    [Fact]
    public void RectangularAdmission_RejectsCoarseSpanBeforeRegistration()
    {
        using GridWorld world = new();
        int additions = 0;
        world.OnActiveGridAdded += _ => additions++;
        uint initialVersion = world.Version;
        GridConfiguration oversized = new(
            new Vector3d(-1_500_000_000, 0, 0),
            new Vector3d(1_500_000_000, 0, 0),
            topologyMetrics: GridTopologyMetrics.Rectangular(new Fixed64(128)),
            storageKind: GridStorageKind.Sparse);
        VoxelIndex origin = new(0, 0, 0);

        Assert.False(world.TryAddGrid(oversized, new[] { origin }, out ushort rejected));
        Assert.Equal(ushort.MaxValue, rejected);
        Assert.Equal(initialVersion, world.Version);
        Assert.Equal(0UL, world.ChangeSequence);
        Assert.Empty(world.ActiveGrids);
        Assert.Empty(world.BoundsTracker);
        Assert.Equal(0, additions);

        GridConfiguration valid = new(Vector3d.Zero, Vector3d.Zero, storageKind: GridStorageKind.Sparse);
        Assert.True(world.TryAddGrid(valid, new[] { origin }, out ushort slot));
        Assert.Equal((ushort)0, slot);
        Assert.Equal(1L, world.ActiveGrids[slot].SpawnToken);
        Assert.True(world.TryGetVoxel(Vector3d.Zero, out Voxel voxel));
        Assert.Equal(origin, voxel.Index);
        Assert.Equal(1, additions);
    }

    [Theory]
    [InlineData(-4)]
    [InlineData(4)]
    public void RectangularAdmission_TinyCellsAtDistantLatticeIndex_RoundTrip(int coordinate)
    {
        Fixed64 edge = Fixed64.FromRaw(2);
        Fixed64 center = new(coordinate);
        Vector3d min = new(center - Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero);
        Vector3d max = new(center + Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero);
        GridConfiguration input = new(min, max,
            topologyMetrics: GridTopologyMetrics.Rectangular(edge, Fixed64.One, Fixed64.One),
            storageKind: GridStorageKind.Sparse);
        Vector3d first = new(center - edge, Fixed64.Zero, Fixed64.Zero);
        Vector3d last = new(center + edge, Fixed64.Zero, Fixed64.Zero);
        VoxelIndex lastIndex = new(2, 0, 0);

        Assert.True(input.TryNormalize(out NormalizedGridConfiguration descriptor));
        Assert.Equal(3, descriptor.AddressCount);
        Assert.Equal(first, descriptor.Configuration.BoundsMin);
        Assert.Equal(last, descriptor.Configuration.BoundsMax);
        using GridWorld world = new();
        Assert.True(world.TryAddGrid(input, new[] { lastIndex }, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.True(world.TryGetVoxel(last, out Voxel voxel));
        Assert.Equal(lastIndex, voxel.Index);
        Assert.Equal(last, voxel.WorldPosition);
        Assert.Equal((last, last), grid.NormalizeBounds(last, last));
    }

    [Theory]
    [InlineData(-128)]
    [InlineData(128)]
    public void RectangularAdmission_RawNeighborsOfCoarseCenter_SnapOutward(int coordinate)
    {
        Fixed64 center = new(coordinate);
        GridConfiguration input = new(
            new Vector3d(center - Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero),
            new Vector3d(center + Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero),
            topologyMetrics: GridTopologyMetrics.Rectangular(new Fixed64(128)));

        Assert.True(input.TryNormalize(out NormalizedGridConfiguration descriptor));
        Assert.Equal(3, descriptor.Width);
        Assert.Equal(new Vector3d(coordinate - 128, 0, 0), descriptor.Configuration.BoundsMin);
        Assert.Equal(new Vector3d(coordinate + 128, 0, 0), descriptor.Configuration.BoundsMax);
    }

    [Theory]
    [InlineData(long.MinValue)]
    [InlineData(long.MaxValue)]
    public void RectangularAdmission_RejectsUnrepresentableOutwardSnap(long raw)
    {
        Vector3d point = new(Fixed64.FromRaw(raw), Fixed64.Zero, Fixed64.Zero);
        GridConfiguration input = new(point, point,
            topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3)));

        Assert.False(input.TryNormalize(out NormalizedGridConfiguration descriptor));
        Assert.Equal(default, descriptor);
    }

    [Fact]
    public void RectangularAdmission_FloorAndLookupKeepPointBelowWideCellBoundary()
    {
        using GridWorld world = new();
        GridConfiguration input = new(Vector3d.Zero, new Vector3d(256, 0, 0),
            scanCellSize: 1, topologyMetrics: GridTopologyMetrics.Rectangular(new Fixed64(128)));
        Assert.True(world.TryAddGrid(input, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        Vector3d point = new(new Fixed64(128) - Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero);

        Assert.Equal(Vector3d.Zero, grid.FloorToGrid(point));
        Assert.Equal((0, 0, 0), grid.SnapToScanCell(point));
        Vector3d beforeOrigin = new(-Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero);
        Assert.Equal((-1, 0, 0), grid.SnapToScanCell(beforeOrigin));
        Assert.True(world.TryGetVoxel(point, out Voxel voxel));
        Assert.Equal(new VoxelIndex(0, 0, 0), voxel.Index);
    }

    [Fact]
    public void RectangularAdmission_CeilingKeepsPointAboveWideCellBoundary()
    {
        using GridWorld world = new();
        GridConfiguration input = new(Vector3d.Zero, new Vector3d(256, 0, 0),
            topologyMetrics: GridTopologyMetrics.Rectangular(new Fixed64(128)));
        Assert.True(world.TryAddGrid(input, out ushort slot));
        Vector3d point = new(new Fixed64(128) + Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero);

        Assert.Equal(new Vector3d(256, 0, 0), world.ActiveGrids[slot].CeilToGrid(point));
    }

    [Fact]
    public void RectangularAdmission_EnforcesInclusiveDimensionLimitWithSmallestMetric()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(Fixed64.MinIncrement);
        GridConfiguration supported = new(Vector3d.Zero,
            new Vector3d(Fixed64.FromRaw(int.MaxValue - 1L), Fixed64.Zero, Fixed64.Zero),
            topologyMetrics: metrics);
        GridConfiguration oversized = new(Vector3d.Zero,
            new Vector3d(Fixed64.FromRaw(int.MaxValue), Fixed64.Zero, Fixed64.Zero),
            topologyMetrics: metrics);

        Assert.True(supported.TryNormalize(out NormalizedGridConfiguration descriptor));
        Assert.Equal(int.MaxValue, descriptor.AddressCount);
        Assert.True(descriptor.IsValidIndex(new VoxelIndex(int.MaxValue - 1, 0, 0)));
        Assert.False(oversized.TryNormalize(out _));
    }

    [Fact]
    public void RectangularAdmission_LargestMetricAdmitsExactCentersWithFalliblePrisms()
    {
        Vector3d last = new(Fixed64.MaxValue, Fixed64.Zero, Fixed64.Zero);
        GridConfiguration input = new(Vector3d.Zero, last,
            topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.MaxValue));

        Assert.True(input.TryNormalize(out NormalizedGridConfiguration descriptor));
        Assert.Equal(2, descriptor.AddressCount);
        Assert.Equal(last, descriptor.Configuration.BoundsMax);
        Assert.False(descriptor.TryGetCellPrism(new VoxelIndex(1, 0, 0), out _));
    }

    [Fact]
    public void TryNormalize_RectangularConfiguration_ReturnsBindingDescriptor()
    {
        GridConfiguration input = new(
            Vector3d.FromDouble(0.25, 0.25, 0.25),
            Vector3d.FromDouble(1.25, 1.25, 1.25),
            scanCellSize: 3,
            topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.Half),
            storageKind: GridStorageKind.Sparse);

        Assert.True(input.TryNormalize(out NormalizedGridConfiguration descriptor));

        Assert.True(descriptor.IsValid);
        Assert.Equal(Vector3d.Zero, descriptor.Configuration.BoundsMin);
        Assert.Equal(Vector3d.FromDouble(1.5, 1.5, 1.5), descriptor.Configuration.BoundsMax);
        Assert.Equal(3, descriptor.Configuration.ScanCellSize);
        Assert.Equal(GridStorageKind.Sparse, descriptor.Configuration.StorageKind);
        Assert.Equal(descriptor.Configuration.ToGridKey(), descriptor.Key);
        Assert.Equal(4, descriptor.Width);
        Assert.Equal(4, descriptor.Height);
        Assert.Equal(4, descriptor.Length);
        Assert.Equal(64, descriptor.AddressCount);
        Assert.True(descriptor.IsValidIndex(default));
        Assert.True(descriptor.IsValidIndex(new VoxelIndex(0, 0, 0)));
        Assert.True(descriptor.IsValidIndex(new VoxelIndex(3, 3, 3)));
        Assert.False(descriptor.IsValidIndex(new VoxelIndex(-1, 0, 0)));
        Assert.False(descriptor.IsValidIndex(new VoxelIndex(4, 0, 0)));
        Assert.False(descriptor.IsValidIndex(new VoxelIndex(0, 4, 0)));
        Assert.False(descriptor.IsValidIndex(new VoxelIndex(0, 0, 4)));

        using GridWorld world = new();
        Assert.True(world.TryAddGrid(input, out ushort gridIndex));
        VoxelGrid activeGrid = world.ActiveGrids[gridIndex];
        Assert.Equal(descriptor.Key, activeGrid.Configuration.ToGridKey());
        Assert.Equal(descriptor.Width, activeGrid.Width);
        Assert.Equal(descriptor.Height, activeGrid.Height);
        Assert.Equal(descriptor.Length, activeGrid.Length);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void TryNormalize_HexConfiguration_UsesTopologyDimensions(HexOrientation orientation)
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
            Fixed64.One,
            new Fixed64(2),
            orientation);
        Vector3d max = HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(2, 1, 3), metrics);
        GridConfiguration input = new(
            Vector3d.Zero,
            max,
            topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: metrics);

        Assert.True(input.TryNormalize(out NormalizedGridConfiguration descriptor));

        Assert.Equal(GridTopologyKind.HexPrism, descriptor.Configuration.TopologyKind);
        Assert.Equal(orientation, descriptor.Configuration.TopologyMetrics.HexOrientation);
        Assert.Equal(3, descriptor.Width);
        Assert.Equal(2, descriptor.Height);
        Assert.Equal(4, descriptor.Length);
        Assert.Equal(24, descriptor.AddressCount);
        Assert.True(descriptor.IsValidIndex(new VoxelIndex(2, 1, 3)));
        Assert.False(descriptor.IsValidIndex(new VoxelIndex(3, 1, 3)));
    }

    [Theory]
    [InlineData(GridTopologyKind.RectangularPrism, HexOrientation.PointyTop)]
    [InlineData(GridTopologyKind.HexPrism, HexOrientation.PointyTop)]
    [InlineData(GridTopologyKind.HexPrism, HexOrientation.FlatTop)]
    public void TryGetCellPrism_UsesNormalizedTopologyProjection(
        GridTopologyKind topologyKind,
        HexOrientation orientation)
    {
        GridTopologyMetrics metrics = topologyKind == GridTopologyKind.RectangularPrism
            ? GridTopologyMetrics.Rectangular(new Fixed64(2), new Fixed64(4), new Fixed64(6))
            : GridTopologyMetrics.Hex(new Fixed64(2), new Fixed64(4), orientation);
        VoxelIndex maxIndex = new(2, 1, 3);
        Vector3d max = topologyKind == GridTopologyKind.RectangularPrism
            ? new Vector3d(4, 4, 18)
            : HexCoordinateUtility.AxialToWorldOffset(maxIndex, metrics);
        GridConfiguration input = new(
            Vector3d.Zero,
            max,
            topologyKind: topologyKind,
            topologyMetrics: metrics);

        Assert.True(input.TryNormalize(out NormalizedGridConfiguration descriptor));
        VoxelIndex index = new(1, 1, 1);
        Assert.True(descriptor.TryGetCellPrism(index, out GridCellPrism prism));

        using GridWorld world = new();
        Assert.True(world.TryAddGrid(input, out ushort gridIndex));
        VoxelGrid grid = world.ActiveGrids[gridIndex];
        Assert.True(grid.TryGetVoxel(index, out Voxel voxel));
        Assert.Equal(voxel.WorldPosition, prism.Center);
        Assert.Equal(topologyKind, prism.TopologyKind);
        Assert.Equal(Fixed64.FromRaw(metrics.LayerHeight.m_rawValue >> 1), prism.Center.Y - prism.VerticalMin);
        Assert.Equal(default, prism.Cell);
        Assert.True(prism.Contains(prism.Center));
        Assert.True(prism.Contains(new Vector3d(prism.Center.X, prism.VerticalMin, prism.Center.Z)));
        Assert.False(prism.Contains(new Vector3d(prism.Center.X, prism.VerticalMax + Fixed64.One, prism.Center.Z)));
        Assert.False(prism.Contains(new Vector3d(
            prism.Center.X + new Fixed64(100),
            prism.Center.Y,
            prism.Center.Z)));

        Assert.False(descriptor.TryGetCellPrism(new VoxelIndex(-1, 0, 0), out _));
        Assert.False(descriptor.TryGetCellPrism(new VoxelIndex(descriptor.Width, 0, 0), out _));
    }

    [Theory]
    [InlineData(GridTopologyKind.RectangularPrism, HexOrientation.PointyTop)]
    [InlineData(GridTopologyKind.HexPrism, HexOrientation.PointyTop)]
    [InlineData(GridTopologyKind.HexPrism, HexOrientation.FlatTop)]
    public void TryValidateNavigationCorridor_ValidatesCanonicalPrimaryFaceChain(
        GridTopologyKind topologyKind,
        HexOrientation orientation)
    {
        GridTopologyMetrics metrics = topologyKind == GridTopologyKind.RectangularPrism
            ? GridTopologyMetrics.Rectangular(new Fixed64(2), new Fixed64(2), new Fixed64(2))
            : GridTopologyMetrics.Hex(new Fixed64(2), new Fixed64(2), orientation);
        VoxelIndex finalIndex = new(2, 0, 0);
        Vector3d max = topologyKind == GridTopologyKind.RectangularPrism
            ? new Vector3d(4, 0, 0)
            : HexCoordinateUtility.AxialToWorldOffset(finalIndex, metrics);
        GridConfiguration configuration = new(
            Vector3d.Zero,
            max,
            topologyKind: topologyKind,
            topologyMetrics: metrics);

        Assert.True(configuration.TryNormalize(out NormalizedGridConfiguration descriptor));
        var prisms = new GridCellPrism[3];
        for (int i = 0; i < prisms.Length; i++)
            Assert.True(descriptor.TryGetCellPrism(new VoxelIndex(i, 0, 0), out prisms[i]));

        var waypoints = new Vector3d[4];
        Assert.True(GridCellGeometry.TryValidateNavigationCorridor(
            prisms,
            prisms[0].Center,
            prisms[2].Center,
            Fixed64.Zero,
            Fixed64.One,
            waypoints,
            out int waypointCount,
            out Fixed64 geometricCost));

        Assert.Equal(2, waypointCount);
        Assert.True(geometricCost > Fixed64.Zero);
        Assert.False(GridCellGeometry.TryValidateNavigationCorridor(
            new[] { prisms[0], prisms[2] },
            prisms[0].Center,
            prisms[2].Center,
            Fixed64.Zero,
            Fixed64.One,
            waypoints,
            out _,
            out _));
        Assert.False(GridCellGeometry.TryValidateNavigationCorridor(
            prisms,
            prisms[0].Center,
            prisms[2].Center,
            new Fixed64(3),
            Fixed64.One,
            waypoints,
            out _,
            out _));
        Assert.False(GridCellGeometry.TryValidateNavigationCorridor(
            prisms,
            new Vector3d(100, 0, 0),
            prisms[2].Center,
            Fixed64.Zero,
            Fixed64.One,
            waypoints,
            out _,
            out _));
    }

    [Fact]
    public void NavigationGeometry_DefaultOrIncompletePrismsFailClosed()
    {
        GridCellPrism invalid = default;

        Assert.False(invalid.Contains(Vector3d.Zero));
        Assert.False(GridCellGeometry.TryValidateNavigationCorridor(
            new[] { invalid },
            Vector3d.Zero,
            Vector3d.Zero,
            Fixed64.Zero,
            Fixed64.One,
            new Vector3d[2],
            out int waypointCount,
            out Fixed64 geometricCost));
        Assert.Equal(0, waypointCount);
        Assert.Equal(Fixed64.Zero, geometricCost);
    }

    [Fact]
    public void TryNormalize_InvalidOrOversizedConfiguration_ReturnsDefaultDescriptor()
    {
        GridConfiguration invalidTopology = new(
            Vector3d.Zero,
            Vector3d.Zero,
            topologyKind: (GridTopologyKind)int.MaxValue);
        GridConfiguration oversized = new(
            Vector3d.Zero,
            new Vector3d(50_000, 50_000, 0));

        Assert.False(invalidTopology.TryNormalize(out NormalizedGridConfiguration invalidDescriptor));
        Assert.False(invalidDescriptor.IsValid);
        Assert.False(oversized.TryNormalize(out NormalizedGridConfiguration oversizedDescriptor));
        Assert.False(oversizedDescriptor.IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void TryNormalize_DimensionOverflow_FailsRegardlessOfAxisAndDiagnostics(int axis)
    {
        Vector3d minimum = axis switch
        {
            0 => new Vector3d(int.MinValue, 0, 0),
            1 => new Vector3d(0, int.MinValue, 0),
            _ => new Vector3d(0, 0, int.MinValue)
        };
        Vector3d maximum = axis switch
        {
            0 => new Vector3d(int.MaxValue, 0, 0),
            1 => new Vector3d(0, int.MaxValue, 0),
            _ => new Vector3d(0, 0, int.MaxValue)
        };
        GridConfiguration overflowed = new(
            minimum,
            maximum);
        DiagnosticLevel previousMinimumLevel = GridForgeLogger.MinimumLevel;

        try
        {
            GridForgeLogger.MinimumLevel = DiagnosticLevel.Warning;
            Assert.False(overflowed.TryNormalize(out NormalizedGridConfiguration warningDescriptor));
            Assert.False(warningDescriptor.IsValid);

            GridForgeLogger.MinimumLevel = DiagnosticLevel.None;
            Assert.False(overflowed.TryNormalize(out NormalizedGridConfiguration quietDescriptor));
            Assert.False(quietDescriptor.IsValid);
        }
        finally
        {
            GridForgeLogger.MinimumLevel = previousMinimumLevel;
        }
    }

    [Fact]
    public void TryNormalize_EquivalentStorageKinds_ShareBindingKey()
    {
        GridConfiguration dense = new(
            Vector3d.FromDouble(0.25, 0, 0.25),
            Vector3d.FromDouble(2.25, 0, 2.25),
            scanCellSize: 2,
            storageKind: GridStorageKind.Dense);
        GridConfiguration sparse = new(
            dense.BoundsMin,
            dense.BoundsMax,
            scanCellSize: 16,
            storageKind: GridStorageKind.Sparse);

        Assert.True(dense.TryNormalize(out NormalizedGridConfiguration denseDescriptor));
        Assert.True(sparse.TryNormalize(out NormalizedGridConfiguration sparseDescriptor));

        Assert.Equal(denseDescriptor.Key, sparseDescriptor.Key);
        Assert.Equal(denseDescriptor.Width, sparseDescriptor.Width);
        Assert.Equal(denseDescriptor.Height, sparseDescriptor.Height);
        Assert.Equal(denseDescriptor.Length, sparseDescriptor.Length);
        Assert.NotEqual(
            denseDescriptor.Configuration.StorageKind,
            sparseDescriptor.Configuration.StorageKind);
    }

    [Fact]
    public void VoxelIndexComparison_IsLexicographicAndIgnoresAllocationSentinel()
    {
        VoxelIndex[] addresses =
        {
            new VoxelIndex(1, 0, 0),
            new VoxelIndex(0, 1, 0),
            new VoxelIndex(0, 0, 1),
            new VoxelIndex(0, 0, 0)
        };

        System.Array.Sort(addresses);

        Assert.Equal(new VoxelIndex(0, 0, 0), addresses[0]);
        Assert.Equal(new VoxelIndex(0, 0, 1), addresses[1]);
        Assert.Equal(new VoxelIndex(0, 1, 0), addresses[2]);
        Assert.Equal(new VoxelIndex(1, 0, 0), addresses[3]);
        Assert.Equal(0, default(VoxelIndex).CompareTo(new VoxelIndex(0, 0, 0)));
    }
}
