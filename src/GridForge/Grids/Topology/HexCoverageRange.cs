//=======================================================================
// HexCoverageRange.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp;
using FixedMathSharp.Geometry;
using GridForge.Spatial;

namespace GridForge.Grids.Topology;

/// <summary>Local hex voxel intervals for resident bounds coverage in Q, layer, R order.</summary>
/// <remarks>
/// The default range is empty. A range describes local coordinates only.
/// Retain the originating grid identity separately when storing a range.
/// </remarks>
public readonly struct HexCoverageRange
{
    /// <summary>Lowest included layer, shared by all occupied rows.</summary>
    public readonly int FirstLayer;

    /// <summary>Highest included layer, shared by all occupied rows.</summary>
    public readonly int LastLayer;

    /// <summary>Lowest candidate axial Q. Check each candidate with <see cref="TryGetRow"/>.</summary>
    public readonly int FirstQ;

    /// <summary>Gets the upper limit for iterating axial Q candidates.</summary>
    /// <value>The highest candidate Q, or -1 for an empty range.</value>
    public int LastQ => _endQ - 1;

    private readonly int _endQ;
    private readonly int _firstR;
    private readonly int _lastR;
    private readonly long _firstHalf;
    private readonly long _lastHalf;
    private readonly bool _flat;

    internal HexCoverageRange(VoxelGrid grid, Vector3d min, Vector3d max)
        : this(grid, min, max, Layers(grid, min, max)) { }

    private static (int first, int last) Layers(VoxelGrid grid, Vector3d min, Vector3d max)
    {
        // Clipping to the first and last center guarantees a layer range.
        GridLatticeAxis.TryGetRange(min.Y, max.Y, grid.BoundsMin.Y, grid.BoundsMax.Y,
            grid.Topology.Metrics.LayerHeight, grid.Height, out int first, out int last);
        return (first, last);
    }

    internal static bool TryCreate(VoxelGrid grid, Vector3d min, Vector3d max,
        FixedBoundBox? centerBounds, out HexCoverageRange coverage)
    {
        coverage = default;
        var layers = Layers(grid, min, max);
        if (centerBounds is { } bounds)
        {
            if (!TopologyVoxelRangeUtility.TryClipBoundsToGrid(grid, bounds.Min, bounds.Max,
                out var low, out var high))
                return false;

            // The resident query snaps Y outward. Restrict its selected layers
            // to centers inside the filter, which snaps inward instead.
            Fixed64 step = grid.Topology.Metrics.LayerHeight;
            layers.first = Math.Max(layers.first, -GridLatticeAxis.FloorIndex(grid.BoundsMin.Y - low.Y, step));
            layers.last = Math.Min(layers.last, GridLatticeAxis.FloorIndex(high.Y - grid.BoundsMin.Y, step));
            min = Vector3d.Max(min, low);
            max = Vector3d.Min(max, high);
            if (layers.first > layers.last || min.X > max.X || min.Z > max.Z)
                return false;
        }

        var candidate = new HexCoverageRange(grid, min, max, layers);
        // A narrow flat-top filter can select a single half column. Then
        // only every other Q has a center, so test both parities.
        if (!candidate.TryGetRow(candidate.FirstQ, out _, out _)
            && !candidate.TryGetRow(candidate.FirstQ + 1, out _, out _))
            return false;

        coverage = candidate;
        return true;
    }

    private HexCoverageRange(VoxelGrid grid, Vector3d min, Vector3d max, (int first, int last) layers)
    {
        FirstLayer = layers.first;
        LastLayer = layers.last;
        // Project relative to the first center. The straight axis is Q for
        // flat tops and R for pointy tops. Along the staggered axis count
        // half columns, Q + 2R or 2Q + R respectively.
        min -= grid.BoundsMin;
        max -= grid.BoundsMin;
        var basis = new HexPlanarBasis(grid.Topology.Metrics);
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
        _endQ = 1 + (int)(_flat
            ? Math.Min(last, _lastHalf)
            : Math.Min(grid.Width - 1, (_lastHalf - _firstR) >> 1));
    }

    /// <summary>Tests whether a local coordinate belongs to the range.</summary>
    /// <param name="index">An axial Q, vertical layer and axial R. Only coordinate values are compared.</param>
    /// <returns>True if the coordinate is included on a covered layer and row.</returns>
    public bool Contains(VoxelIndex index) =>
        index.y >= FirstLayer && index.y <= LastLayer
        && TryGetRow(index.x, out int first, out int last)
        && index.z >= first && index.z <= last;

    /// <summary>Returns the inclusive axial R interval for one Q across all covered layers.</summary>
    /// <param name="q">Local axial Q coordinate.</param>
    /// <param name="firstR">Lowest included R, or zero on failure.</param>
    /// <param name="lastR">Highest included R, or zero on failure.</param>
    /// <returns>False for an empty range, an out-of-range Q or a row containing no selected centers.</returns>
    public bool TryGetRow(int q, out int firstR, out int lastR)
    {
        if (q >= FirstQ && q <= LastQ)
        {
            GetRow(q, out firstR, out lastR);
            if (firstR <= lastR)
                return true;
        }
        firstR = lastR = 0;
        return false;
    }

    internal void GetRow(int q, out int first, out int last)
    {
        // The unfiltered resident trace spans a full center spacing or a
        // clipped extremum. Additional center filtering can leave empty rows.
        // Signed shifts round down, including below the grid origin.
        long lower = _flat ? (_firstHalf - q + 1) >> 1 : _firstHalf - 2L * q;
        long upper = _flat ? (_lastHalf - q) >> 1 : _lastHalf - 2L * q;
        first = (int)Math.Max(_firstR, lower);
        last = (int)Math.Min(_lastR, upper);
    }
}
