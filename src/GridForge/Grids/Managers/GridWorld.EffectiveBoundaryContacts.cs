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
        int count = _spatialIndex.ExceptionalContactSlots.Count;
        cursor.CheckExceptionalPairs = effective && count != 0;
        cursor.ExceptionalOrdinal = 0;
        cursor.ExceptionalPeer = (ushort)count;
        cursor.ContactNode = -1;
    }

    // Exact pairs are already indexed. For each exception, check later exceptions and
    // the existing exact-envelope tree. A regular filter needs only its own envelope.
    private void ProbeExceptionalBoundaryContactPair(GridEffectiveBoundaryContactCursor cursor)
    {
        SwiftList<ushort> slots = _spatialIndex.ExceptionalContactSlots;
        if (cursor.ContactNode >= 0)
        {
            VoxelGrid source = ActiveGrids[slots[cursor.ExceptionalOrdinal - 1]];
            cursor.UnsupportedGeometry = _spatialIndex.ProbeContactEnvelope(
                ExceptionalCompositionEnvelope(source), ref cursor.ContactNode, ref cursor.AscendingContactTree);
            return;
        }
        if (cursor.ExceptionalPeer < slots.Count)
        {
            VoxelGrid source = ActiveGrids[slots[cursor.ExceptionalOrdinal - 1]];
            VoxelGrid peer = ActiveGrids[slots[cursor.ExceptionalPeer++]];
            cursor.UnsupportedGeometry = ExceptionalCompositionEnvelope(source).Intersects(ExceptionalCompositionEnvelope(peer));
            return;
        }
        if (cursor.ExceptionalOrdinal == slots.Count)
        {
            cursor.CheckExceptionalPairs = false;
            return;
        }

        ushort slot = slots[cursor.ExceptionalOrdinal++];
        if (cursor.IsFiltered && slot != cursor.FilterGridIndex)
        {
            cursor.UnsupportedGeometry = ExceptionalCompositionEnvelope(ActiveGrids[slot])
                .Intersects(CompositionEnvelope(ActiveGrids[cursor.FilterGridIndex]));
            return;
        }
        // For an exceptional filter the other exceptions are visited by the branch above.
        cursor.ExceptionalPeer = cursor.IsFiltered ? (ushort)slots.Count : cursor.ExceptionalOrdinal;
        cursor.ContactNode = _spatialIndex.ContactRootNodeIndex;
        cursor.AscendingContactTree = false;
    }

    private void ProbeBoundaryContactMask(GridEffectiveBoundaryContactCursor cursor)
    {
        bool source = cursor.MaskEndpoint == 1;
        ref GridCellPrism endpoint = ref (source ? ref cursor.SourcePrism : ref cursor.MaskTargetPrism);
        // Full preflight proved every exceptional envelope disjoint from every exact
        // grid. A filtered preflight only proved that for the selected registration.
        int exceptionalMasks = cursor.IsFiltered ? _spatialIndex.ExceptionalContactSlots.Count : 0;
        GridCellVisibility status = ProbeCellMask(ref cursor.Mask, endpoint, exceptionalMasks);
        if (status == GridCellVisibility.UnsupportedGeometry)
            cursor.UnsupportedGeometry = true;
        else if (status != GridCellVisibility.ProbeLimitReached)
        {
            if (status == GridCellVisibility.Masked)
                cursor.HasPendingContact = false;
            cursor.Mask = default;
            cursor.MaskEndpoint = source ? (byte)2 : (byte)0;
        }
    }

    private GridCellVisibility ProbeCellMask(ref GridCellMaskTraversal state, in GridCellPrism endpoint, int exceptionalMasks)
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
        if (state.ScanAllSlots)
        {
            // An interior cell can be representable even when its grid has no incident rows.
            if (state.MaskOrdinal == ActiveGrids.PeakCount)
            {
                return state.Masked ? GridCellVisibility.Masked : GridCellVisibility.Visible;
            }
            if (!ActiveGrids.TryGetValue(state.MaskOrdinal++, out other) || other.GridIndex == slot)
                return GridCellVisibility.ProbeLimitReached;
            if (!_spatialIndex.HasContactEnvelope(other.GridIndex))
                return ProbeExceptionalMask(endpoint, other);
        }
        else
        {
            int ordinal = state.MaskOrdinal++;
            if (ordinal < exceptionalMasks)
                return ProbeExceptionalMask(endpoint, ActiveGrids[_spatialIndex.ExceptionalContactSlots[ordinal]]);
            int incident = ordinal - exceptionalMasks;
            _boundaryContactSourcesByTarget.TryGetValue(slot, out SwiftList<ushort>? incoming);
            int offset = incident - (incoming?.Count ?? 0);
            if (offset < 0)
                other = ActiveGrids[incoming![incident]];
            else if (_boundaryContactTargetsBySource.TryGetValue(slot, out SwiftList<ushort>? outgoing) && offset < outgoing.Count)
                other = ActiveGrids[outgoing[offset]];
            else
            {
                return state.Masked ? GridCellVisibility.Masked : GridCellVisibility.Visible;
            }
        }

        InspectIndexedMask(ref state, endpoint, ActiveGrids[slot], other);
        return GridCellVisibility.ProbeLimitReached;
    }

    private static void InspectIndexedMask(ref GridCellMaskTraversal state, in GridCellPrism endpoint,
        VoxelGrid resident, VoxelGrid other)
    {
        if (ShareRectangularLattice(resident, other))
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
    }

    private static GridCellVisibility ProbeExceptionalMask(in GridCellPrism endpoint, VoxelGrid other)
    {
        TopologyVoxelAabb bounds = endpoint.GetAabb();
        FixedBoundVolume envelope = ExceptionalCompositionEnvelope(other);
        return IntersectsClosed(bounds.Min, bounds.Max, envelope.Min, envelope.Max)
            ? GridCellVisibility.UnsupportedGeometry : GridCellVisibility.ProbeLimitReached;
    }
}
