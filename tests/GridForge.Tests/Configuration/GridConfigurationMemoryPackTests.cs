#if !GRIDFORGE_DISABLE_MEMORYPACK
using FixedMathSharp;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using MemoryPack;
using Xunit;

namespace GridForge.Configuration.Tests;

[Collection("GridForgeCollection")]
public class GridConfigurationMemoryPackTests
{
    private static GridConfiguration HexGrid(GridLayout layout = null) =>
        new(new Vector3d(-3, -2, -1), new Vector3d(7, 8, 9), 5, GridTopologyKind.HexPrism,
            GridTopologyMetrics.Hex(new Fixed64(2), new Fixed64(3), HexOrientation.FlatTop), GridStorageKind.Sparse, layout);

    [Fact]
    public void NumberedFields_OmittedLayoutAndUnknownTrailingMembersPreserveFollowingValues()
    {
        // Model a numbered configuration with just the six required members.
        GridConfiguration hex = HexGrid();
        byte[] fields =
        [
            .. MemoryPackSerializer.Serialize(hex.BoundsMin),
            .. MemoryPackSerializer.Serialize(hex.BoundsMax),
            .. MemoryPackSerializer.Serialize(hex.ScanCellSize),
            .. MemoryPackSerializer.Serialize(hex.TopologyKind),
            .. MemoryPackSerializer.Serialize(hex.TopologyMetrics),
            .. MemoryPackSerializer.Serialize(hex.StorageKind)
        ];
        byte[] withoutLayout = [6, 24, 24, 4, 4, 40, 4, .. fields];
        Assert.Equal(hex, MemoryPackSerializer.Deserialize<GridConfiguration>(withoutLayout));

        // Add one unknown byte to each nested object. A reader must skip it before reading its parent.
        byte[] layout = [2, 4, 1, 16, 0, 0, 0, 99];
        byte[] config = [8, 24, 24, 4, 4, 40, 4, (byte)layout.Length, 1, .. fields, .. layout, 98];
        byte[] definition = [5, 4, (byte)config.Length, 4, 4, 1, 1, 0, 0, 0, .. config,
            255, 255, 255, 255, 17, 0, 0, 0, 97];
        GridRegistrationDefinition restored = default;
        Assert.Equal(definition.Length, MemoryPackSerializer.Deserialize(definition, ref restored));
        Assert.Equal(new GridRegistrationDefinition(HexGrid(new GridLayout(16)), null, 17), restored);
    }

    [Fact]
    public void RegistrationArray_PreservesLayoutsAndAdmissionRules()
    {
        GridRegistrationDefinition[] authored =
        [
            new(HexGrid(new GridLayout(2)), "first"),
            new(HexGrid(), "second"),
            new(HexGrid(new GridLayout(0)), "invalid"),
            new(2, HexGrid(), "unsupported")
        ];
        byte[] bytes = MemoryPackSerializer.Serialize(authored);
        var restored = MemoryPackSerializer.Deserialize<GridRegistrationDefinition[]>(bytes);
        Assert.Equal(authored, restored);
        Assert.Equal(bytes, MemoryPackSerializer.Serialize(restored));
        using GridWorld world = new();
        Assert.True(world.TryRegisterGrid(restored[0], out ushort a));
        Assert.True(world.TryRegisterGrid(restored[1], out ushort b));
        Assert.False(world.TryRegisterGrid(restored[2], out _));
        Assert.False(world.TryRegisterGrid(restored[3], out _));
        Assert.Equal(2, world.ActiveGrids[a].SparseBlockSize);
        Assert.Equal(5, world.ActiveGrids[b].SparseBlockSize);
    }
}
#endif
