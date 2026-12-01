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
        cursor.Mask = default;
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
        GridCellVisibility status = ProbeCellMask(ref cursor.Mask, endpoint);
        if (status == GridCellVisibility.UnsupportedGeometry)
            cursor.UnsupportedGeometry = true;
        else if (status != GridCellVisibility.ProbeLimitReached)
        {
            if (status == GridCellVisibility.Masked)
                cursor.HasPendingContact = false;
            cursor.Mask = default;
            cursor.MaskEndpoint = source ? 2 : 0;
        }
    }

    private GridCellVisibility ProbeCellMask(ref GridCellMaskTraversal state, in GridCellPrism endpoint)
    {
        if (state.HasMaskAddress)
        {
            VoxelGrid mask = ActiveGrids[state.MaskGridIndex];
            bool created = TryCreateTopologyPrism(mask, state.MaskAddress, out GridCellPrism prism);
            Debug.Assert(created);
            bool overlaps = GridCellGeometry.HaveOverlappingPrismInteriors(endpoint, prism);
            state.HasMaskAddress = AdvanceBoundaryContactAddress(ref state.MaskAddress, state.MaskMinimum, state.MaskMaximum);
            return overlaps ? GridCellVisibility.UnsupportedGeometry : GridCellVisibility.ProbeLimitReached;
        }

        ushort slot = endpoint.Cell.GridIndex;
        VoxelGrid other;
        if (_spatialIndex.ContactEnvelopeCount != ActiveGrids.Count)
        {
            // An unindexed third registration can still mask the other end of a filtered pair.
            if (state.MaskOrdinal == ActiveGrids.PeakCount)
            {
                return state.Masked ? GridCellVisibility.Masked : GridCellVisibility.Visible;
            }
            if (!ActiveGrids.TryGetValue(state.MaskOrdinal++, out other) || other.GridIndex == slot)
                return GridCellVisibility.ProbeLimitReached;
        }
        else
        {
            _boundaryContactSourcesByTarget.TryGetValue(slot, out SwiftList<ushort>? incoming);
            int offset = state.MaskOrdinal++ - (incoming?.Count ?? 0);
            if (offset < 0)
                other = ActiveGrids[incoming![state.MaskOrdinal - 1]];
            else if (_boundaryContactTargetsBySource.TryGetValue(slot, out SwiftList<ushort>? outgoing) && offset < outgoing.Count)
                other = ActiveGrids[outgoing[offset]];
            else
            {
                return state.Masked ? GridCellVisibility.Masked : GridCellVisibility.Visible;
            }
        }

        VoxelGrid resident = ActiveGrids[slot];
        if (!_spatialIndex.HasContactEnvelope(other.GridIndex))
        {
            TopologyVoxelAabb bounds = endpoint.GetAabb();
            FixedBoundVolume envelope = CompositionEnvelope(other);
            if (IntersectsClosed(bounds.Min, bounds.Max, envelope.Min, envelope.Max))
                return GridCellVisibility.UnsupportedGeometry;
        }
        else if (ShareRectangularLattice(resident, other))
        {
            if (other.TakesPrecedenceOver(resident) && other.IsInBounds(endpoint.Center))
            {
                // A higher address masks the resident even when the winning address is a sparse hole.
                // Continue through both endpoints so unsupported partial overlaps have a
                // consistent outcome regardless of the incident-row and registration order.
                state.Masked = true;
            }
        }
        else
        {
            TopologyVoxelAabb bounds = endpoint.GetAabb();
            state.HasMaskAddress = TopologyVoxelRangeUtility.TryGetPrismCandidateRange(
                other, bounds.Min, bounds.Max, out state.MaskMinimum, out state.MaskMaximum);
            state.MaskGridIndex = other.GridIndex;
            state.MaskAddress = state.MaskMinimum;
        }
        return GridCellVisibility.ProbeLimitReached;
    }

}
