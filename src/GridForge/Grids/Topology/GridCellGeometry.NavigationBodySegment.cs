//=======================================================================
// GridCellGeometry.NavigationBodySegment.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp;
using FixedMathSharp.Geometry;

namespace GridForge.Grids.Topology;

/// <content>Validates swept navigation bodies and computes where their segments cross portals.</content>
public static partial class GridCellGeometry
{
    /// <summary>
    /// Attempts to certify where one straight body-foot segment traverses an exact directed portal.
    /// </summary>
    /// <remarks>
    /// Vertical portals return a directed source/target enclosure around the exact crossing.
    /// Horizontal portals return the ordered parameters of the exact profile anchors. Both forms
    /// certify the body against the authored source/target prism pair.
    /// </remarks>
    /// <param name="sourcePrism">The exact source cell prism.</param>
    /// <param name="targetPrism">The exact target cell prism.</param>
    /// <param name="portal">The selected exact face portal between source and target.</param>
    /// <param name="footStart">The starting foot position in world space.</param>
    /// <param name="footEnd">The ending foot position in world space.</param>
    /// <param name="horizontalRadius">The nonnegative upright body radius in X/Z world units. Zero represents a point footprint.</param>
    /// <param name="bodyHeight">The strictly positive upright body height in world units, extending upward from the foot.</param>
    /// <param name="sourceParameter">On success, the source-side crossing parameter along the foot segment, in [0, 1]. Discard it on failure.</param>
    /// <param name="targetParameter">On success, the target-side crossing parameter along the foot segment, in [0, 1]. Discard it on failure.</param>
    /// <returns>True when representable body traversal parameters can be proved for the selected portal; otherwise false. Use parameter outputs only on success.</returns>
    /// <exception cref="System.ArgumentException">The horizontal radius is negative or body height is not positive.</exception>
    public static bool TryGetNavigationPortalTraversalParameters(
        in GridCellPrism sourcePrism,
        in GridCellPrism targetPrism,
        in GridNavigationPortal portal,
        Vector3d footStart,
        Vector3d footEnd,
        Fixed64 horizontalRadius,
        Fixed64 bodyHeight,
        out Fixed64 sourceParameter,
        out Fixed64 targetParameter)
    {
        ChronicleGuard.ThrowIfArgument(
            horizontalRadius < Fixed64.Zero,
            nameof(horizontalRadius),
            "Horizontal radius must be nonnegative.");
        ChronicleGuard.ThrowIfArgument(
            bodyHeight <= Fixed64.Zero,
            nameof(bodyHeight),
            "Body height must be positive.");

        if (!TryCreateNavigationPortal(
                sourcePrism,
                targetPrism,
                out GridNavigationPortal expectedPortal)
            || !AreSamePortal(portal, expectedPortal)
            || !portal.TryResolveProfile(
                horizontalRadius,
                bodyHeight,
                out Vector3d sourceAnchor,
                out Vector3d targetAnchor))
        {
            sourceParameter = default;
            targetParameter = default;
            return false;
        }

        return TryGetCompiledNavigationPortalTraversalParameters(
            sourcePrism,
            targetPrism,
            portal,
            sourceAnchor,
            targetAnchor,
            footStart,
            footEnd,
            horizontalRadius,
            bodyHeight,
            out sourceParameter,
            out targetParameter);
    }

    internal static bool TryGetCompiledNavigationPortalTraversalParameters(
        in GridCellPrism sourcePrism,
        in GridCellPrism targetPrism,
        in GridNavigationPortal portal,
        Vector3d sourceAnchor,
        Vector3d targetAnchor,
        Vector3d footStart,
        Vector3d footEnd,
        Fixed64 horizontalRadius,
        Fixed64 bodyHeight,
        out Fixed64 sourceParameter,
        out Fixed64 targetParameter)
    {
        sourceParameter = default;
        targetParameter = default;
        if (portal.FaceKind == VoxelContactFaceKind.Vertical)
        {
            FixedSegment2d path = new(
                new Vector2d(footStart.X, footStart.Z),
                new Vector2d(footEnd.X, footEnd.Z));
            FixedSegment2d opening = new(
                portal.VerticalFaceSegmentStart,
                portal.VerticalFaceSegmentEnd);
            if (!IsDirectedPortalCrossing(sourcePrism, path, opening, out int sourceSide)
                || !path.TryGetUniqueIntersectionParameterEnclosure(
                    opening,
                    out _,
                    out sourceParameter,
                    out targetParameter))
            {
                sourceParameter = default;
                targetParameter = default;
                return false;
            }

            EncloseObliqueCrossing(path, opening, sourceSide, ref sourceParameter, ref targetParameter);

            // The directed crossing already proves overlap. A level segment has
            // the same vertical bounds over every nonempty parameter interval.
            Fixed64 overlapEntry = Fixed64.Zero;
            Fixed64 overlapExit = Fixed64.One;
            if (footStart.Y != footEnd.Y)
            {
                path.TryGetCapsuleIntersectionParameterEnclosure(
                    opening,
                    horizontalRadius,
                    out overlapEntry,
                    out overlapExit);
            }
            if (!ClearsPortalGap(sourcePrism, targetPrism, portal, footStart, footEnd,
                    sourceParameter, targetParameter, horizontalRadius)
                || !IsPortalHeightValidOverInterval(
                    footStart.Y,
                    footEnd.Y,
                    overlapEntry,
                    overlapExit,
                    bodyHeight,
                    portal))
            {
                sourceParameter = default;
                targetParameter = default;
                return false;
            }

            return true;
        }

        if (!TryGetPointParameter(footStart, footEnd, sourceAnchor, out sourceParameter)
            || !TryGetPointParameter(footStart, footEnd, targetAnchor, out targetParameter)
            || sourceParameter >= targetParameter)
        {
            sourceParameter = default;
            targetParameter = default;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Determines whether a cylindrical body can sweep one straight foot segment through an exact
    /// cell prism, optionally approaching an incoming and outgoing vertical portal.
    /// </summary>
    /// <remarks>
    /// The horizontal capsule is compared exactly with every blocked wall span. Selected portal
    /// openings retain their own vertical authority and apply only while the sweep overlaps that
    /// opening. Each selected portal must cover its complete possible overlap; a segment that would
    /// need to switch height authority between two same-wall openings is rejected. A non-default
    /// endpoint allowance clips one exact directed footprint-edge crossing inside GridForge before
    /// validating the retained in-prism segment. The method retains no state and allocates nothing.
    /// </remarks>
    /// <param name="prism">The exact cell prism. A default prism has no valid footprint.</param>
    /// <param name="footStart">The starting foot position in world space.</param>
    /// <param name="footEnd">The ending foot position in world space.</param>
    /// <param name="horizontalRadius">The nonnegative upright body radius in X/Z world units. Zero represents a point footprint.</param>
    /// <param name="bodyHeight">The strictly positive upright body height in world units, extending upward from the foot.</param>
    /// <param name="incomingPortal">The selected entry portal; default means no entry portal.</param>
    /// <param name="outgoingPortal">The selected exit portal; default means no exit portal.</param>
    /// <param name="endpointAllowance">Which segment endpoints may use the selected portal clearance allowance.</param>
    /// <returns>True when the entire continuous body segment satisfies prism and selected-portal clearance; otherwise false.</returns>
    /// <exception cref="System.ArgumentException">The horizontal radius is negative or body height is not positive.</exception>
    /// <exception cref="System.ArgumentOutOfRangeException">The endpoint allowance is not one of the supported single allowance values.</exception>
    public static bool IsNavigationBodySegmentValid(
        in GridCellPrism prism,
        Vector3d footStart,
        Vector3d footEnd,
        Fixed64 horizontalRadius,
        Fixed64 bodyHeight,
        in GridNavigationPortal incomingPortal,
        in GridNavigationPortal outgoingPortal,
        GridNavigationBodySegmentEndpointAllowance endpointAllowance)
    {
        ChronicleGuard.ThrowIfArgument(
            horizontalRadius < Fixed64.Zero,
            nameof(horizontalRadius),
            "Horizontal radius must be nonnegative.");
        ChronicleGuard.ThrowIfArgument(
            bodyHeight <= Fixed64.Zero,
            nameof(bodyHeight),
            "Body height must be positive.");

        if (endpointAllowance != GridNavigationBodySegmentEndpointAllowance.None
            && endpointAllowance != GridNavigationBodySegmentEndpointAllowance.StartFootprintEdge
            && endpointAllowance != GridNavigationBodySegmentEndpointAllowance.EndFootprintEdge)
        {
            throw new System.ArgumentOutOfRangeException(nameof(endpointAllowance));
        }

        if (!IsNavigationPrismValid(prism))
            return false;

        int allowedEdgeIndex = -1;
        if (endpointAllowance == GridNavigationBodySegmentEndpointAllowance.StartFootprintEdge)
        {
            if (incomingPortal.IsValid
                || !TryClipNavigationBodySegmentEndpoint(
                    prism,
                    footStart,
                    footEnd,
                    bodyHeight,
                    clipStart: true,
                    out footStart,
                    out allowedEdgeIndex))
            {
                return false;
            }
        }
        else if (endpointAllowance == GridNavigationBodySegmentEndpointAllowance.EndFootprintEdge)
        {
            if (outgoingPortal.IsValid
                || !TryClipNavigationBodySegmentEndpoint(
                    prism,
                    footStart,
                    footEnd,
                    bodyHeight,
                    clipStart: false,
                    out footEnd,
                    out allowedEdgeIndex))
            {
                return false;
            }
        }

        return IsNavigationBodySegmentValidCore(
            prism,
            footStart,
            footEnd,
            horizontalRadius,
            bodyHeight,
            incomingPortal,
            outgoingPortal,
            allowedEdgeIndex);
    }

    private static bool IsNavigationBodySegmentValidCore(
        in GridCellPrism prism,
        Vector3d footStart,
        Vector3d footEnd,
        Fixed64 horizontalRadius,
        Fixed64 bodyHeight,
        in GridNavigationPortal incomingPortal,
        in GridNavigationPortal outgoingPortal,
        int allowedEdgeIndex)
    {
        if (!prism.Contains(footStart)
            || !prism.Contains(footEnd)
            || !Fixed64.TryAdd(footStart.Y, bodyHeight, out Fixed64 startTop)
            || !Fixed64.TryAdd(footEnd.Y, bodyHeight, out Fixed64 endTop)
            || startTop > prism.VerticalMax
            || endTop > prism.VerticalMax)
        {
            return false;
        }

        // A convex prism contains the entire segment between these endpoints.
        // A point footprint needs no additional clearance from its walls.
        if (horizontalRadius == Fixed64.Zero)
            return true;

        FixedSegment2d path = new(
            new Vector2d(footStart.X, footStart.Z),
            new Vector2d(footEnd.X, footEnd.Z));
        for (int edgeIndex = 0; edgeIndex < prism.FootprintVertexCount; edgeIndex++)
        {
            if (edgeIndex == allowedEdgeIndex)
                continue;
            Vector2d edgeStart = prism.GetFootprintVertex(edgeIndex);
            Vector2d edgeEnd = prism.GetFootprintVertex(
                (edgeIndex + 1) % prism.FootprintVertexCount);
            FixedSegment2d edge = new(edgeStart, edgeEnd);
            if (ClearsWall(path, edge, horizontalRadius))
                continue;

            bool hasFirst = TryGetActiveOpening(
                edge,
                path,
                footStart.Y,
                footEnd.Y,
                horizontalRadius,
                bodyHeight,
                incomingPortal,
                edgeStart,
                out Vector2d firstStart,
                out Vector2d firstEnd);
            bool hasSecond = TryGetActiveOpening(
                edge,
                path,
                footStart.Y,
                footEnd.Y,
                horizontalRadius,
                bodyHeight,
                outgoingPortal,
                edgeStart,
                out Vector2d secondStart,
                out Vector2d secondEnd);
            if (!hasFirst && !hasSecond)
                return false;
            if (!hasFirst)
            {
                firstStart = secondStart;
                firstEnd = secondEnd;
                hasSecond = false;
            }
            else if (hasSecond
                && CompareDistanceFrom(edgeStart, secondStart, firstStart) < 0)
            {
                Swap(ref firstStart, ref secondStart);
                Swap(ref firstEnd, ref secondEnd);
            }

            if (!ClearsWall(
                    path,
                    new FixedSegment2d(edgeStart, firstStart),
                    horizontalRadius))
            {
                return false;
            }

            if (!hasSecond
                || CompareDistanceFrom(edgeStart, secondStart, firstEnd) <= 0)
            {
                if (hasSecond
                    && CompareDistanceFrom(edgeStart, secondEnd, firstEnd) > 0)
                {
                    firstEnd = secondEnd;
                }

                if (!ClearsWall(
                        path,
                        new FixedSegment2d(firstEnd, edgeEnd),
                        horizontalRadius))
                {
                    return false;
                }
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryClipNavigationBodySegmentEndpoint(
        in GridCellPrism prism,
        Vector3d footStart,
        Vector3d footEnd,
        Fixed64 bodyHeight,
        bool clipStart,
        out Vector3d clippedEndpoint,
        out int allowedEdgeIndex)
    {
        clippedEndpoint = default;
        allowedEdgeIndex = -1;
        FixedSegment2d path = new(
            new Vector2d(footStart.X, footStart.Z),
            new Vector2d(footEnd.X, footEnd.Z));
        if (path.Start == path.End)
            return false;

        Vector2d center = new(prism.Center.X, prism.Center.Z);
        Fixed64 lowerParameter = default;
        Fixed64 upperParameter = default;
        for (int edgeIndex = 0; edgeIndex < prism.FootprintVertexCount; edgeIndex++)
        {
            Vector2d edgeStart = prism.GetFootprintVertex(edgeIndex);
            Vector2d edgeEnd = prism.GetFootprintVertex(
                (edgeIndex + 1) % prism.FootprintVertexCount);
            FixedSegment2d edge = new(edgeStart, edgeEnd);
            int centerSide = Vector2d.OrientationSign(edgeStart, edgeEnd, center);
            int startSide = Vector2d.OrientationSign(edgeStart, edgeEnd, path.Start);
            int endSide = Vector2d.OrientationSign(edgeStart, edgeEnd, path.End);
            bool directed = clipStart
                ? endSide == centerSide && startSide != centerSide
                : startSide == centerSide && endSide != centerSide;
            if (!directed)
                continue;
            if (!path.TryGetUniqueIntersectionParameterEnclosure(
                    edge,
                    out _,
                    out Fixed64 candidateLower,
                    out Fixed64 candidateUpper))
            {
                continue;
            }
            if (new FixedSegment2d(edgeStart, edgeStart).TryGetUniqueIntersection(path, out _)
                || new FixedSegment2d(edgeEnd, edgeEnd).TryGetUniqueIntersection(path, out _))
            {
                return false;
            }
            allowedEdgeIndex = edgeIndex;
            lowerParameter = candidateLower;
            upperParameter = candidateUpper;
        }

        if (allowedEdgeIndex < 0
            || !IsBodyHeightValidOverInterval(
                footStart.Y,
                footEnd.Y,
                lowerParameter,
                upperParameter,
                bodyHeight,
                prism.VerticalMin,
                prism.VerticalMax))
        {
            return false;
        }

        Fixed64 containedParameter = clipStart ? upperParameter : lowerParameter;
        clippedEndpoint = Vector3d.Lerp(footStart, footEnd, containedParameter);
        return prism.Contains(clippedEndpoint);
    }

    private static bool TryGetActiveOpening(
        FixedSegment2d edge,
        FixedSegment2d path,
        Fixed64 footStartY,
        Fixed64 footEndY,
        Fixed64 horizontalRadius,
        Fixed64 bodyHeight,
        in GridNavigationPortal portal,
        Vector2d edgeStart,
        out Vector2d openingStart,
        out Vector2d openingEnd)
    {
        openingStart = default;
        openingEnd = default;
        if (!portal.IsValid
            || portal.FaceKind != VoxelContactFaceKind.Vertical
            || horizontalRadius > portal.MaximumHorizontalRadius
            || bodyHeight > portal.MaximumBodyHeight
            || !IsPortalCertifiedOnEdge(edge, portal))
        {
            return false;
        }

        openingStart = portal.VerticalFaceSegmentStart;
        openingEnd = portal.VerticalFaceSegmentEnd;
        if (CompareDistanceFrom(edgeStart, openingEnd, openingStart) < 0)
            Swap(ref openingStart, ref openingEnd);

        // The caller already proved the path is closer than its radius to this
        // edge. After ordering, only a full opening inherits that overlap proof.
        if (footStartY == footEndY && openingStart == edge.Start && openingEnd == edge.End)
        {
            return IsPortalHeightValidOverInterval(
                footStartY, footEndY, Fixed64.Zero, Fixed64.One, bodyHeight, portal);
        }

        FixedSegment2d opening = new(openingStart, openingEnd);
        if (!path.TryGetCapsuleIntersectionParameterEnclosure(
                opening,
                horizontalRadius,
                out Fixed64 entry,
                out Fixed64 exit))
        {
            return false;
        }

        return IsPortalHeightValidOverInterval(
            footStartY,
            footEndY,
            entry,
            exit,
            bodyHeight,
            portal);
    }

    private static void EncloseObliqueCrossing(
        FixedSegment2d path, FixedSegment2d opening, int sourceSide,
        ref Fixed64 sourceParameter, ref Fixed64 targetParameter)
    {
        if (opening.Start.X == opening.End.X || opening.Start.Y == opening.End.Y)
            return;

        // For a short stride, one raw parameter step can move neither
        // coordinate. Widen only a bound that reconstructed on the wrong
        // side. The directed test proves both original endpoints, so
        // doubling reaches a valid side within 32 steps. The caller checks
        // the entire widened gap against the walls.
        sourceParameter = OnSide(sourceParameter, sourceSide, -Fixed64.MinIncrement);
        targetParameter = OnSide(targetParameter, -sourceSide, Fixed64.MinIncrement);

        Fixed64 OnSide(Fixed64 parameter, int side, Fixed64 step)
        {
            while (Vector2d.OrientationSign(opening.Start, opening.End,
                Vector2d.Lerp(path.Start, path.End, parameter)) == -side)
            {
                parameter = FixedMath.Clamp01(parameter + step);
                step += step;
            }
            return parameter;
        }
    }

    private static bool IsDirectedPortalCrossing(
        in GridCellPrism sourcePrism,
        FixedSegment2d path,
        FixedSegment2d opening,
        out int sourceSide)
    {
        sourceSide = Vector2d.OrientationSign(opening.Start, opening.End, sourcePrism.Center.ToVector2d());
        if (path.Start == path.End)
            return false;

        int startSide = Vector2d.OrientationSign(opening.Start, opening.End, path.Start);
        int endSide = Vector2d.OrientationSign(opening.Start, opening.End, path.End);
        return (startSide == 0 || startSide == sourceSide)
            && (endSide == 0 || endSide == -sourceSide)
            && (startSide != 0 || endSide != 0);
    }

    private static bool ClearsWall(in FixedSegment2d path, in FixedSegment2d wall, Fixed64 radius)
    {
        // Separation on either axis proves clearance, including tangency.
        // Overlapping projections still need the exact finite-segment test.
        return HasAxisClearance(path.Start.X, path.End.X, wall.Start.X, wall.End.X, radius)
            || HasAxisClearance(path.Start.Y, path.End.Y, wall.Start.Y, wall.End.Y, radius)
            || path.IsDistanceAtLeast(wall, radius);
    }

    private static bool HasAxisClearance(
        Fixed64 pathStart, Fixed64 pathEnd, Fixed64 wallStart, Fixed64 wallEnd, Fixed64 radius)
    {
        // Fixed64 subtraction saturates. Even when the gap exceeds the scalar
        // range, its comparison with a representable nonnegative radius is exact.
        return FixedMath.Min(pathStart, pathEnd) - FixedMath.Max(wallStart, wallEnd) >= radius
            || FixedMath.Min(wallStart, wallEnd) - FixedMath.Max(pathStart, pathEnd) >= radius;
    }

    private static bool ClearsPortalGap(
        in GridCellPrism sourcePrism,
        in GridCellPrism targetPrism,
        in GridNavigationPortal portal,
        Vector3d footStart,
        Vector3d footEnd,
        Fixed64 sourceParameter,
        Fixed64 targetParameter,
        Fixed64 horizontalRadius)
    {
        // The directed crossing is exact. Only a nonzero footprint needs the
        // planar gap between rounded bounds. The caller still checks height.
        if (horizontalRadius == Fixed64.Zero)
            return true;

        FixedSegment2d gap = new(
            Vector3d.Lerp(footStart, footEnd, sourceParameter).ToVector2d(),
            Vector3d.Lerp(footStart, footEnd, targetParameter).ToVector2d());
        return IsPortalTraversalGapPlanarValid(sourcePrism, gap, horizontalRadius, portal)
            && IsPortalTraversalGapPlanarValid(targetPrism, gap, horizontalRadius, portal);
    }

    private static bool IsPortalTraversalGapPlanarValid(
        in GridCellPrism prism,
        FixedSegment2d traversalGap,
        Fixed64 horizontalRadius,
        in GridNavigationPortal portal)
    {
        for (int edgeIndex = 0; edgeIndex < prism.FootprintVertexCount; edgeIndex++)
        {
            Vector2d edgeStart = prism.GetFootprintVertex(edgeIndex);
            Vector2d edgeEnd = prism.GetFootprintVertex(
                (edgeIndex + 1) % prism.FootprintVertexCount);
            FixedSegment2d edge = new(edgeStart, edgeEnd);
            if (!IsPortalCertifiedOnEdge(edge, portal))
            {
                if (!ClearsWall(traversalGap, edge, horizontalRadius))
                {
                    return false;
                }
                continue;
            }

            Vector2d openingStart = portal.VerticalFaceSegmentStart;
            Vector2d openingEnd = portal.VerticalFaceSegmentEnd;
            if (CompareDistanceFrom(edgeStart, openingEnd, openingStart) < 0)
                Swap(ref openingStart, ref openingEnd);
            if (!ClearsWall(
                    traversalGap,
                    new FixedSegment2d(edgeStart, openingStart),
                    horizontalRadius)
                || !ClearsWall(
                    traversalGap,
                    new FixedSegment2d(openingEnd, edgeEnd),
                    horizontalRadius))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsPortalHeightValidOverInterval(
        Fixed64 footStartY,
        Fixed64 footEndY,
        Fixed64 entryParameter,
        Fixed64 exitParameter,
        Fixed64 bodyHeight,
        in GridNavigationPortal portal)
    {
        Fixed64 portalTop = portal.CanonicalFacePoint.Y + portal.MaximumBodyHeight;
        return IsBodyHeightValidOverInterval(
                footStartY,
                footEndY,
                entryParameter,
                exitParameter,
                bodyHeight,
                portal.CanonicalFacePoint.Y,
                portalTop);
    }

    private static bool IsBodyHeightValidOverInterval(
        Fixed64 footStartY,
        Fixed64 footEndY,
        Fixed64 entryParameter,
        Fixed64 exitParameter,
        Fixed64 bodyHeight,
        Fixed64 verticalMin,
        Fixed64 verticalMax)
    {
        GetConservativeLerpBounds(
            footStartY,
            footEndY,
            entryParameter,
            out Fixed64 lowerStartY,
            out Fixed64 upperStartY);
        GetConservativeLerpBounds(
            footStartY,
            footEndY,
            exitParameter,
            out Fixed64 lowerEndY,
            out Fixed64 upperEndY);
        Fixed64 minimumFootY = FixedMath.Min(lowerStartY, lowerEndY);
        Fixed64 maximumFootY = FixedMath.Max(upperStartY, upperEndY);
        return Fixed64.TryAdd(maximumFootY, bodyHeight, out Fixed64 maximumTop)
            && minimumFootY >= verticalMin
            && maximumTop <= verticalMax;
    }

    private static void GetConservativeLerpBounds(
        Fixed64 start,
        Fixed64 end,
        Fixed64 parameter,
        out Fixed64 lower,
        out Fixed64 upper)
    {
        lower = FixedMath.Lerp(start, end, parameter);
        upper = lower;
        if (start == end || parameter == Fixed64.Zero || parameter == Fixed64.One)
            return;
        if (lower > Fixed64.MinValue)
            lower = Fixed64.FromRaw(lower.m_rawValue - 1L);
        if (upper < Fixed64.MaxValue)
            upper = Fixed64.FromRaw(upper.m_rawValue + 1L);
    }

    private static bool TryGetPointParameter(
        Vector3d segmentStart,
        Vector3d segmentEnd,
        Vector3d point,
        out Fixed64 parameter)
    {
        parameter = default;
        FixedSegment segment = new(segmentStart, segmentEnd);
        if (!segment.Contains(point) || segmentStart.Y == segmentEnd.Y)
            return false;

        FixedSegment2d vertical = new(
            new Vector2d(segmentStart.Y, Fixed64.Zero),
            new Vector2d(segmentEnd.Y, Fixed64.Zero));
        FixedSegment2d verticalPoint = new(
            new Vector2d(point.Y, Fixed64.Zero),
            new Vector2d(point.Y, Fixed64.Zero));
        return vertical.TryGetUniqueIntersection(verticalPoint, out parameter);
    }

    private static bool AreSamePortal(
        in GridNavigationPortal first,
        in GridNavigationPortal second)
    {
        return first.FaceKind == second.FaceKind
            && first.SourceToTarget == second.SourceToTarget
            && first.CanonicalFacePoint == second.CanonicalFacePoint
            && first.MaximumHorizontalRadius == second.MaximumHorizontalRadius
            && first.MaximumBodyHeight == second.MaximumBodyHeight
            && first.VerticalFaceSegmentStart == second.VerticalFaceSegmentStart
            && first.VerticalFaceSegmentEnd == second.VerticalFaceSegmentEnd;
    }

    private static int CompareDistanceFrom(
        Vector2d origin,
        Vector2d first,
        Vector2d second)
    {
        return Vector2d.CompareDistanceSquared(origin, first, origin, second);
    }

    private static void Swap(ref Vector2d first, ref Vector2d second)
    {
        Vector2d value = first;
        first = second;
        second = value;
    }

    internal static bool HasPositiveNavigationBodyPrismOverlap(
        in GridCellPrism prism,
        Vector3d footStart,
        Vector3d footEnd,
        Fixed64 horizontalRadius,
        Fixed64 bodyHeight)
    {
        // A strict overlap at either end proves contact. Two misses only
        // settle a stationary body. A moving body can clip a corner in between.
        if (prism.TopologyKind == GridTopologyKind.RectangularPrism && horizontalRadius > Fixed64.Zero)
        {
            if (OverlapsAtEndpoint(prism, footStart, horizontalRadius, bodyHeight))
                return true;
            if (footStart == footEnd)
                return false;
            if (OverlapsAtEndpoint(prism, footEnd, horizontalRadius, bodyHeight))
                return true;
        }

        Fixed64 prismHalfThickness = prism.VerticalMax - prism.Center.Y;

        Span<Vector2d> offsets = stackalloc Vector2d[6];
        Vector2d planarOrigin = new(prism.Center.X, prism.Center.Z);
        for (int i = 0; i < prism.FootprintVertexCount; i++)
            offsets[i] = prism.GetFootprintVertex(i) - planarOrigin;

        return FixedConvexPrismRelations.IntersectsSweptUprightCylinderStrict(
            footStart,
            footEnd,
            horizontalRadius,
            bodyHeight,
            prism.Center,
            Fixed64.Zero,
            offsets[..prism.FootprintVertexCount],
            prismHalfThickness);
    }

    private static bool OverlapsAtEndpoint(
        in GridCellPrism prism, Vector3d foot, Fixed64 radius, Fixed64 height)
    {
        // The trace has checked both top heights. Vertices 0 and 2 are
        // opposite corners of every rectangular footprint.
        if (foot.Y >= prism.VerticalMax || foot.Y + height <= prism.VerticalMin)
            return false;
        Vector2d center = new(foot.X, foot.Z);
        Vector2d nearest = Vector2d.Clamp(center, prism.GetFootprintVertex(0), prism.GetFootprintVertex(2));
        return Vector2d.CompareDistanceSquared(center, nearest, Vector2d.Zero, new Vector2d(radius, Fixed64.Zero)) < 0;
    }

    internal static bool TryGetPlanarSegmentInterval(
        in GridCellPrism prism,
        Vector2d start,
        Vector2d end,
        out Fixed64 overlapEnter,
        out Fixed64 overlapExit)
    {
        if (prism.TopologyKind == GridTopologyKind.RectangularPrism && prism.FootprintVertexCount == 4)
        {
            Vector2d minimum = prism.GetFootprintVertex(0);
            Vector2d maximum = prism.GetFootprintVertex(2);
            // Both nonzero axes must qualify before even a miss is handled.
            // Axis-aligned rays retain the generic collinear projection behavior.
            if (TryGetPlanarSlab(start.X, end.X, minimum.X, maximum.X,
                    out Fixed64 denominatorX, out Fixed64 lowerX, out Fixed64 upperX)
                && TryGetPlanarSlab(start.Y, end.Y, minimum.Y, maximum.Y,
                    out Fixed64 denominatorZ, out Fixed64 lowerZ, out Fixed64 upperZ))
            {
                lowerX = FixedMath.Max(Fixed64.Zero, lowerX);
                upperX = FixedMath.Min(denominatorX, upperX);
                lowerZ = FixedMath.Max(Fixed64.Zero, lowerZ);
                upperZ = FixedMath.Min(denominatorZ, upperZ);
                overlapEnter = default;
                overlapExit = default;
                // Compare the exact rational bounds before rounding: separated
                // bounds can otherwise collapse onto the same raw parameter.
                if (lowerX > upperX || lowerZ > upperZ
                    || Fixed64.CompareProducts(lowerX, denominatorZ, upperZ, denominatorX) > 0
                    || Fixed64.CompareProducts(lowerZ, denominatorX, upperX, denominatorZ) > 0)
                    return false;

                overlapEnter = Fixed64.CompareProducts(lowerX, denominatorZ, lowerZ, denominatorX) >= 0
                    ? lowerX / denominatorX
                    : lowerZ / denominatorZ;
                overlapExit = Fixed64.CompareProducts(upperX, denominatorZ, upperZ, denominatorX) <= 0
                    ? upperX / denominatorX
                    : upperZ / denominatorZ;
                return true;
            }
        }

        Span<Vector2d> vertices = stackalloc Vector2d[6];
        prism.CopyFootprintTo(vertices);
        // A convex footprint strictly on one side cannot meet the supporting line;
        // zero or mixed signs retain the existing exact interval path.
        if (IsFootprintStrictlySeparatedFromLine(vertices[..prism.FootprintVertexCount], start, end))
        {
            overlapEnter = default;
            overlapExit = default;
            return false;
        }

        Vector2d origin = new(prism.Center.X, prism.Center.Z);
        Span<Vector2d> offsets = stackalloc Vector2d[6];
        for (int i = 0; i < prism.FootprintVertexCount; i++)
            offsets[i] = vertices[i] - origin;
        ReadOnlySpan<Vector2d> footprint = offsets[..prism.FootprintVertexCount];

        bool startContained = FixedConvex2dRelations.ContainsPoint(start, origin, footprint);
        if (start == end)
        {
            overlapEnter = Fixed64.Zero;
            overlapExit = Fixed64.One;
            return startContained;
        }

        Span<Fixed64> parameters = stackalloc Fixed64[16];
        int count = 0;
        if (startContained)
            parameters[count++] = Fixed64.Zero;
        if (FixedConvex2dRelations.ContainsPoint(end, origin, footprint))
            parameters[count++] = Fixed64.One;

        FixedSegment2d path = new(start, end);
        for (int i = 0; i < prism.FootprintVertexCount; i++)
        {
            FixedSegment2d edge = new(
                vertices[i],
                vertices[(i + 1) % prism.FootprintVertexCount]);
            if (path.TryGetUniqueIntersection(edge, out Fixed64 parameter))
                AddNavigationBodyParameter(parameters, ref count, parameter);
            if (Vector2d.OrientationSign(start, end, edge.Start) == 0
                && Vector2d.OrientationSign(start, end, edge.End) == 0)
            {
                AddNavigationBodyParameter(parameters, ref count, GetNavigationBodyParameter(path, edge.Start));
                AddNavigationBodyParameter(parameters, ref count, GetNavigationBodyParameter(path, edge.End));
            }
        }

        if (count == 0)
        {
            overlapEnter = default;
            overlapExit = default;
            return false;
        }

        overlapEnter = parameters[0];
        overlapExit = parameters[0];
        for (int i = 1; i < count; i++)
        {
            overlapEnter = FixedMath.Min(overlapEnter, parameters[i]);
            overlapExit = FixedMath.Max(overlapExit, parameters[i]);
        }
        return true;
    }

    internal static bool TryGetPlanarSlab(
        Fixed64 start, Fixed64 end, Fixed64 minimum, Fixed64 maximum,
        out Fixed64 denominator, out Fixed64 lower, out Fixed64 upper)
    {
        denominator = lower = upper = default;
        if (end > start)
            return Fixed64.TrySubtract(end, start, out denominator)
                && Fixed64.TrySubtract(minimum, start, out lower)
                && Fixed64.TrySubtract(maximum, start, out upper);

        return end < start
            && Fixed64.TrySubtract(start, end, out denominator)
            && Fixed64.TrySubtract(start, maximum, out lower)
            && Fixed64.TrySubtract(start, minimum, out upper);
    }

    private static bool IsFootprintStrictlySeparatedFromLine(
        ReadOnlySpan<Vector2d> vertices,
        Vector2d start,
        Vector2d end)
    {
        if (vertices.IsEmpty)
            return false;

        int side = Vector2d.OrientationSign(start, end, vertices[0]);
        if (side == 0)
            return false;
        for (int i = 1; i < vertices.Length; i++)
        {
            if (Vector2d.OrientationSign(start, end, vertices[i]) != side)
                return false;
        }
        return true;
    }

    private static void AddNavigationBodyParameter(
        Span<Fixed64> parameters,
        ref int count,
        Fixed64 parameter)
    {
        if ((ulong)parameter.m_rawValue > (ulong)Fixed64.One.m_rawValue)
            return;
        for (int i = 0; i < count; i++)
        {
            if (parameters[i] == parameter)
                return;
        }
        parameters[count++] = parameter;
    }

    private static Fixed64 GetNavigationBodyParameter(FixedSegment2d path, Vector2d point)
    {
        Vector2d delta = path.Delta;
        return FixedMath.Abs(delta.X) >= FixedMath.Abs(delta.Y)
            ? (point.X - path.Start.X) / delta.X
            : (point.Y - path.Start.Y) / delta.Y;
    }

}
