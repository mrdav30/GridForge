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
        Fixed64 alongOrigin = flat ? boundsMin.Z : boundsMin.X;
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
        int firstRow = Math.Max(0, nearestRow - 1);
        int finalRow = Math.Min(lastRow, nearestRow + 1);
        bool beforeFirst = alongRow < AlongRow(0, firstRow);
        bool beyondLast = alongRow > AlongRow(lastColumn, finalRow);

        // Moving two rows while shifting one column preserves the exact along-row
        // coordinate. An optimum is on the nearest row of its parity or on the
        // column edge that prevents this move.
        // The edge coordinates increase with row. If every row lies on the
        // same side of the query, search that edge directly.
        if (!beforeFirst && !beyondLast)
        {
            for (int row = firstRow; row <= finalRow; row++)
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

        Fixed64 AlongRow(int column, int row) => alongOrigin + _basis.GetAlongRowOffset(column, row);

        void Consider(int column, int row)
        {
            VoxelIndex candidate = Index(column, row);
            ClosestQueryDistance distance = new ClosestQueryDistance(position, GetWorldPosition(boundsMin, candidate));
            UpdateBest(candidate, distance);
        }

        void UpdateBest(VoxelIndex candidate, ClosestQueryDistance distance)
        {
            if (distance.CompareTo(bestDistance, position) < 0)
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        void SearchEdge(int column, int residue, int stride)
        {
            int steps = (lastRow - residue) / stride;
            if (steps == 0)
            {
                Consider(column, residue);
                return;
            }

            Vector3d direction = _basis.GetOffset(Index(0, stride), Fixed64.Zero);
            // On a regular hex lattice the projection onto a column edge is
            // row + (column - edgeColumn)/2. Quantization can shift this hint.
            // Distances on the straight sequence are convex, so its two adjacent
            // centers certify a strict minimum even for translated or saturated queries.
            if (stride == 1)
            {
                Fixed64 rowHint = flat ? q + (r - column) * Fixed64.Half : r + (q - column) * Fixed64.Half;
                int row = Math.Clamp(rowHint.RoundToInt(), 0, lastRow);
                VoxelIndex hint = Index(column, row);
                Vector3d center = GetWorldPosition(boundsMin, hint);
                ClosestQueryDistance hintDistance = new ClosestQueryDistance(position, center);
                if ((row == 0 || Farther(center - direction)) && (row == lastRow || Farther(center + direction)))
                {
                    UpdateBest(hint, hintDistance);
                    return;
                }

                bool Farther(Vector3d adjacent)
                {
                    ClosestQueryDistance neighbor = new ClosestQueryDistance(position, adjacent);
                    return neighbor.CompareTo(hintDistance, position) > 0;
                }
            }

            Vector3d first = GetWorldPosition(boundsMin, Index(column, residue));
            Fixed64 parameter = FixedMath.Min(new Fixed64(steps),
                Vector3d.ProjectNonNegativeDifferenceParameter(position, first, direction));
            int lower = parameter.FloorToInt();
            Fixed64 fraction = parameter - lower;
            // Only an exactly half-integral rounded parameter can straddle the
            // true midpoint. Compare both centers in original increasing order.
            if (fraction == Fixed64.Half)
                Consider(column, residue + stride * lower);
            int nearest = fraction >= Fixed64.Half ? lower + 1 : lower;
            Consider(column, residue + stride * nearest);
        }
    }
}
