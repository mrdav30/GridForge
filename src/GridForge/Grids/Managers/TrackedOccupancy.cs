//=======================================================================
// TrackedOccupancy.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using GridForge.Spatial;

namespace GridForge.Grids;

/// <summary>
/// A voxel address paired with the ticket for that exact registration.
/// </summary>
internal readonly struct TrackedOccupancy
{
    public readonly WorldVoxelIndex VoxelIndex;
    public readonly OccupantTicket Ticket;

    public TrackedOccupancy(WorldVoxelIndex voxelIndex, OccupantTicket ticket)
    {
        VoxelIndex = voxelIndex;
        Ticket = ticket;
    }

    // Bulk removal publishes callbacks in this order, independent of storage
    // and insertion order. Grid generation breaks ties after the coordinates.
    public static int Compare(TrackedOccupancy left, TrackedOccupancy right)
    {
        int result = left.VoxelIndex.WorldSpawnToken.CompareTo(right.VoxelIndex.WorldSpawnToken);
        if (result != 0)
            return result;

        result = left.VoxelIndex.GridIndex.CompareTo(right.VoxelIndex.GridIndex);
        if (result != 0)
            return result;

        result = left.VoxelIndex.VoxelIndex.x.CompareTo(right.VoxelIndex.VoxelIndex.x);
        if (result != 0)
            return result;

        result = left.VoxelIndex.VoxelIndex.y.CompareTo(right.VoxelIndex.VoxelIndex.y);
        if (result != 0)
            return result;

        result = left.VoxelIndex.VoxelIndex.z.CompareTo(right.VoxelIndex.VoxelIndex.z);
        if (result != 0)
            return result;

        result = left.VoxelIndex.GridSpawnToken.CompareTo(right.VoxelIndex.GridSpawnToken);
        if (result != 0)
            return result;

        result = left.Ticket.Slot.CompareTo(right.Ticket.Slot);
        return result != 0
            ? result
            : left.Ticket.Generation.CompareTo(right.Ticket.Generation);
    }
}
