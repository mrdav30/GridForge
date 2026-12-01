//=======================================================================
// GridCellMaskTraversal.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using GridForge.Spatial;

namespace GridForge.Grids.Topology;

internal struct GridCellMaskTraversal
{
    internal bool Masked;
    internal bool ScanAllSlots;
    internal int MaskOrdinal;
    internal ushort MaskGridIndex;
    internal bool HasMaskAddress;
    internal VoxelIndex MaskMinimum;
    internal VoxelIndex MaskMaximum;
    internal VoxelIndex MaskAddress;
}
