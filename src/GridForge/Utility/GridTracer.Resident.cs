//=======================================================================
// GridTracer.Resident.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Collections.Generic;
using FixedMathSharp;
using FixedMathSharp.Geometry;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;

namespace GridForge.Utility;

/// <content>Exposes all-resident line and bounds coverage for callers that need hidden layers.</content>
public static partial class GridTracer
{
    /// <summary>Traces all resident layers, including lower-priority grids used by blockers and partition broad phases.</summary>
    public static class Resident
    {
        /// <summary>Groups sampled voxels from every resident grid by their owning grid.</summary>
        /// <exception cref="OverflowException">The rectangular sample step count is unrepresentable.</exception>
        public static IEnumerable<GridVoxelSet> TraceLine(GridWorld world, Vector3d start, Vector3d end,
            Fixed64? padding = null, bool includeEnd = true)
        {
            if (world == null || !world.IsActive)
                return Array.Empty<GridVoxelSet>();

            return TraceLineIterator(world, start, end, padding, includeEnd);
        }

        /// <summary>Groups all resident physical voxels in a world-space box by their owning grid.</summary>
        public static IEnumerable<GridVoxelSet> GetCoveredVoxels(GridWorld world, Vector3d boundsMin, Vector3d boundsMax,
            Fixed64? padding = null)
        {
            if (world == null || !world.IsActive)
                return Array.Empty<GridVoxelSet>();

            return GetCoveredVoxelsIterator(world, boundsMin, boundsMax, padding);
        }

        /// <summary>Groups physical voxels from every resident grid on the selected world Y layer.</summary>
        public static IEnumerable<GridVoxelSet> GetCoveredVoxels(GridWorld world, Vector2d boundsMin, Vector2d boundsMax,
            Fixed64 layerY = default, Fixed64? padding = null) =>
            GetCoveredVoxels(world, GridPlane2d.ToWorld(boundsMin, layerY), GridPlane2d.ToWorld(boundsMax, layerY), padding);

        /// <summary>Finds the inclusive local voxel range covered by a world-space box on one dense rectangular grid.</summary>
        /// <param name="grid">The resident grid to inspect, regardless of overlapping grids or their priority.</param>
        /// <param name="boundsMin">First world-space corner.</param>
        /// <param name="boundsMax">Second world-space corner.</param>
        /// <param name="minimum">Lowest covered index on each axis, or default on failure.</param>
        /// <param name="maximum">Highest covered index on each axis, or default on failure.</param>
        /// <param name="padding">Positive expansion in world units applied before ordering the corners.</param>
        /// <returns>True for a nonempty range. Null, inactive, sparse and hex grids return false.</returns>
        /// <remarks>Uses the same outward rounding and clipping as resident voxel coverage without enumerating voxels.</remarks>
        public static bool TryGetDenseVoxelRange(VoxelGrid? grid, Vector3d boundsMin, Vector3d boundsMax,
            out VoxelIndex minimum, out VoxelIndex maximum, Fixed64? padding = null)
        {
            if (grid == null || !grid.IsActive || grid.StorageKind != GridStorageKind.Dense
                || grid.Topology.Kind != GridTopologyKind.RectangularPrism)
            {
                minimum = maximum = default;
                return false;
            }

            var (min, max) = CreatePaddedOrderedBounds(boundsMin, boundsMax, padding);
            return TopologyVoxelRangeUtility.TryGetCandidateRange(grid, min, max, out minimum, out maximum);
        }

        /// <summary>Finds the local rows covered by a world-space box on one dense hex-prism grid.</summary>
        /// <param name="grid">The resident grid to inspect, regardless of overlapping grids or their priority.</param>
        /// <param name="boundsMin">First world-space corner.</param>
        /// <param name="boundsMax">Second world-space corner.</param>
        /// <param name="coverage">Nonempty local coverage on success, or the empty default on failure.</param>
        /// <param name="padding">Positive expansion in world units applied before ordering the corners.</param>
        /// <param name="centerBounds">Optional inclusive world-space filter on the selected voxel centers.</param>
        /// <returns>False for a null, inactive, sparse or rectangular grid, or if no centers qualify.</returns>
        /// <remarks>
        /// Applies the resident radius expansion in X/Z and outward layer rounding before filtering centers.
        /// A narrow filter can leave some Q rows empty. No voxels are enumerated.
        /// </remarks>
        public static bool TryGetDenseHexCoverage(VoxelGrid? grid, Vector3d boundsMin, Vector3d boundsMax,
            out HexCoverageRange coverage, Fixed64? padding = null, FixedBoundBox? centerBounds = null)
        {
            coverage = default;
            if (grid == null || !grid.IsActive || grid.StorageKind != GridStorageKind.Dense
                || grid.Topology.Kind != GridTopologyKind.HexPrism)
                return false;

            var (queryMin, queryMax) = CreatePaddedOrderedBounds(boundsMin, boundsMax, padding);
            return TopologyVoxelRangeUtility.TryClipHexBounds(grid, queryMin, queryMax, out var min, out var max)
                && HexCoverageRange.TryCreate(grid, min, max, centerBounds, out coverage);
        }

        /// <summary>Collects physical voxels in a world-space box across every resident layer.</summary>
        public static void GetCoveredVoxelsInto(GridWorld world, Vector3d boundsMin, Vector3d boundsMax,
            SwiftList<Voxel> results, GridTraceScratch scratch, Fixed64? padding = null)
        {
            ChronicleGuard.ThrowIfNull(results, nameof(results));
            ChronicleGuard.ThrowIfNull(scratch, nameof(scratch));

            results.Clear();
            if (world == null || !world.IsActive)
                return;

            AddCoveredVoxelsTo(world, boundsMin, boundsMax, results, scratch, padding);
        }

        /// <summary>Collects physical voxels from all resident grids on the selected world Y layer.</summary>
        public static void GetCoveredVoxelsInto(GridWorld world, Vector2d boundsMin, Vector2d boundsMax,
            SwiftList<Voxel> results, GridTraceScratch scratch, Fixed64 layerY = default, Fixed64? padding = null) =>
            GetCoveredVoxelsInto(world, GridPlane2d.ToWorld(boundsMin, layerY), GridPlane2d.ToWorld(boundsMax, layerY), results, scratch, padding);

        /// <summary>Collects resident voxels whose closed cell bounds intersect a world-space segment.</summary>
        /// <param name="world">World to inspect. A null or inactive world yields an empty result.</param>
        /// <param name="start">First endpoint in world coordinates, included in the query.</param>
        /// <param name="end">Last endpoint in world coordinates, included. Equal endpoints query a point.</param>
        /// <param name="results">Caller-owned list cleared and filled with each matching physical voxel once.</param>
        /// <param name="scratch">Reusable caller-owned traversal storage for this call.</param>
        /// <remarks>Searches every resident layer and skips absent sparse cells. The broad phase uses
        /// enclosing boxes for hex footprints and rounds half-cell extents outward to the scalar lattice.
        /// Consumers must test candidate geometry and apply their own hit ordering.</remarks>
        /// <exception cref="ArgumentNullException">The results or scratch argument is null.</exception>
        public static void GetSegmentCandidatesInto(GridWorld world, Vector3d start, Vector3d end,
            SwiftList<Voxel> results, GridTraceScratch scratch)
        {
            ChronicleGuard.ThrowIfNull(results, nameof(results));
            ChronicleGuard.ThrowIfNull(scratch, nameof(scratch));
            results.Clear();
            scratch.Clear();
            if (world == null || !world.IsActive)
                return;

            var segment = new ResidentSegment(start, end);
            (Vector3d min, Vector3d max) = ExpandOrderedBounds(segment.Min, segment.Max, world.MaxTopologyCellEdge);
            world.CollectGridCandidates(min, max, scratch.CandidateGrids, GridWorld.MaxGrids);
            foreach (ushort slot in scratch.CandidateGrids)
                segment.Collect(world.ActiveGrids[slot], results, scratch);
        }

        /// <summary>Collects sampled voxels across every resident grid using the supplied scratch.</summary>
        /// <exception cref="OverflowException">The rectangular sample step count is unrepresentable.</exception>
        public static void TraceLineInto(GridWorld world, Vector3d start, Vector3d end, SwiftList<Voxel> results,
            GridTraceScratch scratch, Fixed64? padding = null, bool includeEnd = true)
        {
            ChronicleGuard.ThrowIfNull(results, nameof(results));
            ChronicleGuard.ThrowIfNull(scratch, nameof(scratch));

            results.Clear();
            if (world == null || !world.IsActive)
                return;

            scratch.Clear();
            AddTraceLineVoxelsTo(
                world,
                start,
                end,
                padding,
                includeEnd,
                results,
                scratch.VoxelRedundancy,
                scratch.CandidateGrids);
        }
    }
}
