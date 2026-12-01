//=======================================================================
// GridCellVisibility.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

namespace GridForge.Grids.Topology;

/// <summary>Describes the composition of one whole resident topology address, independently of physical presence.</summary>
public enum GridCellVisibility : byte
{
    /// <summary>The address is the winning registration.</summary>
    Visible,
    /// <summary>A higher-precedence whole cell covers this address.</summary>
    Masked,
    /// <summary>A potential mask is unrepresentable or requires partial-cell composition.</summary>
    UnsupportedGeometry,
    /// <summary>The address or registration generation is no longer valid in this world.</summary>
    Stale,
    /// <summary>The probe limit was reached before a complete result was available.</summary>
    ProbeLimitReached
}
