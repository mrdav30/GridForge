//=======================================================================
// OccupantHit.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using FixedMathSharp;
using GridForge.Spatial;

namespace GridForge.Grids;

/// <summary>One registration encountered during a resident radius scan.</summary>
/// <typeparam name="T">The requested occupant type.</typeparam>
/// <remarks>The occupant is live. Distance and registration identity describe the instant
/// it was visited. Discard the result after occupancy changes or world reset.</remarks>
public readonly struct OccupantHit<T> where T : IVoxelOccupant
{
    private readonly long _generation;

    /// <summary>The occupant found at this registration.</summary>
    public T Occupant { get; }

    /// <summary>Squared distance from the scan center, ignoring height for an XZ scan.</summary>
    public Fixed64 DistanceSquared { get; }

    internal OccupantHit(T occupant, Fixed64 distanceSquared, long generation)
    {
        Occupant = occupant;
        DistanceSquared = distanceSquared;
        _generation = generation;
    }

    /// <summary>Checks whether this hit came from the registration that issued <paramref name="ticket"/>.</summary>
    /// <remarks>This compares the process-unique generation at scan time. It does not query current liveness.</remarks>
    public bool Matches(OccupantTicket ticket) => ticket.IsValid && ticket.Generation == _generation;
}
