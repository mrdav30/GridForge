//=======================================================================
// GridTracer.Effective.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp;
using GridForge.Grids;
using GridForge.Spatial;
using SwiftCollections;

namespace GridForge.Utility;

/// <content>Resolves visible voxels for sampled lines and bounds across overlapping registrations.</content>
public static partial class GridTracer
{
    /// <summary>Traces sampled line addresses, choosing the highest-priority resident of each congruent rectangular cell.</summary>
    /// <remarks>A hole in the winning grid yields no voxel. Emits a winner once, at its first sampled address.
    /// Uses the normal line's snapping and endpoint rules. Reuse scratch for successive queries.</remarks>
    /// <param name="world">The owning world.</param>
    /// <param name="start">The starting world position.</param>
    /// <param name="end">The ending world position.</param>
    /// <param name="results">Cleared before admission and filled with effective physical voxels.</param>
    /// <param name="scratch">Caller-owned candidate and duplicate storage.</param>
    /// <param name="padding">Optional world-space expansion used by the sampled line.</param>
    /// <param name="includeEnd">Whether to include the endpoint address.</param>
    /// <exception cref="NotSupportedException">The discovery region admits a possible overlap of incompatible physical envelopes.</exception>
    public static void TraceEffectiveLineInto(GridWorld world, Vector3d start, Vector3d end,
        SwiftList<Voxel> results, GridTraceScratch scratch, Fixed64? padding = null, bool includeEnd = true)
    {
        if (!PrepareEffectiveTrace(world, start, end, results, scratch, padding, line: true,
            out _, out _, out SwiftList<ushort>? owners))
            return;

        foreach (ushort slot in scratch.CandidateGrids)
        {
            AddTraceLineVoxelsForGrid(world.ActiveGrids[slot], start, end, padding, includeEnd,
                results, scratch.VoxelRedundancy, owners);
        }
    }

    /// <summary>Traces effective sampled addresses on the XZ plane at the requested Y layer.</summary>
    /// <param name="world">The owning world.</param>
    /// <param name="start">Starting XZ position.</param>
    /// <param name="end">Ending XZ position.</param>
    /// <param name="results">Cleared and filled with effective physical voxels.</param>
    /// <param name="scratch">Caller-owned trace storage.</param>
    /// <param name="padding">Optional world-space expansion.</param>
    /// <param name="includeEnd">Whether to include the endpoint address.</param>
    /// <param name="layerY">World Y coordinate for the line.</param>
    /// <exception cref="NotSupportedException">The same overlap admission as the 3D trace applies.</exception>
    public static void TraceEffectiveLineInto(GridWorld world, Vector2d start, Vector2d end,
        SwiftList<Voxel> results, GridTraceScratch scratch, Fixed64? padding = null,
        bool includeEnd = true, Fixed64 layerY = default) =>
        TraceEffectiveLineInto(world, GridPlane2d.ToWorld(start, layerY), GridPlane2d.ToWorld(end, layerY),
            results, scratch, padding, includeEnd);

    /// <summary>Collects effective physical voxels from the world's conservative voxel-address coverage of a box.</summary>
    /// <remarks>Retains resident traversal order among winning cells. Missing sparse winners mask lower cells.</remarks>
    /// <param name="world">The owning world.</param>
    /// <param name="boundsMin">First world-space corner.</param>
    /// <param name="boundsMax">Opposite world-space corner.</param>
    /// <param name="results">Cleared before admission and filled with visible voxels.</param>
    /// <param name="scratch">Caller-owned candidate and voxel storage.</param>
    /// <param name="padding">Optional world-space expansion.</param>
    /// <exception cref="NotSupportedException">The discovery region admits a possible overlap of incompatible physical envelopes.</exception>
    public static void GetEffectiveCoveredVoxelsInto(GridWorld world, Vector3d boundsMin, Vector3d boundsMax,
        SwiftList<Voxel> results, GridTraceScratch scratch, Fixed64? padding = null)
    {
        if (!PrepareEffectiveTrace(world, boundsMin, boundsMax, results, scratch, padding, line: false,
            out Vector3d queryMin, out Vector3d queryMax, out SwiftList<ushort>? owners))
            return;

        foreach (ushort slot in scratch.CandidateGrids)
        {
            VoxelGrid grid = world.ActiveGrids[slot];
            if (owners == null)
            {
                AddCoveredGridVoxels(grid, queryMin, queryMax, results, scratch.VoxelRedundancy);
                continue;
            }

            SwiftList<Voxel> resident = scratch.ResidentVoxels;
            AddCoveredGridVoxels(grid, queryMin, queryMax, resident, scratch.VoxelRedundancy);
            foreach (Voxel voxel in resident)
            {
                if (world.ResolveCellOwner(grid, voxel.WorldPosition, owners) == grid)
                    results.Add(voxel);
            }
            resident.Clear();
        }
    }

    /// <summary>Collects effective voxel-address coverage of an XZ box on the requested Y layer.</summary>
    /// <param name="world">The owning world.</param>
    /// <param name="boundsMin">First XZ corner.</param>
    /// <param name="boundsMax">Opposite XZ corner.</param>
    /// <param name="results">Cleared and filled with visible voxels.</param>
    /// <param name="scratch">Caller-owned trace storage.</param>
    /// <param name="layerY">World Y coordinate for the box.</param>
    /// <param name="padding">Optional world-space expansion.</param>
    /// <exception cref="NotSupportedException">The same overlap admission as the 3D box applies.</exception>
    public static void GetEffectiveCoveredVoxelsInto(GridWorld world, Vector2d boundsMin, Vector2d boundsMax,
        SwiftList<Voxel> results, GridTraceScratch scratch, Fixed64 layerY = default, Fixed64? padding = null)
    {
        (Vector3d min, Vector3d max) = GridPlane2d.ToWorldBounds(boundsMin, boundsMax, layerY);
        GetEffectiveCoveredVoxelsInto(world, min, max, results, scratch, padding);
    }

    private static bool PrepareEffectiveTrace(GridWorld world, Vector3d first, Vector3d second, SwiftList<Voxel> results,
        GridTraceScratch scratch, Fixed64? padding, bool line, out Vector3d queryMin, out Vector3d queryMax, out SwiftList<ushort>? owners)
    {
        ChronicleGuard.ThrowIfNull(results, nameof(results));
        ChronicleGuard.ThrowIfNull(scratch, nameof(scratch));
        results.Clear();
        scratch.Clear();
        (queryMin, queryMax) = CreatePaddedOrderedBounds(first, second, padding);
        owners = null;
        if (world == null || !world.IsActive)
            return false;

        // Preserve the native discovery order and extent, including reversed padded lines.
        // A wider discovery pass can find masks; it must not contribute new source addresses.
        (Vector3d lower, Vector3d upper) = ExpandOrderedBounds(queryMin, queryMax, world.MaxTopologyCellEdge);
        world.CollectGridCandidates(lower, upper, scratch.CandidateGrids, GridWorld.MaxGrids);
        if (world.ActiveGrids.Count > 1 && scratch.CandidateGrids.Count != 0)
        {
            // Per-grid clipping retains the actual line end. Reversed padding can shrink
            // native candidate bounds past that endpoint; masks must still cover every sample.
            (Vector3d maskMin, Vector3d maskMax) = line && padding > Fixed64.Zero
                ? ExpandOrderedBounds(Vector3d.Min(first, second), Vector3d.Max(first, second), padding.Value)
                : (queryMin, queryMax);
            if (world.CollectCellCompositionCandidates(maskMin, maskMax, scratch.MaskCandidates, sampled: true))
                owners = scratch.MaskCandidates;
        }
        return true;
    }
}
