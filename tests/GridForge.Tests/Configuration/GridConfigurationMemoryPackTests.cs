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
    private static GridConfiguration HexGrid(GridLayout layout) =>
        new(new Vector3d(-3, -2, -1), new Vector3d(7, 8, 9), layout, GridTopologyKind.HexPrism,
            GridTopologyMetrics.Hex(new Fixed64(2), new Fixed64(3), HexOrientation.FlatTop));

    [Fact]
    public void NumberedFields_RequireLayoutAndSkipUnknownNestedMembers()
    {
        GridConfiguration hex = HexGrid(new GridLayout(new GridDimensions(2, 5, 7), GridStorageKind.Sparse, 16));
        byte[] fields =
        [
            .. MemoryPackSerializer.Serialize(hex.BoundsMin),
            .. MemoryPackSerializer.Serialize(hex.BoundsMax),
            .. MemoryPackSerializer.Serialize(hex.TopologyKind),
            .. MemoryPackSerializer.Serialize(hex.TopologyMetrics)
        ];
        byte[] withoutLayout = [5, 24, 24, 0, 4, 40, .. fields];
        Assert.False(MemoryPackSerializer.Deserialize<GridConfiguration>(withoutLayout).TryNormalize(out _));

        // Append a one-byte field to each object. Zero lengths reserve the retired slots.
        byte[] layout =
        [
            5, 0, 4, 8, 12, 1,
            .. MemoryPackSerializer.Serialize(hex.Layout.StorageKind),
            .. MemoryPackSerializer.Serialize(hex.Layout.SparseBlockSize),
            .. MemoryPackSerializer.Serialize(hex.Layout.ScanCellDimensions),
            99
        ];
        byte[] config = [10, 24, 24, 0, 4, 40, 0, 0, 0, (byte)layout.Length, 1, .. fields, .. layout, 98];
        // The nested configuration exceeds 127 bytes, so MemoryPack uses a two-byte length.
        byte[] definition = [5, 4, 0x84, (byte)config.Length, 0, 4, 4, 1, 1, 0, 0, 0, .. config,
            255, 255, 255, 255, 17, 0, 0, 0, 97];
        GridRegistrationDefinition restored = default;
        Assert.Equal(definition.Length, MemoryPackSerializer.Deserialize(definition, ref restored));
        Assert.Equal(new GridRegistrationDefinition(hex, null, 17), restored);
    }

    [Fact]
    public void RegistrationArray_PreservesLayoutsAndAdmissionRules()
    {
        GridRegistrationDefinition[] authored =
        [
            new(HexGrid(new GridLayout(new GridDimensions(5), GridStorageKind.Sparse, 2)), "first"),
            new(HexGrid(new GridLayout(new GridDimensions(5), GridStorageKind.Sparse)), "second"),
            new(HexGrid(new GridLayout(GridStorageKind.Sparse, 0)), "invalid"),
            new(2, HexGrid(GridLayout.Default), "unsupported")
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
        Assert.Equal(8, world.ActiveGrids[b].SparseBlockSize);
        Assert.Equal(new GridDimensions(5), world.ActiveGrids[b].ScanCellDimensions);
    }
}
#endif
