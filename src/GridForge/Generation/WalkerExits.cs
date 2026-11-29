//=======================================================================
// WalkerExits.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;

namespace GridForge.Generation;

/// <summary>Chooses required X-facing openings for a rectangular walker region.</summary>
/// <remarks>Other boundary cells may also be carved during the walk.</remarks>
[Flags]
public enum WalkerExits
{
    /// <summary>Generate from the start without carving a required exit.</summary>
    None = 0,

    /// <summary>Connect the start to the neighbor at the lower sector X.</summary>
    West = 1,

    /// <summary>Connect the start to the neighbor at the higher sector X.</summary>
    East = 2
}
