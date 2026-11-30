//=======================================================================
// GridCellGeometry.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Runtime.CompilerServices;
using FixedMathSharp;
using FixedMathSharp.Geometry;
using GridForge.Grids.Storage;
using GridForge.Spatial;
using SwiftCollections;

namespace GridForge.Grids.Topology;

/// <summary>
/// Builds exact topology-owned cell prisms and contact manifolds without floating-point conversion.
/// </summary>
public static partial class GridCellGeometry
{
    private const int MaximumIntersectionCandidateCount = 48;

    /// <summary>
    /// Attempts to build the exact prism for one physical voxel in an active grid.
    /// </summary>
    /// <param name="grid">The grid to query or mutate. Voxel references supplied with it must belong to its current generation.</param>
    /// <param name="index">The topology-local voxel address.</param>
    /// <param name="prism">The exact cell prism. A default prism has no valid footprint.</param>
    /// <returns>True when an active physical voxel has exactly representable geometry; otherwise false and prism is default.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="grid"/> is null.</exception>
    public static bool TryGetPrism(
        VoxelGrid grid,
        VoxelIndex index,
        out GridCellPrism prism)
    {
        ChronicleGuard.ThrowIfNull(grid, nameof(grid));

        if (!grid.IsActive || !grid.TryGetVoxel(index, out Voxel? voxel))
        {
            prism = default;
            return false;
        }

        return TryCreatePrism(
            grid.Configuration.TopologyKind,
            grid.Configuration.TopologyMetrics,
            voxel!.WorldPosition,
            voxel.WorldIndex,
            out prism);
    }

    /// <summary>
    /// Attempts to build an exact prism from normalized topology metrics and a world-space cell center.
    /// </summary>
    /// <remarks>
    /// This overload permits offline geometry construction. The supplied identity is copied verbatim.
    /// </remarks>
    /// <param name="cell">The value descriptor to inspect; its stored identity is resolved only by explicit lookup.</param>
    /// <param name="prism">The exact cell prism. A default prism has no valid footprint.</param>
    /// <returns>True when metrics and all derived coordinates are exactly representable; false for invalid metrics, non-bisectable raw dimensions, or arithmetic overflow, with a default prism.</returns>
    /// <param name="topologyKind">The rectangular-prism or hex-prism topology discriminator. Unknown values are unsupported.</param>
    /// <param name="topologyMetrics">The fixed-point topology geometry in world units. This value is read without mutation.</param>
    /// <param name="center">The cell center in fixed-point world coordinates.</param>
    public static bool TryCreatePrism(
        GridTopologyKind topologyKind,
        GridTopologyMetrics topologyMetrics,
        Vector3d center,
        WorldVoxelIndex cell,
        out GridCellPrism prism)
    {
        if (!GridTopologyMetrics.IsValid(topologyKind, topologyMetrics))
        {
            prism = default;
            return false;
        }

        GridTopologyMetrics metrics = GridTopologyMetrics.Normalize(topologyKind, topologyMetrics);
        if (!TryGetExactHalf(metrics.LayerHeight, out Fixed64 halfHeight))
        {
            prism = default;
            return false;
        }

        if (!TryGetSymmetricBounds(center.Y, halfHeight, out Fixed64 verticalMin, out Fixed64 verticalMax))
        {
            prism = default;
            return false;
        }

        Span<Vector2d> footprint = stackalloc Vector2d[6];
        int vertexCount;
        Fixed64 planarInradius;

        if (topologyKind == GridTopologyKind.RectangularPrism)
        {
            if (!TryGetExactHalf(metrics.CellWidth, out Fixed64 halfWidth)
                || !TryGetExactHalf(metrics.CellLength, out Fixed64 halfLength))
            {
                prism = default;
                return false;
            }

            bool hasExactBounds = TryGetSymmetricBounds(
                center.X,
                halfWidth,
                out Fixed64 minX,
                out Fixed64 maxX);
            hasExactBounds &= TryGetSymmetricBounds(
                center.Z,
                halfLength,
                out Fixed64 minZ,
                out Fixed64 maxZ);
            if (!hasExactBounds)
            {
                prism = default;
                return false;
            }
            footprint[0] = new Vector2d(minX, minZ);
            footprint[1] = new Vector2d(maxX, minZ);
            footprint[2] = new Vector2d(maxX, maxZ);
            footprint[3] = new Vector2d(minX, maxZ);
            vertexCount = 4;
            planarInradius = FixedMath.Min(halfWidth, halfLength);
        }
        else
        {
            Fixed64 radius = metrics.CellRadius;
            if (!Fixed64.TryMultiplyAdd(
                    radius,
                    HexCoordinateUtility.Sqrt3,
                    Fixed64.Zero,
                    out Fixed64 fullWidth))
            {
                prism = default;
                return false;
            }

            if (!TryGetExactHalf(radius, out Fixed64 halfRadius)
                || !TryGetExactHalf(fullWidth, out Fixed64 apothem))
            {
                prism = default;
                return false;
            }
            if (metrics.HexOrientation == HexOrientation.FlatTop)
            {
                bool hasExactBounds = TryGetSymmetricBounds(
                    center.X,
                    radius,
                    out Fixed64 minRadiusX,
                    out Fixed64 maxRadiusX);
                hasExactBounds &= TryGetSymmetricBounds(
                    center.X,
                    halfRadius,
                    out Fixed64 minHalfX,
                    out Fixed64 maxHalfX);
                hasExactBounds &= TryGetSymmetricBounds(
                    center.Z,
                    apothem,
                    out Fixed64 minApothemZ,
                    out Fixed64 maxApothemZ);
                if (!hasExactBounds)
                {
                    prism = default;
                    return false;
                }

                footprint[0] = new Vector2d(minRadiusX, center.Z);
                footprint[1] = new Vector2d(minHalfX, minApothemZ);
                footprint[2] = new Vector2d(maxHalfX, minApothemZ);
                footprint[3] = new Vector2d(maxRadiusX, center.Z);
                footprint[4] = new Vector2d(maxHalfX, maxApothemZ);
                footprint[5] = new Vector2d(minHalfX, maxApothemZ);
            }
            else
            {
                bool hasExactBounds = TryGetSymmetricBounds(
                    center.Z,
                    radius,
                    out Fixed64 minRadiusZ,
                    out Fixed64 maxRadiusZ);
                hasExactBounds &= TryGetSymmetricBounds(
                    center.Z,
                    halfRadius,
                    out Fixed64 minHalfZ,
                    out Fixed64 maxHalfZ);
                hasExactBounds &= TryGetSymmetricBounds(
                    center.X,
                    apothem,
                    out Fixed64 minApothemX,
                    out Fixed64 maxApothemX);
                if (!hasExactBounds)
                {
                    prism = default;
                    return false;
                }

                footprint[0] = new Vector2d(center.X, minRadiusZ);
                footprint[1] = new Vector2d(maxApothemX, minHalfZ);
                footprint[2] = new Vector2d(maxApothemX, maxHalfZ);
                footprint[3] = new Vector2d(center.X, maxRadiusZ);
                footprint[4] = new Vector2d(minApothemX, maxHalfZ);
                footprint[5] = new Vector2d(minApothemX, minHalfZ);
            }

            vertexCount = 6;
            planarInradius = apothem;
        }

        ReadOnlySpan<Vector2d> resolvedFootprint = footprint[..vertexCount];
        prism = new GridCellPrism(
            cell,
            topologyKind,
            center,
            verticalMin,
            verticalMax,
            planarInradius,
            resolvedFootprint);
        return true;
    }

    /// <summary>
    /// Computes the exact closed-set contact between two cell prisms.
    /// </summary>
    /// <param name="source">The source cell identity or exact prism.</param>
    /// <param name="target">The target cell identity or exact prism.</param>
    /// <returns>The exact contact classification and fixed-point witness geometry. Consult IsAreaRepresentable before using the witness area.</returns>
    public static VoxelContactManifold GetContact(
        in GridCellPrism source,
        in GridCellPrism target)
    {
        Vector3d sourceToTarget = target.Center - source.Center;
        Fixed64 verticalMin = FixedMath.Max(source.VerticalMin, target.VerticalMin);
        Fixed64 verticalMax = FixedMath.Min(source.VerticalMax, target.VerticalMax);
        if (verticalMin > verticalMax)
            return CreateSeparated(source.Cell, target.Cell, sourceToTarget);

        Span<Vector2d> intersection = stackalloc Vector2d[GridConvexPolygon2d.MaxVertexCount];
        int intersectionCount = BuildFootprintIntersection(source, target, intersection, out bool hasFootprintInterior);
        bool hasVerticalSpan = verticalMax > verticalMin;
        if (hasFootprintInterior)
        {
            Fixed64 overlapArea = Fixed64.Zero;
            GridConvexPolygon2d polygon = default;
            if (intersectionCount >= 3)
            {
                // BuildConvexHull drops collinear vertices. Three or more vertices therefore
                // have positive area even when that area rounds to zero in Fixed64.
                ReadOnlySpan<Vector2d> hull = intersection[..intersectionCount];
                FixedConvex2dRelations.TryGetAreaAndCentroid(hull, out overlapArea, out _);
                polygon = new GridConvexPolygon2d(hull);
            }

            bool areaRepresentable = overlapArea > Fixed64.Zero && overlapArea != Fixed64.MaxValue;
            return new VoxelContactManifold(
                source.Cell,
                target.Cell,
                sourceToTarget,
                hasVerticalSpan ? VoxelContactKind.VolumeOverlap : VoxelContactKind.Face,
                hasVerticalSpan ? VoxelContactFaceKind.None : VoxelContactFaceKind.Horizontal,
                verticalMin,
                verticalMax,
                default,
                default,
                polygon,
                overlapArea,
                areaRepresentable);
        }

        if (intersectionCount == 0)
            return CreateSeparated(source.Cell, target.Cell, sourceToTarget);

        GetSegmentExtents(intersection[..intersectionCount], out Vector2d segmentStart, out Vector2d segmentEnd);
        bool hasHorizontalSpan = segmentStart != segmentEnd;
        if (hasHorizontalSpan && hasVerticalSpan)
        {
            Fixed64 width = VoxelContactManifold.GetVerticalFaceWidth(segmentStart, segmentEnd);
            Fixed64 height = verticalMax - verticalMin;
            bool areaRepresentable = Fixed64.TryMultiplyAdd(
                width,
                height,
                Fixed64.Zero,
                out Fixed64 faceArea) && faceArea > Fixed64.Zero;
            return new VoxelContactManifold(
                source.Cell,
                target.Cell,
                sourceToTarget,
                VoxelContactKind.Face,
                VoxelContactFaceKind.Vertical,
                verticalMin,
                verticalMax,
                segmentStart,
                segmentEnd,
                default,
                faceArea,
                areaRepresentable);
        }

        VoxelContactKind kind = hasHorizontalSpan || hasVerticalSpan
            ? VoxelContactKind.Edge
            : VoxelContactKind.Point;
        return new VoxelContactManifold(
            source.Cell,
            target.Cell,
            sourceToTarget,
            kind,
            VoxelContactFaceKind.None,
            verticalMin,
            verticalMax,
            segmentStart,
            segmentEnd,
            default,
            Fixed64.Zero,
            true);
    }

    /// <summary>
    /// Attempts to get exact face geometry for a safe same-grid primary adjacency.
    /// </summary>
    /// <remarks>
    /// Rectangular diagonals and hex vertical-diagonal offsets are deliberately rejected.
    /// </remarks>
    /// <param name="grid">The grid to query or mutate. Voxel references supplied with it must belong to its current generation.</param>
    /// <param name="sourceIndex">The source topology-local cell address.</param>
    /// <param name="targetIndex">The target topology-local cell address.</param>
    /// <returns>True only for a supported primary same-grid adjacency with exact face contact. On false, the manifold can be default or a computed nonface contact; discard it.</returns>
    /// <param name="manifold">The face manifold on success. Discard it on false, when it can contain a default or nonface result.</param>
    public static bool TryGetPrimaryFace(
        VoxelGrid grid,
        VoxelIndex sourceIndex,
        VoxelIndex targetIndex,
        out VoxelContactManifold manifold)
    {
        if (grid == null)
            throw new ArgumentNullException(nameof(grid));

        manifold = default;
        if (!IsPrimaryOffset(grid.Configuration.TopologyKind, sourceIndex, targetIndex)
            || !TryGetPrism(grid, sourceIndex, out GridCellPrism source)
            || !TryGetPrism(grid, targetIndex, out GridCellPrism target))
        {
            return false;
        }

        manifold = GetContact(source, target);
        return manifold.Kind == VoxelContactKind.Face;
    }

    /// <summary>
    /// Builds exact contacts between physical voxels in a candidate grid pair into caller-owned output.
    /// </summary>
    /// <remarks>
    /// Source and target cells are processed in canonical local-index order. The supplied scratch retains
    /// broad-phase capacity so warmed calls allocate no managed memory. Separated AABB candidates are omitted.
    /// </remarks>
    /// <returns>The number of manifolds written to <paramref name="results"/>.</returns>
    /// <param name="sourceGrid">The source grid whose physical cells are queried.</param>
    /// <param name="targetGrid">The target grid in the same world as the source grid.</param>
    /// <param name="results">Caller-owned output storage. The call clears existing elements before filling it; the collection is not retained.</param>
    /// <param name="scratch">Reusable caller-owned scratch. Contents are cleared during the call; capacity is retained. Do not share it between concurrent or reentrant calls.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="sourceGrid"/>, <paramref name="targetGrid"/>, <paramref name="results"/>, <paramref name="scratch"/> is null.</exception>
    public static int GetExactBoundaryContactsInto(
        VoxelGrid sourceGrid,
        VoxelGrid targetGrid,
        SwiftList<VoxelContactManifold> results,
        GridContactQueryScratch scratch)
    {
        ChronicleGuard.ThrowIfNull(sourceGrid, nameof(sourceGrid));
        ChronicleGuard.ThrowIfNull(targetGrid, nameof(targetGrid));
        ChronicleGuard.ThrowIfNull(results, nameof(results));
        ChronicleGuard.ThrowIfNull(scratch, nameof(scratch));

        results.Clear();
        scratch.Clear();
        if (ReferenceEquals(sourceGrid, targetGrid)
            || !sourceGrid.IsActive
            || !targetGrid.IsActive
            || !ReferenceEquals(sourceGrid.World, targetGrid.World))
        {
            return 0;
        }

        try
        {
            CollectPotentialSourceVoxels(sourceGrid, targetGrid, scratch);

            for (int sourceIndex = 0; sourceIndex < scratch.SourceVoxels.Count; sourceIndex++)
            {
                Voxel sourceVoxel = scratch.SourceVoxels[sourceIndex];
                if (!TryGetPrism(sourceGrid, sourceVoxel.Index, out GridCellPrism sourcePrism))
                    continue;

                TopologyVoxelAabb sourceAabb = sourcePrism.GetAabb();
                TopologyVoxelAabb broadPhaseBounds = sourceAabb.Expand(targetGrid.Topology.MaxCellEdge);
                if (!TopologyVoxelRangeUtility.TryGetCandidateRange(
                    targetGrid,
                    broadPhaseBounds,
                    out VoxelIndex minIndex,
                    out VoxelIndex maxIndex))
                {
                    continue;
                }

                scratch.CandidateVoxels.Clear();
                scratch.ProcessedVoxels.Clear();
                targetGrid.AddVoxelsInIndexRange(
                    minIndex,
                    maxIndex,
                    scratch.CandidateVoxels,
                    scratch.ProcessedVoxels);
                SortByVoxelIndex(scratch.CandidateVoxels);

                for (int targetIndex = 0; targetIndex < scratch.CandidateVoxels.Count; targetIndex++)
                {
                    Voxel targetVoxel = scratch.CandidateVoxels[targetIndex];
                    if (!TryGetPrism(targetGrid, targetVoxel.Index, out GridCellPrism targetPrism)
                        || !sourceAabb.Overlaps(targetPrism.GetAabb(), Fixed64.Zero))
                    {
                        continue;
                    }

                    VoxelContactManifold manifold = GetContact(sourcePrism, targetPrism);
                    if (manifold.Kind != VoxelContactKind.Separated)
                        results.Add(manifold);
                }
            }

            return results.Count;
        }
        finally
        {
            scratch.Clear();
        }
    }

    internal static bool HaveOverlappingPrismInteriors(in GridCellPrism first, in GridCellPrism second) =>
        FixedMath.Max(first.VerticalMin, second.VerticalMin) < FixedMath.Min(first.VerticalMax, second.VerticalMax)
        && HaveOverlappingFootprintInteriors(first, second);

    private static bool HaveOverlappingFootprintInteriors(in GridCellPrism first, in GridCellPrism second)
    {
        TopologyVoxelAabb a = first.GetAabb();
        TopologyVoxelAabb b = second.GetAabb();
        return FixedMath.Max(a.Min.X, b.Min.X) < FixedMath.Min(a.Max.X, b.Max.X)
            && FixedMath.Max(a.Min.Z, b.Min.Z) < FixedMath.Min(a.Max.Z, b.Max.Z)
            && !HasSeparatingFootprintEdge(first, second)
            && !HasSeparatingFootprintEdge(second, first);
    }

    private static bool HasSeparatingFootprintEdge(in GridCellPrism prism, in GridCellPrism other)
    {
        // The AABB tests already covered the rectangular axes. Hex edges require exact open
        // half-plane tests: narrowing an intersection witness can collapse a positive-area sliver.
        if (prism.TopologyKind == GridTopologyKind.RectangularPrism)
            return false;

        Vector2d previous = prism.GetFootprintVertex(prism.FootprintVertexCount - 1);
        for (int edge = 0; edge < prism.FootprintVertexCount; edge++)
        {
            Vector2d next = prism.GetFootprintVertex(edge);
            bool hasInteriorVertex = false;
            for (int i = 0; i < other.FootprintVertexCount; i++)
            {
                if (Vector2d.OrientationSign(previous, next, other.GetFootprintVertex(i)) > 0)
                {
                    hasInteriorVertex = true;
                    break;
                }
            }
            if (!hasInteriorVertex)
                return true;
            previous = next;
        }
        return false;
    }

    private static int BuildRectangleIntersection(in GridCellPrism source, in GridCellPrism target,
        Span<Vector2d> intersection)
    {
        Vector2d sourceMin = source.GetFootprintVertex(0);
        Vector2d targetMin = target.GetFootprintVertex(0);
        Vector2d sourceMax = source.GetFootprintVertex(2);
        Vector2d targetMax = target.GetFootprintVertex(2);
        Vector2d min = new Vector2d(FixedMath.Max(sourceMin.X, targetMin.X), FixedMath.Max(sourceMin.Y, targetMin.Y));
        Vector2d max = new Vector2d(FixedMath.Min(sourceMax.X, targetMax.X), FixedMath.Min(sourceMax.Y, targetMax.Y));
        if (min.X > max.X || min.Y > max.Y)
            return 0;

        intersection[0] = min;
        if (min == max)
            return 1;
        if (min.X == max.X || min.Y == max.Y)
        {
            intersection[1] = max;
            return 2;
        }

        intersection[1] = new Vector2d(max.X, min.Y);
        intersection[2] = max;
        intersection[3] = new Vector2d(min.X, max.Y);
        return 4;
    }

    private static int BuildFootprintIntersection(
        in GridCellPrism source,
        in GridCellPrism target,
        Span<Vector2d> intersection,
        out bool hasFootprintInterior)
    {
        // Default prisms must retain the generic empty-footprint validation.
        bool sourceRectangular = source.TopologyKind == GridTopologyKind.RectangularPrism
            && source.FootprintVertexCount == 4;
        bool targetRectangular = target.TopologyKind == GridTopologyKind.RectangularPrism
            && target.FootprintVertexCount == 4;
        if (sourceRectangular && targetRectangular)
        {
            int count = BuildRectangleIntersection(source, target, intersection);
            hasFootprintInterior = count == 4;
            return count;
        }

        hasFootprintInterior = HaveOverlappingFootprintInteriors(source, target);
        Span<Vector2d> sourceVertices = stackalloc Vector2d[6];
        Span<Vector2d> targetVertices = stackalloc Vector2d[6];
        source.CopyFootprintTo(sourceVertices);
        target.CopyFootprintTo(targetVertices);
        ReadOnlySpan<Vector2d> sourceFootprint = sourceVertices[..source.FootprintVertexCount];
        ReadOnlySpan<Vector2d> targetFootprint = targetVertices[..target.FootprintVertexCount];
        Span<Vector2d> sourceOffsets = stackalloc Vector2d[6];
        Span<Vector2d> targetOffsets = stackalloc Vector2d[6];
        Vector2d sourceOrigin = new Vector2d(source.Center.X, source.Center.Z);
        Vector2d targetOrigin = new Vector2d(target.Center.X, target.Center.Z);
        for (int i = 0; i < sourceFootprint.Length; i++)
            sourceOffsets[i] = sourceFootprint[i] - sourceOrigin;
        for (int i = 0; i < targetFootprint.Length; i++)
            targetOffsets[i] = targetFootprint[i] - targetOrigin;
        ReadOnlySpan<Vector2d> resolvedSourceOffsets = sourceOffsets[..sourceFootprint.Length];
        ReadOnlySpan<Vector2d> resolvedTargetOffsets = targetOffsets[..targetFootprint.Length];
        Span<Vector2d> candidates = stackalloc Vector2d[MaximumIntersectionCandidateCount];
        int candidateCount = 0;

        for (int i = 0; i < sourceFootprint.Length; i++)
        {
            Vector2d vertex = sourceFootprint[i];
            if (targetRectangular
                ? IsPlanarPointContained(target, vertex)
                : FixedConvex2dRelations.ContainsPoint(vertex, targetOrigin, resolvedTargetOffsets))
                AddUnique(candidates, ref candidateCount, vertex);
        }

        for (int i = 0; i < targetFootprint.Length; i++)
        {
            Vector2d vertex = targetFootprint[i];
            if (sourceRectangular
                ? IsPlanarPointContained(source, vertex)
                : FixedConvex2dRelations.ContainsPoint(vertex, sourceOrigin, resolvedSourceOffsets))
                AddUnique(candidates, ref candidateCount, vertex);
        }

        // For a point or a shared boundary segment the endpoints are original vertices.
        // Interpolating the same endpoints along the opposing edge can introduce spurious width.
        if (hasFootprintInterior)
        {
            for (int sourceEdge = 0; sourceEdge < sourceFootprint.Length; sourceEdge++)
            {
                FixedSegment2d sourceSegment = new FixedSegment2d(
                    sourceFootprint[sourceEdge],
                    sourceFootprint[(sourceEdge + 1) % sourceFootprint.Length]);
                for (int targetEdge = 0; targetEdge < targetFootprint.Length; targetEdge++)
                {
                    FixedSegment2d targetSegment = new FixedSegment2d(
                        targetFootprint[targetEdge],
                        targetFootprint[(targetEdge + 1) % targetFootprint.Length]);
                    if (!sourceSegment.TryGetUniqueIntersection(targetSegment, out Fixed64 parameter))
                        continue;

                    if (TryGetContainedCrossing(source, target, sourceSegment, targetSegment, parameter, out Vector2d witness))
                        AddUnique(candidates, ref candidateCount, witness);
                }
            }
        }

        if (candidateCount == 0)
            return 0;
        if (candidateCount == 1)
        {
            intersection[0] = candidates[0];
            return 1;
        }

        return BuildConvexHull(candidates[..candidateCount], intersection);
    }

    private static int BuildConvexHull(Span<Vector2d> candidates, Span<Vector2d> destination)
    {
        for (int i = 1; i < candidates.Length; i++)
        {
            Vector2d candidate = candidates[i];
            int insertion = i - 1;
            while (insertion >= 0 && CompareCoordinates(candidates[insertion], candidate) > 0)
            {
                candidates[insertion + 1] = candidates[insertion];
                insertion--;
            }

            candidates[insertion + 1] = candidate;
        }

        Span<Vector2d> hull = stackalloc Vector2d[MaximumIntersectionCandidateCount * 2];
        int count = 0;
        for (int i = 0; i < candidates.Length; i++)
        {
            while (count >= 2
                && Vector2d.OrientationSign(hull[count - 2], hull[count - 1], candidates[i]) <= 0)
                count--;

            hull[count++] = candidates[i];
        }

        int lowerCount = count;
        for (int i = candidates.Length - 2; i >= 0; i--)
        {
            while (count > lowerCount
                && Vector2d.OrientationSign(hull[count - 2], hull[count - 1], candidates[i]) <= 0)
            {
                count--;
            }

            hull[count++] = candidates[i];
        }

        count--;
        hull[..count].CopyTo(destination);
        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryGetExactHalf(Fixed64 value, out Fixed64 half)
    {
        if ((value.m_rawValue & 1L) != 0L)
        {
            half = default;
            return false;
        }

        half = Fixed64.FromRaw(value.m_rawValue >> 1);
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryGetSymmetricBounds(
        Fixed64 center,
        Fixed64 extent,
        out Fixed64 minimum,
        out Fixed64 maximum)
    {
        maximum = default;
        return Fixed64.TrySubtract(center, extent, out minimum)
            && Fixed64.TryAdd(center, extent, out maximum);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddUnique(Span<Vector2d> candidates, ref int count, Vector2d candidate)
    {
        for (int i = 0; i < count; i++)
        {
            if (candidates[i] == candidate)
                return;
        }

        candidates[count++] = candidate;
    }

    private static void GetSegmentExtents(
        ReadOnlySpan<Vector2d> points,
        out Vector2d start,
        out Vector2d end)
    {
        start = points[0];
        end = points[^1];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CompareCoordinates(Vector2d first, Vector2d second)
    {
        int xComparison = first.X.CompareTo(second.X);
        return xComparison != 0 ? xComparison : first.Y.CompareTo(second.Y);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsPrimaryOffset(
        GridTopologyKind topologyKind,
        VoxelIndex source,
        VoxelIndex target)
    {
        int x = target.x - source.x;
        int y = target.y - source.y;
        int z = target.z - source.z;
        if (topologyKind == GridTopologyKind.RectangularPrism)
        {
            RectangularDirection direction = RectangularDirectionUtility.GetDirectionFromOffset((x, y, z));
            return RectangularDirectionUtility.IsPerpendicularNeighbor(direction);
        }

        VoxelIndex offset = new(x, y, z);
        ReadOnlySpan<HexDirection> directions = HexDirectionUtility.Primary;
        for (int i = 0; i < directions.Length; i++)
        {
            if (HexDirectionUtility.GetOffset(directions[i]) == offset)
                return true;
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static VoxelContactManifold CreateSeparated(
        WorldVoxelIndex source,
        WorldVoxelIndex target,
        Vector3d sourceToTarget) =>
        new VoxelContactManifold(
            source,
            target,
            sourceToTarget,
            VoxelContactKind.Separated,
            VoxelContactFaceKind.None,
            default,
            default,
            default,
            default,
            default,
            Fixed64.Zero,
            true);

    private static void SortByVoxelIndex(SwiftList<Voxel> voxels)
    {
        Voxel[] items = voxels.InnerArray;
        int count = voxels.Count;

        // Array.Sort allocates a comparer-backed sorting helper on this hot path.
        // Heap sort keeps ordering deterministic without allocating or degrading
        // to quadratic behavior for large grid boundaries.
        for (int root = (count >> 1) - 1; root >= 0; root--)
            SiftDown(items, root, count);

        for (int end = count - 1; end > 0; end--)
        {
            (items[0], items[end]) = (items[end], items[0]);
            SiftDown(items, 0, end);
        }
    }

    private static void SiftDown(Voxel[] items, int root, int count)
    {
        while (root < count / 2)
        {
            int child = (root << 1) + 1;
            int right = child + 1;
            if (right < count && items[child].Index.CompareTo(items[right].Index) < 0)
                child = right;

            if (items[root].Index.CompareTo(items[child].Index) >= 0)
                return;

            (items[root], items[child]) = (items[child], items[root]);
            root = child;
        }
    }

    private static void CollectPotentialSourceVoxels(
        VoxelGrid sourceGrid,
        VoxelGrid targetGrid,
        GridContactQueryScratch scratch)
    {
        if (targetGrid.Configuration.StorageKind == GridStorageKind.Sparse)
        {
            AllocatedVoxelCollector collector = new AllocatedVoxelCollector(scratch.CandidateVoxels);
            targetGrid.VisitVoxels(ref collector);
            for (int i = 0; i < scratch.CandidateVoxels.Count; i++)
            {
                Voxel targetVoxel = scratch.CandidateVoxels[i];
                if (!TryGetPrism(targetGrid, targetVoxel.Index, out GridCellPrism targetPrism))
                    continue;

                AddSourceCandidates(
                    sourceGrid,
                    targetPrism.GetAabb().Expand(sourceGrid.Topology.MaxCellEdge),
                    scratch);
            }
        }
        else
        {
            Fixed64 expansion = targetGrid.Topology.MaxCellEdge + sourceGrid.Topology.MaxCellEdge;
            AddSourceCandidates(
                sourceGrid,
                new TopologyVoxelAabb(targetGrid.BoundsMin, targetGrid.BoundsMax).Expand(expansion),
                scratch);
        }

        scratch.CandidateVoxels.Clear();
        scratch.ProcessedVoxels.Clear();
        SortByVoxelIndex(scratch.SourceVoxels);
    }

    private static void AddSourceCandidates(
        VoxelGrid sourceGrid,
        TopologyVoxelAabb targetBounds,
        GridContactQueryScratch scratch)
    {
        if (!TopologyVoxelRangeUtility.TryGetCandidateRange(
            sourceGrid,
            targetBounds,
            out VoxelIndex minIndex,
            out VoxelIndex maxIndex))
        {
            return;
        }

        sourceGrid.AddVoxelsInIndexRange(
            minIndex,
            maxIndex,
            scratch.SourceVoxels,
            scratch.ProcessedVoxels);
    }

    private readonly struct AllocatedVoxelCollector : IVoxelStorageVisitor
    {
        private readonly SwiftList<Voxel> _results;

        public AllocatedVoxelCollector(SwiftList<Voxel> results)
        {
            _results = results;
        }

        public bool Visit(Voxel voxel)
        {
            _results.Add(voxel);
            return true;
        }
    }
}
