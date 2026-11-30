using System;
using System.Linq;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using GridForge.Utility;
using SwiftCollections;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public sealed class EffectiveTraceTests
{
    [Fact]
    public void BridgeOverSparseGap_ContributesTheMissingCellUntilRemoved()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Vector3d gap = new Vector3d(1, 0, 0);
        Vector3d farBank = new Vector3d(2, 0, 0);
        VoxelGrid banks = Register(world, new GridConfiguration(Vector3d.Zero, farBank,
            storageKind: GridStorageKind.Sparse), "banks", 0,
            new[] { new VoxelIndex(0, 0, 0), new VoxelIndex(2, 0, 0) });
        SwiftList<Voxel> cells = new SwiftList<Voxel>();
        GridTraceScratch scratch = new GridTraceScratch();
        GridTracer.TraceEffectiveLineInto(world, Vector3d.Zero, farBank, cells, scratch);
        Assert.Equal(new[] { Vector3d.Zero, farBank }, cells.Select(cell => cell.WorldPosition));

        VoxelGrid bridge = Register(world, new GridConfiguration(gap, gap), "bridge", 10);
        GridTracer.TraceEffectiveLineInto(world, Vector3d.Zero, farBank, cells, scratch);
        Assert.Equal(3, cells.Count);
        Assert.Equal(bridge.GridIndex, Assert.Single(cells, cell => cell.WorldPosition == gap).GridIndex);
        Assert.False(banks.TryGetVoxel(gap, out _));

        Assert.True(world.TryRemoveGrid(bridge.GridIndex));
        GridTracer.TraceEffectiveLineInto(world, Vector3d.Zero, farBank, cells, scratch);
        Assert.Equal(new[] { Vector3d.Zero, farBank }, cells.Select(cell => cell.WorldPosition));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AlignedTrace_ResolvesHighestPriorityAtEachAddressAndRevealsLowerLayer(bool reverse, bool hole)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid[] layers = new VoxelGrid[3];
        for (int n = 0; n < 3; n++)
        {
            int i = reverse ? 2 - n : n;
            GridConfiguration config = new GridConfiguration(new Vector3d(-2 + i, 0, 0), new Vector3d(4 - i, 0, 0),
                storageKind: i == 2 && hole ? GridStorageKind.Sparse : GridStorageKind.Dense);
            layers[i] = Register(world, config, i.ToString(), i, new[] { new VoxelIndex(0, 0, 0), new VoxelIndex(2, 0, 0) });
        }

        SwiftList<Voxel> results = new SwiftList<Voxel>();
        GridTraceScratch scratch = new GridTraceScratch();
        Vector2d start = Vector2d.Zero;
        Vector2d end = new Vector2d(2, 0);
        void CheckWinners(VoxelGrid winner, int[] xs)
        {
            Assert.Equal(xs.Select(x => new Vector3d(x, 0, 0)), results.Select(v => v.WorldPosition));
            Assert.All(results, v => Assert.Equal(winner.GridIndex, v.GridIndex));
        }

        int[] expected = hole ? new[] { 0, 2 } : new[] { 0, 1, 2 };
        GridTracer.TraceEffectiveLineInto(world, start, end, results, scratch);
        CheckWinners(layers[2], expected);
        GridTracer.GetEffectiveCoveredVoxelsInto(world, start, end, results, scratch);
        CheckWinners(layers[2], expected);

        GridTracer.Resident.GetCoveredVoxelsInto(world, start, end, results, scratch);
        Assert.Equal(hole ? 8 : 9, results.Count);
        GridTracer.Resident.TraceLineInto(world, Vector3d.Zero, new Vector3d(2, 0, 0), results, scratch);
        Assert.Equal(hole ? 8 : 9, results.Count);

        Assert.True(world.TryRemoveGrid(layers[2].GridIndex));
        GridTracer.GetEffectiveCoveredVoxelsInto(world, start, end, results, scratch);
        CheckWinners(layers[1], new[] { 0, 1, 2 });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OffCenterLine_ResolvesSampleBeforeCheckingPhysicalPresence(bool overlayPresent)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid floor = Register(world, new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 0),
            storageKind: GridStorageKind.Sparse), "floor", -1, overlayPresent
                ? new[] { new VoxelIndex(1, 0, 0) }
                : new[] { new VoxelIndex(0, 0, 0), new VoxelIndex(1, 0, 0) });
        VoxelGrid overlay = Register(world, new GridConfiguration(Vector3d.Zero, Vector3d.Zero,
            storageKind: GridStorageKind.Sparse), "overlay", 1, overlayPresent
                ? new[] { new VoxelIndex(0, 0, 0) } : Array.Empty<VoxelIndex>());
        Vector3d point = new Vector3d((Fixed64)0.75m, Fixed64.Zero, Fixed64.Zero);
        SwiftList<Voxel> results = new SwiftList<Voxel>();
        GridTraceScratch scratch = new GridTraceScratch();
        GridTracer.TraceEffectiveLineInto(world, point, point, results, scratch);
        if (overlayPresent)
            Assert.Equal(overlay.GridIndex, Assert.Single(results).GridIndex);
        else
            Assert.Empty(results);

        GridTracer.GetEffectiveCoveredVoxelsInto(world, point, point, results, scratch);
        Assert.True(floor.TryGetVoxel(1, 0, 0, out Voxel upperAddress));
        Assert.Contains(upperAddress, results);
        Assert.Equal(overlayPresent ? 2 : 1, results.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IncompatibleOverlap_ThrowsBeforeOutputEvenWhenWinningGridIsEmpty(bool hex)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid floor = Register(world, new GridConfiguration(Vector3d.Zero, Vector3d.Zero,
            topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)2)), "floor", -1);
        Vector3d origin = hex ? Vector3d.Zero : Vector3d.Right;
        Register(world, new GridConfiguration(origin, origin,
            topologyKind: hex ? GridTopologyKind.HexPrism : GridTopologyKind.RectangularPrism,
            topologyMetrics: hex ? GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One) : default,
            storageKind: GridStorageKind.Sparse), "mask", 1);
        Assert.True(floor.TryGetVoxel(Vector3d.Zero, out Voxel existing));
        SwiftList<Voxel> output = new SwiftList<Voxel> { existing };
        GridTraceScratch scratch = new GridTraceScratch();
        Assert.Throws<NotSupportedException>(() =>
            GridTracer.GetEffectiveCoveredVoxelsInto(world, origin, origin, output, scratch));
        Assert.Empty(output);
        Assert.Throws<NotSupportedException>(() =>
            GridTracer.TraceEffectiveLineInto(world, origin, origin, output, scratch));
        Assert.Empty(output);

        GridTracer.Resident.GetCoveredVoxelsInto(world, Vector3d.Zero, Vector3d.Zero, output, scratch);
        Assert.Equal(existing, Assert.Single(output));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AdjacentCongruentCells_KeepDistinctAddresses(int axis)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Register(world, new GridConfiguration(Vector3d.Zero, Vector3d.Zero), "first", 0);
        Vector3d adjacent = Vector3d.Zero;
        adjacent[axis] = Fixed64.One;
        Register(world, new GridConfiguration(adjacent, adjacent), "second", 1);
        SwiftList<Voxel> results = new SwiftList<Voxel>();
        GridTracer.TraceEffectiveLineInto(world, Vector3d.Zero, adjacent, results, new GridTraceScratch());
        Assert.Equal(new[] { Vector3d.Zero, adjacent }, results.Select(v => v.WorldPosition));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void TouchingGridsWithDifferentMetrics_KeepTheirPhysicalCells(int axis)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid source = Register(world, new GridConfiguration(Vector3d.Zero, Vector3d.Zero,
            topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)3)), "source", 0);
        Vector3d adjacent = Vector3d.Zero;
        adjacent[axis] = (Fixed64)2;
        Register(world, new GridConfiguration(adjacent, adjacent), "other", 0);
        SwiftList<Voxel> results = new SwiftList<Voxel>();
        GridTraceScratch scratch = new GridTraceScratch();
        GridTracer.GetEffectiveCoveredVoxelsInto(world, Vector3d.Zero, Vector3d.Zero, results, scratch);
        Assert.Equal(source.GridIndex, Assert.Single(results).GridIndex);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnrepresentablePrismCannotProveMixedCoverage(bool first)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration tiny = new GridConfiguration(Vector3d.Zero, Vector3d.Zero,
            topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3)));
        GridConfiguration unit = new GridConfiguration(Vector3d.Zero, Vector3d.Zero);
        Register(world, first ? tiny : unit, "first", 1);
        Register(world, first ? unit : tiny, "second", -1);
        Assert.Throws<NotSupportedException>(() => GridTracer.TraceEffectiveLineInto(world, Vector3d.Zero,
            Vector3d.Zero, new SwiftList<Voxel>(), new GridTraceScratch()));
    }

    [Fact]
    public void WiderMaskDiscoveryDoesNotEmitAdditionalDisjointCellsOnReversedPaddedLine()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        for (int x = -1; x <= 7; x++)
        {
            Vector3d center = new Vector3d(x, 0, 0);
            Register(world, new GridConfiguration(center, center), x.ToString(), x);
        }
        Vector3d start = new Vector3d(6, 0, 0);
        SwiftList<Voxel> resident = new SwiftList<Voxel>();
        SwiftList<Voxel> effective = new SwiftList<Voxel>();
        GridTraceScratch scratch = new GridTraceScratch();
        GridTracer.TraceLineInto(world, start, Vector3d.Zero, resident, scratch, Fixed64.One);
        GridTracer.TraceEffectiveLineInto(world, start, Vector3d.Zero, effective, scratch, Fixed64.One);
        Assert.Equal(Enumerable.Range(0, 7).Select(x => new Vector3d(x, 0, 0)), resident.Select(v => v.WorldPosition));
        Assert.Equal(resident.ToArray(), effective.ToArray());

        GridTracer.TraceEffectiveLineInto(world, new Vector3d(50, 0, 0), new Vector3d(60, 0, 0), effective, scratch);
        Assert.Empty(effective);
    }

    [Fact]
    public void ReversedPaddedLine_StillChecksMaskAtRetainedEndpoint()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Vector3d start = new Vector3d(6, 0, 0);
        Register(world, new GridConfiguration(Vector3d.Zero, start), "floor", 0);
        Register(world, new GridConfiguration(Vector3d.Zero, Vector3d.Zero, storageKind: GridStorageKind.Sparse), "mask", 1);
        SwiftList<Voxel> results = new SwiftList<Voxel>();
        GridTracer.TraceEffectiveLineInto(world, start, Vector3d.Zero, results, new GridTraceScratch(), (Fixed64)3);
        Assert.Equal(new Vector3d(3, 0, 0), Assert.Single(results).WorldPosition);
    }

    [Fact]
    public void DistantCoarseGridCannotMakeAnOtherwiseLocalQueryUnsupported()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid origin = Register(world, new GridConfiguration(Vector3d.Zero, Vector3d.Zero), "origin", 0);
        Vector3d distant = new Vector3d(100, 0, 0);
        Register(world, new GridConfiguration(distant, distant), "distant-unit", 0);
        Register(world, new GridConfiguration(distant, distant,
            topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)2)), "distant-double", 0);
        Vector3d far = new Vector3d(4096, 0, 0);
        Register(world, new GridConfiguration(far, far,
            topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)1024)), "coarse", 0);

        SwiftList<Voxel> results = new SwiftList<Voxel>();
        GridTracer.GetEffectiveCoveredVoxelsInto(world, Vector3d.Zero, Vector3d.Zero, results, new GridTraceScratch());
        Assert.Equal(origin.GridIndex, Assert.Single(results).GridIndex);
    }

    [Fact]
    public void RawUnusedRectangularMetricFieldsDoNotDistinguishPhysicalLattices()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridTopologyMetrics authored = new GridTopologyMetrics((Fixed64)7, Fixed64.One, Fixed64.One, Fixed64.One,
            HexOrientation.FlatTop);
        GridConfiguration first = new GridConfiguration(Vector3d.Zero, Vector3d.Zero);
        GridConfiguration second = new GridConfiguration(Vector3d.Zero, Vector3d.Zero, topologyMetrics: authored);
        Assert.NotEqual(first.ToGridKey(), second.ToGridKey());
        Register(world, first, "first", 0);
        VoxelGrid winner = Register(world, second, "second", 1);
        SwiftList<Voxel> output = new SwiftList<Voxel>();
        GridTracer.GetEffectiveCoveredVoxelsInto(world, Vector3d.Zero, Vector3d.Zero, output, new GridTraceScratch());
        Assert.Equal(winner.GridIndex, Assert.Single(output).GridIndex);
    }

    [Fact]
    public void UnindexedOddRawMetricStillParticipatesInCoincidentOwnership()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration tiny = new GridConfiguration(Vector3d.Zero, Vector3d.Zero,
            topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3)));
        Register(world, tiny, "low", -1);
        VoxelGrid winner = Register(world, tiny, "high", 1);
        SwiftList<Voxel> output = new SwiftList<Voxel>();
        GridTracer.TraceEffectiveLineInto(world, Vector3d.Zero, Vector3d.Zero, output, new GridTraceScratch());
        Assert.Equal(winner.GridIndex, Assert.Single(output).GridIndex);
    }

    [Fact]
    public void ContactAtFarEndOfLongSourceDoesNotAffectNearEnd()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Vector3d end = new Vector3d(20, 0, 0);
        VoxelGrid source = Register(world, new GridConfiguration(Vector3d.Zero, end), "floor", 0);
        Register(world, new GridConfiguration(end, end), "overlay", 1);
        SwiftList<Voxel> output = new SwiftList<Voxel>();
        GridTracer.TraceEffectiveLineInto(world, Vector3d.Zero, Vector3d.Zero, output, new GridTraceScratch());
        Assert.Equal(source.GridIndex, Assert.Single(output).GridIndex);
    }

    [Fact]
    public void IncompatibleOverlayCanAffectOnlyTheSecondSourcesDiscoveredAddress()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Vector3d halfCell = new Vector3d((Fixed64)0.75m, Fixed64.Zero, Fixed64.Zero);
        Register(world, new GridConfiguration(halfCell, halfCell,
            topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.Quarter)), "fine", 0);
        Register(world, new GridConfiguration(Vector3d.Zero, Vector3d.Zero,
            topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)2)), "coarse", 0);
        Assert.Throws<NotSupportedException>(() => GridTracer.GetEffectiveCoveredVoxelsInto(world, -halfCell, -halfCell,
            new SwiftList<Voxel>(), new GridTraceScratch()));
    }

    [Fact]
    public void EffectiveScanRejectsPartialOverlapAtAReportedOccupantsRemoteRegistration()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Vector3d far = new Vector3d(4, 0, 0);
        VoxelGrid floor = Register(world, new GridConfiguration(Vector3d.Zero, far), "floor", 0);
        TestOccupant moved = new TestOccupant(Vector3d.Zero);
        Assert.True(floor.TryGetVoxel(far, out Voxel bucket));
        Assert.True(floor.TryAddVoxelOccupant(bucket, moved));
        Register(world, new GridConfiguration(far, far,
            topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)2),
            storageKind: GridStorageKind.Sparse), "coarse-hole", 1);
        SwiftList<TestOccupant> matches = new SwiftList<TestOccupant> { moved };
        Assert.Throws<NotSupportedException>(() =>
            GridScanManager.ScanEffectiveRadiusInto(world, Vector3d.Zero, Fixed64.Zero, matches, new GridScanScratch()));
        Assert.Empty(matches);
    }

    [Fact]
    public void EffectiveCoverageRejectsMissingStorageAndClearsOnInactiveWorld()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = Register(world, new GridConfiguration(Vector3d.Zero, Vector3d.Zero), "grid", 0);
        SwiftList<Voxel> results = new SwiftList<Voxel>();
        GridTraceScratch scratch = new GridTraceScratch();
        Vector3d p = Vector3d.Zero;
        Assert.Throws<ArgumentNullException>(() => GridTracer.TraceEffectiveLineInto(world, p, p, null, scratch));
        Assert.Throws<ArgumentNullException>(() => GridTracer.GetEffectiveCoveredVoxelsInto(world, p, p, results, null));
        GridTracer.GetEffectiveCoveredVoxelsInto(world, p, p, results, scratch);
        Assert.Equal(grid.GridIndex, Assert.Single(results).GridIndex);
        GridTracer.TraceEffectiveLineInto(null, p, p, results, scratch);
        Assert.Empty(results);
        world.Reset(deactivate: true);
        GridTracer.GetEffectiveCoveredVoxelsInto(world, p, p, results, scratch);
        Assert.Empty(results);
    }

    private static VoxelGrid Register(GridWorld world, GridConfiguration config, string name, int priority,
        VoxelIndex[] indices = null)
    {
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(config, name, priority), indices, out ushort slot));
        Assert.True(world.TryGetGrid(slot, out VoxelGrid grid));
        return grid;
    }
}
