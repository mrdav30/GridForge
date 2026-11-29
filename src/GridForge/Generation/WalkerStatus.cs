//=======================================================================
// WalkerStatus.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

namespace GridForge.Generation;

/// <summary>Describes the outcome of a rectangular walker generation request.</summary>
public enum WalkerStatus
{
    /// <summary>The settings describe an invalid local domain, target, budget or neighbor.</summary>
    InvalidSettings = 0,

    /// <summary>The returned floor contains exactly the requested number of connected cells.</summary>
    Complete,

    /// <summary>The required exit corridors would carve more unique cells than the target allows.</summary>
    ExitDoesNotFit,

    /// <summary>The move budget was exhausted before the floor was complete.</summary>
    WorkLimitReached
}
