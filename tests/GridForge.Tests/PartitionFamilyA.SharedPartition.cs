using GridForge.Spatial;

namespace GridForge.Grids.Tests;

/// <content>Defines the shared-name partition fixture belonging to family A.</content>
public static partial class PartitionFamilyA
{
    public sealed class SharedPartition : IVoxelPartition
    {
        public WorldVoxelIndex WorldIndex { get; private set; }

        public void SetParentIndex(WorldVoxelIndex worldIndex)
        {
            WorldIndex = worldIndex;
        }

        public void OnAddToVoxel(Voxel voxel) { }

        public void OnRemoveFromVoxel(Voxel voxel) { }
    }
}
