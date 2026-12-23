//=======================================================================
// GridTracer.PlanarNavigationBody.Geometry.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp;
using FixedMathSharp.Geometry;
using GridForge.Configuration;
using GridForge.Grids;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;

namespace GridForge.Utility;

/// <content>Owns planar-only footprint geometry and finite lattice-union closure.</content>
public static partial class GridTracer
{
    /// <summary>Tests whether two cell footprints are coincident or exact planar coverage neighbors.</summary>
    /// <remarks>Uses the source grid's quantized forward topology. Vertical layers and physical voxel presence are ignored.</remarks>
    /// <param name="sourceGrid">The offline normalized source configuration; no live world is required.</param>
    /// <param name="source">The source X/Q and Z/R local address. The Y/layer component is ignored.</param>
    /// <param name="targetGrid">The offline normalized target configuration; no live world is required.</param>
    /// <param name="target">The target X/Q and Z/R local address. The Y/layer component is ignored.</param>
    /// <returns>True when the normalized selected cells coincide or share an admissible planar seam; false for unsupported or unrepresentable geometry.</returns>
    public static bool ArePlanarCoverageNeighborsOrCoincident(in NormalizedGridConfiguration sourceGrid, VoxelIndex source,
        in NormalizedGridConfiguration targetGrid, VoxelIndex target)
    {
        if (!TryGetPlanarProofPrism(sourceGrid, source, out GridCellPrism from)
            || !TryGetPlanarProofPrism(targetGrid, target, out GridCellPrism to))
            return false;

        Span<GridCellPrism> closure = stackalloc GridCellPrism[4];
        return GetPlanarNavigationClosure(sourceGrid.Topology!, from, to, closure) != 0;
    }

    private static bool TryGetPlanarProofPrism(in NormalizedGridConfiguration grid, VoxelIndex index, out GridCellPrism prism)
    {
        index = new VoxelIndex(index.x, 0, index.z);
        if (!grid.IsValidIndex(index))
        {
            prism = default;
            return false;
        }

        IGridTopology topology = grid.Topology!;
        return TryCreatePlanarProofPrism(topology, topology.GetWorldPosition(grid.Configuration.BoundsMin, index), out prism);
    }

    private static bool MatchesPlanarEndpoint(GridWorld world, VoxelGrid grid, int layer, WorldVoxelIndex endpoint) =>
        endpoint.WorldSpawnToken == world.SpawnToken && endpoint.GridIndex == grid.GridIndex
        && endpoint.GridSpawnToken == grid.SpawnToken && endpoint.VoxelIndex.y == layer
        && endpoint.VoxelIndex.x >= 0 && endpoint.VoxelIndex.x < grid.Width
        && endpoint.VoxelIndex.z >= 0 && endpoint.VoxelIndex.z < grid.Length;

    private static bool TryCreatePlanarBodyBounds(Vector2d start, Vector2d end, Fixed64 axis, Fixed64 radius,
        out Vector2d min, out Vector2d max)
    {
        min = default;
        max = default;
        // Only the broad phase rounds outward; the exact relation retains an odd half-axis.
        Fixed64 halfAxis = Fixed64.FromRaw((axis.m_rawValue >> 1) + (axis.m_rawValue & 1));
        if (!Fixed64.TryAdd(halfAxis, radius, out Fixed64 extent)
            || !Fixed64.TrySubtract(FixedMath.Min(start.X, end.X), radius, out Fixed64 minX)
            || !Fixed64.TryAdd(FixedMath.Max(start.X, end.X), radius, out Fixed64 maxX)
            || !Fixed64.TrySubtract(FixedMath.Min(start.Y, end.Y), extent, out Fixed64 minZ)
            || !Fixed64.TryAdd(FixedMath.Max(start.Y, end.Y), extent, out Fixed64 maxZ))
            return false;
        min = new Vector2d(minX, minZ);
        max = new Vector2d(maxX, maxZ);
        return true;
    }

    private static bool TryExpandPlanarCandidateBounds(VoxelGrid grid, Vector2d min, Vector2d max,
        out Vector2d candidateMin, out Vector2d candidateMax)
    {
        candidateMin = default;
        candidateMax = default;
        GridTopologyMetrics metrics = grid.Configuration.TopologyMetrics;
        Fixed64 x = grid.Configuration.TopologyKind == GridTopologyKind.HexPrism ? metrics.CellRadius : metrics.CellWidth * Fixed64.Half;
        Fixed64 z = grid.Configuration.TopologyKind == GridTopologyKind.HexPrism ? metrics.CellRadius : metrics.CellLength * Fixed64.Half;
        if (!Fixed64.TrySubtract(min.X, x, out Fixed64 minX) || !Fixed64.TryAdd(max.X, x, out Fixed64 maxX)
            || !Fixed64.TrySubtract(min.Y, z, out Fixed64 minZ) || !Fixed64.TryAdd(max.Y, z, out Fixed64 maxZ))
            return false;
        candidateMin = new Vector2d(minX, minZ);
        candidateMax = new Vector2d(maxX, maxZ);
        return true;
    }

    private static bool TryCreatePlanarProofPrism(IGridTopology topology, Vector3d center, out GridCellPrism prism)
    {
        GridTopologyMetrics metrics = topology.Metrics;
        // This is an internal footprint key, not a physical prism or a rotated world.
        // Removing Y and thickness lets the existing exact-alternative proof compare planar geometry.
        GridTopologyMetrics planar = new GridTopologyMetrics(metrics.CellRadius, metrics.CellWidth, Fixed64.One, metrics.CellLength, metrics.HexOrientation);
        return GridCellGeometry.TryCreatePrism(topology.Kind, planar,
            new Vector3d(center.X, Fixed64.Zero, center.Z), default, out prism);
    }

    private static bool HasClosedPlanarBodyContact(in GridCellPrism prism, Vector2d center, Fixed64 axis, Fixed64 radius)
    {
        if (prism.Contains(new Vector3d(center.X, Fixed64.Zero, center.Y)))
            return true;

        Span<Vector2d> offsets = stackalloc Vector2d[6];
        Vector2d origin = prism.Center.ToVector2d();
        for (int i = 0; i < prism.FootprintVertexCount; i++)
            offsets[i] = prism.GetFootprintVertex(i) - origin;
        return FixedConvex2dRelations.IntersectsUprightCapsule(center, axis, radius,
            origin, offsets[..prism.FootprintVertexCount]);
    }

    private static bool HasStrictPlanarBodyOverlap(in GridCellPrism prism, Vector2d start, Vector2d end,
        Fixed64 axis, Fixed64 radius, Vector2d queryMin, Vector2d queryMax)
    {
        // The sweep bounds round outward even for an odd raw axis. A shared
        // boundary cannot give strict overlap. Closed endpoint tests stay separate.
        var bounds = prism.GetAabb();
        if (queryMax.X <= bounds.Min.X || queryMin.X >= bounds.Max.X
            || queryMax.Y <= bounds.Min.Z || queryMin.Y >= bounds.Max.Z)
            return false;

        // If the center stays inside a rectangle on one axis, the other
        // projection decides overlap. Rounding an odd half-axis outward
        // crosses no representable edge. Corners and hexes need the full test.
        if (prism.TopologyKind == GridTopologyKind.RectangularPrism
            && (InsideSpan(start.X, end.X, bounds.Min.X, bounds.Max.X)
                || InsideSpan(start.Y, end.Y, bounds.Min.Z, bounds.Max.Z)))
            return true;

        Span<Vector2d> offsets = stackalloc Vector2d[6];
        Vector2d origin = prism.Center.ToVector2d();
        for (int i = 0; i < prism.FootprintVertexCount; i++)
            offsets[i] = prism.GetFootprintVertex(i) - origin;
        return FixedConvex2dRelations.IntersectsSweptUprightCapsuleStrict(start, end, axis, radius, origin, offsets[..prism.FootprintVertexCount]);
    }

    private static bool InsideSpan(Fixed64 start, Fixed64 end, Fixed64 min, Fixed64 max) =>
        FixedMath.Min(start, end) >= min & FixedMath.Max(start, end) <= max;

    private static int GetPlanarNavigationClosure(IGridTopology topology, in GridCellPrism source, in GridCellPrism target, Span<GridCellPrism> closure)
    {
        closure[0] = source;
        if (AreSameNavigationBodyPrism(source, target))
            return 1;
        for (int slot = 0; slot < topology.NeighborSlotCount; slot++)
        {
            VoxelIndex offset = topology.GetNeighborOffset(slot);
            if (offset.y != 0)
                continue;
            if (!Vector3d.TryAdd(source.Center, topology.GetWorldOffset((offset.x, 0, offset.z)), out Vector3d center)
                || !TryCreatePlanarProofPrism(topology, center, out GridCellPrism neighbor))
                return 0;
            if (!AreSameNavigationBodyPrism(neighbor, target))
                continue;
            closure[1] = target;
            if (topology.Kind != GridTopologyKind.RectangularPrism || offset.x == 0 || offset.z == 0)
                return 2;
            // Each rectangular axis bound is already represented by source or target.
            // Their Cartesian combinations add no new arithmetic or topology dimension.
            _ = TryCreatePlanarProofPrism(topology, new Vector3d(source.Center.X, Fixed64.Zero, target.Center.Z), out closure[2]);
            _ = TryCreatePlanarProofPrism(topology, new Vector3d(target.Center.X, Fixed64.Zero, source.Center.Z), out closure[3]);
            return 4;
        }
        return 0;
    }

    private static GridNavigationBodyTraceStatus ClosePlanarBodyUnion(VoxelGrid sourceGrid, int sourceCandidate, int targetCandidate,
        Vector2d start, Vector2d end, Fixed64 axis, Fixed64 radius, Vector2d queryMin, Vector2d queryMax,
        GridNavigationBodyTraceScratch scratch)
    {
        SwiftList<GridNavigationBodyTraceCandidate> candidates = scratch.AddressCandidates;
        bool pinBoth = targetCandidate != sourceCandidate
            && AreSameNavigationBodyPrism(candidates[sourceCandidate].Prism, candidates[targetCandidate].Prism);
        if (scratch.UnionMembers.Capacity < (pinBoth ? 2 : 1))
            return GridNavigationBodyTraceStatus.AddressLimitExceeded;
        AddNavigationBodyUnionMember(candidates, scratch.UnionMembers, sourceCandidate);
        if (pinBoth)
            AddNavigationBodyUnionMember(candidates, scratch.UnionMembers, targetCandidate);
        for (int i = 0; i < scratch.UnionMembers.Count; i++)
        {
            GridCellPrism member = candidates[scratch.UnionMembers[i]].Prism;
            for (int slot = 0; slot < sourceGrid.Topology.NeighborSlotCount; slot++)
            {
                VoxelIndex offset = sourceGrid.Topology.GetNeighborOffset(slot);
                if (offset.y != 0)
                    continue;
                if (!Vector3d.TryAdd(member.Center, sourceGrid.Topology.GetWorldOffset((offset.x, 0, offset.z)), out Vector3d center)
                    || !TryCreatePlanarProofPrism(sourceGrid.Topology, center, out GridCellPrism neighbor))
                    return GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry;
                int match = FindBestMatchingNavigationBodyPrism(candidates, neighbor, sourceCandidate, targetCandidate);
                if (match < 0)
                {
                    if (HasStrictPlanarBodyOverlap(neighbor, start, end, axis, radius, queryMin, queryMax))
                        return GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry;
                    continue;
                }
                if (!candidates[match].IsVisited && !TryAddPlanarUnionMember(scratch, match))
                    return GridNavigationBodyTraceStatus.AddressLimitExceeded;
            }
        }
        // A distinct target is either pinned above or an admitted immediate source
        // neighbor, so the first closure iteration necessarily visits it.
        return GridNavigationBodyTraceStatus.Complete;
    }

    private static bool TryAddPlanarUnionMember(GridNavigationBodyTraceScratch scratch, int index)
    {
        if (scratch.UnionMembers.Count == scratch.UnionMembers.Capacity)
            return false;
        AddNavigationBodyUnionMember(scratch.AddressCandidates, scratch.UnionMembers, index);
        return true;
    }
}
