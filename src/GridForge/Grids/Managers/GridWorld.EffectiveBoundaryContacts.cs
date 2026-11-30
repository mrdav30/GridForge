//=======================================================================
// GridWorld.EffectiveBoundaryContacts.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System.Diagnostics;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;
using SwiftCollections.Query;

namespace GridForge.Grids;

/// <content>Resumes priority and physical-presence checks for bounded boundary contacts.</content>
public sealed partial class GridWorld
{
    private void ConfigureBoundaryContactScope(GridBoundaryContactCursor query, bool effective)
    {
        if (query is not GridEffectiveBoundaryContactCursor cursor)
            return;
        cursor.Effective = effective;
        cursor.UnsupportedGeometry = false;
        cursor.MaskEndpoint = 0;
        cursor.HasMaskAddress = false;
        cursor.ExceptionalSlot = 0;
        cursor.ExceptionalPeer = -1;
        cursor.CheckExceptionalPairs = effective && _spatialIndex.ContactEnvelopeCount != ActiveGrids.Count;
    }

    // The resident pair index intentionally omits grids without representable endpoint prisms.
    // Check each such registration against its peers, one slot per probe, even if the exact
    // index is empty. A filtered run needs only pairs incident to the requested registration.
    private void ProbeExceptionalBoundaryContactPair(GridEffectiveBoundaryContactCursor cursor)
    {
        if (cursor.ExceptionalSlot >= ActiveGrids.PeakCount)
        {
            cursor.CheckExceptionalPairs = false;
            return;
        }

        ushort slot = (ushort)cursor.ExceptionalSlot;
        if (cursor.ExceptionalPeer < 0)
        {
            if (!ActiveGrids.IsAllocated(slot) || _spatialIndex.HasContactEnvelope(slot))
            {
                cursor.ExceptionalSlot++;
                return;
            }
            if (cursor.IsFiltered && slot != cursor.FilterGridIndex)
            {
                cursor.UnsupportedGeometry = MayHaveUnrepresentableContact(ActiveGrids[slot], ActiveGrids[cursor.FilterGridIndex]);
                cursor.ExceptionalSlot++;
                return;
            }
            cursor.ExceptionalPeer = 0;
            return;
        }

        int peer = cursor.ExceptionalPeer++;
        if (peer != slot && ActiveGrids.TryGetValue(peer, out VoxelGrid grid))
            cursor.UnsupportedGeometry = MayHaveUnrepresentableContact(ActiveGrids[slot], grid);
        if (cursor.ExceptionalPeer == ActiveGrids.PeakCount)
        {
            cursor.ExceptionalSlot++;
            cursor.ExceptionalPeer = -1;
        }
    }

    private static bool MayHaveUnrepresentableContact(VoxelGrid left, VoxelGrid right)
    {
        FixedBoundVolume first = CompositionEnvelope(left);
        FixedBoundVolume second = CompositionEnvelope(right);
        return IntersectsClosed(first.Min, first.Max, second.Min, second.Max);
    }

    private void ProbeBoundaryContactMask(GridEffectiveBoundaryContactCursor cursor)
    {
        bool source = cursor.MaskEndpoint == 1;
        ref GridCellPrism endpoint = ref (source ? ref cursor.SourcePrism : ref cursor.MaskTargetPrism);
        if (cursor.HasMaskAddress)
        {
            VoxelGrid mask = ActiveGrids[cursor.MaskGridIndex];
            bool created = TryCreateTopologyPrism(mask, cursor.MaskAddress, out GridCellPrism prism);
            Debug.Assert(created);
            cursor.UnsupportedGeometry = GridCellGeometry.HaveOverlappingPrismInteriors(endpoint, prism);
            cursor.HasMaskAddress = AdvanceBoundaryContactAddress(ref cursor.MaskAddress, cursor.MaskMinimum, cursor.MaskMaximum);
            return;
        }

        ushort slot = endpoint.Cell.GridIndex;
        VoxelGrid other;
        if (_spatialIndex.ContactEnvelopeCount != ActiveGrids.Count)
        {
            // An unindexed third registration can still mask the other end of a filtered pair.
            if (cursor.MaskOrdinal == ActiveGrids.PeakCount)
            {
                AdvanceMaskEndpoint(cursor);
                return;
            }
            if (!ActiveGrids.TryGetValue(cursor.MaskOrdinal++, out other) || other.GridIndex == slot)
                return;
        }
        else
        {
            _boundaryContactSourcesByTarget.TryGetValue(slot, out SwiftList<ushort>? incoming);
            int offset = cursor.MaskOrdinal++ - (incoming?.Count ?? 0);
            if (offset < 0)
                other = ActiveGrids[incoming![cursor.MaskOrdinal - 1]];
            else if (_boundaryContactTargetsBySource.TryGetValue(slot, out SwiftList<ushort>? outgoing) && offset < outgoing.Count)
                other = ActiveGrids[outgoing[offset]];
            else
            {
                AdvanceMaskEndpoint(cursor);
                return;
            }
        }

        VoxelGrid resident = ActiveGrids[slot];
        if (!_spatialIndex.HasContactEnvelope(other.GridIndex))
        {
            TopologyVoxelAabb bounds = endpoint.GetAabb();
            FixedBoundVolume envelope = CompositionEnvelope(other);
            cursor.UnsupportedGeometry = IntersectsClosed(bounds.Min, bounds.Max, envelope.Min, envelope.Max);
        }
        else if (ShareRectangularLattice(resident, other))
        {
            if (other.TakesPrecedenceOver(resident) && other.IsInBounds(endpoint.Center))
            {
                // A higher address masks the resident even when the winning address is a sparse hole.
                // Continue through both endpoints so unsupported partial overlaps have a
                // consistent outcome regardless of the incident-row and registration order.
                cursor.HasPendingContact = false;
            }
        }
        else
        {
            TopologyVoxelAabb bounds = endpoint.GetAabb();
            cursor.HasMaskAddress = TopologyVoxelRangeUtility.TryGetPrismCandidateRange(
                other, bounds.Min, bounds.Max, out cursor.MaskMinimum, out cursor.MaskMaximum);
            cursor.MaskGridIndex = other.GridIndex;
            cursor.MaskAddress = cursor.MaskMinimum;
        }
    }

    private static void AdvanceMaskEndpoint(GridEffectiveBoundaryContactCursor cursor)
    {
        cursor.MaskOrdinal = 0;
        cursor.MaskEndpoint = cursor.MaskEndpoint == 1 ? 2 : 0;
    }
}
