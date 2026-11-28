//=======================================================================
// HexPrismTopology.Closest.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp;
using GridForge.Spatial;

namespace GridForge.Grids.Topology;

internal sealed partial class HexPrismTopology
{
    public VoxelIndex GetClosestVoxelIndex(Vector3d boundsMin, int width, int height, int length, Vector3d position)
    {
        Vector3d offset = position - boundsMin;
        int layer = GridLatticeAxis.ClosestIndex(offset.Y, Metrics.LayerHeight, height);
        _basis.GetAxial(offset.X, offset.Z, out Fixed64 q, out Fixed64 r);
        HexCoordinateUtility.RoundCube(q, r, out int roundedQ, out int roundedR);
        // Keep the ordinary cube-rounding choice on genuine ties.
        VoxelIndex best = new VoxelIndex(Math.Clamp(roundedQ, 0, width - 1), layer, Math.Clamp(roundedR, 0, length - 1));
        Vector3d bestCenter = GetWorldPosition(boundsMin, best);
        if (bestCenter.X == position.X && bestCenter.Z == position.Z)
            return best;

        bool flat = _basis.IsFlat;
        int lastRow = (flat ? width : length) - 1;
        int lastColumn = (flat ? length : width) - 1;
        Fixed64 alongRow = flat ? position.Z : position.X;
        Fixed64 rowStep = _basis.RowStep;
        Fixed64 columnStep = _basis.Width;
        // Different rows are separated by rowStep; adjacent centers within a
        // staggered row are separated by at least columnStep minus one raw unit.
        // Inside half this distance the cube candidate is already nearest.
        Fixed64 halfSeparation = Fixed64.FromRaw(Math.Min(rowStep.m_rawValue, columnStep.m_rawValue - 1) / 2);
        if ((position.X - bestCenter.X).Abs() + (position.Z - bestCenter.Z).Abs() <= halfSeparation)
            return best;
        int nearestRow = GridLatticeAxis.ClosestIndex(flat ? offset.X : offset.Z, rowStep, lastRow + 1);
        ClosestQueryDistance bestDistance = new ClosestQueryDistance(position, bestCenter);
        bool beforeFirst = false;
        bool beyondLast = false;

        // Moving two rows while shifting one column preserves the exact along-row
        // coordinate. An optimum is on the nearest row of its parity or on the
        // column edge that prevents this move.
        for (int row = Math.Max(0, nearestRow - 1); row <= Math.Min(lastRow, nearestRow + 1); row++)
        {
            Fixed64 first = AlongRow(0, row);
            if (alongRow < first)
            {
                beforeFirst = true;
                continue;
            }
            if (alongRow > AlongRow(lastColumn, row))
            {
                beyondLast = true;
                continue;
            }
            // Odd raw widths on a staggered row have alternating half-raw
            // rounding errors. Adjacent-center midpoints then lie on integer
            // raw coordinates: shifting the origin by half a raw unit can
            // choose either tied center but cannot skip a strictly nearer one.
            int column = GridLatticeAxis.ClosestIndex(alongRow - first, columnStep, lastColumn + 1);
            Consider(column, row);
        }

        if (beforeFirst || beyondLast)
        {
            // With even raw width the whole edge is straight. Otherwise every
            // fourth row advances by two whole widths with identical rounding.
            int stride = (columnStep.m_rawValue & 1) == 0 ? 1 : 4;
            for (int residue = 0; residue < stride && residue <= lastRow; residue++)
            {
                if (beforeFirst)
                    SearchEdge(0, residue, stride);
                if (beyondLast)
                    SearchEdge(lastColumn, residue, stride);
            }
        }
        return best;

        VoxelIndex Index(int column, int row) =>
            flat ? new VoxelIndex(row, layer, column) : new VoxelIndex(column, layer, row);

        Fixed64 AlongRow(int column, int row)
        {
            Vector3d center = GetWorldPosition(boundsMin, Index(column, row));
            return flat ? center.Z : center.X;
        }

        void Consider(int column, int row)
        {
            VoxelIndex candidate = Index(column, row);
            ClosestQueryDistance distance = new ClosestQueryDistance(position, GetWorldPosition(boundsMin, candidate));
            if (distance.CompareTo(bestDistance, position) < 0)
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        void SearchEdge(int column, int residue, int stride)
        {
            int steps = (lastRow - residue) / stride;
            Vector2d first = GetWorldPosition(boundsMin, Index(column, residue)).ToVector2d();
            Vector2d last = GetWorldPosition(boundsMin, Index(column, residue + stride * steps)).ToVector2d();
            Vector2d projected = Vector2d.ClosestPointOnLineSegment(position.ToVector2d(), first, last);
            Fixed64 distance = flat ? projected.X - first.X : projected.Y - first.Y;
            int nearest = GridLatticeAxis.ClosestIndex(distance, rowStep * stride, steps + 1);
            // Narrowing the segment fraction to Q32.32 loses less than half a
            // step over an Int32 address space. Coordinate rounding costs at
            // most another half-step. Compare the adjacent centers exactly.
            for (int step = Math.Max(0, nearest - 1); step <= Math.Min(steps, nearest + 1); step++)
                Consider(column, residue + stride * step);
        }
    }
}
