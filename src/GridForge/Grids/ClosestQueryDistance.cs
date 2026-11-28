//=======================================================================
// ClosestQueryDistance.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Runtime.CompilerServices;
using FixedMathSharp;

namespace GridForge.Grids;

internal readonly struct ClosestQueryDistance
{
    // Three independently rounded squares contribute at most 1.5 raw units of
    // error per key. A gap greater than three orders the exact distances, even
    // when the larger key saturated. Two saturated keys always need refinement.
    private const int ComparisonMargin = 3;

    private readonly Vector3d _point;
    private readonly long _squaredRaw;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ClosestQueryDistance(Vector3d origin, Vector3d point)
    {
        _point = point;
        _squaredRaw = origin.DistanceSquared(point.X, point.Y, point.Z).m_rawValue;
    }

    // An uncertain lower bound stays in the search; only winners need exact ordering.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Excludes(Fixed64 lowerBoundSquared) => lowerBoundSquared.m_rawValue - _squaredRaw > ComparisonMargin;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int CompareTo(in ClosestQueryDistance other, Vector3d origin)
    {
        long difference = _squaredRaw - other._squaredRaw;
        if (Math.Abs(difference) > ComparisonMargin)
            return Math.Sign(difference);
        return Vector3d.CompareDistanceSquared(origin, _point, origin, other._point);
    }
}
