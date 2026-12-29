using System.Collections.Generic;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public sealed class GridBoundaryContactIntegrationTests
{
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    public void ResidentCursorPreservesSubQuantumContactAcrossChunks(bool reverse, int y)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var hex = new GridConfiguration(Vector3d.Zero, Vector3d.Zero, topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: GridTopologyMetrics.Hex(new Fixed64(2), Fixed64.One, HexOrientation.FlatTop));
        var center = new Vector3d(Fixed64.FromRaw(8589934590L), new Fixed64(y), Fixed64.FromRaw(6));
        var rectangle = new GridConfiguration(center, center, topologyMetrics: GridTopologyMetrics.Rectangular(
            Fixed64.FromRaw(2), Fixed64.One, Fixed64.FromRaw(2)));
        GridConfiguration first = reverse ? rectangle : hex;
        GridConfiguration second = reverse ? hex : rectangle;
        Assert.True(world.TryAddGrid(first, out ushort source));
        Assert.True(world.TryAddGrid(second, out ushort target));

        var cursor = new GridBoundaryContactCursor();
        Assert.True(world.TryBeginBoundaryContacts(second.ToGridKey(), cursor));
        GridBoundaryContact record = Assert.Single(Drain(world, cursor));
        Assert.Equal(first.ToGridKey(), record.SourceConfigurationKey);
        Assert.Equal(second.ToGridKey(), record.TargetConfigurationKey);
        Assert.Equal(source, record.Contact.Source.GridIndex);
        Assert.Equal(target, record.Contact.Target.GridIndex);
        Assert.Equal(y == 0 ? VoxelContactKind.VolumeOverlap : VoxelContactKind.Face, record.Contact.Kind);
        Assert.False(record.Contact.IsAreaRepresentable);
        Assert.False(record.Contact.IsPositiveAreaFace);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FilteredBridgeContactsFollowMaskAndReveal(bool bridgeFirst)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var bank = new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 0), layout: new GridLayout(GridStorageKind.Sparse));
        var bridge = new GridRegistrationDefinition(new GridConfiguration(Vector3d.Right, Vector3d.Right), "bridge", 5);
        var cells = new[] { default(VoxelIndex), new VoxelIndex(2, 0, 0) };
        if (bridgeFirst)
            Assert.True(world.TryRegisterGrid(bridge, out _));
        Assert.True(world.TryAddGrid(bank, cells, out ushort bankSlot));
        if (!bridgeFirst)
            Assert.True(world.TryRegisterGrid(bridge, out _));

        var cursor = new GridEffectiveBoundaryContactCursor();
        void AssertBanks()
        {
            Assert.True(world.TryBeginEffectiveBoundaryContacts(bank.ToGridKey(), cursor));
            List<GridBoundaryContact> visible = Drain(world, cursor);
            Assert.Equal(2, visible.Count);
            var bankAddresses = new HashSet<VoxelIndex>();
            foreach (GridBoundaryContact record in visible)
            {
                VoxelContactManifold contact = record.Contact;
                Assert.Equal(VoxelContactKind.Face, contact.Kind);
                Assert.True(contact.IsPositiveAreaFace);
                bankAddresses.Add(contact.Source.GridIndex == bankSlot ? contact.Source.VoxelIndex : contact.Target.VoxelIndex);
            }
            Assert.True(bankAddresses.SetEquals(cells));
        }

        AssertBanks();
        var hole = new GridRegistrationDefinition(new GridConfiguration(Vector3d.Right, Vector3d.Right,
            layout: new GridLayout(GridStorageKind.Sparse)), "hole", 10);
        Assert.True(world.TryRegisterGrid(hole, out ushort holeSlot));
        Assert.True(world.TryBeginEffectiveBoundaryContacts(bank.ToGridKey(), cursor));
        Assert.Empty(Drain(world, cursor));
        Assert.True(world.TryRemoveGrid(holeSlot));
        AssertBanks();
        Assert.True(world.TryGetNamedGrid("bridge", out VoxelGrid bridgeGrid));
        Assert.True(world.TryRemoveGrid(bridgeGrid.GridIndex));
        Assert.True(world.TryBeginEffectiveBoundaryContacts(bank.ToGridKey(), cursor));
        Assert.Empty(Drain(world, cursor));
    }

    [Fact]
    public void RemovingTheWinningTiedLayerInvalidatesPendingFacesAndRevealsItsPeer()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var bank = new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 0));
        var overlay = new GridConfiguration(Vector3d.Right, Vector3d.Right);
        Assert.True(world.TryAddGrid(bank, out _));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(overlay, "first", 5), out ushort first));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(overlay, "peer", 5), out ushort peer));

        var cursor = new GridEffectiveBoundaryContactCursor();
        Assert.False(world.TryBeginEffectiveBoundaryContacts(overlay.ToGridKey(), cursor));
        Assert.True(world.TryBeginEffectiveBoundaryContacts(bank.ToGridKey(), cursor));
        List<GridBoundaryContact> initial = Drain(world, cursor);
        Assert.Equal(2, initial.Count);
        Assert.All(initial, record => Assert.Equal(first, record.Contact.Target.GridIndex));

        Assert.True(world.TryBeginEffectiveBoundaryContacts(bank.ToGridKey(), cursor));
        var chunk = new GridBoundaryContact[1];
        Assert.Equal(GridBoundaryContactCursorStatus.More,
            world.AdvanceBoundaryContacts(cursor, chunk, 128, 0, out int probes, out int count));
        Assert.True(probes > 0);
        Assert.Equal(0, count);
        Assert.True(world.TryRemoveGrid(first));
        Assert.Equal(GridBoundaryContactCursorStatus.Stale,
            world.AdvanceBoundaryContacts(cursor, chunk, 0, 1, out probes, out count));
        Assert.Equal(0, probes);
        Assert.Equal(0, count);

        Assert.True(world.TryBeginEffectiveBoundaryContacts(overlay.ToGridKey(), cursor));
        List<GridBoundaryContact> revealed = Drain(world, cursor);
        Assert.Equal(2, revealed.Count);
        Assert.All(revealed, record => Assert.Equal(peer, record.Contact.Target.GridIndex));
    }

    private static List<GridBoundaryContact> Drain(GridWorld world, GridBoundaryContactCursor cursor)
    {
        var contacts = new List<GridBoundaryContact>();
        var chunk = new GridBoundaryContact[1];
        GridBoundaryContactCursorStatus status;
        do
        {
            status = world.AdvanceBoundaryContacts(cursor, chunk, 1, 1, out int probes, out int count);
            Assert.InRange(probes, 0, 1);
            Assert.InRange(count, 0, 1);
            Assert.True(probes + count > 0 || status != GridBoundaryContactCursorStatus.More);
            if (count == 1)
                contacts.Add(chunk[0]);
        } while (status == GridBoundaryContactCursorStatus.More);

        Assert.Equal(GridBoundaryContactCursorStatus.Complete, status);
        return contacts;
    }
}
