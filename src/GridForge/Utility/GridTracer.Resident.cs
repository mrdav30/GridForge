//=======================================================================
// GridTracer.Resident.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Collections.Generic;
using FixedMathSharp;
using GridForge.Grids;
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

        /// <summary>Collects sampled voxels across every resident grid using the supplied scratch.</summary>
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
