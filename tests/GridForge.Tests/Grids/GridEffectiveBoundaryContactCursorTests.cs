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

        var hole = new GridConfiguration(new Vector3d(1, 0, 0), new Vector3d(1, 0, 0), storageKind: GridStorageKind.Sparse);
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
        GridConfiguration regular = Cell(0);
        GridConfiguration odd = Cell(0, GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3)));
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
        GridConfiguration missing = new GridConfiguration(Vector3d.Zero, Vector3d.Zero, storageKind: GridStorageKind.Sparse);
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
