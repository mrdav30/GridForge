using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Topology;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public sealed class GridBoundaryContactVisibilityTests
{
    [Fact]
    public void EffectiveContactsRejectTheSubQuantumHexRectangleVolume()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var hex = new GridConfiguration(Vector3d.Zero, Vector3d.Zero, topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: GridTopologyMetrics.Hex(new Fixed64(2), Fixed64.One, HexOrientation.FlatTop));
        var center = new Vector3d(Fixed64.FromRaw(8589934590L), Fixed64.Zero, Fixed64.FromRaw(6));
        var rectangle = new GridConfiguration(center, center, topologyMetrics: GridTopologyMetrics.Rectangular(
            Fixed64.FromRaw(2), Fixed64.One, Fixed64.FromRaw(2)));
        Assert.True(world.TryAddGrid(hex, out _));
        Assert.True(world.TryAddGrid(rectangle, out _));

        var cursor = new GridEffectiveBoundaryContactCursor();
        world.BeginEffectiveBoundaryContacts(cursor);
        var output = new VoxelContactManifold[1];
        Assert.Equal(GridBoundaryContactCursorStatus.UnsupportedGeometry,
            world.AdvanceBoundaryContacts(cursor, output, 64, output.Length, out _, out int count));
        Assert.Equal(0, count);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void MixedHorizontalSeamRejectsOnlyPositiveInteriorOverlapWithAThirdGrid(int hexShiftRaw)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var lowerCenter = new Vector3d(0, -1, 0);
        var lower = new GridConfiguration(lowerCenter, lowerCenter);
        Assert.True(world.TryAddGrid(lower, out ushort lowerSlot));

        // At zero shift, (9.5, 3.5) is exactly one third down the sloping hex edge.
        // The third rectangle starts at that corner and extends away from the hex.
        var hexCenter = new Vector3d(-Fixed64.Half, Fixed64.Zero, Fixed64.FromRaw(154182388L + hexShiftRaw));
        var hex = new GridConfiguration(hexCenter, hexCenter, topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: GridTopologyMetrics.Hex(new Fixed64(12), Fixed64.One, HexOrientation.FlatTop));
        Assert.True(world.TryAddGrid(hex, out ushort hexSlot));
        var cornerCenter = new Vector3d(10, 0, 4);
        Assert.True(world.TryAddGrid(new GridConfiguration(cornerCenter, cornerCenter), out _));

        var cursor = new GridEffectiveBoundaryContactCursor();
        Assert.True(world.TryBeginEffectiveBoundaryContacts(lower.ToGridKey(), cursor));
        var output = new VoxelContactManifold[1];
        int count = 0;
        do
        {
            world.AdvanceBoundaryContacts(cursor, output, 1, 1, out int probes, out int written);
            Assert.InRange(probes, 0, 1);
            Assert.True(cursor.Status != GridBoundaryContactCursorStatus.More || probes + written > 0);
            if (written == 1)
            {
                Assert.Equal(lowerSlot, output[0].Source.GridIndex);
                Assert.Equal(hexSlot, output[0].Target.GridIndex);
                Assert.Equal(VoxelContactFaceKind.Horizontal, output[0].FaceKind);
                Assert.Equal(Fixed64.One, output[0].CheckedArea);
                count++;
            }
        } while (cursor.Status == GridBoundaryContactCursorStatus.More);

        Assert.Equal(hexShiftRaw > 0 ? GridBoundaryContactCursorStatus.UnsupportedGeometry
            : GridBoundaryContactCursorStatus.Complete, cursor.Status);
        Assert.Equal(hexShiftRaw > 0 ? 0 : 1, count);
    }
}
