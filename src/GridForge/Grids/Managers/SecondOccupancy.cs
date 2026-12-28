//=======================================================================
// SecondOccupancy.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using GridForge.Spatial;

namespace GridForge.Grids;

/// <summary>One additional registration while an occupant straddles two voxels.</summary>
internal sealed class SecondOccupancy
{
    public WorldVoxelIndex Index;
    public OccupantTicket Ticket;
}
