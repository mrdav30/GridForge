//=======================================================================
// HexWalkerExits.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;

namespace GridForge.Generation;

/// <summary>Selects required openings on the four boundaries of an axial Q×R domain.</summary>
/// <remarks>The walk may also visit other boundary cells.</remarks>
[Flags]
public enum HexWalkerExits
{
    /// <summary>Start without required openings.</summary>
    None = 0,
    /// <summary>Connect to the sector at the next lower Q address.</summary>
    QNegative = 1,
    /// <summary>Connect to the sector at the next higher Q address.</summary>
    QPositive = 2,
    /// <summary>Connect to the sector at the next lower R address.</summary>
    RNegative = 4,
    /// <summary>Connect to the sector at the next higher R address.</summary>
    RPositive = 8
}
