//=======================================================================
// OccupancySlot.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

namespace GridForge.Grids;

/// <summary>Reusable storage for a second registration during overlapping moves.</summary>
internal sealed class OccupancySlot
{
    public TrackedOccupancy Value;
}
