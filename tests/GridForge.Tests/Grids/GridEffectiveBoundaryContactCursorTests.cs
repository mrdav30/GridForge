using System;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public sealed class GridEffectiveBoundaryContactCursorTests
{
    private const GridBoundaryContactCursorStatus Unsupported = GridBoundaryContactCursorStatus.UnsupportedGeometry;

    [Theory]
    [InlineData(false, false, 1)]
    [InlineData(true, false, 1)]
    [InlineData(false, true, -1)]
    [InlineData(true, true, -1)]
    public void PartialInteriorOverlapInvalidatesHiddenContactInEitherRowOrEndpointOrder(
        bool narrowFirst, bool selectedSecond, int partialPriority)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration selected = Cell(0);
        GridConfiguration neighbor = Cell(1);
        Register(world, selectedSecond ? neighbor : selected, "first");
        Register(world, selectedSecond ? selected : neighbor, "second");

        var hole = new GridConfiguration(new Vector3d(1, 0, 0), new Vector3d(1, 0, 0), layout: new GridLayout(GridStorageKind.Sparse));
        GridConfiguration narrow = Cell(1, GridTopologyMetrics.Rectangular(Fixed64.Half));
        if (narrowFirst)
            Register(world, narrow, "partial", partialPriority);
        Register(world, hole, "hole", 2);
        if (!narrowFirst)
            Register(world, narrow, "partial", partialPriority);

        var cursor = new GridEffectiveBoundaryContactCursor();
        Assert.True(world.TryBeginEffectiveBoundaryContacts(selected.ToGridKey(), cursor));
        Assert.Equal((Unsupported, 0), Drain(world, cursor, 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void UnindexedContactRejectsEvenWithoutResidentPairRows(int scope)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration regular = Cell(0, GridTopologyMetrics.Rectangular(Fixed64.FromRaw(6)));
        // The regular prism ends at raw X=3. The odd grid's conservative envelope starts there.
        Vector3d center = new Vector3d(Fixed64.FromRaw(6), Fixed64.Zero, Fixed64.Zero);
        GridConfiguration odd = new GridConfiguration(center, center,
            topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3)));
        Register(world, regular, "ordinary");
        Register(world, odd, "unrepresentable");
        var cursor = new GridEffectiveBoundaryContactCursor();
        if (scope == 0)
            world.BeginEffectiveBoundaryContacts(cursor);
        else
            Assert.True(world.TryBeginEffectiveBoundaryContacts((scope == 1 ? regular : odd).ToGridKey(), cursor));
        Assert.Equal((Unsupported, 0), Drain(world, cursor, 1));
        world.BeginBoundaryContacts(cursor);
        Assert.Equal((GridBoundaryContactCursorStatus.Complete, 0), Drain(world, cursor, 1));
        Assert.False(world.TryBeginEffectiveBoundaryContacts(Cell(20).ToGridKey(), cursor));
        Assert.Equal(GridBoundaryContactCursorStatus.Stale, cursor.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnindexedThirdGridOnlyInvalidatesTheFilteredSeamWhenItCanMaskAnEndpoint(bool nearby)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration selected = Cell(0);
        Register(world, selected, "selected");
        Register(world, Cell(1), "neighbor");
        ushort removed = Register(world, Cell(20), "leave-slot-vacant");
        Register(world, Cell(nearby ? 1 : 4, GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3))), "odd", 10);
        Assert.True(world.TryRemoveGrid(removed));

        var cursor = new GridEffectiveBoundaryContactCursor();
        Assert.True(world.TryBeginEffectiveBoundaryContacts(selected.ToGridKey(), cursor));
        Assert.Equal(nearby ? (Unsupported, 0) : (GridBoundaryContactCursorStatus.Complete, 1), Drain(world, cursor, 1));
        if (!nearby)
        {
            world.BeginEffectiveBoundaryContacts(cursor);
            Assert.Equal((GridBoundaryContactCursorStatus.Complete, 1), Drain(world, cursor, 64));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DistantExceptionKeepsTheSeamWithinBudgetAfterSlotsAreVacated(bool filtered)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration selected = Cell(0);
        Register(world, selected, "selected");
        Register(world, Cell(1), "neighbor");
        var distant = new ushort[40];
        for (int i = 0; i < distant.Length; i++)
            distant[i] = Register(world, Cell(100 + 4 * i), $"distant-{i}");
        Register(world, Cell(900, GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3))), "exception");
        foreach (ushort slot in distant)
            Assert.True(world.TryRemoveGrid(slot));

        var cursor = new GridEffectiveBoundaryContactCursor();
        if (filtered)
            Assert.True(world.TryBeginEffectiveBoundaryContacts(selected.ToGridKey(), cursor));
        else
            world.BeginEffectiveBoundaryContacts(cursor);
        Assert.Equal((GridBoundaryContactCursorStatus.Complete, 1), Drain(world, cursor, 1));
        Assert.InRange(cursor.CandidateOrdinal, 1UL, 32UL);
    }

    [Fact]
    public void DistantExceptionKeepsSparseMaskVisibilityWithinALocalBudget()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        ushort lower = Register(world, Cell(0), "lower");
        var cover = new GridConfiguration(Vector3d.Zero, Vector3d.Zero, layout: new GridLayout(GridStorageKind.Sparse));
        ushort hole = Register(world, cover, "opaque-hole", 2);
        for (int i = 0; i < 24; i++)
            Register(world, Cell(10 + 4 * i), $"distant-{i}");
        Register(world, Cell(900, GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3))), "exception");
        Assert.True(world.ActiveGrids[lower].TryGetVoxel(Vector3d.Zero, out Voxel cell));

        Assert.Equal(GridCellVisibility.Masked, world.GetCellVisibility(cell.WorldIndex, 8, out _));
        Assert.True(world.TryRemoveGrid(hole));
        Assert.Equal(GridCellVisibility.Visible, world.GetCellVisibility(cell.WorldIndex, 8, out _));
    }

    [Fact]
    public void ExceptionalSourceStillChecksOrdinaryMasksOnItsRepresentableInteriorCells()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Vector3d edge = new Vector3d(Fixed64.MinValue, Fixed64.Zero, Fixed64.Zero);
        Vector3d interior = edge + Vector3d.Right;
        ushort source = Register(world, new GridConfiguration(edge, interior + Vector3d.Right), "edge");
        Assert.True(world.ActiveGrids[source].TryGetVoxel(edge, out Voxel outer));
        Assert.True(world.ActiveGrids[source].TryGetVoxel(interior, out Voxel inner));
        Assert.Equal(GridCellVisibility.UnsupportedGeometry, world.GetCellVisibility(outer.WorldIndex, 8, out _));

        ushort mask = Register(world, new GridConfiguration(interior, interior), "ordinary-mask", 2);
        Assert.Equal(GridCellVisibility.Masked, world.GetCellVisibility(inner.WorldIndex, 8, out _));
        Assert.True(world.TryRemoveGrid(mask));
        Assert.Equal(GridCellVisibility.Visible, world.GetCellVisibility(inner.WorldIndex, 8, out _));
        Register(world, new GridConfiguration(edge, interior), "overlapping-exception");
        Assert.Equal(GridCellVisibility.UnsupportedGeometry, world.GetCellVisibility(inner.WorldIndex, 8, out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExceptionalQueryResumesThroughInternalBoundsThatMissAllTheirLeaves(bool filtered)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        foreach (int x in new[] { -20, -10, 10, 20 })
            Register(world, Cell(x), $"ordinary-{x}");
        var odd = GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3));
        GridConfiguration inGap = Cell(0, odd);
        Register(world, inGap, "gap");
        Register(world, Cell(4, odd), "distant-exception");

        var cursor = new GridEffectiveBoundaryContactCursor();
        if (filtered)
            Assert.True(world.TryBeginEffectiveBoundaryContacts(inGap.ToGridKey(), cursor));
        else
            world.BeginEffectiveBoundaryContacts(cursor);
        Assert.Equal((GridBoundaryContactCursorStatus.Complete, 0), Drain(world, cursor, 1));

        Register(world, Cell(0), "intersecting-child");
        if (filtered)
            Assert.True(world.TryBeginEffectiveBoundaryContacts(inGap.ToGridKey(), cursor));
        else
            world.BeginEffectiveBoundaryContacts(cursor);
        Assert.Equal((Unsupported, 0), Drain(world, cursor, 1));
    }

    [Fact]
    public void RemovingAndReusingAnExceptionalSlotInvalidatesTheRunAndRebindsItsPeers()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var odd = GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3));
        GridConfiguration selected = Cell(0, odd);
        Register(world, selected, "first-exception");
        GridConfiguration distant = Cell(30, odd);
        Register(world, distant, "distant-exception");
        ushort other = Register(world, Cell(0, GridTopologyMetrics.Rectangular(Fixed64.FromRaw(5))), "second-exception");

        var cursor = new GridEffectiveBoundaryContactCursor();
        Assert.True(world.TryBeginEffectiveBoundaryContacts(distant.ToGridKey(), cursor));
        Assert.Equal((GridBoundaryContactCursorStatus.Complete, 0), Drain(world, cursor, 1));
        Assert.True(world.TryBeginEffectiveBoundaryContacts(selected.ToGridKey(), cursor));
        Assert.Equal((Unsupported, 0), Drain(world, cursor, 1));
        Assert.True(world.TryRemoveGrid(other));
        Assert.Equal(other, Register(world, Cell(64), "ordinary-replacement"));
        Assert.Equal(GridBoundaryContactCursorStatus.Stale, world.AdvanceBoundaryContacts(
            cursor, Span<VoxelContactManifold>.Empty, 0, 0, out _, out _));

        world.BeginEffectiveBoundaryContacts(cursor);
        Assert.Equal((GridBoundaryContactCursorStatus.Complete, 0), Drain(world, cursor, 1));
        world.Reset();
        Register(world, Cell(0), "left");
        Register(world, Cell(1), "right");
        world.BeginEffectiveBoundaryContacts(cursor);
        Assert.Equal((GridBoundaryContactCursorStatus.Complete, 1), Drain(world, cursor, 1));
    }

    [Fact]
    public void IncompatiblePairAfterValidSeamPreservesReportedPrefixAndZeroBudgetTerminalResult()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        ushort left = Register(world, Cell(0), "left");
        ushort right = Register(world, Cell(1), "right");
        Register(world, Cell(10), "large");
        Register(world, Cell(10, GridTopologyMetrics.Rectangular(Fixed64.Half)), "small");

        var cursor = new GridEffectiveBoundaryContactCursor();
        world.BeginEffectiveBoundaryContacts(cursor);
        var output = new VoxelContactManifold[4];
        Assert.Equal(GridBoundaryContactCursorStatus.More,
            world.AdvanceBoundaryContacts(cursor, output, 256, 4, out _, out int count));
        Assert.Equal(1, count);
        Assert.Equal(left, output[0].Source.GridIndex);
        Assert.Equal(right, output[0].Target.GridIndex);
        ulong ordinal = cursor.CandidateOrdinal;
        Assert.Equal(Unsupported, world.AdvanceBoundaryContacts(cursor, output, 0, 4, out int probes, out count));
        Assert.Equal(0, probes);
        Assert.Equal(0, count);
        Assert.Equal(ordinal, cursor.CandidateOrdinal);
        Assert.Equal(right, output[0].Target.GridIndex);
        Assert.True(world.TryRemoveGrid(left));
        Assert.Equal(GridBoundaryContactCursorStatus.Stale, world.AdvanceBoundaryContacts(cursor, output, 0, 0, out _, out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingEndpointDoesNotPublishAnEffectiveContact(bool missingSource)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        GridConfiguration missing = new GridConfiguration(Vector3d.Zero, Vector3d.Zero, layout: new GridLayout(GridStorageKind.Sparse));
        Register(world, missingSource ? missing : Cell(1), "first");
        Register(world, missingSource ? Cell(1) : missing, "second");
        var cursor = new GridEffectiveBoundaryContactCursor();
        world.BeginEffectiveBoundaryContacts(cursor);
        Assert.Equal((GridBoundaryContactCursorStatus.Complete, 0), Drain(world, cursor, 1));
    }

    private static GridConfiguration Cell(int x, GridTopologyMetrics metrics = default)
    {
        var center = new Vector3d(x, 0, 0);
        return new GridConfiguration(center, center, topologyMetrics: metrics);
    }

    private static ushort Register(GridWorld world, GridConfiguration configuration, string name, int priority = 0)
    {
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(configuration, name, priority), out ushort slot));
        return slot;
    }

    private static (GridBoundaryContactCursorStatus, int) Drain(GridWorld world, GridEffectiveBoundaryContactCursor cursor, int limit)
    {
        var output = new VoxelContactManifold[8];
        int total = 0;
        do
        {
            ulong previous = cursor.CandidateOrdinal;
            world.AdvanceBoundaryContacts(cursor, output, limit, output.Length, out int probes, out int count);
            Assert.InRange(probes, 0, limit);
            Assert.Equal(previous + (uint)probes, cursor.CandidateOrdinal);
            total += count;
        }
        while (cursor.Status == GridBoundaryContactCursorStatus.More);
        return (cursor.Status, total);
    }
}
