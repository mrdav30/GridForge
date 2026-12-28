//=======================================================================
// OccupancyRecord.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using GridForge.Spatial;
using SwiftCollections;

namespace GridForge.Grids;

/// <summary>
/// Tracks all voxel registrations for a single occupant.
/// </summary>
internal sealed class OccupancyRecord
{
    public readonly IVoxelOccupant Occupant;
    public WorldVoxelIndex FirstIndex { get; private set; }
    public OccupantTicket FirstTicket { get; private set; }

    // Keep the single-voxel record small. The only alternatives are one extra
    // slot or a table containing all registrations, including the first.
    private object? _extra;
    public SwiftDictionary<WorldVoxelIndex, OccupantTicket>? MultipleTickets =>
        _extra as SwiftDictionary<WorldVoxelIndex, OccupantTicket>;
    public SecondOccupancy? Second => _extra as SecondOccupancy;

    public OccupancyRecord(IVoxelOccupant occupant, WorldVoxelIndex index, OccupantTicket ticket)
    {
        Occupant = occupant;
        FirstIndex = index;
        FirstTicket = ticket;
    }

    public bool TryAddTicket(WorldOccupancyRegistry registry, WorldVoxelIndex index, OccupantTicket ticket)
    {
        if (MultipleTickets is { } map)
            return map.Add(index, ticket);
        if (index == FirstIndex)
            return false;

        SecondOccupancy second = Second ?? registry.TakeSecond();
        if (!second.Ticket.IsValid)
        {
            second.Index = index;
            second.Ticket = ticket;
            _extra = second;
            return true;
        }
        if (index == second.Index)
            return false;

        // A third address is a multi-voxel registration. Keep the table until
        // final removal so fluctuating footprints do not repeatedly rebuild it.
        var tickets = registry.TakeTicketMap();
        tickets.Add(FirstIndex, FirstTicket);
        tickets.Add(second.Index, second.Ticket);
        tickets.Add(index, ticket);
        _extra = tickets;
        registry.ReturnSecond(second);
        return true;
    }

    public bool TryGetTicket(WorldVoxelIndex index, out OccupantTicket ticket)
    {
        if (MultipleTickets is { } tickets)
            return tickets.TryGetValue(index, out ticket);
        if (index == FirstIndex)
        {
            ticket = FirstTicket;
            return true;
        }
        if (Second is { } second && second.Index == index)
        {
            ticket = second.Ticket;
            return ticket.IsValid;
        }
        ticket = default;
        return false;
    }

    // The caller holds the registry lock and has matched this exact ticket.
    public bool RemoveTicketAndCheckEmpty(WorldOccupancyRegistry registry, WorldVoxelIndex index)
    {
        if (MultipleTickets is { } tickets)
        {
            if (tickets.Count > 1)
            {
                tickets.Remove(index);
                return false;
            }
            registry.ReturnTicketMap(tickets);
        }
        else if (Second is { } second && second.Ticket.IsValid)
        {
            if (index == FirstIndex)
            {
                FirstIndex = second.Index;
                FirstTicket = second.Ticket;
            }
            // If another handoff already filled the spare, keep this empty
            // slot with its actor for the next wave of overlapping moves.
            if (registry.ReturnSecond(second))
                _extra = null;
            return false;
        }
        _extra = null;
        return true;
    }
}
