//=======================================================================
// GridScanManager.Resident.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp;
using GridForge.Spatial;
using SwiftCollections;

namespace GridForge.Grids;

/// <content>Provides occupant scans across resident grids, including hidden registrations.</content>
public static partial class GridScanManager
{
    /// <summary>Queries occupants registered on any matching grid, including grids covered by an overlay.</summary>
    public static class Resident
    {
        /// <summary>Collects matching occupants from every resident grid within a world-space sphere.</summary>
        /// <typeparam name="T">The occupant type to include. Use <see cref="IVoxelOccupant"/> for every type.</typeparam>
        /// <param name="world">The owning world. A null or inactive world yields an empty result.</param>
        /// <param name="position">Center of the search in world coordinates.</param>
        /// <param name="radius">Nonnegative search radius, inclusive of the boundary.</param>
        /// <param name="results">Caller-owned list cleared before the scan. Distinct registrations can yield the same occupant.</param>
        /// <param name="scratch">Caller-owned temporary storage, exclusive to this scan.</param>
        /// <param name="occupantCondition">Optional occupant predicate.</param>
        /// <param name="groupCondition">Optional occupant group predicate.</param>
        public static void ScanRadiusInto<T>(GridWorld world, Vector3d position, Fixed64 radius,
            SwiftList<T> results, GridScanScratch scratch, Func<IVoxelOccupant, bool>? occupantCondition = null,
            Func<byte, bool>? groupCondition = null) where T : IVoxelOccupant =>
            ScanRadiusCore(world, position, radius, results, scratch, planar: false, effective: false, occupantCondition, groupCondition);

        /// <summary>Collects matching occupants from every resident grid within an XZ circle on the selected world Y layer.</summary>
        /// <typeparam name="T">The occupant type to include. Use <see cref="IVoxelOccupant"/> for every type.</typeparam>
        /// <param name="world">The owning world. A null or inactive world yields an empty result.</param>
        /// <param name="position">Center of the search in world XZ coordinates.</param>
        /// <param name="radius">Nonnegative horizontal search radius, inclusive of the boundary.</param>
        /// <param name="results">Caller-owned list cleared before the scan. Distinct registrations can yield the same occupant.</param>
        /// <param name="scratch">Caller-owned temporary storage, exclusive to this scan.</param>
        /// <param name="layerY">World Y position used to select the voxel layer in each grid.</param>
        /// <param name="occupantCondition">Optional occupant predicate.</param>
        /// <param name="groupCondition">Optional occupant group predicate.</param>
        public static void ScanRadiusInto<T>(GridWorld world, Vector2d position, Fixed64 radius,
            SwiftList<T> results, GridScanScratch scratch, Fixed64 layerY = default,
            Func<IVoxelOccupant, bool>? occupantCondition = null, Func<byte, bool>? groupCondition = null) where T : IVoxelOccupant =>
            ScanRadiusCore(world, GridPlane2d.ToWorld(position, layerY), radius, results, scratch, planar: true, effective: false, occupantCondition, groupCondition);

        /// <summary>Collects registration matches and squared distances from every resident grid within a world-space sphere.</summary>
        /// <typeparam name="T">The occupant type to include. Use <see cref="IVoxelOccupant"/> for every type.</typeparam>
        /// <param name="world">The owning world. A null or inactive world yields an empty result.</param>
        /// <param name="position">Center of the search in world coordinates.</param>
        /// <param name="radius">Nonnegative search radius, inclusive of the boundary.</param>
        /// <param name="results">Caller-owned hit buffer cleared before scanning. Each registration yields a separate hit.</param>
        /// <param name="scratch">Caller-owned temporary storage, exclusive to this scan.</param>
        /// <param name="occupantCondition">Optional occupant predicate.</param>
        /// <param name="groupCondition">Optional occupant group predicate.</param>
        public static void ScanRadiusHitsInto<T>(GridWorld world, Vector3d position, Fixed64 radius,
            SwiftList<OccupantHit<T>> results, GridScanScratch scratch, Func<IVoxelOccupant, bool>? occupantCondition = null,
            Func<byte, bool>? groupCondition = null) where T : IVoxelOccupant =>
            ScanRadiusHitsCore(world, position, radius, results, scratch, planar: false, occupantCondition, groupCondition);

        /// <summary>Collects registration matches and squared distances from every resident grid within an XZ circle on the selected world Y layer.</summary>
        /// <typeparam name="T">The occupant type to include. Use <see cref="IVoxelOccupant"/> for every type.</typeparam>
        /// <param name="world">The owning world. A null or inactive world yields an empty result.</param>
        /// <param name="position">Center of the search in world XZ coordinates.</param>
        /// <param name="radius">Nonnegative horizontal search radius, inclusive of the boundary.</param>
        /// <param name="results">Caller-owned hit buffer cleared before scanning. Each registration yields a separate hit.</param>
        /// <param name="scratch">Caller-owned temporary storage, exclusive to this scan.</param>
        /// <param name="layerY">World Y position used to select the voxel layer in each grid.</param>
        /// <param name="occupantCondition">Optional occupant predicate.</param>
        /// <param name="groupCondition">Optional occupant group predicate.</param>
        public static void ScanRadiusHitsInto<T>(GridWorld world, Vector2d position, Fixed64 radius,
            SwiftList<OccupantHit<T>> results, GridScanScratch scratch, Fixed64 layerY = default,
            Func<IVoxelOccupant, bool>? occupantCondition = null, Func<byte, bool>? groupCondition = null) where T : IVoxelOccupant =>
            ScanRadiusHitsCore(world, GridPlane2d.ToWorld(position, layerY), radius, results, scratch, planar: true, occupantCondition, groupCondition);

        // Keep the choice of result outside the per-occupant loop. Resident hits
        // never require the visibility pass used by effective world queries.
        private static void ScanRadiusHitsCore<T>(GridWorld world, Vector3d center, Fixed64 radius,
            SwiftList<OccupantHit<T>> results, GridScanScratch scratch, bool planar,
            Func<IVoxelOccupant, bool>? occupantCondition, Func<byte, bool>? groupCondition) where T : IVoxelOccupant
        {
            if (!PrepareRadiusScan(world, center, radius, results, scratch, planar, out _, out _))
                return;

            Fixed64 squaredRadius = radius * radius;
            foreach (ScanCell cell in scratch.ScanCells)
            {
                int? layer = planar ? GetScanCellLocalLayerY(world, cell, center.Y) : null;
                cell.AddResidentHits(results, center, squaredRadius, layer, occupantCondition, groupCondition);
            }
        }
    }
}
