//=======================================================================
// GridLatticeAxis.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Runtime.CompilerServices;
using FixedMathSharp;

namespace GridForge.Grids.Topology;

internal static class GridLatticeAxis
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Fixed64 Floor(Fixed64 coordinate, Fixed64 cellSize)
    {
        Fixed64 remainder = coordinate % cellSize;
        return coordinate - (remainder < Fixed64.Zero ? remainder + cellSize : remainder);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Fixed64 Ceiling(Fixed64 coordinate, Fixed64 cellSize)
    {
        Fixed64 remainder = coordinate % cellSize;
        return coordinate + (remainder > Fixed64.Zero ? cellSize - remainder : -remainder);
    }

    // Outside-grid scan positions can have negative or unrepresentably large local indices.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int FloorIndex(Fixed64 offset, Fixed64 cellSize)
    {
        long index = Math.DivRem(offset.m_rawValue, cellSize.m_rawValue, out long remainder);
        if (remainder < 0)
            index--;
        return (int)Math.Clamp(index, int.MinValue, int.MaxValue);
    }

    // Count whole intervals inward from aligned centers to round the low
    // endpoint down and the high endpoint up, even at negative origins.
    // Match NormalizeBounds by ordering after snapping, then clip.
    internal static bool TryGetRange(
        Fixed64 min, Fixed64 max, Fixed64 first, Fixed64 last, Fixed64 step, int count,
        out int lower, out int upper)
    {
        lower = CountIntervals(first, min, step, count);
        upper = count - 1 - CountIntervals(max, last, step, count);
        if (lower > upper)
            (lower, upper) = (upper, lower);

        lower = Math.Max(0, lower);
        upper = Math.Min(count - 1, upper);
        return lower <= upper;
    }

    // One index beyond either end suffices to distinguish a miss from a
    // clipped range. The distance across the fixed domain can exceed Int64.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CountIntervals(Fixed64 from, Fixed64 to, Fixed64 step, int count)
    {
        if (to < from)
            return -1;

        ulong distance = unchecked((ulong)(to.m_rawValue - from.m_rawValue));
        return (int)Math.Min(distance / (ulong)step.m_rawValue, (ulong)count);
    }

    // Compare the raw remainder to the other half of the interval, preserving
    // the nearest-even midpoint rule without rounding the quotient first.
    internal static int ClosestIndex(Fixed64 offset, Fixed64 cellSize, int size, bool midpointToEven = true)
    {
        long index = Math.DivRem(Math.Max(0L, offset.m_rawValue), cellSize.m_rawValue, out long remainder);
        long complement = cellSize.m_rawValue - remainder;
        if (remainder > complement || (remainder == complement && midpointToEven && (index & 1) != 0))
            index++;
        return (int)Math.Min(index, size - 1);
    }

    // Inclusive count between outward-snapped centers, or zero for an unsupported axis.
    internal static int GetLength(Fixed64 min, Fixed64 max, Fixed64 cellSize)
    {
        // Projection needs the full center offset to fit. Clipping at both limits
        // necessarily fails this check.
        if (!Fixed64.TrySubtract(max, min, out Fixed64 span))
            return 0;

        // If only one end clipped, the other is on the lattice and the span
        // cannot be a whole number of intervals.
        long lastIndex = Math.DivRem(span.m_rawValue, cellSize.m_rawValue, out long remainder);
        return remainder == 0 && (ulong)lastIndex < int.MaxValue ? (int)lastIndex + 1 : 0;
    }
}
