using System;
using GridForge.Spatial;

namespace GridForge.Grids.Tests;

public sealed class ThrowOnRemovePartition : VoxelPartition
{
    protected override void OnRemoveFromVoxel(Voxel voxel)
    {
        throw new InvalidOperationException("remove failure");
    }
}
