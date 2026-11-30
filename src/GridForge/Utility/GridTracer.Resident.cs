//=======================================================================
// GridTracer.Resident.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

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
        /// <inheritdoc cref="GridTracer.GetCoveredVoxels(GridWorld, Vector3d, Vector3d, Fixed64?)"/>
        public static IEnumerable<GridVoxelSet> GetCoveredVoxels(GridWorld world, Vector3d boundsMin, Vector3d boundsMax,
            Fixed64? padding = null) => GridTracer.GetCoveredVoxels(world, boundsMin, boundsMax, padding);

        /// <inheritdoc cref="GridTracer.GetCoveredVoxelsInto(GridWorld, Vector3d, Vector3d, SwiftList{Voxel}, GridTraceScratch, Fixed64?)"/>
        public static void GetCoveredVoxelsInto(GridWorld world, Vector3d boundsMin, Vector3d boundsMax,
            SwiftList<Voxel> results, GridTraceScratch scratch, Fixed64? padding = null) =>
            GridTracer.GetCoveredVoxelsInto(world, boundsMin, boundsMax, results, scratch, padding);

        /// <inheritdoc cref="GridTracer.GetCoveredVoxelsInto(GridWorld, Vector2d, Vector2d, SwiftList{Voxel}, GridTraceScratch, Fixed64, Fixed64?)"/>
        public static void GetCoveredVoxelsInto(GridWorld world, Vector2d boundsMin, Vector2d boundsMax,
            SwiftList<Voxel> results, GridTraceScratch scratch, Fixed64 layerY = default, Fixed64? padding = null) =>
            GridTracer.GetCoveredVoxelsInto(world, boundsMin, boundsMax, results, scratch, layerY, padding);

        /// <inheritdoc cref="GridTracer.TraceLineInto(GridWorld, Vector3d, Vector3d, SwiftList{Voxel}, GridTraceScratch, Fixed64?, bool)"/>
        public static void TraceLineInto(GridWorld world, Vector3d start, Vector3d end, SwiftList<Voxel> results,
            GridTraceScratch scratch, Fixed64? padding = null, bool includeEnd = true) =>
            GridTracer.TraceLineInto(world, start, end, results, scratch, padding, includeEnd);
    }
}
