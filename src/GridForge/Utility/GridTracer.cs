//=======================================================================
// GridTracer.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System.Collections.Generic;
using FixedMathSharp;
using FixedMathSharp.Geometry;
using GridForge.Grids;
using GridForge.Spatial;
using SwiftCollections;
using SwiftCollections.Pool;

namespace GridForge.Utility;

/// <summary>
/// Traces sampled lines and voxel bounds on the world's visible grid layers.
/// Use <see cref="Resident"/> to include matching physical voxels on hidden grids.
/// Scan-cell queries always return resident broad-phase buckets.
/// </summary>
public static partial class GridTracer
{
    private readonly struct TraceLinePlan
    {
        public readonly Vector3d TraceStart;
        public readonly Fixed64 Steps;
        public readonly Fixed64 StepX;
        public readonly Fixed64 StepY;
        public readonly Fixed64 StepZ;

        public TraceLinePlan(
            Vector3d traceStart,
            Fixed64 steps,
            Fixed64 stepX,
            Fixed64 stepY,
            Fixed64 stepZ)
        {
            TraceStart = traceStart;
            Steps = steps;
            StepX = stepX;
            StepY = stepY;
            StepZ = stepZ;
        }
    }

    /// <summary>
    /// Traces a 3D line between two points in the supplied world.
    /// The traced points are returned as grid voxels.
    /// </summary>
    /// <remarks>
    /// Uses a fractional step algorithm inspired by Bresenham's line algorithm.
    /// This implementation leverages fixed-point math to maintain precision across a deterministic grid.
    /// Consume each pooled voxel list inside the enumeration or copy its contents
    /// to caller-owned storage. Retained results should use <c>TraceLineInto</c>.
    /// </remarks>
    /// <param name="world">The world whose grids should be traced.</param>
    /// <param name="start">Starting position in world space.</param>
    /// <param name="end">Ending position in world space.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <param name="includeEnd">Whether to include the end voxel in the traced line.</param>
    /// <returns>Grouped results whose voxel lists are lent until enumeration completes or is disposed.</returns>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    /// <exception cref="System.OverflowException">The rectangular sample step count is unrepresentable.</exception>
    public static IEnumerable<GridVoxelSet> TraceLine(
        GridWorld world,
        Vector3d start,
        Vector3d end,
        Fixed64? padding = null,
        bool includeEnd = true)
    {
        if (world == null || !world.IsActive)
            return System.Array.Empty<GridVoxelSet>();

        return GetEffectiveVoxelSets(world, start, end, padding, line: true, includeEnd);
    }

    /// <summary>
    /// Clears and fills caller-owned storage with voxels traced by a 3D line.
    /// </summary>
    /// <param name="world">The world whose grids should be traced.</param>
    /// <param name="start">Starting position in world space.</param>
    /// <param name="end">Ending position in world space.</param>
    /// <param name="results">Caller-owned storage that receives traced voxels.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <param name="includeEnd">Whether to include the end voxel in the traced line.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="results"/> is null.</exception>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    /// <exception cref="System.OverflowException">The rectangular sample step count is unrepresentable.</exception>
    public static void TraceLineInto(
        GridWorld world,
        Vector3d start,
        Vector3d end,
        SwiftList<Voxel> results,
        Fixed64? padding = null,
        bool includeEnd = true)
    {
        GridTraceScratch scratch = Pools.TraceScratchPool.Rent();
        try
        {
            TraceLineInto(world, start, end, results, scratch, padding, includeEnd);
        }
        finally
        {
            Pools.TraceScratchPool.Release(scratch);
        }
    }

    /// <summary>
    /// Clears and fills caller-owned storage with voxels traced by a 3D line using caller-owned scratch collections.
    /// </summary>
    /// <param name="world">The world whose grids should be traced.</param>
    /// <param name="start">Starting position in world space.</param>
    /// <param name="end">Ending position in world space.</param>
    /// <param name="results">Caller-owned storage that receives traced voxels.</param>
    /// <param name="scratch">Reusable scratch storage for grid candidates and duplicate-voxel guards.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <param name="includeEnd">Whether to include the end voxel in the traced line.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="results"/>, <paramref name="scratch"/> is null.</exception>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    /// <exception cref="System.OverflowException">The rectangular sample step count is unrepresentable.</exception>
    public static void TraceLineInto(
        GridWorld world,
        Vector3d start,
        Vector3d end,
        SwiftList<Voxel> results,
        GridTraceScratch scratch,
        Fixed64? padding = null,
        bool includeEnd = true)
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

    /// <summary>
    /// Traces a 2D XZ-plane line between two points in the supplied world, snapping them to grid coordinates.
    /// </summary>
    /// <remarks>
    /// This method maps <see cref="Vector2d.X"/> to world X, <see cref="Vector2d.Y"/> to world Z,
    /// and <paramref name="layerY"/> to world Y. The default layer is world Y = 0.
    /// </remarks>
    /// <param name="world">The world whose grids should be traced.</param>
    /// <param name="start">Starting XZ-plane position in world space.</param>
    /// <param name="end">Ending XZ-plane position in world space.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <param name="includeEnd">Whether to include the end voxel in the traced line.</param>
    /// <param name="layerY">The world Y layer to trace. Defaults to zero.</param>
    /// <returns>Grouped results whose voxel lists are lent until enumeration completes or is disposed.</returns>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    /// <exception cref="System.OverflowException">The rectangular sample step count is unrepresentable.</exception>
    public static IEnumerable<GridVoxelSet> TraceLine(
        GridWorld world,
        Vector2d start,
        Vector2d end,
        Fixed64? padding = null,
        bool includeEnd = true,
        Fixed64 layerY = default)
    {
        Vector3d start3D = GridPlane2d.ToWorld(start, layerY);
        Vector3d end3D = GridPlane2d.ToWorld(end, layerY);

        return TraceLine(world, start3D, end3D, padding, includeEnd);
    }

    /// <summary>
    /// Clears and fills caller-owned storage with voxels traced by a 2D XZ-plane line.
    /// </summary>
    /// <param name="world">The world whose grids should be traced.</param>
    /// <param name="start">Starting XZ-plane position in world space.</param>
    /// <param name="end">Ending XZ-plane position in world space.</param>
    /// <param name="results">Caller-owned storage that receives traced voxels.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <param name="includeEnd">Whether to include the end voxel in the traced line.</param>
    /// <param name="layerY">The world Y layer to trace. Defaults to zero.</param>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    /// <exception cref="System.OverflowException">The rectangular sample step count is unrepresentable.</exception>
    public static void TraceLineInto(
        GridWorld world,
        Vector2d start,
        Vector2d end,
        SwiftList<Voxel> results,
        Fixed64? padding = null,
        bool includeEnd = true,
        Fixed64 layerY = default)
    {
        Vector3d start3D = GridPlane2d.ToWorld(start, layerY);
        Vector3d end3D = GridPlane2d.ToWorld(end, layerY);

        TraceLineInto(world, start3D, end3D, results, padding, includeEnd);
    }

    /// <summary>
    /// Clears and fills caller-owned storage with voxels traced by a 2D XZ-plane line using caller-owned scratch collections.
    /// </summary>
    /// <param name="world">The world whose grids should be traced.</param>
    /// <param name="start">Starting XZ-plane position in world space.</param>
    /// <param name="end">Ending XZ-plane position in world space.</param>
    /// <param name="results">Caller-owned storage that receives traced voxels.</param>
    /// <param name="scratch">Reusable scratch storage for grid candidates and duplicate-voxel guards.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <param name="includeEnd">Whether to include the end voxel in the traced line.</param>
    /// <param name="layerY">The world Y layer to trace. Defaults to zero.</param>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    /// <exception cref="System.OverflowException">The rectangular sample step count is unrepresentable.</exception>
    public static void TraceLineInto(
        GridWorld world,
        Vector2d start,
        Vector2d end,
        SwiftList<Voxel> results,
        GridTraceScratch scratch,
        Fixed64? padding = null,
        bool includeEnd = true,
        Fixed64 layerY = default)
    {
        Vector3d start3D = GridPlane2d.ToWorld(start, layerY);
        Vector3d end3D = GridPlane2d.ToWorld(end, layerY);

        TraceLineInto(world, start3D, end3D, results, scratch, padding, includeEnd);
    }

    /// <summary>
    /// Retrieves the visible physical voxels covered by the given bounding area in the supplied world.
    /// </summary>
    /// <remarks>
    /// Each result lends a pooled voxel list until enumeration completes or is
    /// disposed. Copy contents before retaining them, or use <c>GetCoveredVoxelsInto</c>.
    /// </remarks>
    /// <param name="world">The owning world. World-space queries use only grids registered in this world.</param>
    /// <param name="boundsMin">The minimum world-space corner, in fixed-point world units.</param>
    /// <param name="boundsMax">The maximum world-space corner, in fixed-point world units.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <returns>Lazy grid groups containing borrowed pooled voxel lists. Consume or copy each group during enumeration; lists are released when enumeration completes or is disposed.</returns>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    public static IEnumerable<GridVoxelSet> GetCoveredVoxels(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        Fixed64? padding = null)
    {
        if (world == null || !world.IsActive)
            return System.Array.Empty<GridVoxelSet>();

        return GetEffectiveVoxelSets(world, boundsMin, boundsMax, padding, line: false, includeEnd: true);
    }

    /// <summary>
    /// Retrieves the visible physical voxels covered by the given XZ-plane bounding area on the supplied world Y layer.
    /// </summary>
    /// <param name="world">The world whose grids should be queried.</param>
    /// <param name="boundsMin">The 2D minimum corner whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="boundsMax">The 2D maximum corner whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="layerY">The world Y layer to cover. Defaults to zero.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <returns>Grouped results whose voxel lists are lent until enumeration completes or is disposed.</returns>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    public static IEnumerable<GridVoxelSet> GetCoveredVoxels(
        GridWorld world,
        Vector2d boundsMin,
        Vector2d boundsMax,
        Fixed64 layerY = default,
        Fixed64? padding = null)
    {
        (Vector3d min, Vector3d max) = GridPlane2d.ToWorldBounds(boundsMin, boundsMax, layerY);
        return GetCoveredVoxels(world, min, max, padding);
    }

    /// <summary>
    /// Retrieves the visible physical voxels covered by the given XZ-plane area on the supplied world Y layer.
    /// </summary>
    /// <param name="world">The world whose grids should be queried.</param>
    /// <param name="area">The 2D area whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="layerY">The world Y layer to cover. Defaults to zero.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <returns>Grouped results whose voxel lists are lent until enumeration completes or is disposed.</returns>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    public static IEnumerable<GridVoxelSet> GetCoveredVoxels(
        GridWorld world,
        FixedBoundArea area,
        Fixed64 layerY = default,
        Fixed64? padding = null)
    {
        return GetCoveredVoxels(world, area.Min, area.Max, layerY, padding);
    }

    /// <summary>
    /// Clears and fills caller-owned storage with voxels covered by the supplied bounding area.
    /// </summary>
    /// <param name="world">The world whose grids should be queried.</param>
    /// <param name="boundsMin">The minimum corner of the bounding area.</param>
    /// <param name="boundsMax">The maximum corner of the bounding area.</param>
    /// <param name="results">Caller-owned storage that receives covered voxels.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="results"/> is null.</exception>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    public static void GetCoveredVoxelsInto(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        SwiftList<Voxel> results,
        Fixed64? padding = null)
    {
        GridTraceScratch scratch = Pools.TraceScratchPool.Rent();
        try
        {
            GetCoveredVoxelsInto(world, boundsMin, boundsMax, results, scratch, padding);
        }
        finally
        {
            Pools.TraceScratchPool.Release(scratch);
        }
    }

    /// <summary>
    /// Clears and fills caller-owned storage with voxels covered by the supplied XZ-plane bounding area.
    /// </summary>
    /// <param name="world">The world whose grids should be queried.</param>
    /// <param name="boundsMin">The 2D minimum corner whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="boundsMax">The 2D maximum corner whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="results">Caller-owned storage that receives covered voxels.</param>
    /// <param name="layerY">The world Y layer to cover. Defaults to zero.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    public static void GetCoveredVoxelsInto(
        GridWorld world,
        Vector2d boundsMin,
        Vector2d boundsMax,
        SwiftList<Voxel> results,
        Fixed64 layerY = default,
        Fixed64? padding = null)
    {
        (Vector3d min, Vector3d max) = GridPlane2d.ToWorldBounds(boundsMin, boundsMax, layerY);
        GetCoveredVoxelsInto(world, min, max, results, padding);
    }

    /// <summary>
    /// Clears and fills caller-owned storage with voxels covered by the supplied XZ-plane area.
    /// </summary>
    /// <param name="world">The world whose grids should be queried.</param>
    /// <param name="area">The 2D area whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="results">Caller-owned storage that receives covered voxels.</param>
    /// <param name="layerY">The world Y layer to cover. Defaults to zero.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    public static void GetCoveredVoxelsInto(
        GridWorld world,
        FixedBoundArea area,
        SwiftList<Voxel> results,
        Fixed64 layerY = default,
        Fixed64? padding = null)
    {
        GetCoveredVoxelsInto(world, area.Min, area.Max, results, layerY, padding);
    }

    /// <summary>
    /// Clears and fills caller-owned storage using caller-owned scratch collections.
    /// </summary>
    /// <param name="world">The world whose grids should be queried.</param>
    /// <param name="boundsMin">The minimum corner of the bounding area.</param>
    /// <param name="boundsMax">The maximum corner of the bounding area.</param>
    /// <param name="results">Caller-owned storage that receives covered voxels.</param>
    /// <param name="scratch">Reusable scratch storage for grid candidates and duplicate-voxel guards.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="results"/>, <paramref name="scratch"/> is null.</exception>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    public static void GetCoveredVoxelsInto(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        SwiftList<Voxel> results,
        GridTraceScratch scratch,
        Fixed64? padding = null)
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

            if (grid.BoundsMin == grid.BoundsMax)
            {
                if (world.ResolveCellOwner(grid, grid.BoundsMin, owners) == grid)
                    AddCoveredGridVoxels(grid, queryMin, queryMax, results, scratch.VoxelRedundancy);
                continue;
            }

            // Congruent rectangular masks end on lattice centers. Containing both
            // clipped corners therefore includes all outward-snapped source centers.
            // On an exterior axis the corners can cross, bracketing the source edge.
            Vector3d lower = Vector3d.Max(grid.BoundsMin, queryMin);
            VoxelGrid cornerOwner = world.ResolveCellOwner(grid, lower, owners);
            if (cornerOwner != grid && cornerOwner.IsInBounds(Vector3d.Min(grid.BoundsMax, queryMax)))
                continue;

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

    /// <summary>
    /// Clears and fills caller-owned storage using caller-owned scratch collections for an XZ-plane bounding area.
    /// </summary>
    /// <param name="world">The world whose grids should be queried.</param>
    /// <param name="boundsMin">The 2D minimum corner whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="boundsMax">The 2D maximum corner whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="results">Caller-owned storage that receives covered voxels.</param>
    /// <param name="scratch">Reusable scratch storage for grid candidates and duplicate-voxel guards.</param>
    /// <param name="layerY">The world Y layer to cover. Defaults to zero.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    public static void GetCoveredVoxelsInto(
        GridWorld world,
        Vector2d boundsMin,
        Vector2d boundsMax,
        SwiftList<Voxel> results,
        GridTraceScratch scratch,
        Fixed64 layerY = default,
        Fixed64? padding = null)
    {
        (Vector3d min, Vector3d max) = GridPlane2d.ToWorldBounds(boundsMin, boundsMax, layerY);
        GetCoveredVoxelsInto(world, min, max, results, scratch, padding);
    }

    /// <summary>
    /// Clears and fills caller-owned storage using caller-owned scratch collections for an XZ-plane area.
    /// </summary>
    /// <param name="world">The world whose grids should be queried.</param>
    /// <param name="area">The 2D area whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="results">Caller-owned storage that receives covered voxels.</param>
    /// <param name="scratch">Reusable scratch storage for grid candidates and duplicate-voxel guards.</param>
    /// <param name="layerY">The world Y layer to cover. Defaults to zero.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <exception cref="System.NotSupportedException">The query region admits unsupported overlapping cell lattices.</exception>
    public static void GetCoveredVoxelsInto(
        GridWorld world,
        FixedBoundArea area,
        SwiftList<Voxel> results,
        GridTraceScratch scratch,
        Fixed64 layerY = default,
        Fixed64? padding = null)
    {
        GetCoveredVoxelsInto(world, area.Min, area.Max, results, scratch, layerY, padding);
    }

    /// <summary>
    /// Retrieves all scan cells within the given bounding area across relevant grids in the supplied world.
    /// </summary>
    /// <param name="world">The world whose grids should be queried.</param>
    /// <param name="boundsMin">The minimum corner of the bounding area.</param>
    /// <param name="boundsMax">The maximum corner of the bounding area.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <returns>An enumerable of covered scan cells grouped by grid.</returns>
    public static IEnumerable<ScanCell> GetCoveredScanCells(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        Fixed64? padding = null)
    {
        if (world == null || !world.IsActive)
            return System.Array.Empty<ScanCell>();

        return GetCoveredScanCellsIterator(world, boundsMin, boundsMax, padding);
    }

    /// <summary>
    /// Retrieves all scan cells within the given XZ-plane bounding area on the supplied world Y layer.
    /// </summary>
    /// <param name="world">The world whose grids should be queried.</param>
    /// <param name="boundsMin">The 2D minimum corner whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="boundsMax">The 2D maximum corner whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="layerY">The world Y layer to cover. Defaults to zero.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <returns>An enumerable of covered scan cells grouped by grid.</returns>
    public static IEnumerable<ScanCell> GetCoveredScanCells(
        GridWorld world,
        Vector2d boundsMin,
        Vector2d boundsMax,
        Fixed64 layerY = default,
        Fixed64? padding = null)
    {
        (Vector3d min, Vector3d max) = GridPlane2d.ToWorldBounds(boundsMin, boundsMax, layerY);
        return GetCoveredScanCells(world, min, max, padding);
    }

    /// <summary>
    /// Retrieves all scan cells within the given XZ-plane area on the supplied world Y layer.
    /// </summary>
    /// <param name="world">The world whose grids should be queried.</param>
    /// <param name="area">The 2D area whose X component maps to world X and Y component maps to world Z.</param>
    /// <param name="layerY">The world Y layer to cover. Defaults to zero.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <returns>An enumerable of covered scan cells grouped by grid.</returns>
    public static IEnumerable<ScanCell> GetCoveredScanCells(
        GridWorld world,
        FixedBoundArea area,
        Fixed64 layerY = default,
        Fixed64? padding = null)
    {
        return GetCoveredScanCells(world, area.Min, area.Max, layerY, padding);
    }

    /// <summary>
    /// Clears and fills caller-owned storage with scan cells covered by the supplied bounding area.
    /// </summary>
    /// <param name="world">The owning world. World-space queries use only grids registered in this world.</param>
    /// <param name="boundsMin">The minimum world-space corner, in fixed-point world units.</param>
    /// <param name="boundsMax">The maximum world-space corner, in fixed-point world units.</param>
    /// <param name="results">Caller-owned output storage. The call clears existing elements before filling it; the collection is not retained.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="results"/> is null.</exception>
    public static void GetCoveredScanCellsInto(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        SwiftList<ScanCell> results,
        Fixed64? padding = null)
    {
        ChronicleGuard.ThrowIfNull(results, nameof(results));

        results.Clear();
        if (world == null || !world.IsActive)
            return;

        AddCoveredScanCellsTo(world, boundsMin, boundsMax, results, padding);
    }

    /// <summary>
    /// Clears and fills caller-owned storage with scan cells covered by the supplied XZ-plane bounding area.
    /// </summary>
    /// <param name="world">The owning world. World-space queries use only grids registered in this world.</param>
    /// <param name="boundsMin">The minimum world-space corner, in fixed-point world units.</param>
    /// <param name="boundsMax">The maximum world-space corner, in fixed-point world units.</param>
    /// <param name="results">Caller-owned output storage. The call clears existing elements before filling it; the collection is not retained.</param>
    /// <param name="layerY">The world Y position used to resolve the planar layer; defaults to zero.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    public static void GetCoveredScanCellsInto(
        GridWorld world,
        Vector2d boundsMin,
        Vector2d boundsMax,
        SwiftList<ScanCell> results,
        Fixed64 layerY = default,
        Fixed64? padding = null)
    {
        (Vector3d min, Vector3d max) = GridPlane2d.ToWorldBounds(boundsMin, boundsMax, layerY);
        GetCoveredScanCellsInto(world, min, max, results, padding);
    }

    /// <summary>
    /// Clears and fills caller-owned storage with scan cells covered by the supplied XZ-plane area.
    /// </summary>
    /// <param name="world">The owning world. World-space queries use only grids registered in this world.</param>
    /// <param name="area">The world-space X/Z area; its Y components represent world Z.</param>
    /// <param name="results">Caller-owned output storage. The call clears existing elements before filling it; the collection is not retained.</param>
    /// <param name="layerY">The world Y position used to resolve the planar layer; defaults to zero.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    public static void GetCoveredScanCellsInto(
        GridWorld world,
        FixedBoundArea area,
        SwiftList<ScanCell> results,
        Fixed64 layerY = default,
        Fixed64? padding = null)
    {
        GetCoveredScanCellsInto(world, area.Min, area.Max, results, layerY, padding);
    }

    /// <summary>
    /// Clears and fills caller-owned storage using caller-owned scratch collections.
    /// </summary>
    /// <param name="world">The owning world. World-space queries use only grids registered in this world.</param>
    /// <param name="boundsMin">The minimum world-space corner, in fixed-point world units.</param>
    /// <param name="boundsMax">The maximum world-space corner, in fixed-point world units.</param>
    /// <param name="results">Caller-owned output storage. The call clears existing elements before filling it; the collection is not retained.</param>
    /// <param name="scratch">Reusable caller-owned scratch. Contents are cleared during the call; capacity is retained. Do not share it between concurrent or reentrant calls.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="results"/>, <paramref name="scratch"/> is null.</exception>
    public static void GetCoveredScanCellsInto(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        SwiftList<ScanCell> results,
        GridScanScratch scratch,
        Fixed64? padding = null)
    {
        ChronicleGuard.ThrowIfNull(results, nameof(results));
        ChronicleGuard.ThrowIfNull(scratch, nameof(scratch));

        results.Clear();
        if (world == null || !world.IsActive)
            return;

        AddCoveredScanCellsTo(world, boundsMin, boundsMax, results, scratch, padding);
    }

    /// <summary>
    /// Clears and fills caller-owned storage using caller-owned scratch collections for an XZ-plane bounding area.
    /// </summary>
    /// <param name="world">The owning world. World-space queries use only grids registered in this world.</param>
    /// <param name="boundsMin">The minimum world-space corner, in fixed-point world units.</param>
    /// <param name="boundsMax">The maximum world-space corner, in fixed-point world units.</param>
    /// <param name="results">Caller-owned output storage. The call clears existing elements before filling it; the collection is not retained.</param>
    /// <param name="scratch">Reusable caller-owned scratch. Contents are cleared during the call; capacity is retained. Do not share it between concurrent or reentrant calls.</param>
    /// <param name="layerY">The world Y position used to resolve the planar layer; defaults to zero.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    public static void GetCoveredScanCellsInto(
        GridWorld world,
        Vector2d boundsMin,
        Vector2d boundsMax,
        SwiftList<ScanCell> results,
        GridScanScratch scratch,
        Fixed64 layerY = default,
        Fixed64? padding = null)
    {
        (Vector3d min, Vector3d max) = GridPlane2d.ToWorldBounds(boundsMin, boundsMax, layerY);
        GetCoveredScanCellsInto(world, min, max, results, scratch, padding);
    }

    /// <summary>
    /// Clears and fills caller-owned storage using caller-owned scratch collections for an XZ-plane area.
    /// </summary>
    /// <param name="world">The owning world. World-space queries use only grids registered in this world.</param>
    /// <param name="area">The world-space X/Z area; its Y components represent world Z.</param>
    /// <param name="results">Caller-owned output storage. The call clears existing elements before filling it; the collection is not retained.</param>
    /// <param name="scratch">Reusable caller-owned scratch. Contents are cleared during the call; capacity is retained. Do not share it between concurrent or reentrant calls.</param>
    /// <param name="layerY">The world Y position used to resolve the planar layer; defaults to zero.</param>
    /// <param name="padding">Optional positive expansion in world units, subtracted from the first corner and added to the second before normalization. Null, zero, and negative values use zero.</param>
    public static void GetCoveredScanCellsInto(
        GridWorld world,
        FixedBoundArea area,
        SwiftList<ScanCell> results,
        GridScanScratch scratch,
        Fixed64 layerY = default,
        Fixed64? padding = null)
    {
        GetCoveredScanCellsInto(world, area.Min, area.Max, results, scratch, layerY, padding);
    }

    /// <summary>
    /// Appends covered scan cells without allocating an iterator for hot-path callers.
    /// </summary>
    internal static void AddCoveredScanCellsTo(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        SwiftList<ScanCell> scanCells,
        Fixed64? padding = null)
    {
        SwiftHashSet<ScanCell> voxelRedundancyCheck = SwiftHashSetPool<ScanCell>.Shared.Rent();
        SwiftList<ushort> candidateGrids = SwiftListPool<ushort>.Shared.Rent();

        try
        {
            AddCoveredScanCellsCore(
                world,
                boundsMin,
                boundsMax,
                scanCells,
                candidateGrids,
                voxelRedundancyCheck,
                padding);
        }
        finally
        {
            SwiftHashSetPool<ScanCell>.Shared.Release(voxelRedundancyCheck);
            SwiftListPool<ushort>.Shared.Release(candidateGrids);
        }
    }

    /// <summary>
    /// Appends covered scan cells using caller-owned scratch state for allocation-sensitive scans.
    /// </summary>
    internal static void AddCoveredScanCellsTo(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        SwiftList<ScanCell> scanCells,
        GridScanScratch scratch,
        Fixed64? padding = null)
    {
        scratch.Clear();
        AddCoveredScanCellsCore(
            world,
            boundsMin,
            boundsMax,
            scanCells,
            scratch.CandidateGrids,
            scratch.ScanCellRedundancy,
            padding);
    }

    /// <summary>
    /// Appends covered voxels using caller-owned scratch state for allocation-sensitive coverage scans.
    /// </summary>
    internal static void AddCoveredVoxelsTo(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        SwiftList<Voxel> voxels,
        GridTraceScratch scratch,
        Fixed64? padding = null)
    {
        scratch.Clear();
        AddCoveredVoxelsCore(
            world,
            boundsMin,
            boundsMax,
            voxels,
            scratch.CandidateGrids,
            scratch.VoxelRedundancy,
            padding);
    }

    private static void AddCoveredVoxelsCore(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        SwiftList<Voxel> voxels,
        SwiftList<ushort> candidateGrids,
        SwiftHashSet<Voxel> voxelRedundancyCheck,
        Fixed64? padding = null)
    {
        (Vector3d queryMin, Vector3d queryMax) =
            CreatePaddedOrderedBounds(boundsMin, boundsMax, padding);
        (Vector3d candidateMin, Vector3d candidateMax) =
            ExpandOrderedBounds(queryMin, queryMax, world.MaxTopologyCellEdge);

        _ = world.CollectGridCandidates(
            candidateMin,
            candidateMax,
            candidateGrids,
            GridWorld.MaxGrids);
        foreach (ushort gridIndex in candidateGrids)
        {
            AddCoveredGridVoxels(
                world.ActiveGrids[gridIndex],
                queryMin,
                queryMax,
                voxels,
                voxelRedundancyCheck);
        }
    }

    private static void AddCoveredScanCellsCore(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        SwiftList<ScanCell> scanCells,
        SwiftList<ushort> candidateGrids,
        SwiftHashSet<ScanCell> voxelRedundancyCheck,
        Fixed64? padding = null)
    {
        (Vector3d queryMin, Vector3d queryMax) =
            CreatePaddedOrderedBounds(boundsMin, boundsMax, padding);
        (Vector3d candidateMin, Vector3d candidateMax) =
            ExpandOrderedBounds(queryMin, queryMax, world.MaxTopologyCellEdge);
        _ = world.CollectGridCandidates(
            candidateMin,
            candidateMax,
            candidateGrids,
            GridWorld.MaxGrids);
        foreach (ushort gridIndex in candidateGrids)
        {
            AddCoveredScanCellsForGrid(
                world.ActiveGrids[gridIndex],
                queryMin,
                queryMax,
                scanCells,
                voxelRedundancyCheck);
        }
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

    private static IEnumerable<GridVoxelSet> GetEffectiveVoxelSets(GridWorld world, Vector3d first, Vector3d second,
        Fixed64? padding, bool line, bool includeEnd)
    {
        // With a single resident, native grouped traversal already produces the effective result.
        // Check at enumeration time so registrations published after iterator creation participate.
        if (world.ActiveGrids.Count <= 1)
        {
            IEnumerable<GridVoxelSet> resident = line
                ? TraceLineIterator(world, first, second, padding, includeEnd)
                : GetCoveredVoxelsIterator(world, first, second, padding);
            foreach (GridVoxelSet group in resident)
                yield return group;
            yield break;
        }

        SwiftList<GridVoxelSet> groups = SwiftListPool<GridVoxelSet>.Shared.Rent();
        SwiftList<Voxel> voxels = SwiftListPool<Voxel>.Shared.Rent();
        SwiftDictionary<ushort, SwiftList<Voxel>> bySlot = SwiftDictionaryPool<ushort, SwiftList<Voxel>>.Shared.Rent();
        try
        {
            if (line)
                TraceLineInto(world, first, second, voxels, padding, includeEnd);
            else
                GetCoveredVoxelsInto(world, first, second, voxels, padding);

            foreach (Voxel voxel in voxels)
            {
                if (!bySlot.TryGetValue(voxel.GridIndex, out SwiftList<Voxel> group))
                {
                    group = SwiftListPool<Voxel>.Shared.Rent();
                    groups.Add(new GridVoxelSet(world.ActiveGrids[voxel.GridIndex], group));
                    bySlot.Add(voxel.GridIndex, group);
                }
                group.Add(voxel);
            }
            foreach (GridVoxelSet group in groups)
                yield return group;
        }
        finally
        {
            SwiftDictionaryPool<ushort, SwiftList<Voxel>>.Shared.Release(bySlot);
            SwiftListPool<Voxel>.Shared.Release(voxels);
            ReleaseGridVoxelSets(groups);
        }
    }

    private static IEnumerable<GridVoxelSet> GetCoveredVoxelsIterator(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        Fixed64? padding)
    {
        SwiftList<GridVoxelSet> gridVoxelSets = SwiftListPool<GridVoxelSet>.Shared.Rent();
        SwiftHashSet<Voxel> voxelRedundancyCheck = SwiftHashSetPool<Voxel>.Shared.Rent();
        SwiftList<ushort> candidateGrids = SwiftListPool<ushort>.Shared.Rent();

        try
        {
            AddCoveredVoxelsToMapping(
                world,
                boundsMin,
                boundsMax,
                padding,
                gridVoxelSets,
                voxelRedundancyCheck,
                candidateGrids);

            foreach (GridVoxelSet gridVoxelSet in gridVoxelSets)
                yield return gridVoxelSet;
        }
        finally
        {
            ReleaseGridVoxelSets(gridVoxelSets);
            SwiftHashSetPool<Voxel>.Shared.Release(voxelRedundancyCheck);
            SwiftListPool<ushort>.Shared.Release(candidateGrids);
        }
    }

    private static void AddCoveredVoxelsToMapping(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        Fixed64? padding,
        SwiftList<GridVoxelSet> gridVoxelSets,
        SwiftHashSet<Voxel> voxelRedundancyCheck,
        SwiftList<ushort> candidateGrids)
    {
        (Vector3d queryMin, Vector3d queryMax) =
            CreatePaddedOrderedBounds(boundsMin, boundsMax, padding);
        (Vector3d candidateMin, Vector3d candidateMax) =
            ExpandOrderedBounds(queryMin, queryMax, world.MaxTopologyCellEdge);

        _ = world.CollectGridCandidates(
            candidateMin,
            candidateMax,
            candidateGrids,
            GridWorld.MaxGrids);
        foreach (ushort gridIndex in candidateGrids)
        {
            AddCoveredVoxelsForGrid(
                world.ActiveGrids[gridIndex],
                queryMin,
                queryMax,
                gridVoxelSets,
                voxelRedundancyCheck);
        }
    }

    private static IEnumerable<ScanCell> GetCoveredScanCellsIterator(
        GridWorld world,
        Vector3d boundsMin,
        Vector3d boundsMax,
        Fixed64? padding)
    {
        SwiftList<ScanCell> scanCells = SwiftListPool<ScanCell>.Shared.Rent();
        SwiftHashSet<ScanCell> voxelRedundancyCheck = SwiftHashSetPool<ScanCell>.Shared.Rent();
        SwiftList<ushort> candidateGrids = SwiftListPool<ushort>.Shared.Rent();

        try
        {
            AddCoveredScanCellsCore(
                world,
                boundsMin,
                boundsMax,
                scanCells,
                candidateGrids,
                voxelRedundancyCheck,
                padding);

            foreach (ScanCell scanCell in scanCells)
                yield return scanCell;
        }
        finally
        {
            SwiftListPool<ScanCell>.Shared.Release(scanCells);
            SwiftHashSetPool<ScanCell>.Shared.Release(voxelRedundancyCheck);
            SwiftListPool<ushort>.Shared.Release(candidateGrids);
        }
    }
}
