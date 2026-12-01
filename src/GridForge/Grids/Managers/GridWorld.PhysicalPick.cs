//=======================================================================
// GridWorld.PhysicalPick.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System.Diagnostics;
using FixedMathSharp;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;
using SwiftCollections.Query;

namespace GridForge.Grids;

/// <content>Selects a single physical owner at a closed world-space point.</content>
public sealed partial class GridWorld
{
    // Both buffers belong to this world and are used only while ChangeSyncRoot is held.
    private SwiftList<ushort>? _physicalPickSlots;
    private SwiftList<GridCellPrism>? _physicalPickPrisms;

    /// <summary>Whether any potential whole-cell overlap can reach the supplied closed physical bounds.</summary>
    /// <remarks>Use this conservative broad-phase check to select an exact composed proof.
    /// It includes positive-volume intersections of indexed envelopes and possible unrepresentable geometry.
    /// Exhausting the 64-probe broad phase conservatively requests the exact proof.</remarks>
    /// <param name="first">One world-space corner.</param>
    /// <param name="second">The opposite world-space corner.</param>
    /// <returns>True when a local proof may need priority composition.</returns>
    public bool MayHaveOverlapInBounds(Vector3d first, Vector3d second)
    {
        lock (ChangeSyncRoot)
        {
            bool exceptional = HasExceptionalComposition;
            if (_overlappingContactPairs == 0 && !exceptional)
                return false;
            Vector3d min = Vector3d.Min(first, second);
            Vector3d max = Vector3d.Max(first, second);
            int exceptionalCount = _spatialIndex.ExceptionalContactSlots.Count;
            if (exceptionalCount > GridSpatialIndex.RegionalOverlapProbeLimit || HasExceptionalEnvelopeInBounds(min, max))
                return true;

            return _overlappingContactPairs > 0 && _spatialIndex.MayHaveContactOverlap(
                new FixedBoundVolume(min, max), GridSpatialIndex.RegionalOverlapProbeLimit - exceptionalCount);
        }
    }

    private bool HasExceptionalEnvelopeInBounds(Vector3d min, Vector3d max)
    {
        foreach (ushort slot in _spatialIndex.ExceptionalContactSlots)
        {
            FixedBoundVolume envelope = ExceptionalCompositionEnvelope(ActiveGrids[slot]);
            if (IntersectsClosed(min, max, envelope.Min, envelope.Max))
                return true;
        }
        return false;
    }

    /// <summary>Resolves the highest-priority cell prism containing a point, including outer half-cells.</summary>
    /// <param name="position">The physical world position.</param>
    /// <param name="grid">The selected registration on Present or Missing.</param>
    /// <param name="voxel">The borrowed physical voxel on Present.</param>
    /// <returns>The result of composition. Equal priorities use the lower grid slot, then the lowest local address.</returns>
    public GridPhysicalPickStatus PickPhysicalCell(Vector3d position, out VoxelGrid? grid, out Voxel? voxel)
    {
        lock (ChangeSyncRoot)
            return PickPhysicalCellUnderLock(position, out grid, out voxel);
    }

    /// <summary>Checks an exact topology address against every potential mask within a hard probe limit.</summary>
    /// <param name="cell">A world and grid generation plus an in-bounds local address, including sparse holes.</param>
    /// <param name="probeLimit">Maximum generation, incident registration and candidate prism probes for this call.</param>
    /// <param name="probesConsumed">Probes charged, including validation and traversal completion.</param>
    /// <returns>The whole-cell visibility, independently of sparse materialization. A larger limit can retry an incomplete proof.</returns>
    public GridCellVisibility GetCellVisibility(WorldVoxelIndex cell, int probeLimit, out int probesConsumed) =>
        GetCellVisibility(cell, probeLimit, out probesConsumed, out _);

    /// <summary>Checks whole-cell visibility and captures the source registration's last change stamp during the same query.</summary>
    /// <param name="cell">A world and grid generation plus an in-bounds local address, including sparse holes.</param>
    /// <param name="probeLimit">Maximum generation, incident registration and candidate prism probes.</param>
    /// <param name="probesConsumed">Probes charged to this call.</param>
    /// <param name="gridLastChangeSequence">The stamp of the validated source grid. Zero when the budget prevents address
    /// validation or the address is stale. Compare it with a published snapshot only after checking the visibility result.</param>
    /// <returns>The whole-cell visibility independently of sparse materialization.</returns>
    public GridCellVisibility GetCellVisibility(WorldVoxelIndex cell, int probeLimit, out int probesConsumed,
        out ulong gridLastChangeSequence)
    {
        ChronicleGuard.ThrowIfNegative(probeLimit, nameof(probeLimit));
        probesConsumed = 0;
        gridLastChangeSequence = 0;
        if (probeLimit == 0)
            return GridCellVisibility.ProbeLimitReached;
        lock (ChangeSyncRoot)
        {
            probesConsumed++;
            VoxelIndex index = cell.VoxelIndex;
            if (cell.WorldSpawnToken != SpawnToken || !ActiveGrids.TryGetValue(cell.GridIndex, out VoxelGrid grid)
                || cell.GridSpawnToken != grid.SpawnToken || !grid.IsVoxelIndexInBounds(index.x, index.y, index.z))
                return GridCellVisibility.Stale;
            gridLastChangeSequence = grid.LastChangeSequence;
            if (!TryCreateTopologyPrism(grid, index, out GridCellPrism prism))
                return GridCellVisibility.UnsupportedGeometry;

            GridCellMaskTraversal traversal = default;
            int exceptionalMasks = _spatialIndex.ExceptionalContactSlots.Count;
            traversal.ScanAllSlots = exceptionalMasks != 0 && !_spatialIndex.HasContactEnvelope(cell.GridIndex);
            GridCellVisibility status = GridCellVisibility.ProbeLimitReached;
            while (probesConsumed < probeLimit && status == GridCellVisibility.ProbeLimitReached)
            {
                probesConsumed++;
                status = ProbeCellMask(ref traversal, prism, exceptionalMasks);
            }
            return status;
        }
    }

    private GridPhysicalPickStatus PickPhysicalCellUnderLock(Vector3d position, out VoxelGrid? grid, out Voxel? voxel)
    {
        grid = null;
        voxel = null;
        if (ActiveGrids.Count == 0)
            return GridPhysicalPickStatus.Outside;
        if (_spatialIndex.ContactEnvelopeCount != ActiveGrids.Count && HasExceptionalEnvelopeInBounds(position, position))
            return GridPhysicalPickStatus.UnsupportedGeometry;

        SwiftList<ushort> slots = _physicalPickSlots ??= new SwiftList<ushort>();
        _spatialIndex.CollectContactCandidates(new FixedBoundVolume(position, position), slots);
        if (slots.Count == 0)
            return GridPhysicalPickStatus.Outside;

        VoxelGrid winner = ActiveGrids[slots[0]];
        if (winner.Topology.Kind != GridTopologyKind.RectangularPrism)
            return PickAmongPhysicalCells(position, slots, out grid, out voxel);

        // A rectangular envelope is exactly the union of its closed prisms. On a
        // common lattice every candidate therefore owns an address at this point.
        // Rank registrations first, then resolve the shared face in the winning grid.
        for (int i = 1; i < slots.Count; i++)
        {
            VoxelGrid candidate = ActiveGrids[slots[i]];
            if (!ShareRectangularLattice(winner, candidate))
                return PickAmongPhysicalCells(position, slots, out grid, out voxel);
            if (candidate.TakesPrecedenceOver(winner))
                winner = candidate;
        }

        Vector3d offset = position - winner.BoundsMin;
        GridTopologyMetrics metrics = winner.Topology.Metrics;
        VoxelIndex index = new(
            GridLatticeAxis.ClosestIndex(offset.X, metrics.CellWidth, winner.Width, midpointToEven: false),
            GridLatticeAxis.ClosestIndex(offset.Y, metrics.LayerHeight, winner.Height, midpointToEven: false),
            GridLatticeAxis.ClosestIndex(offset.Z, metrics.CellLength, winner.Length, midpointToEven: false));
        grid = winner;
        return winner.TryGetVoxel(index, out voxel) ? GridPhysicalPickStatus.Present : GridPhysicalPickStatus.Missing;
    }

    private GridPhysicalPickStatus PickAmongPhysicalCells(Vector3d position, SwiftList<ushort> slots,
        out VoxelGrid? grid, out Voxel? voxel)
    {
        grid = null;
        voxel = null;
        SwiftList<GridCellPrism> touched = _physicalPickPrisms ??= new SwiftList<GridCellPrism>();
        touched.Clear();
        VoxelIndex selected = default;
        foreach (ushort slot in slots)
        {
            VoxelGrid candidate = ActiveGrids[slot];
            if (!TopologyVoxelRangeUtility.TryGetPrismCandidateRange(candidate, position, position, out var min, out var max))
                continue;
            VoxelIndex index = min;
            do
            {
                bool created = TryCreateTopologyPrism(candidate, index, out GridCellPrism prism);
                Debug.Assert(created);
                if (!prism.Contains(position))
                    continue;
                foreach (GridCellPrism previous in touched)
                {
                    if (previous.Cell.GridIndex != slot && !ShareRectangularLattice(candidate, ActiveGrids[previous.Cell.GridIndex])
                        && GridCellGeometry.HaveOverlappingPrismInteriors(previous, prism))
                    {
                        grid = null;
                        return GridPhysicalPickStatus.UnsupportedGeometry;
                    }
                }
                touched.Add(prism);
                // Ascending X/Y/Z traversal visits a shared face's lower address first.
                if (grid == null || candidate.TakesPrecedenceOver(grid))
                {
                    grid = candidate;
                    selected = index;
                }
            } while (AdvanceBoundaryContactAddress(ref index, min, max));
        }
        if (grid == null)
            return GridPhysicalPickStatus.Outside;
        return grid.TryGetVoxel(selected, out voxel) ? GridPhysicalPickStatus.Present : GridPhysicalPickStatus.Missing;
    }
}
