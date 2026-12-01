//=======================================================================
// GridPhysicalPickStatus.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

namespace GridForge.Grids.Topology;

/// <summary>Describes the result of selecting one cell at a physical world point.</summary>
public enum GridPhysicalPickStatus : byte
{
    /// <summary>No resident cell contains the point.</summary>
    Outside,
    /// <summary>The winning address has a physical voxel.</summary>
    Present,
    /// <summary>The winning sparse address is absent.</summary>
    Missing,
    /// <summary>A potential cell is unrepresentable or intersecting interiors require partial-cell composition.</summary>
    UnsupportedGeometry
}
