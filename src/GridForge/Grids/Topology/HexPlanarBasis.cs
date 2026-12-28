//=======================================================================
// HexPlanarBasis.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System.Runtime.CompilerServices;
using FixedMathSharp;
using GridForge.Spatial;

namespace GridForge.Grids.Topology;

internal readonly struct HexPlanarBasis
{
    internal readonly Fixed64 Width;
    internal readonly Fixed64 RowStep;
    internal readonly bool IsFlat;

    internal HexPlanarBasis(GridTopologyMetrics metrics)
    {
        Width = metrics.CellRadius * HexCoordinateUtility.Sqrt3;
        RowStep = metrics.CellRadius * Fixed64.Three * Fixed64.Half;
        IsFlat = metrics.HexOrientation == HexOrientation.FlatTop;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Vector3d GetOffset(VoxelIndex index, Fixed64 layerHeight)
    {
        GetFactors(index, out Fixed64 column, out Fixed64 row);
        Fixed64 along = Width * column;
        Fixed64 across = RowStep * row;
        Fixed64 y = index.y * layerHeight;
        return IsFlat ? new Vector3d(across, y, along) : new Vector3d(along, y, across);
    }

    internal bool TryGetOffset(VoxelIndex index, out Vector2d offset)
    {
        GetFactors(index, out Fixed64 column, out Fixed64 row);
        bool fits = Fixed64.TryMultiplyAdd(Width, column, Fixed64.Zero, out Fixed64 along);
        fits &= Fixed64.TryMultiplyAdd(RowStep, row, Fixed64.Zero, out Fixed64 across);
        offset = IsFlat ? new Vector2d(across, along) : new Vector2d(along, across);
        return fits;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void GetFactors(VoxelIndex index, out Fixed64 column, out Fixed64 row)
    {
        int rowIndex = IsFlat ? index.x : index.z;
        row = new Fixed64(rowIndex);
        column = GetColumnFactor(IsFlat ? index.z : index.x, rowIndex);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Fixed64 GetAlongRowOffset(int column, int row) => Width * GetColumnFactor(column, row);

    // Each row staggers the column coordinate by exactly half a unit.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Fixed64 GetColumnFactor(int column, int row) =>
        new Fixed64(column) + Fixed64.FromRaw((long)row << (FixedMath.SHIFT_AMOUNT_I - 1));

    // Invert Width * (column + row / 2) on the raw lattice. For a local
    // upper bound b, the half-way value b + 1/2 rounds to b only if b is
    // even. Doubling a clipped nonnegative offset fits UInt64. Width is
    // at least two raw units, even for the smallest admitted radius.
    internal long LastHalfColumn(Fixed64 offset)
    {
        ulong raw = (ulong)offset.m_rawValue;
        return (long)((2 * raw + (1 - (raw & 1))) / (ulong)Width.m_rawValue);
    }

    internal long FirstHalfColumn(Fixed64 offset) =>
        offset == Fixed64.Zero ? 0 : LastHalfColumn(offset - Fixed64.MinIncrement) + 1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void GetAxial(Fixed64 x, Fixed64 z, out Fixed64 q, out Fixed64 r)
    {
        // Invert the same quantized steps used by the forward projection.
        if (IsFlat)
        {
            q = x / RowStep;
            r = z / Width - q * Fixed64.Half;
        }
        else
        {
            r = z / RowStep;
            q = x / Width - r * Fixed64.Half;
        }
    }
}
