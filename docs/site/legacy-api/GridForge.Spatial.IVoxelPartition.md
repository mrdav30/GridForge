# IVoxelPartition in GridForge 11.0

<a id="GridForge_Spatial_IVoxelPartition"></a>

GridForge 11.1 replaces this interface with
<xref:GridForge.Spatial.VoxelPartition>. See the
[partition migration](https://github.com/mrdav30/GridForge/blob/main/docs/MIGRATION.md#custom-voxel-partitions)
for changes to existing implementations.

<a id="properties"></a>
<a id="GridForge_Spatial_IVoxelPartition_WorldIndex"></a>
<a id="GridForge_Spatial_IVoxelPartition_WorldIndex_"></a>

The base class provides `WorldIndex`. Use `IsPartitioned` to check whether the
partition is currently attached.

<a id="methods"></a>
<a id="GridForge_Spatial_IVoxelPartition_SetParentIndex_"></a>
<a id="GridForge_Spatial_IVoxelPartition_SetParentIndex_GridForge_Spatial_WorldVoxelIndex_"></a>
<a id="GridForge_Spatial_IVoxelPartition_SetParentIndex_GridForge_Spatial_WorldVoxelIndex__remarks"></a>

`Voxel.TryAddPartition` sets the parent before invoking the add hook.

<a id="GridForge_Spatial_IVoxelPartition_OnAddToVoxel_"></a>
<a id="GridForge_Spatial_IVoxelPartition_OnAddToVoxel_GridForge_Grids_Voxel_"></a>
<a id="GridForge_Spatial_IVoxelPartition_OnAddToVoxel_GridForge_Grids_Voxel__remarks"></a>
<a id="GridForge_Spatial_IVoxelPartition_OnRemoveFromVoxel_"></a>
<a id="GridForge_Spatial_IVoxelPartition_OnRemoveFromVoxel_GridForge_Grids_Voxel_"></a>
<a id="GridForge_Spatial_IVoxelPartition_OnRemoveFromVoxel_GridForge_Grids_Voxel__remarks"></a>

Override the protected `OnAddToVoxel` and `OnRemoveFromVoxel` hooks on the base
class for payload setup and cleanup.
