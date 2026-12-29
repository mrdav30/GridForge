using System;
using System.Reflection;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Spatial;

namespace GridForge.Grids.Tests;

internal static class GridWorldTestFactory
{
    public static GridWorld CreateWorld(int spatialGridCellSize = GridWorld.DefaultSpatialGridCellSize)
    {
        return new GridWorld(spatialGridCellSize);
    }

    public static Voxel ReplaceSparseVoxel(VoxelGrid grid, Voxel voxel, bool reuseHeldInstance)
    {
        WorldVoxelIndex address = voxel.WorldIndex;
        if (reuseHeldInstance)
        {
            // Exercise the storage reset/initialize path on the same empty voxel without
            // surrendering it to another world. Its next lifetime starts after all pending events.
            int scanCellKey = voxel.ScanCellKey;
            ulong nextLifetime = grid.World.ChangeSequence + 1;
            voxel.Reset(grid);
            voxel.Initialize(address, grid.GetWorldPosition(address.VoxelIndex), scanCellKey,
                grid.IsOnBoundary(address.VoxelIndex), grid.Version, nextLifetime);
            if (!grid.TryGetVoxel(address.VoxelIndex, out Voxel live) || !ReferenceEquals(voxel, live))
                throw new InvalidOperationException("The grid lost the voxel being reused in place.");

            return live;
        }

        if (!grid.TryRemoveVoxel(address.VoxelIndex) || !grid.TryAddVoxel(address.VoxelIndex, out Voxel replacement))
            throw new InvalidOperationException("Could not replace the sparse voxel.");

        return replacement;
    }

    // Seed a fully published prefix with no pending notifications.
    public static void SeedPublishedSequence(GridWorld world, ulong sequence)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(GridWorld).GetField("_changeSequence", fields).SetValue(world, sequence);
        typeof(GridWorld).GetField("_publishedChangeSequence", fields).SetValue(world, sequence);
    }

    public static VoxelGrid AddGrid(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        int scanCellSize = 8)
    {
        GridConfiguration configuration = new(boundsMin, boundsMax, layout: new GridLayout(new GridDimensions(scanCellSize)));
        return AddGrid(world, configuration);
    }

    public static VoxelGrid AddGrid(
        GridWorld world,
        GridConfiguration configuration)
    {
        if (!world.TryAddGrid(configuration, out ushort gridIndex))
            throw new InvalidOperationException($"Unable to add grid for bounds {configuration.BoundsMin} -> {configuration.BoundsMax}.");

        return world.ActiveGrids[gridIndex];
    }
}
