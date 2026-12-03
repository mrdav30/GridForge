//=======================================================================
// GridTracer.ResidentSegment.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;

namespace GridForge.Utility;

/// <content>Discovers physical cell bounds along a closed world-space segment.</content>
public static partial class GridTracer
{
    private readonly struct ResidentSegment
    {
        private readonly Vector3d start, end;
        internal readonly Vector3d Min, Max;

        internal ResidentSegment(Vector3d start, Vector3d end)
        {
            this.start = start;
            this.end = end;
            Min = Vector3d.Min(start, end);
            Max = Vector3d.Max(start, end);
        }

        internal void Collect(VoxelGrid grid, SwiftList<Voxel> results, GridTraceScratch scratch)
        {
            GridTopologyMetrics metrics = grid.Topology.Metrics;
            bool rectangular = grid.Topology.Kind == GridTopologyKind.RectangularPrism;
            Vector3d half = new(rectangular ? HalfExtent(metrics.CellWidth) : metrics.CellRadius,
                HalfExtent(metrics.LayerHeight), rectangular ? HalfExtent(metrics.CellLength) : metrics.CellRadius);
            if (!Intersects(grid.BoundsMin - half, grid.BoundsMax + half))
                return;
            Vector3d spacing = new(metrics.CellWidth, metrics.LayerHeight, metrics.CellLength);
            bool flat = metrics.HexOrientation == HexOrientation.FlatTop;
            if (!rectangular)
            {
                var basis = new HexPlanarBasis(metrics);
                spacing.X = flat ? basis.RowStep : basis.Width;
                spacing.Z = flat ? basis.Width : basis.RowStep;
            }
            GetCenterRange(grid, spacing, half, out VoxelIndex first, out VoxelIndex last);
            int span = Math.Max(last.x - first.x, Math.Max(last.y - first.y, last.z - first.z));
            if (grid.StorageKind == GridStorageKind.Sparse && grid.ConfiguredVoxelCount <= span)
            {
                var visitor = new PhysicalSegmentVisitor(this, half, results);
                grid.VisitVoxels(ref visitor);
            }
            else if (rectangular && (start.X == end.X && start.Y == end.Y
                || start.X == end.X && start.Z == end.Z || start.Y == end.Y && start.Z == end.Z))
            {
                // An axial segment fills its bounding box. The inclusive center ranges are sufficient.
                grid.AddVoxelsInIndexRange(first, last, results, scratch.VoxelRedundancy);
            }
            else if (rectangular)
                CollectRectangularSlabs(grid, first, last, half, spacing, results);
            else
                CollectHexSlabs(grid, first, last, half, spacing, flat, results);
        }

        private void GetCenterRange(VoxelGrid grid, Vector3d spacing, Vector3d half,
            out VoxelIndex first, out VoxelIndex last)
        {
            // Grid admission guarantees representable offsets between its first and last centers.
            Vector3d low = Vector3d.Max(Min - half, grid.BoundsMin);
            Vector3d high = Vector3d.Min(Max + half, grid.BoundsMax);
            low -= grid.BoundsMin;
            high -= grid.BoundsMin;
            first = new(FirstCenter(low.X, spacing.X), FirstCenter(low.Y, spacing.Y),
                FirstCenter(low.Z, spacing.Z));
            last = new(GridLatticeAxis.FloorIndex(high.X, spacing.X),
                GridLatticeAxis.FloorIndex(high.Y, spacing.Y), GridLatticeAxis.FloorIndex(high.Z, spacing.Z));
        }

        private static Fixed64 HalfExtent(Fixed64 edge) =>
            Fixed64.FromRaw((edge.m_rawValue >> 1) + (edge.m_rawValue & 1));

        private static int FirstCenter(Fixed64 offset, Fixed64 spacing)
        {
            long index = Math.DivRem(offset.m_rawValue, spacing.m_rawValue, out long remainder);
            return (int)(remainder == 0 ? index : index + 1);
        }

        private void CollectRectangularSlabs(VoxelGrid grid, VoxelIndex first, VoxelIndex last,
            Vector3d half, Vector3d spacing, SwiftList<Voxel> results)
        {
            Span<SegmentAxis> axes = stackalloc SegmentAxis[3];
            axes[0] = new SegmentAxis(start.X, end.X, grid.BoundsMin.X, spacing.X, half.X, first.x, last.x);
            axes[1] = new SegmentAxis(start.Y, end.Y, grid.BoundsMin.Y, spacing.Y, half.Y, first.y, last.y);
            axes[2] = new SegmentAxis(start.Z, end.Z, grid.BoundsMin.Z, spacing.Z, half.Z, first.z, last.z);
            CollectSlabs(grid, axes, -1, results);
        }

        private void CollectHexSlabs(VoxelGrid grid, VoxelIndex first, VoxelIndex last, Vector3d half,
            Vector3d spacing, bool flat, SwiftList<Voxel> results)
        {
            // In each row parity the axial lattice is rectangular: q + r/2 is an integer
            // column plus a constant half-column stagger (swap q/r for flat-top grids).
            int column = flat ? 2 : 0;
            int row = 2 - column;
            int rowMin = flat ? first.x : first.z;
            int rowMax = flat ? last.x : last.z;
            int colMin = flat ? first.z : first.x;
            int colMax = flat ? last.z : last.x;
            int columns = flat ? grid.Length : grid.Width;
            Span<SegmentAxis> axes = stackalloc SegmentAxis[3];
            for (int parity = 0; parity <= 1; parity++)
            {
                int firstRow = rowMin + ((rowMin ^ parity) & 1);
                int lastRow = rowMax - ((rowMax ^ parity) & 1);
                if (firstRow > lastRow)
                    continue;
                // An odd row may also touch the preceding whole column. Bound the sheared
                // column addresses by actual resident rows before projecting their centers.
                int firstColumn = Math.Max(firstRow / 2, colMin - parity);
                int lastColumn = Math.Min(columns - 1 + lastRow / 2, colMax);
                if (firstColumn > lastColumn)
                    continue;
                axes[column] = new SegmentAxis(start[column], end[column], grid.BoundsMin[column], spacing[column],
                    half[column], firstColumn, lastColumn, stagger: parity != 0);
                if (parity != 0)
                    axes[column].TrimStaggeredEnds();
                if (axes[column].Count == 0)
                    continue;
                axes[row] = new SegmentAxis(start[row], end[row], grid.BoundsMin[row], spacing[row],
                    half[row], firstRow, lastRow, stride: 2);
                axes[1] = new SegmentAxis(start.Y, end.Y, grid.BoundsMin.Y, spacing.Y, half.Y, first.y, last.y);
                CollectSlabs(grid, axes, column, results);
            }
        }
        private static bool TryGetSlabVoxel(VoxelGrid grid, Span<int> address, int hexColumn, out Voxel? voxel)
        {
            int x = address[0], z = address[2];
            if (hexColumn == 0)
                x -= z / 2;
            else if (hexColumn == 2)
                z -= x / 2;
            return grid.TryGetVoxel(x, address[1], z, out voxel);
        }

        private static void CollectSlabs(VoxelGrid grid, Span<SegmentAxis> axes, int hexColumn,
            SwiftList<Voxel> results)
        {
            // Visit the longest address interval once. Each shorter-axis window contains precisely
            // the closed cell intervals that overlap this slab. Test the remaining pair before emission.
            int major = axes[0].Count >= axes[1].Count ? 0 : 1;
            if (axes[2].Count > axes[major].Count)
                major = 2;
            int second = (major + 1) % 3;
            int third = (second + 1) % 3;
            ref SegmentAxis a = ref axes[major];
            ref SegmentAxis b = ref axes[second];
            ref SegmentAxis c = ref axes[third];
            b.PrepareWindow();
            c.PrepareWindow();
            Span<int> address = stackalloc int[3];
            for (int i = 0; i < a.Count; i++)
            {
                address[major] = a.Index(i);
                Slab slab = a.Interval(i);
                b.Advance(slab);
                c.Advance(slab);
                for (int j = b.First; j < b.Limit; j++)
                {
                    address[second] = b.Index(j);
                    Slab row = b.WindowInterval(j);
                    for (int k = c.First; k < c.Limit; k++)
                    {
                        address[third] = c.Index(k);
                        if (row.Overlaps(c.WindowInterval(k))
                            && TryGetSlabVoxel(grid, address, hexColumn, out Voxel? voxel))
                            results.Add(voxel!);
                    }
                }
            }
        }

        internal bool Intersects(Vector3d low, Vector3d high)
        {
            // Intersect each coordinate slab with the endpoint range before forming unsigned
            // distances. This also handles segments spanning the entire scalar domain.
            low = Vector3d.Max(low, Min);
            high = Vector3d.Min(high, Max);
            if (low.X > high.X || low.Y > high.Y || low.Z > high.Z)
                return false;
            Slab x = new(start.X, end.X, low.X, high.X);
            Slab y = new(start.Y, end.Y, low.Y, high.Y);
            Slab z = new(start.Z, end.Z, low.Z, high.Z);
            return x.Overlaps(y) && x.Overlaps(z) && y.Overlaps(z);
        }
    }

    // Visit indices in ray direction. The near and far ends of the projected window only
    // advance as the major-axis slabs advance, even on reversed rays and shared faces.
    private struct SegmentAxis
    {
        private readonly Fixed64 _start, _end, _min, _max, _gridOrigin, _spacing, _half;
        private int _firstIndex;
        private readonly int _step;
        private readonly long _staggerOffset, _roundHalfToEven;
        internal int Count;
        internal int First, Limit;
        private Slab _firstSlab, _limitSlab;

        internal SegmentAxis(Fixed64 start, Fixed64 end, Fixed64 gridOrigin, Fixed64 spacing,
            Fixed64 half, int first, int last, int stride = 1, bool stagger = false)
        {
            _start = start;
            _end = end;
            _min = FixedMath.Min(start, end);
            _max = FixedMath.Max(start, end);
            _gridOrigin = gridOrigin;
            _spacing = spacing;
            _half = half;
            _step = start <= end ? stride : -stride;
            _staggerOffset = stagger ? spacing.m_rawValue >> 1 : 0;
            _roundHalfToEven = stagger ? spacing.m_rawValue & 1 : 0;
            _firstIndex = start <= end ? first : last;
            Count = (last - first) / stride + 1;
            First = Limit = 0;
            _firstSlab = _limitSlab = default;
        }

        internal readonly int Index(int ordinal) => _firstIndex + _step * ordinal;

        internal void TrimStaggeredEnds()
        {
            Fixed64 low = _min - _half;
            Fixed64 high = _max + _half;
            Fixed64 first = Center(0);
            Fixed64 last = Center(Count - 1);
            if (first < low || first > high)
            {
                _firstIndex += _step;
                Count--;
            }
            if (Count > 0 && (last < low || last > high))
                Count--;
        }

        private readonly Fixed64 Center(int ordinal)
        {
            // Grid admission proves the translated center fits. For a half-column stagger,
            // an odd raw width leaves an exact half-raw tie; round the complete offset to even.
            long offset = Index(ordinal) * _spacing.m_rawValue + _staggerOffset;
            return Fixed64.FromRaw(_gridOrigin.m_rawValue + offset + (offset & _roundHalfToEven));
        }
        internal readonly Slab Interval(int ordinal)
        {
            Fixed64 center = Center(ordinal);
            return new Slab(_start, _end, FixedMath.Max(_min, center - _half), FixedMath.Min(_max, center + _half));
        }

        internal void PrepareWindow() => _firstSlab = _limitSlab = Interval(0);

        internal readonly Slab WindowInterval(int ordinal) => ordinal == First ? _firstSlab : Interval(ordinal);

        internal void Advance(Slab slab)
        {
            while (First < Count && _firstSlab.EndsBefore(slab))
            {
                if (++First < Count)
                    _firstSlab = Interval(First);
            }
            if (Limit < First)
            {
                Limit = First;
                _limitSlab = _firstSlab;
            }
            while (Limit < Count && !slab.EndsBefore(_limitSlab))
            {
                if (++Limit < Count)
                    _limitSlab = Interval(Limit);
            }
        }
    }

    // Closed intervals in segment parameter space. Pairwise overlap is sufficient for three
    // intervals on a line. A constant coordinate has already passed the spatial range check.
    private readonly struct Slab
    {
        private readonly ulong enter, exit, length;

        internal Slab(Fixed64 start, Fixed64 end, Fixed64 low, Fixed64 high)
        {
            long origin = start.m_rawValue;
            if (end >= start)
            {
                length = unchecked((ulong)(end.m_rawValue - origin));
                enter = unchecked((ulong)(low.m_rawValue - origin));
                exit = unchecked((ulong)(high.m_rawValue - origin));
            }
            else
            {
                length = unchecked((ulong)(origin - end.m_rawValue));
                enter = unchecked((ulong)(origin - high.m_rawValue));
                exit = unchecked((ulong)(origin - low.m_rawValue));
            }
        }

        internal bool EndsBefore(Slab other) =>
            FixedMath.CompareUnsignedProducts(exit, other.length, other.enter, length) < 0;

        internal bool Overlaps(Slab other) =>
            FixedMath.CompareUnsignedProducts(enter, other.length, other.exit, length) <= 0
            && FixedMath.CompareUnsignedProducts(other.enter, length, exit, other.length) <= 0;
    }

    private readonly struct PhysicalSegmentVisitor : IVoxelStorageVisitor
    {
        private readonly ResidentSegment segment;
        private readonly Vector3d half;
        private readonly SwiftList<Voxel> results;

        internal PhysicalSegmentVisitor(ResidentSegment segment, Vector3d half, SwiftList<Voxel> results)
        {
            this.segment = segment;
            this.half = half;
            this.results = results;
        }

        public bool Visit(Voxel voxel)
        {
            if (segment.Intersects(voxel.WorldPosition - half, voxel.WorldPosition + half))
                results.Add(voxel);
            return true;
        }
    }
}
