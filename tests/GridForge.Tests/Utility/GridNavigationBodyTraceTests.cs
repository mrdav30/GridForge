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
public sealed class GridNavigationBodyTraceTests : IDisposable
{
    private readonly GridWorld _world = GridWorldTestFactory.CreateWorld(spatialGridCellSize: 16);

    public void Dispose()
    {
        _world.Dispose();
        GC.SuppressFinalize(this);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResidentSweepRejectsAnEndpointOutsideItsGrid(bool sourceOutside)
    {
        Assert.True(_world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.Zero), out ushort slot));
        VoxelGrid grid = _world.ActiveGrids[slot];
        WorldVoxelIndex inside = Address(grid, new VoxelIndex(0, 0, 0));
        WorldVoxelIndex outside = Address(grid, new VoxelIndex(-1, 0, 0));
        Vector3d outsideFoot = new Vector3d(-1, 0, 0);
        SwiftList<GridNavigationBodyTraceCell> cells = new SwiftList<GridNavigationBodyTraceCell>(1);
        GridNavigationBodyTraceScratch scratch = new GridNavigationBodyTraceScratch(1, 1);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world, sourceOutside ? outside : inside, sourceOutside ? inside : outside,
            sourceOutside ? outsideFoot : Vector3d.Zero, sourceOutside ? Vector3d.Zero : outsideFoot,
            Fixed64.Zero, Fixed64.Half, cells, scratch, 1, 1, 1, 2);

        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, report.Status);
        Assert.Empty(cells);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EffectiveSweeps_AllowTangentHexWhenOnlyTheBoundingBoxesOverlap(bool planar)
    {
        GridConfiguration row = new GridConfiguration(new Vector3d(1, 0, 2), new Vector3d(2, 0, 3));
        Assert.True(_world.TryAddGrid(row, out ushort slot));
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex((Fixed64)2, Fixed64.One, HexOrientation.FlatTop);
        GridConfiguration mask = new GridConfiguration(Vector3d.Zero, Vector3d.Zero,
            topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics);
        Assert.True(_world.TryRegisterGrid(new GridRegistrationDefinition(mask, "mask", 5), out _));
        Assert.True(GridCellGeometry.TryCreatePrism(GridTopologyKind.HexPrism, metrics, Vector3d.Zero, default, out GridCellPrism hex));
        // The circle touches the hex at its upper-right vertex and the endpoint square at its
        // left face. Their AABBs overlap, but the hex's sloping edge separates both footprints.
        Vector3d center = new Vector3d(Fixed64.One, Fixed64.Zero, hex.GetFootprintVertex(4).Y + Fixed64.Half);
        WorldVoxelIndex endpoint = Address(_world.ActiveGrids[slot], new VoxelIndex(1, 0, 0));
        SwiftList<GridNavigationBodyTraceCell> cells = new SwiftList<GridNavigationBodyTraceCell>(8);
        GridNavigationBodyTraceScratch scratch = new GridNavigationBodyTraceScratch(2, 8);
        GridNavigationBodyTraceReport report = planar
            ? GridTracer.TraceEffectivePlanarNavigationBodyInto(_world, Fixed64.Zero, endpoint, endpoint,
                center.ToVector2d(), center.ToVector2d(), Fixed64.Zero, Fixed64.Half, cells, scratch, 2, 8, 8, 10)
            : GridTracer.TraceEffectiveNavigationBodyInto(_world, endpoint, endpoint, center, center,
                Fixed64.Half, Fixed64.Half, cells, scratch, 2, 8, 8, 10);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, report.Status);
        Assert.Contains(cells, cell => cell.Cell == endpoint);
        Assert.All(cells, cell => Assert.Equal(slot, cell.Cell.GridIndex));
    }

    [Theory]
    [InlineData(false, 1, 2, false)]
    [InlineData(false, 2, 1, false)]
    [InlineData(false, 2, 2, false)]
    [InlineData(true, 1, 2, false)]
    [InlineData(true, 2, 1, false)]
    [InlineData(true, 2, 2, false)]
    [InlineData(false, 1, 2, true)]
    [InlineData(true, 1, 2, true)]
    public void EffectiveSweeps_RejectMaskedTangentEndpointAndAllowFaceOnlyNeighbor(bool planar, int from, int to, bool hex)
    {
        GridConfiguration banks = hex
            ? new GridConfiguration(Vector3d.Zero, new Vector3d(4, 0, 0),
                topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)4, Fixed64.One, Fixed64.One))
            : new GridConfiguration(Vector3d.Right, new Vector3d(2, 0, 0));
        Assert.True(_world.TryAddGrid(banks, out ushort lower));
        GridConfiguration upper = hex
            ? new GridConfiguration(Vector3d.Zero, Vector3d.Zero, topologyKind: GridTopologyKind.HexPrism,
                topologyMetrics: GridTopologyMetrics.Hex((Fixed64)2, Fixed64.One, HexOrientation.FlatTop))
            : new GridConfiguration(Vector3d.Zero, Vector3d.Zero,
                topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)3, Fixed64.One, Fixed64.One));
        Assert.True(GridCellGeometry.TryCreatePrism(upper.TopologyKind, upper.TopologyMetrics, Vector3d.Zero, default, out _));
        Assert.True(_world.TryRegisterGrid(new GridRegistrationDefinition(upper, "mask", 5), out _));
        VoxelGrid floor = _world.ActiveGrids[lower];
        WorldVoxelIndex source = Address(floor, new VoxelIndex(from - 1, 0, 0));
        WorldVoxelIndex target = Address(floor, new VoxelIndex(to - 1, 0, 0));
        // The mask overlaps the first bank and ends at its right boundary (X=1.5 or 2).
        // The body lies in the second bank and just touches the first at the closed endpoint.
        Vector3d center = new Vector3d(Fixed64.FromFraction(hex ? 9 : 7, 4), Fixed64.Zero, Fixed64.Zero);
        Fixed64 radius = Fixed64.FromFraction(1, 4);
        SwiftList<GridNavigationBodyTraceCell> cells = new SwiftList<GridNavigationBodyTraceCell>(8);
        GridNavigationBodyTraceScratch scratch = new GridNavigationBodyTraceScratch(2, 8);
        GridNavigationBodyTraceReport report = planar
            ? GridTracer.TraceEffectivePlanarNavigationBodyInto(_world, Fixed64.Zero, source, target,
                center.ToVector2d(), center.ToVector2d(), Fixed64.Zero, radius, cells, scratch, 2, 8, 8, 10)
            : GridTracer.TraceEffectiveNavigationBodyInto(_world, source, target, center, center,
                radius, Fixed64.Half, cells, scratch, 2, 8, 8, 10);
        if (from == 2 && to == 2)
        {
            Assert.Equal(GridNavigationBodyTraceStatus.Complete, report.Status);
            Assert.Equal(source, Assert.Single(cells).Cell);
        }
        else
        {
            Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, report.Status);
            Assert.Empty(cells);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EffectiveSweepRequiresTheWinningBridgeGeneration(bool overlayFirst)
    {
        GridConfiguration lower = new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 0),
            layout: new GridLayout(GridStorageKind.Sparse));
        GridConfiguration upper = new GridConfiguration(Vector3d.Right, Vector3d.Right,
            layout: new GridLayout(GridStorageKind.Sparse));
        VoxelIndex[] banks = { new VoxelIndex(0, 0, 0), new VoxelIndex(2, 0, 0) };
        GridRegistrationDefinition bridge = new GridRegistrationDefinition(upper, "bridge", 5);
        if (overlayFirst)
            Assert.True(_world.TryRegisterGrid(bridge, out _));
        Assert.True(_world.TryAddGrid(lower, banks, out ushort slot));
        if (!overlayFirst)
            Assert.True(_world.TryRegisterGrid(bridge, out _));
        Assert.True(_world.TryGetNamedGrid("bridge", out VoxelGrid span));
        VoxelGrid floor = _world.ActiveGrids[slot];
        WorldVoxelIndex left = Address(floor, banks[0]);
        WorldVoxelIndex right = Address(floor, banks[1]);
        WorldVoxelIndex middle = Address(span, default);
        WorldVoxelIndex hidden = Address(floor, new VoxelIndex(1, 0, 0));
        var cells = new SwiftList<GridNavigationBodyTraceCell>(8);
        var scratch = new GridNavigationBodyTraceScratch(2, 8);

        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, Sweep(left, middle, 0, 1));
        Assert.True(span.TryAddVoxel(default(VoxelIndex), out _));
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Sweep(left, middle, 0, 1));
        Assert.Contains(cells, c => c.Cell == middle && c.IsPhysicallyPresent);
        Assert.DoesNotContain(cells, c => c.Cell == hidden);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Sweep(middle, right, 1, 2));
        Assert.True(floor.TryAddVoxel(hidden.VoxelIndex, out _));
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, Sweep(left, hidden, 0, 1));
        Assert.Empty(cells);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, Sweep(hidden, right, 1, 2));
        Assert.True(floor.TryRemoveVoxel(hidden.VoxelIndex));
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Sweep(left, middle, 0, 1));
        ulong bridgeSequence = _world.ChangeSequence;
        ulong bankSequence = floor.LastChangeSequence;
        Assert.True(_world.TryRemoveGrid(span.GridIndex));
        Assert.True(_world.ChangeSequence > bridgeSequence);
        Assert.Equal(bankSequence, floor.LastChangeSequence);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, Sweep(left, middle, 0, 1));
        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, Sweep(left, hidden, 0, 1));

        GridNavigationBodyTraceStatus Sweep(WorldVoxelIndex from, WorldVoxelIndex to, int x, int next) =>
            GridTracer.TraceEffectiveNavigationBodyInto(_world, from, to, new Vector3d(x, 0, 0),
                new Vector3d(next, 0, 0), Fixed64.FromFraction(1, 4), Fixed64.Half,
                cells, scratch, 2, 8, 8, 10).Status;
    }

    [Theory]
    [InlineData(31, false)]
    [InlineData(31, true)]
    [InlineData(-1, false)]
    [InlineData(-1, true)]
    public void TranslatedSectorSeamMasksAndRevealsBothBaseRegistrations(int westX, bool overlayFirst)
    {
        Vector3d west = new Vector3d(westX, 0, 0);
        Vector3d east = west + Vector3d.Right;
        var overlay = new GridRegistrationDefinition(
            new GridConfiguration(west, east, layout: new GridLayout(GridStorageKind.Sparse)), "deck", 5);
        VoxelIndex eastIndex = new VoxelIndex(1, 0, 0);
        VoxelIndex[] deckCells = { default, eastIndex };
        if (overlayFirst)
            Assert.True(_world.TryRegisterGrid(overlay, deckCells, out _));
        Assert.True(_world.TryRegisterGrid(new GridRegistrationDefinition(new GridConfiguration(west, west), "west"), out ushort westSlot));
        Assert.True(_world.TryRegisterGrid(new GridRegistrationDefinition(new GridConfiguration(east, east), "east"), out ushort eastSlot));
        if (!overlayFirst)
            Assert.True(_world.TryRegisterGrid(overlay, deckCells, out _));
        Assert.True(_world.TryGetNamedGrid("deck", out VoxelGrid deck));

        var cells = new SwiftList<GridNavigationBodyTraceCell>(16);
        var scratch = new GridNavigationBodyTraceScratch(3, 16);
        WorldVoxelIndex first = Address(deck, default);
        WorldVoxelIndex last = Address(deck, eastIndex);
        Assert.Equal(GridPhysicalPickStatus.Present, _world.PickPhysicalCell(west + Vector3d.Right * Fixed64.Half, out VoxelGrid winner, out _));
        Assert.Same(deck, winner);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Sweep(first, last));
        Assert.Equal(new[] { first, last }, cells.Select(cell => cell.Cell).OrderBy(cell => cell.VoxelIndex));

        Assert.True(deck.TryRemoveVoxel(eastIndex));
        Assert.Equal(GridPhysicalPickStatus.Missing, _world.PickPhysicalCell(east, out winner, out _));
        Assert.Same(deck, winner);
        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, Sweep(first, last));
        Assert.Equal(last, Assert.Single(cells, cell => !cell.IsPhysicallyPresent).Cell);

        Assert.True(_world.TryRemoveGrid(deck.GridIndex));
        first = Address(_world.ActiveGrids[westSlot], default);
        last = Address(_world.ActiveGrids[eastSlot], default);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Sweep(first, last));
        Assert.Contains(cells, cell => cell.Cell == first);
        Assert.Contains(cells, cell => cell.Cell == last);

        GridNavigationBodyTraceStatus Sweep(WorldVoxelIndex from, WorldVoxelIndex to) =>
            GridTracer.TraceEffectiveNavigationBodyInto(_world, from, to, west, east,
                Fixed64.FromFraction(1, 4), Fixed64.Half, cells, scratch, 3, 16, 16, 64).Status;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EffectiveSweepRejectsAnIncompatiblePrismInTheBody(bool hex)
    {
        Assert.True(_world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.Zero), out ushort slot));
        GridConfiguration mask = hex
            ? new GridConfiguration(Vector3d.Zero, Vector3d.Zero, topologyKind: GridTopologyKind.HexPrism, topologyMetrics: GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, HexOrientation.PointyTop))
            : new GridConfiguration(Vector3d.Zero, Vector3d.Zero, topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)2));
        Assert.True(_world.TryRegisterGrid(new GridRegistrationDefinition(mask, "mask", 2), out _));
        WorldVoxelIndex endpoint = Address(_world.ActiveGrids[slot], default);
        var cells = new SwiftList<GridNavigationBodyTraceCell>(4);
        var result = GridTracer.TraceEffectiveNavigationBodyInto(_world, endpoint, endpoint, Vector3d.Zero, Vector3d.Zero,
            Fixed64.FromFraction(1, 4), Fixed64.Half, cells, new GridNavigationBodyTraceScratch(2, 4), 2, 4, 4, 6);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, result.Status);
        Assert.Empty(cells);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void EffectiveSweepOrdersCoincidentEndpointsByPriorityThenSlot(int priority)
    {
        GridConfiguration geometry = new GridConfiguration(Vector3d.Zero, Vector3d.Zero);
        Assert.True(_world.TryRegisterGrid(new GridRegistrationDefinition(geometry, "first"), out ushort first));
        Assert.True(_world.TryRegisterGrid(new GridRegistrationDefinition(geometry, "second", priority), out ushort second));
        WorldVoxelIndex winner = Address(_world.ActiveGrids[priority > 0 ? second : first], default);
        var cells = new SwiftList<GridNavigationBodyTraceCell>(1);
        var result = GridTracer.TraceEffectiveNavigationBodyInto(_world, winner, winner, Vector3d.Zero, Vector3d.Zero,
            Fixed64.FromFraction(1, 4), Fixed64.Half, cells, new GridNavigationBodyTraceScratch(2, 2), 2, 2, 1, 4);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, result.Status);
        Assert.Equal(winner, Assert.Single(cells).Cell);
    }

    [Fact]
    public void EffectiveSweepChargesHiddenFlankAndRequiresTheMissingWinner()
    {
        Assert.True(_world.TryAddGrid(new GridConfiguration(new Vector3d(-1, 0, -1), new Vector3d(1, 0, 1)), out ushort slot));
        GridConfiguration mask = new GridConfiguration(Vector3d.Right, Vector3d.Right, layout: new GridLayout(GridStorageKind.Sparse));
        Assert.True(_world.TryRegisterGrid(new GridRegistrationDefinition(mask, "hole", 10), out ushort maskSlot));
        WorldVoxelIndex center = Address(_world.ActiveGrids[slot], new VoxelIndex(1, 0, 1));
        var cells = new SwiftList<GridNavigationBodyTraceCell>(16);
        var scratch = new GridNavigationBodyTraceScratch(2, 16);
        GridNavigationBodyTraceReport Trace(long work) =>
            GridTracer.TraceEffectiveNavigationBodyInto(_world, center, center, Vector3d.Zero, Vector3d.Zero,
                Fixed64.FromFraction(5, 8), Fixed64.Half, cells, scratch, 2, 16, 16, work);
        GridNavigationBodyTraceReport result = Trace(18);
        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, result.Status);
        GridNavigationBodyTraceCell absence = Assert.Single(cells, cell => !cell.IsPhysicallyPresent);
        Assert.Equal(maskSlot, absence.Cell.GridIndex);
        Assert.All(cells, cell => Assert.Equal(GridNavigationBodyTraceCellRole.RequiredCoverage, cell.Role));
        Assert.Equal(GridNavigationBodyTraceStatus.CandidateWorkLimitExceeded, Trace(result.CandidateWorkCount - 1).Status);
        Assert.Empty(cells);
    }

    [Fact]
    public void LowPassage_ResolvesTravelAndChangesOfBodySizeAtTheSameFoot()
    {
        // Five floor cells, with standing room at both ends. The middle cell also
        // lacks the side cell needed by a wider body moving on this foot line.
        GridConfiguration config = new GridConfiguration(Vector3d.Zero, new Vector3d(4, 1, 2),
            layout: new GridLayout(GridStorageKind.Sparse));
        VoxelIndex[] cells =
        {
            new VoxelIndex(0, 0, 1), new VoxelIndex(0, 1, 1), new VoxelIndex(0, 0, 2),
            new VoxelIndex(1, 0, 1), new VoxelIndex(1, 0, 2),
            new VoxelIndex(2, 0, 1),
            new VoxelIndex(3, 0, 1), new VoxelIndex(3, 0, 2),
            new VoxelIndex(4, 0, 1), new VoxelIndex(4, 1, 1), new VoxelIndex(4, 0, 2)
        };
        Assert.True(_world.TryAddGrid(config, cells, out ushort slot));
        VoxelGrid grid = _world.ActiveGrids[slot];
        GridNavigationBodyTraceScratch scratch = new GridNavigationBodyTraceScratch(1, 32);
        SwiftList<GridNavigationBodyTraceCell> evidence = new SwiftList<GridNavigationBodyTraceCell>(32);
        Fixed64 radius = Fixed64.FromFraction(1, 4);
        Fixed64 standing = Fixed64.FromFraction(3, 2);
        Fixed64 crouched = Fixed64.FromFraction(3, 4);
        Fixed64 ballRadius = Fixed64.FromFraction(3, 8);
        Fixed64 maxRadius = Fixed64.FromFraction(5, 16);
        Fixed64 rawUnit = Fixed64.FromRaw(1);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Trace(0, 0, radius, standing));
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Trace(0, 0, ballRadius, crouched));
        // Both end poses fit here. At 5/8 of a simultaneous linear change from
        // standing to ball, the upper flank reaches into the missing corner.
        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage,
            Trace(0, 0, Fixed64.FromFraction(21, 64), Fixed64.FromFraction(33, 32)));
        Assert.Equal(new VoxelIndex(0, 1, 2), MissingCell());
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Trace(4, 4, radius, standing));
        for (int x = 0; x < 4; x++)
        {
            Assert.Equal(GridNavigationBodyTraceStatus.Complete, Trace(x, x + 1, maxRadius, crouched));
            Assert.Equal(GridNavigationBodyTraceStatus.Complete, Trace(x + 1, x, maxRadius, crouched));
        }

        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, Trace(2, 2, radius, standing));
        Assert.Equal(new VoxelIndex(2, 1, 1), MissingCell());
        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, Trace(2, 2, radius, crouched + rawUnit));
        Assert.Equal(new VoxelIndex(2, 1, 1), MissingCell());
        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, Trace(1, 2, maxRadius + rawUnit, crouched));
        Assert.Equal(new VoxelIndex(2, 0, 2), MissingCell());
        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, Trace(1, 2, ballRadius, crouched));
        Assert.Equal(new VoxelIndex(2, 0, 2), MissingCell());

        GridNavigationBodyTraceStatus Trace(int from, int to, Fixed64 r, Fixed64 h)
        {
            Vector3d foot = new Vector3d((Fixed64)from, Fixed64.FromFraction(-1, 4), Fixed64.FromFraction(19, 16));
            Vector3d end = new Vector3d((Fixed64)to, foot.Y, foot.Z);
            return GridTracer.TraceNavigationBodyInto(_world,
                Address(grid, new VoxelIndex(from, 0, 1)), Address(grid, new VoxelIndex(to, 0, 1)),
                foot, end, r, h, evidence, scratch, 1, 32, 32, 33).Status;
        }

        VoxelIndex MissingCell() => Assert.Single(evidence, cell => !cell.IsPhysicallyPresent).Cell.VoxelIndex;
    }

    [Fact]
    public void RectangularTwoAxisTrace_ShouldRetainMissingFourCellClosureAndRejectUnion()
    {
        GridConfiguration configuration = new GridConfiguration(
            Vector3d.Zero,
            new Vector3d(1, 0, 1),
            layout: new GridLayout(GridStorageKind.Sparse));
        Assert.True(_world.TryAddGrid(
            configuration,
            new[]
            {
                new VoxelIndex(0, 0, 0),
                new VoxelIndex(1, 0, 0),
                new VoxelIndex(1, 0, 1)
            },
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex source = new WorldVoxelIndex(
            _world.SpawnToken,
            gridIndex,
            grid.SpawnToken,
            new VoxelIndex(0, 0, 0));
        WorldVoxelIndex target = new WorldVoxelIndex(
            _world.SpawnToken,
            gridIndex,
            grid.SpawnToken,
            new VoxelIndex(1, 0, 1));
        SwiftList<GridNavigationBodyTraceCell> results =
            new SwiftList<GridNavigationBodyTraceCell>(4);
        GridNavigationBodyTraceScratch scratch =
            new GridNavigationBodyTraceScratch(gridCapacity: 1, addressCapacity: 4);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world,
            source,
            target,
            new Vector3d(Fixed64.Zero, Fixed64.FromFraction(-1, 2), Fixed64.Zero),
            new Vector3d(Fixed64.One, Fixed64.FromFraction(-1, 2), Fixed64.One),
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 4,
            outputLimit: 4,
            candidateWorkLimit: 5L);

        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, report.Status);
        Assert.False(report.IsComplete);
        Assert.Equal(1, report.GridCandidateCount);
        Assert.Equal(4, report.AddressCandidateCount);
        Assert.Equal(5, report.CandidateWorkCount);
        Assert.Equal(4, report.CellCount);
        Assert.Equal(
            new[]
            {
                new VoxelIndex(0, 0, 0),
                new VoxelIndex(0, 0, 1),
                new VoxelIndex(1, 0, 0),
                new VoxelIndex(1, 0, 1)
            },
            results.Select(value => value.Cell.VoxelIndex));
        Assert.Equal(new VoxelIndex(0, 0, 1), Assert.Single(results, value => !value.IsPhysicallyPresent).Cell.VoxelIndex);
        Assert.All(results, value => Assert.Equal(grid.LastChangeSequence, value.GridLastChangeSequence));
    }

    [Fact]
    public void RectangularThreeAxisTrace_ShouldRetainAllEightClosureCells()
    {
        GridConfiguration configuration = new GridConfiguration(
            Vector3d.Zero,
            Vector3d.One,
            layout: new GridLayout(GridStorageKind.Sparse));
        VoxelIndex missing = new VoxelIndex(0, 1, 0);
        VoxelIndex[] present =
        {
            new VoxelIndex(0, 0, 0), new VoxelIndex(0, 0, 1),
            new VoxelIndex(0, 1, 1), new VoxelIndex(1, 0, 0),
            new VoxelIndex(1, 0, 1), new VoxelIndex(1, 1, 0),
            new VoxelIndex(1, 1, 1)
        };
        Assert.True(_world.TryAddGrid(configuration, present, out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex source = Address(grid, new VoxelIndex(0, 0, 0));
        WorldVoxelIndex target = Address(grid, new VoxelIndex(1, 1, 1));
        SwiftList<GridNavigationBodyTraceCell> results = new(8);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 8);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world, source, target,
            new Vector3d(Fixed64.Zero, Fixed64.FromFraction(-1, 2), Fixed64.Zero),
            new Vector3d(Fixed64.One, Fixed64.FromFraction(1, 2), Fixed64.One),
            Fixed64.Zero, Fixed64.One, results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 8, outputLimit: 8, candidateWorkLimit: 9L);

        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, report.Status);
        Assert.Equal(8, report.AddressCandidateCount);
        Assert.Equal(9, report.CandidateWorkCount);
        Assert.Equal(8, report.CellCount);
        Assert.Equal(missing, Assert.Single(results, value => !value.IsPhysicallyPresent).Cell.VoxelIndex);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void HexVerticalPlanarTrace_ShouldRetainFourCellClosure(HexOrientation orientation)
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
            Fixed64.One,
            Fixed64.One,
            orientation);
        VoxelIndex targetIndex = new VoxelIndex(1, 1, 0);
        GridConfiguration configuration = new GridConfiguration(
            Vector3d.Zero,
            HexCoordinateUtility.AxialToWorldOffset(targetIndex, metrics),
            topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: metrics,
            layout: new GridLayout(GridStorageKind.Sparse));
        VoxelIndex missing = new VoxelIndex(0, 1, 0);
        Assert.True(_world.TryAddGrid(
            configuration,
            new[]
            {
                new VoxelIndex(0, 0, 0),
                new VoxelIndex(1, 0, 0),
                targetIndex
            },
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Assert.True(GridCellGeometry.TryGetPrism(grid, new VoxelIndex(0, 0, 0), out GridCellPrism sourcePrism));
        Assert.True(GridCellGeometry.TryGetPrism(grid, targetIndex, out GridCellPrism targetPrism));
        SwiftList<GridNavigationBodyTraceCell> results = new(4);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 4);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world,
            Address(grid, new VoxelIndex(0, 0, 0)),
            Address(grid, targetIndex),
            new Vector3d(sourcePrism.Center.X, sourcePrism.VerticalMin, sourcePrism.Center.Z),
            new Vector3d(targetPrism.Center.X, targetPrism.VerticalMin, targetPrism.Center.Z),
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 4,
            outputLimit: 4,
            candidateWorkLimit: 5L);

        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, report.Status);
        Assert.Equal(4, report.AddressCandidateCount);
        Assert.Equal(5, report.CandidateWorkCount);
        Assert.Equal(4, report.CellCount);
        Assert.Equal(
            new[]
            {
                new VoxelIndex(0, 0, 0),
                new VoxelIndex(0, 1, 0),
                new VoxelIndex(1, 0, 0),
                new VoxelIndex(1, 1, 0)
            },
            results.Select(value => value.Cell.VoxelIndex));
        Assert.Equal(missing, Assert.Single(results, value => !value.IsPhysicallyPresent).Cell.VoxelIndex);
    }

    [Fact]
    public void LargeStationaryBody_ShouldIncludePositiveOverlapBeyondClosureButExcludeTangency()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 2)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex center = Address(grid, new VoxelIndex(1, 0, 1));
        Vector3d foot = new Vector3d(Fixed64.One, Fixed64.FromFraction(-1, 2), Fixed64.One);
        SwiftList<GridNavigationBodyTraceCell> results = new(9);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 9);

        GridNavigationBodyTraceReport large = GridTracer.TraceNavigationBodyInto(
            _world, center, center, foot, foot,
            Fixed64.FromFraction(3, 4), Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 9, outputLimit: 9, candidateWorkLimit: 10L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, large.Status);
        Assert.True(large.IsComplete);
        Assert.Equal(9, large.AddressCandidateCount);
        Assert.Equal(9, large.CellCount);
        Assert.Equal(
            new[]
            {
                new VoxelIndex(0, 0, 0), new VoxelIndex(0, 0, 1), new VoxelIndex(0, 0, 2),
                new VoxelIndex(1, 0, 0), new VoxelIndex(1, 0, 1), new VoxelIndex(1, 0, 2),
                new VoxelIndex(2, 0, 0), new VoxelIndex(2, 0, 1), new VoxelIndex(2, 0, 2)
            },
            results.Select(value => value.Cell.VoxelIndex));

        GridNavigationBodyTraceReport tangent = GridTracer.TraceNavigationBodyInto(
            _world, center, center, foot, foot,
            Fixed64.Half, Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 9, outputLimit: 9, candidateWorkLimit: 10L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, tangent.Status);
        Assert.Equal(new[] { center.VoxelIndex }, results.Select(value => value.Cell.VoxelIndex));

        GridNavigationBodyTraceReport oneRawOverlap = GridTracer.TraceNavigationBodyInto(
            _world, center, center, foot, foot,
            Fixed64.FromRaw(Fixed64.Half.m_rawValue + 1L), Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 9, outputLimit: 9, candidateWorkLimit: 10L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, oneRawOverlap.Status);
        Assert.Equal(5, oneRawOverlap.CellCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SweepRetainsMissingCellTouchedOnlyBetweenEndpoints(bool reverse)
    {
        // The center stays more than 5/8 from the missing cell at both ends.
        // Halfway along the sweep it passes just 19/32 from its near face.
        VoxelIndex missing = new(2, 1, 2);
        var configuration = new GridConfiguration(Vector3d.Zero, new Vector3d(3, 3, 3),
            layout: new GridLayout(GridStorageKind.Sparse));
        var present = from x in Enumerable.Range(0, 4)
                      from y in Enumerable.Range(0, 4)
                      from z in Enumerable.Range(0, 4)
                      let index = new VoxelIndex(x, y, z)
                      where index != missing
                      select index;
        Assert.True(_world.TryAddGrid(configuration, present, out ushort slot));
        VoxelGrid grid = _world.ActiveGrids[slot];
        WorldVoxelIndex source = Address(grid, new VoxelIndex(1, 1, 1));
        WorldVoxelIndex target = Address(grid, new VoxelIndex(2, 1, 1));
        Vector3d start = new(Fixed64.One, Fixed64.Half, Fixed64.One);
        Vector3d end = new((Fixed64)2, Fixed64.Half, Fixed64.FromFraction(13, 16));
        SwiftList<GridNavigationBodyTraceCell> results = new(64);
        GridNavigationBodyTraceScratch scratch = new(1, 64);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world, reverse ? target : source, reverse ? source : target,
            reverse ? end : start, reverse ? start : end, Fixed64.FromFraction(5, 8), Fixed64.One,
            results, scratch, 1, 64, 64, 65);

        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, report.Status);
        Assert.Equal(missing, Assert.Single(results, cell => !cell.IsPhysicallyPresent).Cell.VoxelIndex);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void TranslatingLargeBody_ShouldClaimPrismsBeyondBothEndpointBounds(
        bool alongDepth,
        bool reverse)
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                Vector3d.Zero,
                alongDepth ? new Vector3d(2, 0, 3) : new Vector3d(3, 0, 2)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex source = Address(grid, new VoxelIndex(1, 0, 1));
        WorldVoxelIndex target = Address(
            grid,
            alongDepth ? new VoxelIndex(1, 0, 2) : new VoxelIndex(2, 0, 1));
        Vector3d start = new Vector3d(Fixed64.One, -Fixed64.Half, Fixed64.One);
        Vector3d end = alongDepth
            ? new Vector3d(Fixed64.One, -Fixed64.Half, new Fixed64(2))
            : new Vector3d(new Fixed64(2), -Fixed64.Half, Fixed64.One);
        SwiftList<GridNavigationBodyTraceCell> results = new SwiftList<GridNavigationBodyTraceCell>(12);
        GridNavigationBodyTraceScratch scratch = new GridNavigationBodyTraceScratch(1, 12);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world,
            reverse ? target : source,
            reverse ? source : target,
            reverse ? end : start,
            reverse ? start : end,
            Fixed64.FromFraction(3, 4), Fixed64.One,
            results, scratch,
            gridCandidateLimit: 1, addressCandidateLimit: 12,
            outputLimit: 12, candidateWorkLimit: 13L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, report.Status);
        Assert.Equal(1, report.GridCandidateCount);
        Assert.Equal(12, report.AddressCandidateCount);
        Assert.Equal(13L, report.CandidateWorkCount);
        Assert.Equal(12, report.CellCount);
        Assert.Equal(_world.ChangeSequence, report.RunStamp.ChangeSequence);
        VoxelIndex[] expected = alongDepth
            ? new[]
            {
                new VoxelIndex(0, 0, 0), new VoxelIndex(0, 0, 1),
                new VoxelIndex(0, 0, 2), new VoxelIndex(0, 0, 3),
                new VoxelIndex(1, 0, 0), new VoxelIndex(1, 0, 1),
                new VoxelIndex(1, 0, 2), new VoxelIndex(1, 0, 3),
                new VoxelIndex(2, 0, 0), new VoxelIndex(2, 0, 1),
                new VoxelIndex(2, 0, 2), new VoxelIndex(2, 0, 3)
            }
            : new[]
            {
                new VoxelIndex(0, 0, 0), new VoxelIndex(0, 0, 1), new VoxelIndex(0, 0, 2),
                new VoxelIndex(1, 0, 0), new VoxelIndex(1, 0, 1), new VoxelIndex(1, 0, 2),
                new VoxelIndex(2, 0, 0), new VoxelIndex(2, 0, 1), new VoxelIndex(2, 0, 2),
                new VoxelIndex(3, 0, 0), new VoxelIndex(3, 0, 1), new VoxelIndex(3, 0, 2)
            };
        Assert.Equal(expected.Select(index => Address(grid, index)), results.Select(value => value.Cell));
        Assert.All(results, value =>
        {
            Assert.True(value.IsPhysicallyPresent);
            Assert.Equal(GridNavigationBodyTraceCellRole.RequiredCoverage, value.Role);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TranslatingZeroRadiusBody_ShouldClaimUpperEndpointHeightBeyondClosure(bool reverse)
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(0, 3, 0)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex source = Address(grid, new VoxelIndex(0, 1, 0));
        WorldVoxelIndex target = Address(grid, new VoxelIndex(0, 2, 0));
        Vector3d start = new Vector3d(Fixed64.Zero, Fixed64.Half, Fixed64.Zero);
        Vector3d end = new Vector3d(Fixed64.Zero, Fixed64.FromFraction(3, 2), Fixed64.Zero);
        SwiftList<GridNavigationBodyTraceCell> results = new SwiftList<GridNavigationBodyTraceCell>(3);
        GridNavigationBodyTraceScratch scratch = new GridNavigationBodyTraceScratch(1, 4);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world,
            reverse ? target : source,
            reverse ? source : target,
            reverse ? end : start,
            reverse ? start : end,
            Fixed64.Zero, Fixed64.FromFraction(3, 2),
            results, scratch,
            gridCandidateLimit: 1, addressCandidateLimit: 4,
            outputLimit: 3, candidateWorkLimit: 5L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, report.Status);
        Assert.Equal(1, report.GridCandidateCount);
        Assert.Equal(4, report.AddressCandidateCount);
        Assert.Equal(5L, report.CandidateWorkCount);
        Assert.Equal(3, report.CellCount);
        Assert.Equal(_world.ChangeSequence, report.RunStamp.ChangeSequence);
        Assert.Equal(
            new[] { source, target, Address(grid, new VoxelIndex(0, 3, 0)) },
            results.Select(value => value.Cell));
        Assert.All(results, value =>
        {
            Assert.True(value.IsPhysicallyPresent);
            Assert.Equal(GridNavigationBodyTraceCellRole.RequiredCoverage, value.Role);
        });
    }

    [Fact]
    public void DisjointPlanarAndVerticalInteriorIntervals_ShouldExcludePrism()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(-Fixed64.One, new Fixed64(-2), -Fixed64.One),
                new Vector3d(new Fixed64(2), Fixed64.One, Fixed64.One)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        VoxelIndex excludedIndex = new(2, 3, 1);
        Assert.True(GridCellGeometry.TryGetPrism(grid, excludedIndex, out GridCellPrism excludedPrism));
        Assert.Equal(new Vector3d(Fixed64.One, Fixed64.One, Fixed64.Zero), excludedPrism.Center);
        SwiftList<GridNavigationBodyTraceCell> results = new(48);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 48);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world,
            Address(grid, new VoxelIndex(1, 2, 1)),
            Address(grid, new VoxelIndex(2, 1, 1)),
            new Vector3d(
                Fixed64.FromFraction(-1, 4),
                Fixed64.FromFraction(-1, 4),
                Fixed64.Zero),
            new Vector3d(
                Fixed64.FromFraction(3, 4),
                Fixed64.FromFraction(-5, 4),
                Fixed64.Zero),
            Fixed64.Half,
            Fixed64.One,
            results,
            scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 48,
            outputLimit: 48,
            candidateWorkLimit: 49L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, report.Status);
        Assert.DoesNotContain(results, value => value.Cell.VoxelIndex == excludedIndex);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeclaredEndpointsWithoutBodyContact_ShouldFailClosedInBothDirections(bool reverse)
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(10, 0, 10)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex source = Address(grid, new VoxelIndex(0, 0, 0));
        WorldVoxelIndex target = Address(grid, new VoxelIndex(1, 0, 0));
        Vector3d start = new(Fixed64.Zero, Fixed64.FromFraction(19, 2), Fixed64.Zero);
        Vector3d end = new(new Fixed64(10), -Fixed64.Half, Fixed64.Zero);
        SwiftList<GridNavigationBodyTraceCell> results = new(121);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 121);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world,
            reverse ? target : source,
            reverse ? source : target,
            reverse ? end : start,
            reverse ? start : end,
            Fixed64.Zero, Fixed64.One, results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 121, outputLimit: 121, candidateWorkLimit: 122L);

        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, report.Status);
        Assert.Equal(0, report.GridCandidateCount);
        Assert.Equal(0, report.AddressCandidateCount);
        Assert.Equal(0L, report.CandidateWorkCount);
        Assert.Equal(0, report.CellCount);
        Assert.Empty(results);
    }

    [Fact]
    public void BodyAtFiniteGridBoundary_ShouldAcceptTangencyAndRejectOneRawPenetration()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, Vector3d.Zero),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex center = Address(grid, default);
        Vector3d foot = new(Fixed64.Zero, Fixed64.FromFraction(-1, 2), Fixed64.Zero);
        SwiftList<GridNavigationBodyTraceCell> results = new(1);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 1);

        GridNavigationBodyTraceReport tangent = GridTracer.TraceNavigationBodyInto(
            _world, center, center, foot, foot,
            Fixed64.Half, Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 1, outputLimit: 1, candidateWorkLimit: 2L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, tangent.Status);
        Assert.Single(results);

        GridNavigationBodyTraceReport planarPenetration = GridTracer.TraceNavigationBodyInto(
            _world, center, center, foot, foot,
            Fixed64.FromRaw(Fixed64.Half.m_rawValue + 1L), Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 1, outputLimit: 1, candidateWorkLimit: 2L);

        Assert.Equal(
            GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry,
            planarPenetration.Status);
        Assert.Empty(results);

        GridNavigationBodyTraceReport verticalPenetration = GridTracer.TraceNavigationBodyInto(
            _world, center, center, foot, foot,
            Fixed64.Zero, Fixed64.FromRaw(Fixed64.One.m_rawValue + 1L),
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 1, outputLimit: 1, candidateWorkLimit: 2L);

        Assert.Equal(
            GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry,
            verticalPenetration.Status);
        Assert.Empty(results);

        Vector3d boundaryFoot = new(Fixed64.Half, -Fixed64.Half, Fixed64.Zero);
        GridNavigationBodyTraceReport zeroRadiusBoundary = GridTracer.TraceNavigationBodyInto(
            _world, center, center, boundaryFoot, boundaryFoot,
            Fixed64.Zero, Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 1, outputLimit: 1, candidateWorkLimit: 2L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, zeroRadiusBoundary.Status);
        Assert.Single(results);

        Vector3d oneRawOutside = new(
            Fixed64.FromRaw(Fixed64.Half.m_rawValue + 1L),
            -Fixed64.Half,
            Fixed64.Zero);
        GridNavigationBodyTraceReport zeroRadiusPenetration = GridTracer.TraceNavigationBodyInto(
            _world, center, center, oneRawOutside, oneRawOutside,
            Fixed64.Zero, Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 1, outputLimit: 1, candidateWorkLimit: 2L);

        Assert.Equal(
            GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry,
            zeroRadiusPenetration.Status);
        Assert.Empty(results);
    }

    [Fact]
    public void ZeroRadiusBoundaryLine_ShouldUseClosureOwnershipAndRejectOneRawOutside()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(0, 0, 1)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex source = Address(grid, default);
        WorldVoxelIndex target = Address(grid, new VoxelIndex(0, 0, 1));
        SwiftList<GridNavigationBodyTraceCell> results = new(2);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 2);
        Vector3d start = new(Fixed64.Half, -Fixed64.Half, Fixed64.Zero);
        Vector3d end = new(Fixed64.Half, -Fixed64.Half, Fixed64.One);

        GridNavigationBodyTraceReport boundary = GridTracer.TraceNavigationBodyInto(
            _world, source, target, start, end,
            Fixed64.Zero, Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 2, outputLimit: 2, candidateWorkLimit: 3L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, boundary.Status);
        Assert.Equal(2, boundary.CellCount);

        Fixed64 outsideX = Fixed64.FromRaw(Fixed64.Half.m_rawValue + 1L);
        GridNavigationBodyTraceReport outside = GridTracer.TraceNavigationBodyInto(
            _world,
            source,
            target,
            new Vector3d(outsideX, -Fixed64.Half, Fixed64.Zero),
            new Vector3d(outsideX, -Fixed64.Half, Fixed64.One),
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 2,
            outputLimit: 2,
            candidateWorkLimit: 3L);

        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, outside.Status);
        Assert.Empty(results);
    }

    [Fact]
    public void CrossGridSparseGap_ShouldRetainCanonicalEvidenceAndRefreshOnlyChangedGrid()
    {
        GridConfiguration firstConfiguration = new(
            Vector3d.Zero,
            new Vector3d(1, 0, 0),
            layout: new GridLayout(GridStorageKind.Sparse));
        GridConfiguration secondConfiguration = new(
            new Vector3d(2, 0, 0),
            new Vector3d(3, 0, 0),
            layout: new GridLayout(GridStorageKind.Sparse));
        Assert.True(_world.TryAddGrid(
            firstConfiguration,
            new[] { new VoxelIndex(1, 0, 0) },
            out ushort firstIndex));
        Assert.True(_world.TryAddGrid(
            secondConfiguration,
            Array.Empty<VoxelIndex>(),
            out ushort secondIndex));
        VoxelGrid firstGrid = _world.ActiveGrids[firstIndex];
        VoxelGrid secondGrid = _world.ActiveGrids[secondIndex];
        WorldVoxelIndex source = Address(firstGrid, new VoxelIndex(1, 0, 0));
        WorldVoxelIndex target = Address(secondGrid, new VoxelIndex(0, 0, 0));
        Vector3d start = new(Fixed64.One, Fixed64.FromFraction(-1, 2), Fixed64.Zero);
        Vector3d end = new(new Fixed64(2), Fixed64.FromFraction(-1, 2), Fixed64.Zero);
        SwiftList<GridNavigationBodyTraceCell> results = new(2);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 2, addressCapacity: 4);

        GridNavigationBodyTraceReport missing = GridTracer.TraceNavigationBodyInto(
            _world, source, target, start, end,
            Fixed64.FromFraction(1, 4), Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 4, outputLimit: 2, candidateWorkLimit: 6L);

        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, missing.Status);
        Assert.Equal(2, missing.GridCandidateCount);
        Assert.Equal(4, missing.AddressCandidateCount);
        Assert.Equal(6, missing.CandidateWorkCount);
        Assert.Equal(2, missing.CellCount);
        GridNavigationBodyTraceCell retainedMissing = Assert.Single(results, value => !value.IsPhysicallyPresent);
        Assert.Equal(target, retainedMissing.Cell);
        ulong firstLastChangeSequence = results[0].GridLastChangeSequence;
        GridCoveredAddressRunStamp firstRun = missing.RunStamp;

        GridNavigationBodyTraceReport missingSource = GridTracer.TraceNavigationBodyInto(
            _world,
            target,
            source,
            end,
            start,
            Fixed64.FromFraction(1, 4),
            Fixed64.One,
            results,
            scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 4,
            outputLimit: 2,
            candidateWorkLimit: 6L);
        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, missingSource.Status);
        Assert.Equal(target, Assert.Single(results, value => !value.IsPhysicallyPresent).Cell);
        Assert.DoesNotContain(
            results,
            value => value.Role == GridNavigationBodyTraceCellRole.PhysicalAlternativeDependency);

        Assert.True(secondGrid.TryAddVoxel(new VoxelIndex(0, 0, 0), out _));
        GridNavigationBodyTraceReport complete = GridTracer.TraceNavigationBodyInto(
            _world, source, target, start, end,
            Fixed64.FromFraction(1, 4), Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 4, outputLimit: 2, candidateWorkLimit: 6L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, complete.Status);
        Assert.NotEqual(firstRun, complete.RunStamp);
        Assert.Equal(firstLastChangeSequence, results[0].GridLastChangeSequence);
        Assert.True(results[1].GridLastChangeSequence > retainedMissing.GridLastChangeSequence);
    }

    [Fact]
    public void StationaryLargeBody_ShouldUseAlignedPrismsAcrossAdjacentGrids()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(0, 0, 2)),
            out ushort firstIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(1, 0, 0), new Vector3d(1, 0, 2)),
            out ushort secondIndex));
        VoxelGrid first = _world.ActiveGrids[firstIndex];
        VoxelGrid second = _world.ActiveGrids[secondIndex];
        WorldVoxelIndex source = Address(first, new VoxelIndex(0, 0, 1));
        WorldVoxelIndex target = Address(second, new VoxelIndex(0, 0, 1));
        Vector3d foot = new(Fixed64.Half, Fixed64.FromFraction(-1, 2), Fixed64.One);
        SwiftList<GridNavigationBodyTraceCell> results = new(6);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 2, addressCapacity: 6);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world, source, target, foot, foot,
            Fixed64.FromFraction(3, 4), Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 6, outputLimit: 6, candidateWorkLimit: 8L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, report.Status);
        Assert.Equal(2, report.GridCandidateCount);
        Assert.Equal(6, report.AddressCandidateCount);
        Assert.Equal(8, report.CandidateWorkCount);
        Assert.Equal(6, report.CellCount);
        Assert.Equal(3, results.Count(value => value.Cell.GridIndex == first.GridIndex));
        Assert.Equal(3, results.Count(value => value.Cell.GridIndex == second.GridIndex));
    }

    [Fact]
    public void CrossGridRectangularDiagonal_ShouldRetainTheGeometryDerivedFourCellClosure()
    {
        VoxelGrid[] grids = new VoxelGrid[4];
        Vector3d[] centers =
        {
            Vector3d.Zero,
            new Vector3d(Fixed64.Zero, Fixed64.Zero, Fixed64.One),
            new Vector3d(Fixed64.One, Fixed64.Zero, Fixed64.Zero),
            new Vector3d(Fixed64.One, Fixed64.Zero, Fixed64.One)
        };
        for (int i = 0; i < centers.Length; i++)
        {
            Assert.True(_world.TryAddGrid(
                new GridConfiguration(centers[i], centers[i]),
                out ushort gridIndex));
            grids[i] = _world.ActiveGrids[gridIndex];
        }

        SwiftList<GridNavigationBodyTraceCell> results = new(4);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 4, addressCapacity: 4);
        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world,
            Address(grids[0], default),
            Address(grids[3], default),
            new Vector3d(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero),
            new Vector3d(Fixed64.One, -Fixed64.Half, Fixed64.One),
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 4,
            outputLimit: 4,
            candidateWorkLimit: 8L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, report.Status);
        Assert.Equal(4, report.GridCandidateCount);
        Assert.Equal(4, report.AddressCandidateCount);
        Assert.Equal(8, report.CandidateWorkCount);
        Assert.Equal(4, report.CellCount);
        Assert.Equal(centers, results.Select(value => value.ConfigurationKey.BoundsMin));

        Assert.True(_world.TryRemoveGrid(grids[1].GridIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                centers[1],
                centers[1],
                layout: new GridLayout(GridStorageKind.Sparse)),
            Array.Empty<VoxelIndex>(),
            out _));

        GridNavigationBodyTraceReport missingIntermediate = GridTracer.TraceNavigationBodyInto(
            _world,
            Address(grids[0], default),
            Address(grids[3], default),
            new Vector3d(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero),
            new Vector3d(Fixed64.One, -Fixed64.Half, Fixed64.One),
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 4,
            outputLimit: 4,
            candidateWorkLimit: 8L);

        Assert.Equal(
            GridNavigationBodyTraceStatus.IncompletePhysicalCoverage,
            missingIntermediate.Status);
        GridNavigationBodyTraceCell missing = Assert.Single(
            results,
            value => !value.IsPhysicallyPresent);
        Assert.Equal(centers[1], missing.ConfigurationKey.BoundsMin);
        Assert.Equal(GridNavigationBodyTraceCellRole.RequiredCoverage, missing.Role);
        Assert.DoesNotContain(
            results,
            value => value.Role == GridNavigationBodyTraceCellRole.PhysicalAlternativeDependency);
    }

    [Fact]
    public void DuplicateMissingPrism_ShouldNotPoisonACompleteSelectedUnion()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 0)),
            out ushort denseIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(1, 0, 0),
                new Vector3d(1, 0, 0),
                layout: new GridLayout(GridStorageKind.Sparse)),
            Array.Empty<VoxelIndex>(),
            out _));
        VoxelGrid dense = _world.ActiveGrids[denseIndex];
        WorldVoxelIndex center = Address(dense, new VoxelIndex(1, 0, 0));
        Vector3d foot = new(Fixed64.One, -Fixed64.Half, Fixed64.Zero);
        SwiftList<GridNavigationBodyTraceCell> results = new(1);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 2, addressCapacity: 4);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world, center, center, foot, foot,
            Fixed64.FromFraction(1, 4), Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 4, outputLimit: 1, candidateWorkLimit: 6L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, report.Status);
        Assert.Equal(2, report.GridCandidateCount);
        Assert.Equal(4, report.AddressCandidateCount);
        Assert.Equal(6, report.CandidateWorkCount);
        Assert.Equal(1, report.CellCount);
        GridNavigationBodyTraceCell selected = Assert.Single(results);
        Assert.Equal(center, selected.Cell);
        Assert.True(selected.IsPhysicallyPresent);
    }

    [Fact]
    public void DistinctDuplicateEndpoints_ShouldRetainBothPinnedIdentitiesUnderReversal()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 0)),
            out ushort denseIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(1, 0, 0),
                new Vector3d(1, 0, 0),
                layout: new GridLayout(GridStorageKind.Sparse)),
            Array.Empty<VoxelIndex>(),
            out ushort sparseIndex));
        VoxelGrid dense = _world.ActiveGrids[denseIndex];
        VoxelGrid sparse = _world.ActiveGrids[sparseIndex];
        WorldVoxelIndex source = Address(dense, new VoxelIndex(1, 0, 0));
        WorldVoxelIndex target = Address(sparse, default);
        Vector3d foot = new(Fixed64.One, -Fixed64.Half, Fixed64.Zero);
        SwiftList<GridNavigationBodyTraceCell> results = new(2);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 2, addressCapacity: 4);

        GridNavigationBodyTraceReport forward = GridTracer.TraceNavigationBodyInto(
            _world, source, target, foot, foot,
            Fixed64.FromFraction(1, 4), Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 4, outputLimit: 2, candidateWorkLimit: 6L);

        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, forward.Status);
        Assert.Equal(2, forward.CellCount);
        Assert.Equal(new[] { source, target }, results.Select(value => value.Cell));
        Assert.Equal(new[] { true, false }, results.Select(value => value.IsPhysicallyPresent));

        GridNavigationBodyTraceReport reverse = GridTracer.TraceNavigationBodyInto(
            _world, target, source, foot, foot,
            Fixed64.FromFraction(1, 4), Fixed64.One,
            results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 4, outputLimit: 2, candidateWorkLimit: 6L);

        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, reverse.Status);
        Assert.Equal(forward.CellCount, reverse.CellCount);
        Assert.Equal(new[] { source, target }, results.Select(value => value.Cell));
        Assert.Equal(new[] { true, false }, results.Select(value => value.IsPhysicallyPresent));
    }

    [Fact]
    public void AllMissingDuplicateAlternatives_ShouldPublishAffectedOnlyDependencyEvidence()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(-Fixed64.One, Fixed64.Zero, -Fixed64.One),
                new Vector3d(1, 0, 1),
                layout: new GridLayout(GridStorageKind.Sparse)),
            new[]
            {
                new VoxelIndex(0, 0, 0),
                new VoxelIndex(0, 0, 1),
                new VoxelIndex(0, 0, 2),
                new VoxelIndex(1, 0, 0),
                new VoxelIndex(1, 0, 1),
                new VoxelIndex(1, 0, 2),
                new VoxelIndex(2, 0, 0),
                new VoxelIndex(2, 0, 2)
            },
            out ushort routeIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(1, 0, 0),
                new Vector3d(1, 0, 0),
                layout: new GridLayout(GridStorageKind.Sparse)),
            Array.Empty<VoxelIndex>(),
            out ushort alternativeIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(10, 0, 0), new Vector3d(10, 0, 0)),
            out ushort unrelatedIndex));
        VoxelGrid route = _world.ActiveGrids[routeIndex];
        VoxelGrid alternative = _world.ActiveGrids[alternativeIndex];
        VoxelGrid unrelatedGrid = _world.ActiveGrids[unrelatedIndex];
        WorldVoxelIndex source = Address(route, new VoxelIndex(1, 0, 1));
        SwiftList<GridNavigationBodyTraceCell> routeEvidence = new(10);
        SwiftList<GridNavigationBodyTraceCell> unrelatedEvidence = new(1);
        GridNavigationBodyTraceScratch routeScratch = new(gridCapacity: 2, addressCapacity: 10);
        GridNavigationBodyTraceScratch unrelatedScratch = new(gridCapacity: 1, addressCapacity: 1);

        GridNavigationBodyTraceReport oneBelow = GridTracer.TraceNavigationBodyInto(
            _world, source, source,
            new Vector3d(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero),
            new Vector3d(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero),
            Fixed64.FromFraction(3, 4), Fixed64.One,
            routeEvidence, routeScratch,
            gridCandidateLimit: routeScratch.CandidateGrids.Capacity,
            addressCandidateLimit: 10, outputLimit: 9, candidateWorkLimit: 12L);

        Assert.Equal(GridNavigationBodyTraceStatus.OutputLimitExceeded, oneBelow.Status);
        Assert.Equal(2, oneBelow.GridCandidateCount);
        Assert.Equal(10, oneBelow.AddressCandidateCount);
        Assert.Equal(12, oneBelow.CandidateWorkCount);
        Assert.Equal(0, oneBelow.CellCount);
        Assert.Empty(routeEvidence);

        GridNavigationBodyTraceReport missing = GridTracer.TraceNavigationBodyInto(
            _world, source, source,
            new Vector3d(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero),
            new Vector3d(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero),
            Fixed64.FromFraction(3, 4), Fixed64.One,
            routeEvidence, routeScratch,
            gridCandidateLimit: routeScratch.CandidateGrids.Capacity,
            addressCandidateLimit: 10, outputLimit: 10, candidateWorkLimit: 12L);
        WorldVoxelIndex unrelated = Address(unrelatedGrid, default);
        GridNavigationBodyTraceReport unrelatedReport = GridTracer.TraceNavigationBodyInto(
            _world, unrelated, unrelated,
            new Vector3d(new Fixed64(10), -Fixed64.Half, Fixed64.Zero),
            new Vector3d(new Fixed64(10), -Fixed64.Half, Fixed64.Zero),
            Fixed64.FromFraction(1, 4), Fixed64.One,
            unrelatedEvidence, unrelatedScratch,
            gridCandidateLimit: unrelatedScratch.CandidateGrids.Capacity,
            addressCandidateLimit: 1, outputLimit: 1, candidateWorkLimit: 2L);

        Assert.Equal(GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, missing.Status);
        Assert.Equal(10, missing.CellCount);
        Assert.Equal(9, routeEvidence.Count(value =>
            value.Role == GridNavigationBodyTraceCellRole.RequiredCoverage));
        GridNavigationBodyTraceCell dependency = Assert.Single(routeEvidence, value =>
            value.Role == GridNavigationBodyTraceCellRole.PhysicalAlternativeDependency);
        Assert.Equal(Address(alternative, default), dependency.Cell);
        Assert.False(dependency.IsPhysicallyPresent);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, unrelatedReport.Status);
        Assert.True(EvidenceIsCurrent(_world, routeEvidence));
        Assert.True(EvidenceIsCurrent(_world, unrelatedEvidence));

        Assert.True(alternative.TryAddVoxel(default, out _));

        Assert.NotEqual(unrelatedReport.RunStamp.ChangeSequence, _world.ChangeSequence);
        Assert.False(EvidenceIsCurrent(_world, routeEvidence));
        Assert.True(EvidenceIsCurrent(_world, unrelatedEvidence));

        GridNavigationBodyTraceReport complete = GridTracer.TraceNavigationBodyInto(
            _world, source, source,
            new Vector3d(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero),
            new Vector3d(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero),
            Fixed64.FromFraction(3, 4), Fixed64.One,
            routeEvidence, routeScratch,
            gridCandidateLimit: routeScratch.CandidateGrids.Capacity,
            addressCandidateLimit: 10, outputLimit: 9, candidateWorkLimit: 12L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, complete.Status);
        Assert.Equal(9, complete.CellCount);
        Assert.All(routeEvidence, value =>
            Assert.Equal(GridNavigationBodyTraceCellRole.RequiredCoverage, value.Role));
    }

    [Fact]
    public void GridCandidateLimit_ShouldStopBeforeSecondGridAndRemainIndependentFromCombinedWork()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, Vector3d.Zero),
            out ushort sourceGridIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(1, 0, 0), new Vector3d(1, 0, 0)),
            out _));
        VoxelGrid sourceGrid = _world.ActiveGrids[sourceGridIndex];
        WorldVoxelIndex source = Address(sourceGrid, default);
        Vector3d foot = new(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero);
        SwiftList<GridNavigationBodyTraceCell> results = new(1);
        GridNavigationBodyTraceScratch exactScratch = new(gridCapacity: 2, addressCapacity: 2);

        GridNavigationBodyTraceReport exact = GridTracer.TraceNavigationBodyInto(
            _world, source, source, foot, foot,
            Fixed64.Zero, Fixed64.One, results, exactScratch,
            gridCandidateLimit: 2,
            addressCandidateLimit: 2,
            outputLimit: 1,
            candidateWorkLimit: 4L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, exact.Status);
        Assert.Equal(2, exact.GridCandidateCount);
        Assert.Equal(2, exact.AddressCandidateCount);
        Assert.Equal(4L, exact.CandidateWorkCount);
        Assert.Single(results);

        GridNavigationBodyTraceScratch boundedScratch = new(gridCapacity: 1, addressCapacity: 1);

        GridNavigationBodyTraceReport oneBelow = GridTracer.TraceNavigationBodyInto(
            _world, source, source, foot, foot,
            Fixed64.Zero, Fixed64.One, results, boundedScratch,
            gridCandidateLimit: 1,
            addressCandidateLimit: 1,
            outputLimit: 1,
            candidateWorkLimit: 2L);

        Assert.Equal(GridNavigationBodyTraceStatus.GridCandidateLimitExceeded, oneBelow.Status);
        Assert.Equal(1, oneBelow.GridCandidateCount);
        Assert.Equal(0, oneBelow.AddressCandidateCount);
        Assert.Equal(1L, oneBelow.CandidateWorkCount);
        Assert.Empty(results);

        GridNavigationBodyTraceReport combinedTighter = GridTracer.TraceNavigationBodyInto(
            _world, source, source, foot, foot,
            Fixed64.Zero, Fixed64.One, results, boundedScratch,
            gridCandidateLimit: 2,
            addressCandidateLimit: 1,
            outputLimit: 1,
            candidateWorkLimit: 1L);
        Assert.Equal(
            GridNavigationBodyTraceStatus.CandidateWorkLimitExceeded,
            combinedTighter.Status);
        Assert.Equal(1L, combinedTighter.CandidateWorkCount);

        GridNavigationBodyTraceReport equalTie = GridTracer.TraceNavigationBodyInto(
            _world, source, source, foot, foot,
            Fixed64.Zero, Fixed64.One, results, boundedScratch,
            gridCandidateLimit: 1,
            addressCandidateLimit: 1,
            outputLimit: 1,
            candidateWorkLimit: 1L);
        Assert.Equal(GridNavigationBodyTraceStatus.GridCandidateLimitExceeded, equalTie.Status);
        Assert.Equal(1L, equalTie.CandidateWorkCount);
    }

    [Fact]
    public void CheckedBodyBoundsArithmetic_ShouldBeDistinctFromInvalidGeometry()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, Vector3d.Zero),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex source = Address(grid, default);
        SwiftList<GridNavigationBodyTraceCell> results = new(1);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 1);

        GridNavigationBodyTraceReport topOverflow = GridTracer.TraceNavigationBodyInto(
            _world, source, source,
            new Vector3d(Fixed64.Zero, Fixed64.MaxValue, Fixed64.Zero),
            new Vector3d(Fixed64.Zero, Fixed64.MaxValue, Fixed64.Zero),
            Fixed64.Zero, Fixed64.MinIncrement, results, scratch,
            gridCandidateLimit: 1,
            addressCandidateLimit: 1,
            outputLimit: 1,
            candidateWorkLimit: 2L);
        Assert.Equal(GridNavigationBodyTraceStatus.ArithmeticOverflow, topOverflow.Status);
        Assert.Equal(0L, topOverflow.CandidateWorkCount);

        GridNavigationBodyTraceReport boundsOverflow = GridTracer.TraceNavigationBodyInto(
            _world, source, source,
            new Vector3d(Fixed64.MaxValue, -Fixed64.Half, Fixed64.Zero),
            new Vector3d(Fixed64.MaxValue, -Fixed64.Half, Fixed64.Zero),
            Fixed64.MinIncrement, Fixed64.One, results, scratch,
            gridCandidateLimit: 1,
            addressCandidateLimit: 1,
            outputLimit: 1,
            candidateWorkLimit: 2L);
        Assert.Equal(GridNavigationBodyTraceStatus.ArithmeticOverflow, boundsOverflow.Status);
        Assert.Equal(0L, boundsOverflow.CandidateWorkCount);

        Fixed64 maximumCellOrigin = new Fixed64(int.MaxValue);
        Vector3d maximumCell = new(maximumCellOrigin, Fixed64.Zero, Fixed64.Zero);
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(maximumCell, maximumCell),
            out ushort maximumGridIndex));
        WorldVoxelIndex maximumSource = Address(_world.ActiveGrids[maximumGridIndex], default);
        GridNavigationBodyTraceReport expandedBoundsOverflow = GridTracer.TraceNavigationBodyInto(
            _world, maximumSource, maximumSource,
            new Vector3d(maximumCellOrigin, -Fixed64.Half, Fixed64.Zero),
            new Vector3d(maximumCellOrigin, -Fixed64.Half, Fixed64.Zero),
            Fixed64.Zero, Fixed64.One, results, scratch,
            gridCandidateLimit: 1,
            addressCandidateLimit: 1,
            outputLimit: 1,
            candidateWorkLimit: 2L);
        Assert.Equal(
            GridNavigationBodyTraceStatus.ArithmeticOverflow,
            expandedBoundsOverflow.Status);
        Assert.Equal(0L, expandedBoundsOverflow.CandidateWorkCount);
    }

    [Fact]
    public void LimitsInvalidReversalAndWarmup_ShouldRemainExactAndAllocationFree()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 2)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex source = Address(grid, new VoxelIndex(0, 0, 0));
        WorldVoxelIndex target = Address(grid, new VoxelIndex(1, 0, 1));
        Vector3d start = new(Fixed64.Zero, Fixed64.FromFraction(-1, 2), Fixed64.Zero);
        Vector3d end = new(Fixed64.One, Fixed64.FromFraction(-1, 2), Fixed64.One);
        SwiftList<GridNavigationBodyTraceCell> results = new(9);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 9);

        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() =>
            GridTracer.TraceNavigationBodyInto(
                _world, source, target, start, end,
                Fixed64.Zero, Fixed64.One, results, scratch,
                gridCandidateLimit: -1,
                addressCandidateLimit: 9,
                outputLimit: 4,
                candidateWorkLimit: 10L));
        Assert.Equal("gridCandidateLimit", exception.ParamName);

        GridNavigationBodyTraceReport exact = GridTracer.TraceNavigationBodyInto(
            _world, source, target, start, end,
            Fixed64.Zero, Fixed64.One, results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 9, outputLimit: 4, candidateWorkLimit: 10L);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, exact.Status);
        WorldVoxelIndex[] canonical = results.Select(value => value.Cell).ToArray();

        GridNavigationBodyTraceReport reverse = GridTracer.TraceNavigationBodyInto(
            _world, target, source, end, start,
            Fixed64.Zero, Fixed64.One, results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 9, outputLimit: 4, candidateWorkLimit: 10L);
        Assert.Equal(canonical, results.Select(value => value.Cell));

        GridNavigationBodyTraceReport addressFailure = GridTracer.TraceNavigationBodyInto(
            _world, source, target, start, end,
            Fixed64.Zero, Fixed64.One, results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 8, outputLimit: 4, candidateWorkLimit: 10L);
        Assert.Equal(GridNavigationBodyTraceStatus.AddressLimitExceeded, addressFailure.Status);
        Assert.Equal(8, addressFailure.AddressCandidateCount);
        Assert.Empty(results);

        GridNavigationBodyTraceReport workFailure = GridTracer.TraceNavigationBodyInto(
            _world, source, target, start, end,
            Fixed64.Zero, Fixed64.One, results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 9, outputLimit: 4, candidateWorkLimit: 9L);
        Assert.Equal(GridNavigationBodyTraceStatus.CandidateWorkLimitExceeded, workFailure.Status);
        Assert.Equal(9, workFailure.CandidateWorkCount);
        Assert.Empty(results);

        GridNavigationBodyTraceReport outputFailure = GridTracer.TraceNavigationBodyInto(
            _world,
            Address(grid, new VoxelIndex(1, 0, 1)),
            Address(grid, new VoxelIndex(1, 0, 1)),
            new Vector3d(Fixed64.One, Fixed64.FromFraction(-1, 2), Fixed64.One),
            new Vector3d(Fixed64.One, Fixed64.FromFraction(-1, 2), Fixed64.One),
            Fixed64.FromFraction(3, 4), Fixed64.One, results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 9, outputLimit: 8, candidateWorkLimit: 10L);
        Assert.Equal(GridNavigationBodyTraceStatus.OutputLimitExceeded, outputFailure.Status);
        Assert.Empty(results);

        GridNavigationBodyTraceReport invalid = GridTracer.TraceNavigationBodyInto(
            _world, source, target, start, end,
            -Fixed64.MinIncrement, Fixed64.One, results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 9, outputLimit: 4, candidateWorkLimit: 10L);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, invalid.Status);
        Assert.Empty(results);

        _ = GridTracer.TraceNavigationBodyInto(
            _world, source, target, start, end,
            Fixed64.Zero, Fixed64.One, results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 9, outputLimit: 4, candidateWorkLimit: 10L);
        long before = GC.GetAllocatedBytesForCurrentThread();
        _ = GridTracer.TraceNavigationBodyInto(
            _world, source, target, start, end,
            Fixed64.Zero, Fixed64.One, results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 9, outputLimit: 4, candidateWorkLimit: 10L);
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }

    [Fact]
    public void TraceNavigationBody_ShouldRejectInvalidLimitsWorldsProfilesAndEndpointIdentities()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 0)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex source = Address(grid, default);
        WorldVoxelIndex target = Address(grid, new VoxelIndex(1, 0, 0));
        Vector3d start = new(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero);
        Vector3d end = new(Fixed64.One, -Fixed64.Half, Fixed64.Zero);
        SwiftList<GridNavigationBodyTraceCell> results = new(3);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 3);

        Assert.Equal("addressCandidateLimit", Assert.Throws<ArgumentOutOfRangeException>(() =>
            GridTracer.TraceNavigationBodyInto(
                _world, source, target, start, end,
                Fixed64.Zero, Fixed64.One, results, scratch,
                1, -1, 2, 4L)).ParamName);
        Assert.Equal("outputLimit", Assert.Throws<ArgumentOutOfRangeException>(() =>
            GridTracer.TraceNavigationBodyInto(
                _world, source, target, start, end,
                Fixed64.Zero, Fixed64.One, results, scratch,
                1, 3, -1, 4L)).ParamName);
        Assert.Equal("candidateWorkLimit", Assert.Throws<ArgumentOutOfRangeException>(() =>
            GridTracer.TraceNavigationBodyInto(
                _world, source, target, start, end,
                Fixed64.Zero, Fixed64.One, results, scratch,
                1, 3, 2, -1L)).ParamName);

        GridNavigationBodyTraceReport nullWorld = GridTracer.TraceNavigationBodyInto(
            null,
            source,
            target,
            start,
            end,
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            1,
            3,
            2,
            4L);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, nullWorld.Status);

        GridNavigationBodyTraceReport zeroHeight = GridTracer.TraceNavigationBodyInto(
            _world, source, target, start, end,
            Fixed64.Zero, Fixed64.Zero, results, scratch,
            1, 3, 2, 4L);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, zeroHeight.Status);

        WorldVoxelIndex missingSource = new(
            _world.SpawnToken + 1L,
            source.GridIndex,
            source.GridSpawnToken,
            source.VoxelIndex);
        GridNavigationBodyTraceReport missingEndpoint = GridTracer.TraceNavigationBodyInto(
            _world, missingSource, target, start, end,
            Fixed64.Zero, Fixed64.One, results, scratch,
            1, 3, 2, 4L);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, missingEndpoint.Status);

        GridWorld disposedWorld = GridWorldTestFactory.CreateWorld();
        disposedWorld.Dispose();
        GridNavigationBodyTraceReport disposed = GridTracer.TraceNavigationBodyInto(
            disposedWorld, source, target, start, end,
            Fixed64.Zero, Fixed64.One, results, scratch,
            1, 3, 2, 4L);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, disposed.Status);
        Assert.Empty(results);
    }

    [Fact]
    public void TraceNavigationBody_ShouldFailClosedForUnbisectablePrismsAndNonNeighborEndpoints()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, Vector3d.Zero),
            out ushort validEndpointGridIndex));
        VoxelGrid validEndpointGrid = _world.ActiveGrids[validEndpointGridIndex];
        WorldVoxelIndex validEndpoint = Address(validEndpointGrid, default);
        Fixed64 oddRaw = Fixed64.FromRaw(Fixed64.One.m_rawValue + 1L);
        GridTopologyMetrics invalidPrismMetrics = GridTopologyMetrics.Rectangular(
            oddRaw,
            Fixed64.One,
            Fixed64.One);
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                Vector3d.Zero,
                Vector3d.Zero,
                topologyMetrics: invalidPrismMetrics),
            out ushort invalidGridIndex));
        VoxelGrid invalidGrid = _world.ActiveGrids[invalidGridIndex];
        WorldVoxelIndex invalidCell = Address(invalidGrid, default);
        SwiftList<GridNavigationBodyTraceCell> results = new(16);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 4, addressCapacity: 16);

        GridNavigationBodyTraceReport invalidEndpointPrism = GridTracer.TraceNavigationBodyInto(
            _world,
            invalidCell,
            invalidCell,
            Vector3d.Zero,
            Vector3d.Zero,
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            4,
            16,
            16,
            20L);
        Assert.Equal(
            GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry,
            invalidEndpointPrism.Status);

        GridNavigationBodyTraceReport invalidTargetPrism = GridTracer.TraceNavigationBodyInto(
            _world,
            validEndpoint,
            invalidCell,
            Vector3d.Zero,
            Vector3d.Zero,
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            4,
            16,
            16,
            20L);
        Assert.Equal(
            GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry,
            invalidTargetPrism.Status);

        GridNavigationBodyTraceReport invalidCandidatePrism = GridTracer.TraceNavigationBodyInto(
            _world,
            validEndpoint,
            validEndpoint,
            Vector3d.Zero,
            Vector3d.Zero,
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            4,
            16,
            16,
            20L);
        Assert.Equal(
            GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry,
            invalidCandidatePrism.Status);

        Assert.True(_world.TryRemoveGrid(invalidGridIndex));
        Assert.True(_world.TryRemoveGrid(validEndpointGridIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 0)),
            out ushort validGridIndex));
        VoxelGrid validGrid = _world.ActiveGrids[validGridIndex];
        WorldVoxelIndex source = Address(validGrid, default);
        WorldVoxelIndex nonNeighbor = Address(validGrid, new VoxelIndex(2, 0, 0));
        GridNavigationBodyTraceReport disconnected = GridTracer.TraceNavigationBodyInto(
            _world,
            source,
            nonNeighbor,
            new Vector3d(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero),
            new Vector3d(new Fixed64(2), -Fixed64.Half, Fixed64.Zero),
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            4,
            16,
            16,
            20L);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, disconnected.Status);
        Assert.Empty(results);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void CoincidentMixedGeometry_ShouldNotPoisonTheSelectedPhysicalUnion(int geometry)
    {
        GridTopologyMetrics sourceMetrics = GridTopologyMetrics.Rectangular(
            Fixed64.One,
            Fixed64.One,
            new Fixed64(2));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                Vector3d.Zero,
                Vector3d.Zero,
                topologyMetrics: sourceMetrics),
            out ushort sourceGridIndex));

        GridTopologyKind comparisonKind = geometry == 0
            ? GridTopologyKind.HexPrism
            : GridTopologyKind.RectangularPrism;
        GridTopologyMetrics comparisonMetrics = geometry switch
        {
            0 => GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, HexOrientation.PointyTop),
            1 => GridTopologyMetrics.Rectangular(Fixed64.One, new Fixed64(2), new Fixed64(2)),
            2 => GridTopologyMetrics.Rectangular(new Fixed64(2), Fixed64.One, new Fixed64(2)),
            3 => GridTopologyMetrics.Rectangular(new Fixed64(2), Fixed64.One, Fixed64.One),
            _ => GridTopologyMetrics.Rectangular(Fixed64.One, Fixed64.One, new Fixed64(3))
        };
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                Vector3d.Zero,
                Vector3d.Zero,
                topologyKind: comparisonKind,
                topologyMetrics: comparisonMetrics),
            out _));

        VoxelGrid sourceGrid = _world.ActiveGrids[sourceGridIndex];
        WorldVoxelIndex source = Address(sourceGrid, default);
        SwiftList<GridNavigationBodyTraceCell> results = new(2);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 2, addressCapacity: 2);
        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world,
            source,
            source,
            new Vector3d(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero),
            new Vector3d(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero),
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            2,
            2,
            2,
            4L);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, report.Status);
        Assert.Equal(2, report.GridCandidateCount);
        Assert.Equal(2, report.AddressCandidateCount);
        Assert.Equal(source, Assert.Single(results).Cell);
    }

    [Theory]
    [InlineData(int.MaxValue, 1, true)]
    [InlineData(2_147_483_640, 6, false)]
    public void ClosureDiscovery_ShouldFailClosedAtTheFixedPointWorldEdge(int alignedX, int cellWidth, bool neighborCenterOverflows)
    {
        Fixed64 sourceX = new(alignedX);
        Fixed64 width = new(cellWidth);
        Assert.Equal(!neighborCenterOverflows, Fixed64.TryAdd(sourceX, width, out Fixed64 neighborX));
        if (!neighborCenterOverflows)
            Assert.False(Fixed64.TryAdd(neighborX, width * Fixed64.Half, out _));
        Vector3d minimum = new(sourceX, Fixed64.Zero, Fixed64.Zero);
        Vector3d maximum = new(sourceX, Fixed64.Zero, Fixed64.One);
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(width, Fixed64.One, Fixed64.One);
        Assert.True(_world.TryAddGrid(new GridConfiguration(minimum, maximum, topologyMetrics: metrics), out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex source = Address(grid, default);
        WorldVoxelIndex target = Address(grid, new VoxelIndex(0, 0, 1));
        Assert.True(GridCellGeometry.TryGetPrism(grid, source.VoxelIndex, out _));
        Assert.True(GridCellGeometry.TryGetPrism(grid, target.VoxelIndex, out _));
        SwiftList<GridNavigationBodyTraceCell> results = new(2);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 2);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world,
            source,
            target,
            new Vector3d(sourceX, -Fixed64.Half, Fixed64.Zero),
            new Vector3d(sourceX, -Fixed64.Half, Fixed64.One),
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            1,
            2,
            2,
            3L);

        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, report.Status);
        Assert.Empty(results);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CandidateExpansion_ShouldReportVerticalFixedPointOverflow(bool upper)
    {
        Fixed64 centerY = upper ? Fixed64.One : -Fixed64.One;
        Vector3d center = new(Fixed64.Zero, centerY, Fixed64.Zero);
        Assert.True(_world.TryAddGrid(new GridConfiguration(center, center), out ushort gridIndex));
        Fixed64 hugeEdge = Fixed64.FromRaw(Fixed64.MaxValue.m_rawValue - 1L);
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(new Fixed64(10), Fixed64.Zero, Fixed64.Zero),
                new Vector3d(new Fixed64(10), Fixed64.Zero, Fixed64.Zero),
                topologyMetrics: GridTopologyMetrics.Rectangular(
                    hugeEdge,
                    Fixed64.One,
                    Fixed64.One)),
            out _));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex cell = Address(grid, default);
        Vector3d foot = new(Fixed64.Zero, centerY - Fixed64.Half, Fixed64.Zero);
        SwiftList<GridNavigationBodyTraceCell> results = new(1);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 1);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world,
            cell,
            cell,
            foot,
            foot,
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            1,
            1,
            1,
            2L);

        Assert.Equal(GridNavigationBodyTraceStatus.ArithmeticOverflow, report.Status);
        Assert.Empty(results);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CandidateExpansion_ShouldReportDepthFixedPointOverflow(bool upper)
    {
        Fixed64 centerZ = upper ? new Fixed64(2) : new Fixed64(-2);
        Vector3d center = new(Fixed64.Zero, Fixed64.Zero, centerZ);
        Assert.True(_world.TryAddGrid(new GridConfiguration(center, center), out ushort gridIndex));
        Fixed64 hugeEdge = Fixed64.FromRaw(
            Fixed64.MaxValue.m_rawValue - Fixed64.One.m_rawValue - 1L);
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(new Fixed64(10), Fixed64.Zero, Fixed64.Zero),
                new Vector3d(new Fixed64(10), Fixed64.Zero, Fixed64.Zero),
                topologyMetrics: GridTopologyMetrics.Rectangular(
                    hugeEdge,
                    Fixed64.One,
                    Fixed64.One)),
            out _));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex cell = Address(grid, default);
        Vector3d foot = new(Fixed64.Zero, -Fixed64.Half, centerZ);
        SwiftList<GridNavigationBodyTraceCell> results = new(1);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 1);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world,
            cell,
            cell,
            foot,
            foot,
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            1,
            1,
            1,
            2L);

        Assert.Equal(GridNavigationBodyTraceStatus.ArithmeticOverflow, report.Status);
        Assert.Empty(results);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CandidateExpansion_ShouldReportWidthFixedPointOverflow(bool upper)
    {
        Fixed64 centerX = upper ? new Fixed64(2) : new Fixed64(-2);
        Vector3d center = new(centerX, Fixed64.Zero, Fixed64.Zero);
        Assert.True(_world.TryAddGrid(new GridConfiguration(center, center), out ushort gridIndex));
        Fixed64 hugeEdge = Fixed64.FromRaw(
            Fixed64.MaxValue.m_rawValue - Fixed64.One.m_rawValue - 1L);
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(new Fixed64(10), Fixed64.Zero, Fixed64.Zero),
                new Vector3d(new Fixed64(10), Fixed64.Zero, Fixed64.Zero),
                topologyMetrics: GridTopologyMetrics.Rectangular(
                    hugeEdge,
                    Fixed64.One,
                    Fixed64.One)),
            out _));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex cell = Address(grid, default);
        Vector3d foot = new(centerX, -Fixed64.Half, Fixed64.Zero);
        SwiftList<GridNavigationBodyTraceCell> results = new(1);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 1);

        GridNavigationBodyTraceReport report = GridTracer.TraceNavigationBodyInto(
            _world,
            cell,
            cell,
            foot,
            foot,
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            1,
            1,
            1,
            2L);

        Assert.Equal(GridNavigationBodyTraceStatus.ArithmeticOverflow, report.Status);
        Assert.Empty(results);
    }

    [Fact]
    public void TraceNavigationBody_ShouldReportEveryPreLookupArithmeticOverflow()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, Vector3d.Zero),
            out ushort gridIndex));
        WorldVoxelIndex cell = Address(_world.ActiveGrids[gridIndex], default);
        SwiftList<GridNavigationBodyTraceCell> results = new(1);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 1);

        Vector3d[] feet =
        {
            new(Fixed64.MinValue, Fixed64.Zero, Fixed64.Zero),
            new(Fixed64.Zero, Fixed64.Zero, Fixed64.MinValue),
            new(Fixed64.MaxValue, Fixed64.Zero, Fixed64.Zero),
            new(Fixed64.Zero, Fixed64.Zero, Fixed64.MaxValue)
        };
        foreach (Vector3d foot in feet)
        {
            GridNavigationBodyTraceReport boundsOverflow = GridTracer.TraceNavigationBodyInto(
                _world,
                cell,
                cell,
                foot,
                foot,
                Fixed64.MinIncrement,
                Fixed64.One,
                results,
                scratch,
                1,
                1,
                1,
                2L);
            Assert.Equal(GridNavigationBodyTraceStatus.ArithmeticOverflow, boundsOverflow.Status);
        }

        GridNavigationBodyTraceReport startTopOverflow = GridTracer.TraceNavigationBodyInto(
            _world,
            cell,
            cell,
            new Vector3d(Fixed64.Zero, Fixed64.MaxValue, Fixed64.Zero),
            Vector3d.Zero,
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            1,
            1,
            1,
            2L);
        GridNavigationBodyTraceReport endTopOverflow = GridTracer.TraceNavigationBodyInto(
            _world,
            cell,
            cell,
            Vector3d.Zero,
            new Vector3d(Fixed64.Zero, Fixed64.MaxValue, Fixed64.Zero),
            Fixed64.Zero,
            Fixed64.One,
            results,
            scratch,
            1,
            1,
            1,
            2L);
        Assert.Equal(GridNavigationBodyTraceStatus.ArithmeticOverflow, startTopOverflow.Status);
        Assert.Equal(GridNavigationBodyTraceStatus.ArithmeticOverflow, endTopOverflow.Status);
    }

    [Fact]
    public void BodyHeightEquality_ShouldExcludeVerticalTangencyAndOneRawOverlapShouldClaimUpperCell()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(0, 2, 0)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex center = Address(grid, new VoxelIndex(0, 1, 0));
        Vector3d foot = new(Fixed64.Zero, Fixed64.Half, Fixed64.Zero);
        SwiftList<GridNavigationBodyTraceCell> results = new(3);
        GridNavigationBodyTraceScratch scratch = new(gridCapacity: 1, addressCapacity: 3);

        GridNavigationBodyTraceReport exact = GridTracer.TraceNavigationBodyInto(
            _world, center, center, foot, foot,
            Fixed64.Zero, Fixed64.One, results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 3, outputLimit: 3, candidateWorkLimit: 4L);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, exact.Status);
        Assert.Equal(new[] { center.VoxelIndex }, results.Select(value => value.Cell.VoxelIndex));

        GridNavigationBodyTraceReport oneRaw = GridTracer.TraceNavigationBodyInto(
            _world, center, center, foot, foot,
            Fixed64.Zero, Fixed64.FromRaw(Fixed64.One.m_rawValue + 1L), results, scratch,
            gridCandidateLimit: scratch.CandidateGrids.Capacity,
            addressCandidateLimit: 3, outputLimit: 3, candidateWorkLimit: 4L);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, oneRaw.Status);
        Assert.Equal(
            new[] { new VoxelIndex(0, 1, 0), new VoxelIndex(0, 2, 0) },
            results.Select(value => value.Cell.VoxelIndex));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExcludedGeneration_ShouldNeitherShadowNorSupplyCongruentCoverage(bool hasSpatialCell)
    {
        GridConfiguration spatial = new GridConfiguration(new Vector3d(-1, 1, -1), new Vector3d(1, 1, 1),
            layout: new GridLayout(GridStorageKind.Sparse));
        GridConfiguration excluded = new GridConfiguration(new Vector3d(-2, 0, -1), new Vector3d(1, 1, 1));
        VoxelIndex missing = new VoxelIndex(2, 0, 1);
        VoxelIndex[] present = (from x in Enumerable.Range(0, 3)
                                from z in Enumerable.Range(0, 3)
                                let index = new VoxelIndex(x, 0, z)
                                where hasSpatialCell || index != missing
                                select index).ToArray();
        Assert.True(_world.TryAddGrid(spatial, present, out ushort sourceGridIndex));
        Assert.True(_world.TryAddGrid(excluded, out ushort excludedGridIndex));
        VoxelGrid sourceGrid = _world.ActiveGrids[sourceGridIndex];
        VoxelGrid excludedGrid = _world.ActiveGrids[excludedGridIndex];
        long excludedToken = excludedGrid.SpawnToken;
        WorldVoxelIndex source = Address(sourceGrid, new VoxelIndex(1, 0, 1));
        Vector3d foot = new Vector3d(Fixed64.Zero, Fixed64.Half, Fixed64.Zero);
        SwiftList<GridNavigationBodyTraceCell> results = new SwiftList<GridNavigationBodyTraceCell>(9);
        GridNavigationBodyTraceScratch scratch = new GridNavigationBodyTraceScratch(2, 32);
        SwiftList<GridConfigurationKey> excludedCandidates = new SwiftList<GridConfigurationKey>(2);

        GridNavigationBodyTraceReport unfiltered = Trace(null, 2, 64, 66);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, unfiltered.Status);
        Assert.Contains(results, cell => cell.Cell.GridSpawnToken == excludedToken);

        SwiftPackedSet<long> exclusions = new SwiftPackedSet<long> { excludedToken };
        GridNavigationBodyTraceReport filtered = Trace(exclusions, 2, 9, 11);
        Assert.Equal(hasSpatialCell ? GridNavigationBodyTraceStatus.Complete :
            GridNavigationBodyTraceStatus.IncompletePhysicalCoverage, filtered.Status);
        Assert.Equal(2, filtered.GridCandidateCount);
        Assert.Equal(9, filtered.AddressCandidateCount);
        Assert.Equal(11, filtered.CandidateWorkCount);
        Assert.Equal(9, filtered.CellCount);
        Assert.Equal(excluded.ToGridKey(), Assert.Single(excludedCandidates));
        Assert.All(results, cell => Assert.Equal(source.GridSpawnToken, cell.Cell.GridSpawnToken));
        if (!hasSpatialCell)
            Assert.Equal(missing, Assert.Single(results, cell => !cell.IsPhysicallyPresent).Cell.VoxelIndex);
        Assert.Equal(filtered.Status, GridTracer.TraceNavigationBodyInto(
            _world, source, source, foot, foot, Fixed64.FromFraction(3, 4), Fixed64.One,
            results, scratch, 2, 9, 9, 11, exclusions).Status);

        Assert.Equal(GridNavigationBodyTraceStatus.GridCandidateLimitExceeded, Trace(exclusions, 1, 9, 11).Status);
        Assert.Empty(results);
        Assert.Empty(excludedCandidates);
        Assert.Equal(GridNavigationBodyTraceStatus.CandidateWorkLimitExceeded, Trace(exclusions, 2, 9, 10).Status);
        Assert.Empty(results);

        WorldVoxelIndex excludedTarget = Address(excludedGrid, new VoxelIndex(2, 1, 1));
        GridNavigationBodyTraceReport blockedTarget = GridTracer.TraceNavigationBodyInto(
            _world, source, excludedTarget, foot, foot, Fixed64.FromFraction(3, 4), Fixed64.One,
            results, scratch, 2, 9, 9, 11, exclusions);
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, blockedTarget.Status);
        Assert.Equal(0, blockedTarget.CandidateWorkCount);

        Assert.True(_world.TryRemoveGrid(excludedGridIndex));
        Assert.True(_world.TryAddGrid(excluded, out ushort replacementIndex));
        long replacementToken = _world.ActiveGrids[replacementIndex].SpawnToken;
        Assert.NotEqual(excludedToken, replacementToken);
        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Trace(exclusions, 2, 64, 66).Status);
        Assert.Contains(results, cell => cell.Cell.GridSpawnToken == replacementToken);
        Assert.Empty(excludedCandidates);

        GridNavigationBodyTraceReport Trace(SwiftPackedSet<long> skip, int grids, int addresses, long work) =>
            GridTracer.TraceNavigationBodyInto(_world, source, source, foot, foot,
                Fixed64.FromFraction(3, 4), Fixed64.One, results, scratch, grids, addresses, 9, work, skip,
                excludedCandidates);
    }

    [Fact]
    public void ExcludedSource_ShouldClearCoverageAndChargeNoCandidateWork()
    {
        Assert.True(_world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.One), out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        WorldVoxelIndex source = Address(grid, default);
        WorldVoxelIndex target = Address(grid, new VoxelIndex(1, 0, 0));
        Vector3d start = new Vector3d(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero);
        Vector3d end = new Vector3d(Fixed64.One, -Fixed64.Half, Fixed64.Zero);
        SwiftList<GridNavigationBodyTraceCell> results = new SwiftList<GridNavigationBodyTraceCell>(2);
        GridNavigationBodyTraceScratch scratch = new GridNavigationBodyTraceScratch(1, 8);

        Assert.Equal(GridNavigationBodyTraceStatus.Complete, Trace(null).Status);
        Assert.NotEmpty(results);
        GridNavigationBodyTraceReport filtered = Trace(new SwiftPackedSet<long> { grid.SpawnToken });
        Assert.Equal(GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry, filtered.Status);
        Assert.Equal(0, filtered.CandidateWorkCount);
        Assert.Empty(results);

        GridNavigationBodyTraceReport Trace(SwiftPackedSet<long> skip) =>
            GridTracer.TraceNavigationBodyInto(_world, source, target, start, end, Fixed64.Zero, Fixed64.One,
                results, scratch, 1, 8, 2, 9, skip);
    }

    private WorldVoxelIndex Address(VoxelGrid grid, VoxelIndex index) =>
        new WorldVoxelIndex(_world.SpawnToken, grid.GridIndex, grid.SpawnToken, index);

    private static bool EvidenceIsCurrent(
        GridWorld world,
        SwiftList<GridNavigationBodyTraceCell> evidence)
    {
        for (int i = 0; i < evidence.Count; i++)
        {
            GridNavigationBodyTraceCell cell = evidence[i];
            if (!world.TryGetGrid(cell.Cell, out VoxelGrid grid)
                || grid.LastChangeSequence != cell.GridLastChangeSequence)
            {
                return false;
            }
        }

        return true;
    }
}
