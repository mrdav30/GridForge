//=======================================================================
// HexCoverageRange.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp;

namespace GridForge.Grids.Topology;

/// <summary>Exact hex center intervals for unmetered bounds coverage in Q, layer, R order.</summary>
internal readonly struct HexCoverageRange
{
    internal readonly int FirstLayer;
    internal readonly int LastLayer;
    internal readonly int FirstQ;
    internal readonly int LastQ;
    private readonly int _firstR;
    private readonly int _lastR;
    private readonly long _firstHalf;
    private readonly long _lastHalf;
    private readonly bool _flat;

    internal HexCoverageRange(VoxelGrid grid, Vector3d min, Vector3d max)
    {
        GridTopologyMetrics metrics = grid.Topology.Metrics;
        // Clipping to the first and last center guarantees a layer range.
        GridLatticeAxis.TryGetRange(min.Y, max.Y, grid.BoundsMin.Y, grid.BoundsMax.Y,
            metrics.LayerHeight, grid.Height, out FirstLayer, out LastLayer);

        // Project relative to the first center. The straight axis is Q for
        // flat tops and R for pointy tops. Along the staggered axis count
        // half columns, Q + 2R or 2Q + R respectively.
        min -= grid.BoundsMin;
        max -= grid.BoundsMin;
        var basis = new HexPlanarBasis(metrics);
        _flat = basis.IsFlat;
        int first = -GridLatticeAxis.FloorIndex(-(_flat ? min.X : min.Z), basis.RowStep);
        int last = GridLatticeAxis.FloorIndex(_flat ? max.X : max.Z, basis.RowStep);
        _firstHalf = basis.FirstHalfColumn(_flat ? min.Z : min.X);
        _lastHalf = basis.LastHalfColumn(_flat ? max.Z : max.X);

        // Intersect with the finite R extent before walking Q. Half-column
        // counts may exceed Int32 even when every address fits.
        _firstR = _flat ? 0 : first;
        _lastR = _flat ? grid.Length - 1 : last;
        FirstQ = (int)(_flat
            ? Math.Max(first, _firstHalf - 2L * _lastR)
            : Math.Max(0, (_firstHalf - _lastR + 1) >> 1));
        LastQ = (int)(_flat
            ? Math.Min(last, _lastHalf)
            : Math.Min(grid.Width - 1, (_lastHalf - _firstR) >> 1));
    }

    internal void GetRow(int q, out int first, out int last)
    {
        // The expanded interval spans at least a full center spacing.
        // If clipping leaves only one half column, it is a grid extremum
        // and the Q limits above admit only its matching corner.
        // Signed shifts round down, including below the grid origin.
        long lower = _flat ? (_firstHalf - q + 1) >> 1 : _firstHalf - 2L * q;
        long upper = _flat ? (_lastHalf - q) >> 1 : _lastHalf - 2L * q;
        first = (int)Math.Max(_firstR, lower);
        last = (int)Math.Min(_lastR, upper);
    }
}
