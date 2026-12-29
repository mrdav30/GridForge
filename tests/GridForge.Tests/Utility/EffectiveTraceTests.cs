using System;
using System.Collections.Generic;
using System.Linq;
using FixedMathSharp;
using FixedMathSharp.Geometry;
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
    public void SeparateSparseMasksAtOppositeCornersLeaveTheMiddleVisible()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Vector3d end = Vector3d.Right * 2;
        VoxelGrid floor = Register(world, new GridConfiguration(Vector3d.Zero, end), "floor", 0);
        Register(world, new GridConfiguration(Vector3d.Zero, Vector3d.Zero, layout: new GridLayout(GridStorageKind.Sparse)), "left", 1);
        Register(world, new GridConfiguration(end, end, layout: new GridLayout(GridStorageKind.Sparse)), "right", 2);

        var cells = new SwiftList<Voxel>();
        GridTracer.GetCoveredVoxelsInto(world, Vector3d.Zero, end, cells, new GridTraceScratch());
        Voxel middle = Assert.Single(cells);
        Assert.Equal(floor.GridIndex, middle.GridIndex);
        Assert.Equal(Vector3d.Right, middle.WorldPosition);
    }

    [Fact]
    public void BoundsJustOutsideSourceStillSampleThePartiallyMaskedEdge()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Vector3d end = new Vector3d(2, 0, 2);
        VoxelGrid floor = Register(world, new GridConfiguration(Vector3d.Zero, end), "floor", 0);
        Register(world, new GridConfiguration(end, end, layout: new GridLayout(GridStorageKind.Sparse)), "mask", 1);

        // The entire raw box is east of the floor. Outward snapping still samples
        // its last X column, where only the voxel at Z=2 is masked.
        Vector3d first = new Vector3d(Fixed64.FromFraction(9, 4), Fixed64.Zero, Fixed64.FromFraction(1, 4));
        Vector3d last = new Vector3d(Fixed64.FromFraction(5, 2), Fixed64.Zero, Fixed64.FromFraction(7, 4));
        var cells = new SwiftList<Voxel>();
        GridTracer.GetCoveredVoxelsInto(world, last, first, cells, new GridTraceScratch());

        Assert.Equal(new[] { new Vector3d(2, 0, 0), new Vector3d(2, 0, 1) }, cells.Select(v => v.WorldPosition));
        Assert.All(cells, v => Assert.Equal(floor.GridIndex, v.GridIndex));
    }

    [Fact]
    public void BridgeOverSparseGap_ContributesTheMissingCellUntilRemoved()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Vector3d gap = new Vector3d(1, 0, 0);
        Vector3d farBank = new Vector3d(2, 0, 0);
        VoxelGrid banks = Register(world, new GridConfiguration(Vector3d.Zero, farBank,
            layout: new GridLayout(GridStorageKind.Sparse)), "banks", 0,
            new[] { new VoxelIndex(0, 0, 0), new VoxelIndex(2, 0, 0) });
        SwiftList<Voxel> cells = new SwiftList<Voxel>();
        GridTraceScratch scratch = new GridTraceScratch();
        GridTracer.TraceLineInto(world, Vector3d.Zero, farBank, cells, scratch);
        Assert.Equal(new[] { Vector3d.Zero, farBank }, cells.Select(cell => cell.WorldPosition));

        VoxelGrid bridge = Register(world, new GridConfiguration(gap, gap), "bridge", 10);
        GridTracer.TraceLineInto(world, Vector3d.Zero, farBank, cells, scratch);
        Assert.Equal(3, cells.Count);
        Assert.Equal(bridge.GridIndex, Assert.Single(cells, cell => cell.WorldPosition == gap).GridIndex);
        Assert.False(banks.TryGetVoxel(gap, out _));

        Assert.True(world.TryRemoveGrid(bridge.GridIndex));
        GridTracer.TraceLineInto(world, Vector3d.Zero, farBank, cells, scratch);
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
                layout: new GridLayout(storageKind: i == 2 && hole ? GridStorageKind.Sparse : GridStorageKind.Dense));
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
        GridTracer.TraceLineInto(world, start, end, results, scratch);
        CheckWinners(layers[2], expected);
        GridTracer.GetCoveredVoxelsInto(world, start, end, results, scratch);
        CheckWinners(layers[2], expected);

        GridTracer.Resident.GetCoveredVoxelsInto(world, start, end, results, scratch);
        Assert.Equal(hole ? 8 : 9, results.Count);
        var resident = results.Select(voxel => voxel.WorldIndex).ToArray();
        Assert.Equal(resident.Length, resident.Distinct().Count());
        Assert.Equal(resident, GridTracer.Resident.GetCoveredVoxels(world, end, start)
            .SelectMany(group => group.Voxels.Select(voxel => voxel.WorldIndex)));
        GridTracer.Resident.TraceLineInto(world, Vector3d.Zero, new Vector3d(2, 0, 0), results, scratch);
        Assert.Equal(hole ? 8 : 9, results.Count);

        Assert.True(world.TryRemoveGrid(layers[2].GridIndex));
        GridTracer.GetCoveredVoxelsInto(world, start, end, results, scratch);
        CheckWinners(layers[1], new[] { 0, 1, 2 });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OffCenterLine_ResolvesSampleBeforeCheckingPhysicalPresence(bool overlayPresent)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid floor = Register(world, new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 0),
            layout: new GridLayout(GridStorageKind.Sparse)), "floor", -1, overlayPresent
                ? new[] { new VoxelIndex(1, 0, 0) }
                : new[] { new VoxelIndex(0, 0, 0), new VoxelIndex(1, 0, 0) });
        VoxelGrid overlay = Register(world, new GridConfiguration(Vector3d.Zero, Vector3d.Zero,
            layout: new GridLayout(GridStorageKind.Sparse)), "overlay", 1, overlayPresent
                ? new[] { new VoxelIndex(0, 0, 0) } : Array.Empty<VoxelIndex>());
        Vector3d point = new Vector3d((Fixed64)0.75m, Fixed64.Zero, Fixed64.Zero);
        SwiftList<Voxel> results = new SwiftList<Voxel>();
        GridTraceScratch scratch = new GridTraceScratch();
        GridTracer.TraceLineInto(world, point, point, results, scratch);
        if (overlayPresent)
            Assert.Equal(overlay.GridIndex, Assert.Single(results).GridIndex);
        else
            Assert.Empty(results);

        GridTracer.GetCoveredVoxelsInto(world, point, point, results, scratch);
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
            layout: new GridLayout(GridStorageKind.Sparse)), "mask", 1);
        Assert.True(floor.TryGetVoxel(Vector3d.Zero, out Voxel existing));
        SwiftList<Voxel> output = new SwiftList<Voxel> { existing };
        GridTraceScratch scratch = new GridTraceScratch();
        Assert.Throws<NotSupportedException>(() =>
            GridTracer.GetCoveredVoxelsInto(world, origin, origin, output, scratch));
        Assert.Empty(output);
        Assert.Throws<NotSupportedException>(() =>
            GridTracer.TraceLineInto(world, origin, origin, output, scratch));
        Assert.Empty(output);

        Assert.Throws<NotSupportedException>(() => GridTracer.TraceLine(world, origin, origin).First());
        Assert.Throws<NotSupportedException>(() => GridTracer.GetCoveredVoxels(world, origin, origin).First());
        var occupant = new TestOccupant(origin);
        Assert.True(floor.TryAddVoxelOccupant(existing, occupant));
        var matches = new SwiftList<TestOccupant> { occupant };
        bool called = false;
        Assert.Throws<NotSupportedException>(() => GridScanManager.ScanRadiusInto(world, origin, Fixed64.One, matches,
            occupantCondition: _ => called = true));
        Assert.Empty(matches);
        Assert.False(called);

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
        GridTracer.TraceLineInto(world, Vector3d.Zero, adjacent, results, new GridTraceScratch());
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
        GridTracer.GetCoveredVoxelsInto(world, Vector3d.Zero, Vector3d.Zero, results, scratch);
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
        Assert.Throws<NotSupportedException>(() => GridTracer.TraceLineInto(world, Vector3d.Zero,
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
        GridTracer.TraceLineInto(world, start, Vector3d.Zero, effective, scratch, Fixed64.One);
        Assert.Equal(Enumerable.Range(0, 7).Select(x => new Vector3d(x, 0, 0)), resident.Select(v => v.WorldPosition));
        Assert.Equal(resident.ToArray(), effective.ToArray());

        GridTracer.TraceLineInto(world, new Vector3d(50, 0, 0), new Vector3d(60, 0, 0), effective, scratch);
        Assert.Empty(effective);
    }

    [Fact]
    public void ReversedPaddedLine_StillChecksMaskAtRetainedEndpoint()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Vector3d start = new Vector3d(6, 0, 0);
        Register(world, new GridConfiguration(Vector3d.Zero, start), "floor", 0);
        Register(world, new GridConfiguration(Vector3d.Zero, Vector3d.Zero, layout: new GridLayout(GridStorageKind.Sparse)), "mask", 1);
        SwiftList<Voxel> results = new SwiftList<Voxel>();
        GridTracer.TraceLineInto(world, start, Vector3d.Zero, results, new GridTraceScratch(), (Fixed64)3);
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
        GridTracer.GetCoveredVoxelsInto(world, Vector3d.Zero, Vector3d.Zero, results, new GridTraceScratch());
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
        GridTracer.GetCoveredVoxelsInto(world, Vector3d.Zero, Vector3d.Zero, output, new GridTraceScratch());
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
        GridTracer.TraceLineInto(world, Vector3d.Zero, Vector3d.Zero, output, new GridTraceScratch());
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
        GridTracer.TraceLineInto(world, Vector3d.Zero, Vector3d.Zero, output, new GridTraceScratch());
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
        Assert.Throws<NotSupportedException>(() => GridTracer.GetCoveredVoxelsInto(world, -halfCell, -halfCell,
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
            layout: new GridLayout(GridStorageKind.Sparse)), "coarse-hole", 1);
        SwiftList<TestOccupant> matches = new SwiftList<TestOccupant> { moved };
        Assert.Throws<NotSupportedException>(() =>
            GridScanManager.ScanRadiusInto(world, Vector3d.Zero, Fixed64.Zero, matches, new GridScanScratch()));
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
        Assert.Throws<ArgumentNullException>(() => GridTracer.TraceLineInto(world, p, p, null, scratch));
        Assert.Throws<ArgumentNullException>(() => GridTracer.GetCoveredVoxelsInto(world, p, p, results, scratch: null));
        GridTracer.GetCoveredVoxelsInto(world, p, p, results, scratch);
        Assert.Equal(grid.GridIndex, Assert.Single(results).GridIndex);
        GridTracer.TraceLineInto(null, p, p, results, scratch);
        Assert.Empty(results);
        world.Reset(deactivate: true);
        GridTracer.GetCoveredVoxelsInto(world, p, p, results, scratch);
        Assert.Empty(results);
    }

    [Fact]
    public void OrdinarySampledOverloads_GroupByWinningOwnerAndKeepResidentAccess()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Vector3d end = new Vector3d(2, 0, 0);
        VoxelGrid floor = Register(world, new GridConfiguration(Vector3d.Zero, end), "floor", 0);
        var beforeOverlay = GridTracer.TraceLine(world, Vector3d.Zero, end);
        VoxelGrid bridge = Register(world, new GridConfiguration(Vector3d.Right, Vector3d.Right), "bridge", 1);
        var scratch = new GridTraceScratch();
        var cells = new SwiftList<Voxel>();
        Vector2d end2 = new Vector2d(2, 0);
        FixedBoundArea area = FixedBoundArea.FromMinMax(Vector2d.Zero, end2);
        void CheckCells() => Assert.Equal(new[] { floor.GridIndex, bridge.GridIndex, floor.GridIndex },
            cells.OrderBy(v => v.WorldPosition.X).Select(v => v.GridIndex));
        void CheckGroups(IEnumerable<GridVoxelSet> grouped)
        {
            Assert.Collection(grouped,
                first =>
                {
                    Assert.Same(floor, first.Grid);
                    Assert.Equal(new[] { Vector3d.Zero, end }, first.Voxels.Select(v => v.WorldPosition));
                },
                second =>
                {
                    Assert.Same(bridge, second.Grid);
                    Assert.Equal(bridge.GridIndex, Assert.Single(second.Voxels).GridIndex);
                });
        }

        CheckGroups(beforeOverlay);
        CheckGroups(GridTracer.TraceLine(world, Vector2d.Zero, end2));
        CheckGroups(GridTracer.GetCoveredVoxels(world, Vector3d.Zero, end));
        CheckGroups(GridTracer.GetCoveredVoxels(world, Vector2d.Zero, end2));
        CheckGroups(GridTracer.GetCoveredVoxels(world, area));
        GridTracer.TraceLineInto(world, Vector3d.Zero, end, cells);
        CheckCells();
        GridTracer.TraceLineInto(world, Vector3d.Zero, end, cells, scratch);
        CheckCells();
        GridTracer.TraceLineInto(world, Vector2d.Zero, end2, cells);
        CheckCells();
        GridTracer.TraceLineInto(world, Vector2d.Zero, end2, cells, scratch);
        CheckCells();
        GridTracer.GetCoveredVoxelsInto(world, Vector3d.Zero, end, cells);
        CheckCells();
        GridTracer.GetCoveredVoxelsInto(world, Vector3d.Zero, end, cells, scratch);
        CheckCells();
        GridTracer.GetCoveredVoxelsInto(world, Vector2d.Zero, end2, cells);
        CheckCells();
        GridTracer.GetCoveredVoxelsInto(world, Vector2d.Zero, end2, cells, scratch);
        CheckCells();
        GridTracer.GetCoveredVoxelsInto(world, area, cells);
        CheckCells();
        GridTracer.GetCoveredVoxelsInto(world, area, cells, scratch);
        CheckCells();

        Assert.Equal(new[] { 3, 1 }, GridTracer.Resident.GetCoveredVoxels(world, Vector2d.Zero, end2)
            .Select(group => group.Voxels.Count));
    }

    [Fact]
    public void AllRadiusOverloads_FilterVisibleRegistrationsBeforeCallingPredicates()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration cell = new GridConfiguration(Vector3d.Zero, Vector3d.Zero);
        VoxelGrid floor = Register(world, cell, "floor", 0);
        VoxelGrid mask = Register(world, cell, "mask", 1);
        var hidden = new TestOccupant(Vector3d.Zero, 1);
        var visible = new TestOccupant(Vector3d.Zero, 2);
        Assert.True(floor.TryAddVoxelOccupant(hidden));
        Assert.True(mask.TryAddVoxelOccupant(visible));
        var scratch = new GridScanScratch();
        var typed = new SwiftList<TestOccupant>();
        var untyped = new SwiftList<IVoxelOccupant>();
        bool IsVisible(IVoxelOccupant occupant)
        {
            Assert.Same(visible, occupant);
            return true;
        }
        bool InGroup(byte id)
        {
            Assert.Equal(visible.OccupantGroupId, id);
            return true;
        }

        Assert.Same(visible, Assert.Single(GridScanManager.ScanRadius(world, Vector3d.Zero, Fixed64.One, IsVisible, InGroup)));
        Assert.Same(visible, Assert.Single(GridScanManager.ScanRadius(world, Vector2d.Zero, Fixed64.One, default, IsVisible, InGroup)));
        Assert.Same(visible, Assert.Single(GridScanManager.ScanRadius<TestOccupant>(world, Vector3d.Zero, Fixed64.One, IsVisible, InGroup)));
        Assert.Same(visible, Assert.Single(GridScanManager.ScanRadius<TestOccupant>(world, Vector2d.Zero, Fixed64.One, default, IsVisible, InGroup)));
        GridScanManager.ScanRadiusInto(world, Vector3d.Zero, Fixed64.One, untyped, IsVisible, InGroup);
        Assert.Same(visible, Assert.Single(untyped));
        GridScanManager.ScanRadiusInto(world, Vector3d.Zero, Fixed64.One, untyped, scratch, IsVisible, InGroup);
        Assert.Same(visible, Assert.Single(untyped));
        GridScanManager.ScanRadiusInto(world, Vector2d.Zero, Fixed64.One, untyped, default(Fixed64), IsVisible, InGroup);
        Assert.Same(visible, Assert.Single(untyped));
        GridScanManager.ScanRadiusInto(world, Vector2d.Zero, Fixed64.One, untyped, scratch, default, IsVisible, InGroup);
        Assert.Same(visible, Assert.Single(untyped));
        GridScanManager.ScanRadiusInto(world, Vector3d.Zero, Fixed64.One, typed, IsVisible, InGroup);
        Assert.Same(visible, Assert.Single(typed));
        GridScanManager.ScanRadiusInto(world, Vector3d.Zero, Fixed64.One, typed, scratch, IsVisible, InGroup);
        Assert.Same(visible, Assert.Single(typed));
        GridScanManager.ScanRadiusInto(world, Vector2d.Zero, Fixed64.One, typed, default(Fixed64), IsVisible, InGroup);
        Assert.Same(visible, Assert.Single(typed));
        GridScanManager.ScanRadiusInto(world, Vector2d.Zero, Fixed64.One, typed, scratch, default, IsVisible, InGroup);
        Assert.Same(visible, Assert.Single(typed));
        GridScanManager.Resident.ScanRadiusInto(world, Vector2d.Zero, Fixed64.One, typed, scratch);
        Assert.Equal(new[] { hidden, visible }, typed);
    }

    [Fact]
    public void ResidentTraversal_NullOrInactiveWorldClearsResults()
    {
        using GridWorld inactive = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = Register(inactive, new GridConfiguration(Vector3d.Zero, Vector3d.Zero), "cell", 0);
        Assert.True(grid.TryGetVoxel(Vector3d.Zero, out Voxel existing));
        var cells = new SwiftList<Voxel>();
        var scratch = new GridTraceScratch();
        Vector3d p = Vector3d.Zero;
        inactive.Reset(deactivate: true);
        foreach (GridWorld world in new GridWorld[] { null, inactive })
        {
            Assert.Empty(GridTracer.Resident.TraceLine(world, p, p));
            Assert.Empty(GridTracer.Resident.GetCoveredVoxels(world, p, p));
            cells.Add(existing);
            GridTracer.Resident.TraceLineInto(world, p, p, cells, scratch);
            Assert.Empty(cells);
            cells.Add(existing);
            GridTracer.Resident.GetCoveredVoxelsInto(world, p, p, cells, scratch);
            Assert.Empty(cells);
        }
    }

    [Fact]
    public void ResidentBounds_ClippedPartialRowsPreservePointIdentityAndPerItemOverrides()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration config = new GridConfiguration(new Vector3d(-6, -3, -2), new Vector3d(0, 3, 2),
            topologyMetrics: GridTopologyMetrics.Rectangular(new Fixed64(2), new Fixed64(3), Fixed64.One));
        VoxelGrid grid = Register(world, config, "rows", 0);
        var scratch = new GridTraceScratch();
        var cells = new SwiftList<Voxel>();
        var observed = new CountingVoxelList();
        Vector3d min = new Vector3d(-4, -3, -1);
        Vector3d max = new Vector3d(1, 4, 3);

        GridTracer.Resident.GetCoveredVoxelsInto(world, min, max, cells, scratch);
        GridTracer.Resident.GetCoveredVoxelsInto(world, max, min, observed, scratch);
        Assert.Equal(36, cells.Count);
        Assert.Equal(cells.Count, observed.Additions);
        int i = 0;
        for (int x = 1; x <= 3; x++)
        {
            for (int y = 0; y <= 2; y++)
            {
                for (int z = 1; z <= 4; z++)
                {
                    Assert.True(grid.TryGetVoxel(x, y, z, out Voxel voxel));
                    Assert.Equal(new VoxelIndex(x, y, z), voxel.Index);
                    Assert.Same(voxel, cells[i]);
                    Assert.Same(voxel, observed[i++]);
                }
            }
        }

        Assert.False(grid.TryGetVoxel(0, 0, grid.Length, out _));
        Assert.False(grid.TryGetVoxel(0, grid.Height, 0, out _));
    }

    [Fact]
    public void ResidentBounds_ReplacingGridDuringAddStopsBeforeTheNextRowElement()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, new Vector3d(0, 0, 2));
        using var iterator = grid.EnumerateVoxels().GetEnumerator();
        Assert.True(iterator.MoveNext());
        var cells = new CountingVoxelList
        {
            OnFirstAdd = () =>
            {
                Assert.True(world.TryRemoveGrid(grid.GridIndex));
                GridWorldTestFactory.AddGrid(world, Vector3d.Zero, new Vector3d(2, 0, 0));
            }
        };

        GridTracer.Resident.GetCoveredVoxelsInto(world, Vector3d.Zero, new Vector3d(0, 0, 2),
            cells, new GridTraceScratch());

        Assert.Equal(1, cells.Additions);
        Assert.False(iterator.MoveNext());
    }

    private sealed class CountingVoxelList : SwiftList<Voxel>
    {
        public Action OnFirstAdd { get; init; }
        public int Additions { get; private set; }

        public override void Add(Voxel item)
        {
            Additions++;
            base.Add(item);
            if (Additions == 1)
                OnFirstAdd?.Invoke();
        }
    }

    private static VoxelGrid Register(GridWorld world, GridConfiguration config, string name, int priority,
        VoxelIndex[] indices = null)
    {
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(config, name, priority), indices, out ushort slot));
        Assert.True(world.TryGetGrid(slot, out VoxelGrid grid));
        return grid;
    }
}
