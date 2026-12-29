//=======================================================================
// GridNavigationPortal.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FixedMathSharp;

namespace GridForge.Grids.Topology;

/// <summary>
/// Stores one exact, agent-independent navigation crossing compiled from two cell prisms.
/// </summary>
/// <remarks>
/// The value retains no live grid state. Profile resolution uses only the stored face geometry,
/// direction, and conservative fixed-point capacities.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct GridNavigationPortal
{
    /// <summary>The stable retained value size used by exact byte-accounted storage.</summary>
    public const int SizeInBytes = 104;

    /// <summary>The orientation of the shared positive-area face.</summary>
    /// <value>The orientation of the shared positive-area face.</value>
    public VoxelContactFaceKind FaceKind { get; }

    /// <summary>The exact target-center displacement from the source center.</summary>
    /// <value>The exact target-center displacement from the source center.</value>
    public Vector3d SourceToTarget { get; }

    /// <summary>The exact point crossing on the shared face. Use <see cref="TryResolveProfile"/>
    /// for the directed anchors of a body with radius.</summary>
    /// <value>The canonical foot crossing on the shared face.</value>
    public Vector3d CanonicalFacePoint { get; }

    /// <summary>The greatest conservatively representable horizontal body radius at the crossing.</summary>
    /// <value>The greatest conservatively representable horizontal body radius at the crossing.</value>
    public Fixed64 MaximumHorizontalRadius { get; }

    /// <summary>The greatest body height supported by both directed sides of the crossing.</summary>
    /// <value>The greatest body height supported by both directed sides of the crossing.</value>
    public Fixed64 MaximumBodyHeight { get; }

    /// <summary>The first exact XZ endpoint certifying a compiled vertical face.</summary>
    /// <value>The first exact XZ endpoint certifying a compiled vertical face.</value>
    public Vector2d VerticalFaceSegmentStart { get; }

    /// <summary>The second exact XZ endpoint certifying a compiled vertical face.</summary>
    /// <value>The second exact XZ endpoint certifying a compiled vertical face.</value>
    public Vector2d VerticalFaceSegmentEnd { get; }

    /// <summary>Whether this value contains a compiled positive-area navigation face.</summary>
    /// <value>Whether this value contains a compiled positive-area navigation face.</value>
    public bool IsValid =>
        ((FaceKind == VoxelContactFaceKind.Vertical
                && VerticalFaceSegmentStart != VerticalFaceSegmentEnd)
            || FaceKind == VoxelContactFaceKind.Horizontal)
        && MaximumHorizontalRadius >= Fixed64.Zero
        && MaximumBodyHeight > Fixed64.Zero;

    internal GridNavigationPortal(
        VoxelContactFaceKind faceKind,
        Vector3d sourceToTarget,
        Vector3d canonicalFacePoint,
        Fixed64 maximumHorizontalRadius,
        Fixed64 maximumBodyHeight,
        Vector2d verticalFaceSegmentStart,
        Vector2d verticalFaceSegmentEnd)
    {
        FaceKind = faceKind;
        SourceToTarget = sourceToTarget;
        CanonicalFacePoint = canonicalFacePoint;
        MaximumHorizontalRadius = maximumHorizontalRadius;
        MaximumBodyHeight = maximumBodyHeight;
        VerticalFaceSegmentStart = verticalFaceSegmentStart;
        VerticalFaceSegmentEnd = verticalFaceSegmentEnd;
    }

    /// <summary>
    /// Attempts to rigidly translate the canonical face point without fixed-point saturation.
    /// </summary>
    /// <param name="offset">The exact translation applied to the canonical face point.</param>
    /// <param name="translated">The translated portal, or <see langword="default"/> on failure.</param>
    /// <returns>
    /// <see langword="true"/> when this portal is valid and the translated face point is representable;
    /// otherwise, <see langword="false"/>.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryTranslate(Vector3d offset, out GridNavigationPortal translated)
    {
        translated = default;
        if (!IsValid
            || !Vector3d.TryAdd(CanonicalFacePoint, offset, out Vector3d translatedFacePoint))
        {
            return false;
        }

        Vector2d translatedSegmentStart = default;
        Vector2d translatedSegmentEnd = default;
        if (FaceKind == VoxelContactFaceKind.Vertical)
        {
            var horizontalOffset = new Vector2d(offset.X, offset.Z);
            if (!Vector2d.TryAdd(
                    VerticalFaceSegmentStart,
                    horizontalOffset,
                    out translatedSegmentStart)
                || !Vector2d.TryAdd(
                    VerticalFaceSegmentEnd,
                    horizontalOffset,
                    out translatedSegmentEnd))
            {
                return false;
            }
        }

        translated = new GridNavigationPortal(
            FaceKind,
            SourceToTarget,
            translatedFacePoint,
            MaximumHorizontalRadius,
            MaximumBodyHeight,
            translatedSegmentStart,
            translatedSegmentEnd);
        return true;
    }

    /// <summary>
    /// Attempts to fit a fixed-point body profile and resolve its directed source and target foot anchors.
    /// </summary>
    /// <remarks>
    /// On a sloping face without a representable midpoint, a positive-radius
    /// body crosses between distinct anchors. Traverse both in order.
    /// </remarks>
    /// <param name="horizontalRadius">The required nonnegative horizontal body radius.</param>
    /// <param name="bodyHeight">The required positive body height.</param>
    /// <param name="sourceFootAnchor">The last canonical foot anchor on the source side.</param>
    /// <param name="targetFootAnchor">The first canonical foot anchor on the target side.</param>
    /// <returns><see langword="true"/> when the profile fits and both anchors are representable.</returns>
    /// <exception cref="System.ArgumentException">The horizontal radius is negative or body height is not positive.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryResolveProfile(
        Fixed64 horizontalRadius,
        Fixed64 bodyHeight,
        out Vector3d sourceFootAnchor,
        out Vector3d targetFootAnchor)
    {
        ChronicleGuard.ThrowIfArgument(
            horizontalRadius < Fixed64.Zero,
            nameof(horizontalRadius),
            "Horizontal radius must be nonnegative.");
        ChronicleGuard.ThrowIfArgument(
            bodyHeight <= Fixed64.Zero,
            nameof(bodyHeight),
            "Body height must be positive.");

        sourceFootAnchor = default;
        targetFootAnchor = default;
        if (!IsValid
            || horizontalRadius > MaximumHorizontalRadius
            || bodyHeight > MaximumBodyHeight)
        {
            return false;
        }

        if (FaceKind == VoxelContactFaceKind.Vertical)
        {
            if (horizontalRadius > Fixed64.Zero && NeedsMidpointCrossing())
            {
                ResolveMidpointCrossing(out sourceFootAnchor, out targetFootAnchor);
                return true;
            }
            sourceFootAnchor = CanonicalFacePoint;
            targetFootAnchor = CanonicalFacePoint;
            return true;
        }

        if (!Fixed64.TrySubtract(CanonicalFacePoint.Y, bodyHeight, out Fixed64 lowerFootY))
            return false;

        Vector3d lowerFoot = new Vector3d(CanonicalFacePoint.X, lowerFootY, CanonicalFacePoint.Z);
        if (SourceToTarget.Y > Fixed64.Zero)
        {
            sourceFootAnchor = lowerFoot;
            targetFootAnchor = CanonicalFacePoint;
            return true;
        }

        if (SourceToTarget.Y < Fixed64.Zero)
        {
            sourceFootAnchor = CanonicalFacePoint;
            targetFootAnchor = lowerFoot;
            return true;
        }

        sourceFootAnchor = default;
        targetFootAnchor = default;
        return false;
    }

    private bool NeedsMidpointCrossing()
    {
        Vector2d a = VerticalFaceSegmentStart;
        Vector2d b = VerticalFaceSegmentEnd;
        // Axis-aligned faces already have the nearest usable point on the face.
        return a.X != b.X && a.Y != b.Y
            && (((a.X.m_rawValue ^ b.X.m_rawValue) | (a.Y.m_rawValue ^ b.Y.m_rawValue)) & 1L) != 0;
    }

    private void ResolveMidpointCrossing(out Vector3d source, out Vector3d target)
    {
        Vector2d start = VerticalFaceSegmentStart;
        Vector2d end = VerticalFaceSegmentEnd;
        Vector2d delta = end - start;
        var half = new Vector2d(Fixed64.FromRaw(delta.X.m_rawValue / 2), Fixed64.FromRaw(delta.Y.m_rawValue / 2));
        // Round X toward one endpoint and Z toward the other. Even when
        // both spans are odd the pair crosses the face, never along it.
        var first = new Vector3d(start.X + half.X, CanonicalFacePoint.Y, end.Y - half.Y);
        var second = new Vector3d(end.X - half.X, CanonicalFacePoint.Y, start.Y + half.Y);
        int targetSide = Vector2d.OrientationSign(Vector2d.Zero, delta, SourceToTarget.ToVector2d());
        if (Vector2d.OrientationSign(start, end, first.ToVector2d()) == targetSide)
            (first, second) = (second, first);
        source = first;
        target = second;
    }
}
