//=======================================================================
// GridWorld.CellComposition.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp;
using GridForge.Grids.Topology;
using GridForge.Utility;
using SwiftCollections;
using SwiftCollections.Query;

namespace GridForge.Grids;

public sealed partial class GridWorld
{
    internal bool CollectCellCompositionCandidates(Vector3d min, Vector3d max, SwiftList<ushort> candidates, bool sampled = false)
    {
        // Broad discovery must reach both a sampled cell's outer face and a mask whose center
        // is beyond it. Use local geometry below for admission; distant large grids only widen discovery.
        Fixed64 edge = MaxTopologyCellEdge;
        Fixed64 margin = sampled ? edge + edge + edge * Fixed64.Half : edge;
        (Vector3d lower, Vector3d upper) = GridTracer.ExpandOrderedBounds(min, max, margin);
        CollectGridCandidates(lower, upper, candidates, MaxGrids);
        bool overlap = false;
        foreach (ushort slot in candidates)
        {
            VoxelGrid source = ActiveGrids[slot];
            if (_boundaryContactTargetsBySource.TryGetValue(slot, out SwiftList<ushort>? neighbors))
            {
                foreach (ushort target in neighbors)
                {
                    if (Array.BinarySearch(candidates.InnerArray, 0, candidates.Count, target) >= 0)
                        overlap |= InspectCompositionPair(source, ActiveGrids[target], min, max, sampled);
                }
            }

            // The exact contact index omits unrepresentable prisms. Compare just those
            // exceptional sources with the candidate set, visiting each unordered pair once.
            if (!_spatialIndex.HasContactEnvelope(slot))
            {
                foreach (ushort target in candidates)
                {
                    if (target > slot || _spatialIndex.HasContactEnvelope(target))
                        overlap |= InspectCompositionPair(source, ActiveGrids[target], min, max, sampled);
                }
            }
        }
        return overlap;
    }

    private static bool InspectCompositionPair(VoxelGrid left, VoxelGrid right, Vector3d min, Vector3d max, bool sampled)
    {
        if (!ShareRectangularLattice(left, right))
        {
            RequireDisjointComposition(left, right, min, max, sampled);
            return false;
        }

        // Rectangular configurations normalize to the same origin-based lattice.
        Vector3d lo = Vector3d.Max(left.BoundsMin, right.BoundsMin);
        Vector3d hi = Vector3d.Min(left.BoundsMax, right.BoundsMax);
        (Vector3d first, Vector3d last) = sampled ? left.NormalizeBounds(min, max) : (min, max);
        return IntersectsClosed(lo, hi, first, last);
    }

    private static void RequireDisjointComposition(VoxelGrid left, VoxelGrid right,
        Vector3d queryMin, Vector3d queryMax, bool sampled)
    {
        FixedBoundVolume first = CompositionEnvelope(left);
        FixedBoundVolume second = CompositionEnvelope(right);
        Vector3d lower = Vector3d.Max(first.Min, second.Min);
        Vector3d upper = Vector3d.Min(first.Max, second.Max);
        // Touching faces, edges and corners have disjoint interiors.
        if (lower.X >= upper.X || lower.Y >= upper.Y || lower.Z >= upper.Z)
            return;
        bool affected = sampled
            ? SamplesOverlap(left, queryMin, queryMax, lower, upper) || SamplesOverlap(right, queryMin, queryMax, lower, upper)
            : IntersectsClosed(lower, upper, queryMin, queryMax);
        if (affected)
            throw new NotSupportedException("Effective coverage requires disjoint physical envelopes or congruent rectangular cells.");
    }

    private static FixedBoundVolume CompositionEnvelope(VoxelGrid grid)
    {
        if (TryCreateBoundaryContactEnvelope(grid, out FixedBoundVolume envelope))
            return envelope;

        return ExceptionalCompositionEnvelope(grid);
    }

    private static FixedBoundVolume ExceptionalCompositionEnvelope(VoxelGrid grid)
    {
        // Admission of the center span does not guarantee representable exact prism corners.
        (Vector3d min, Vector3d max) = GridTracer.ExpandOrderedBounds(grid.BoundsMin, grid.BoundsMax, grid.Topology.MaxCellEdge);
        return new FixedBoundVolume(min, max);
    }

    private static bool SamplesOverlap(VoxelGrid source, Vector3d queryMin, Vector3d queryMax, Vector3d lower, Vector3d upper)
    {
        if (!TopologyVoxelRangeUtility.TryGetCandidateRange(source, queryMin, queryMax, out var first, out var last))
            return false;

        // Includes unconfigured addresses; clipping to this grid's actual address range avoids
        // rejecting a local query because a pair of incompatible grids intersects elsewhere.
        TopologyVoxelAabb from = TopologyVoxelAabb.FromIndex(source, first);
        TopologyVoxelAabb to = TopologyVoxelAabb.FromIndex(source, last);
        return IntersectsClosed(lower, upper, from.Min, to.Max);
    }

    private static bool IntersectsClosed(Vector3d lower, Vector3d upper, Vector3d queryMin, Vector3d queryMax)
    {
        Vector3d min = Vector3d.Max(lower, queryMin);
        Vector3d max = Vector3d.Min(upper, queryMax);
        return min.X <= max.X && min.Y <= max.Y && min.Z <= max.Z;
    }

    private static bool ShareRectangularLattice(VoxelGrid left, VoxelGrid right) =>
        left.Topology.Kind == GridTopologyKind.RectangularPrism
        && right.Topology.Kind == GridTopologyKind.RectangularPrism
        && left.Topology.Metrics == right.Topology.Metrics;

    internal VoxelGrid ResolveCellOwner(VoxelGrid source, Vector3d center, SwiftList<ushort> candidates)
    {
        VoxelGrid winner = source;
        if (_spatialIndex.ContactEnvelopeCount != ActiveGrids.Count)
            return ChooseCellOwner(source, center, candidates, winner);

        if (_boundaryContactSourcesByTarget.TryGetValue(source.GridIndex, out SwiftList<ushort>? lowerSlots))
            winner = ChooseCellOwner(source, center, lowerSlots, winner);
        if (_boundaryContactTargetsBySource.TryGetValue(source.GridIndex, out SwiftList<ushort>? higherSlots))
            winner = ChooseCellOwner(source, center, higherSlots, winner);
        return winner;
    }

    private VoxelGrid ChooseCellOwner(VoxelGrid source, Vector3d center, SwiftList<ushort> slots, VoxelGrid winner)
    {
        foreach (ushort slot in slots)
        {
            VoxelGrid other = ActiveGrids[slot];
            if (other.TakesPrecedenceOver(winner) && ShareRectangularLattice(source, other) && other.IsInBounds(center))
                winner = other;
        }
        return winner;
    }
}
