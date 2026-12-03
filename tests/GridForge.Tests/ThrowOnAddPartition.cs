using System;
using GridForge.Spatial;

namespace GridForge.Grids.Tests;

public sealed class ThrowOnAddPartition : VoxelPartition
{
    protected override void OnAddToVoxel(Voxel voxel)
    {
        throw new InvalidOperationException("add failure");
    }

}
