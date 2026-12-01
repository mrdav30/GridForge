//=======================================================================
// GridCellGeometry.Crossing.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp;
using FixedMathSharp.Geometry;

namespace GridForge.Grids.Topology;

/// <content>Materializes contained fixed-point witnesses for exact crossings of footprint edges.</content>
public static partial class GridCellGeometry
{
    private static bool TryGetContainedCrossing(in GridCellPrism source, in GridCellPrism target,
        FixedSegment2d edge, FixedSegment2d other, Fixed64 nearestParameter, out Vector2d witness)
    {
        Span<ulong> denominator = stackalloc ulong[2];
        GetCrossMagnitude(edge.Start, edge.End, other.Start, other.End, denominator);
        if ((denominator[0] | denominator[1]) == 0)
        {
            // A unique collinear intersection is a shared endpoint, already collected by containment.
            witness = default;
            return false;
        }

        Span<ulong> numerator = stackalloc ulong[2];
        GetCrossMagnitude(edge.Start, other.Start, other.Start, other.End, numerator);
        // For a confirmed crossing t = numerator / denominator lies in [0,1]. Floor each
        // physical coordinate directly so the four surrounding lattice points are order independent.
        Fixed64 x = FloorCrossingCoordinate(edge.Start.X, edge.End.X, other.Start.X, other.End.X,
            numerator, denominator, nearestParameter);
        Fixed64 z = FloorCrossingCoordinate(edge.Start.Y, edge.End.Y, other.Start.Y, other.End.Y,
            numerator, denominator, nearestParameter);
        for (int corner = 0; corner < 4; corner++)
        {
            witness = new Vector2d((corner & 1) == 0 ? x : x + Fixed64.MinIncrement,
                (corner & 2) == 0 ? z : z + Fixed64.MinIncrement);
            if (IsPlanarPointContained(source, witness) && IsPlanarPointContained(target, witness))
                return true;
        }

        witness = default;
        return false;
    }

    private static void GetCrossMagnitude(Vector2d firstStart, Vector2d firstEnd,
        Vector2d secondStart, Vector2d secondEnd, Span<ulong> result)
    {
        GetSignedDifference(firstEnd.X.m_rawValue, firstStart.X.m_rawValue, out bool axNegative, out ulong ax);
        GetSignedDifference(firstEnd.Y.m_rawValue, firstStart.Y.m_rawValue, out bool azNegative, out ulong az);
        GetSignedDifference(secondEnd.X.m_rawValue, secondStart.X.m_rawValue, out bool bxNegative, out ulong bx);
        GetSignedDifference(secondEnd.Y.m_rawValue, secondStart.Y.m_rawValue, out bool bzNegative, out ulong bz);
        Span<ulong> firstProduct = stackalloc ulong[2];
        Span<ulong> secondProduct = stackalloc ulong[2];
        Multiply64(ax, bz, firstProduct);
        Multiply64(az, bx, secondProduct);
        // Edge components fit in 63 magnitude bits, so their determinant fits in 127.
        // For a crossing the parameter numerator is no larger than that determinant.
        GetSignedDifferenceMagnitude(firstProduct, axNegative ^ bzNegative, secondProduct,
            !(azNegative ^ bxNegative), result);
    }

    private static Fixed64 FloorCrossingCoordinate(Fixed64 start, Fixed64 end, Fixed64 otherStart, Fixed64 otherEnd,
        ReadOnlySpan<ulong> numerator, ReadOnlySpan<ulong> denominator, Fixed64 nearestParameter)
    {
        // Either edge can fix this coordinate exactly at a confirmed crossing.
        if (start == end)
            return start;
        if (otherStart == otherEnd)
            return otherStart;

        GetSignedDifference(end.m_rawValue, start.m_rawValue, out bool negative, out ulong length);
        Fixed64 estimate = Fixed64.FromRaw((long)length) * nearestParameter;
        ulong estimatedRaw = (ulong)estimate.m_rawValue;
        // Rounding t to Q32.32 costs at most length / 2^33 raw units. One more unit
        // bounds rounding the product. Only the exact product comparisons choose the coordinate.
        ulong error = (length >> 33) + 2;
        ulong low = estimatedRaw > error ? estimatedRaw - error : 0;
        ulong high = Math.Min(length, estimatedRaw + error);
        Span<ulong> scale = stackalloc ulong[1];
        Span<ulong> product = stackalloc ulong[3];
        Span<ulong> comparison = stackalloc ulong[3];
        scale[0] = length;
        MultiplyWords(numerator, scale, product);
        while (low < high)
        {
            ulong middle = low + ((high - low + 1) >> 1);
            scale[0] = middle;
            MultiplyWords(denominator, scale, comparison);
            if (CompareWords(comparison, product) <= 0)
                low = middle;
            else
                high = middle - 1;
        }

        if (negative)
        {
            scale[0] = low;
            MultiplyWords(denominator, scale, comparison);
            if (CompareWords(comparison, product) < 0)
                low++;
        }

        return Fixed64.FromRaw(negative ? start.m_rawValue - (long)low : start.m_rawValue + (long)low);
    }
}
