//=======================================================================
// HexPrismTopology.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System.Runtime.CompilerServices;
using FixedMathSharp;
using GridForge.Spatial;

namespace GridForge.Grids.Topology;

internal sealed partial class HexPrismTopology : IGridTopology
{
    private readonly HexPlanarBasis _basis;

    public GridTopologyKind Kind => GridTopologyKind.HexPrism;

    public GridTopologyMetrics Metrics { get; }

    public Fixed64 OverlapTolerance => MaxCellEdge * Fixed64.Half;

    public Fixed64 MaxCellEdge => Metrics.LargestHexEdge;

    public int NeighborSlotCount => HexDirectionUtility.Offsets.Length;

    public HexPrismTopology(GridTopologyMetrics metrics)
    {
        Metrics = GridTopologyMetrics.Normalize(GridTopologyKind.HexPrism, metrics);
        _basis = new HexPlanarBasis(Metrics);
    }

    public GridDimensions NormalizeConfiguration(Vector3d min, Vector3d max, out Vector3d boundsMin, out Vector3d boundsMax)
    {
        boundsMin = new Vector3d(min.X, GridLatticeAxis.Floor(min.Y, Metrics.LayerHeight), min.Z);
        boundsMax = default;

        // The forward basis forms 3 * radius before halving. A valid triple
        // also bounds the smaller width (sqrt(3) * radius).
        if (Metrics.CellRadius.m_rawValue > long.MaxValue / 3
            || !Vector2d.TrySubtract(max.ToVector2d(), min.ToVector2d(), out Vector2d span))
            return default;

        _basis.GetAxial(span.X, span.Y, out Fixed64 q, out Fixed64 r);
        // A valid Q by R address space has lastQ + lastR <= AddressCount - 1.
        // A saturated inverse or cube sum cannot describe an admissible corner.
        if (FixedMath.Max(FixedMath.Max(q, r), q + r) >= new Fixed64(int.MaxValue))
            return default;

        VoxelIndex maxIndex = GetMaxIndex(span, q, r);
        // Each horizontal coordinate increases monotonically over nonnegative
        // local indices. Checking the furthest offset and then its translation
        // proves both operations fit at every center.
        if (!_basis.TryGetOffset(maxIndex, out Vector2d offset)
            || !Vector2d.TryAdd(min.ToVector2d(), offset, out Vector2d corner))
            return default;

        boundsMax = new Vector3d(corner.X, GridLatticeAxis.Ceiling(max.Y, Metrics.LayerHeight), corner.Y);
        int height = GridLatticeAxis.GetLength(boundsMin.Y, boundsMax.Y, Metrics.LayerHeight);
        return new GridDimensions(maxIndex.x + 1, height, maxIndex.z + 1);
    }

    public (Vector3d min, Vector3d max) NormalizeBounds(Vector3d min, Vector3d max, Fixed64? padding = null)
    {
        Fixed64 fixedPadding = padding.HasValue && padding.Value > Fixed64.Zero
            ? padding.Value
            : Fixed64.Zero;

        min -= fixedPadding;
        max += fixedPadding;

        Fixed64 yMin = GridLatticeAxis.Floor(min.Y, Metrics.LayerHeight);
        Fixed64 yMax = GridLatticeAxis.Ceiling(max.Y, Metrics.LayerHeight);
        Vector3d normalizedMin = new(min.X, yMin, min.Z);

        Vector2d span = max.ToVector2d() - min.ToVector2d();
        _basis.GetAxial(span.X, span.Y, out Fixed64 q, out Fixed64 r);
        VoxelIndex maxIndex = GetMaxIndex(span, q, r);
        Vector3d planarOffset = _basis.GetOffset(maxIndex, Metrics.LayerHeight);
        Vector3d normalizedMax = new Vector3d(min.X + planarOffset.X, yMax, min.Z + planarOffset.Z);

        return (normalizedMin, normalizedMax);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsInBounds(
        Vector3d boundsMin,
        Vector3d boundsMax,
        int width,
        int height,
        int length,
        Vector3d position) =>
        TryGetVoxelIndex(boundsMin, boundsMax, width, height, length, position, out _);

    public bool TryGetVoxelIndex(
        Vector3d boundsMin,
        Vector3d boundsMax,
        int width,
        int height,
        int length,
        Vector3d position,
        out VoxelIndex result)
    {
        result = default;

        if (!IsInsideCoarseBounds(boundsMin, boundsMax, position))
            return false;

        VoxelIndex rounded = GetVoxelIndex(boundsMin, position);
        if ((uint)rounded.x >= (uint)width
            || (uint)rounded.y >= (uint)height
            || (uint)rounded.z >= (uint)length)
        {
            return false;
        }

        result = rounded;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3d GetWorldPosition(Vector3d boundsMin, VoxelIndex index) =>
        boundsMin + _basis.GetOffset(index, Metrics.LayerHeight);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3d GetWorldOffset((int x, int y, int z) offset) =>
        _basis.GetOffset(new VoxelIndex(offset.x, offset.y, offset.z), Metrics.LayerHeight);

    public VoxelIndex GetNeighborOffset(int slot) => HexDirectionUtility.Offsets[slot];

    public bool TryGetNeighborSlotFromWorldDelta(Vector3d worldDelta, out int slot)
    {
        _basis.GetAxial(worldDelta.X, worldDelta.Z, out Fixed64 q, out Fixed64 r);
        HexCoordinateUtility.RoundCube(q, r, out int roundedQ, out int roundedR);

        int yDirection = worldDelta.Y.Sign();
        if (yDirection != 0)
        {
            if (roundedQ == 0 && roundedR == 0)
                return TryGetNeighborSlot(new VoxelIndex(0, yDirection, 0), out slot);

            VoxelIndex planarOffset = NormalizePlanarOffset(roundedQ, roundedR);
            if (planarOffset == default)
            {
                slot = -1;
                return false;
            }

            return TryGetNeighborSlot(new VoxelIndex(planarOffset.x, yDirection, planarOffset.z), out slot);
        }

        return TryGetNeighborSlot(NormalizePlanarOffset(roundedQ, roundedR), out slot);
    }

    public bool IsFacingBoundary(VoxelIndex voxelIndex, int slot, int width, int height, int length)
    {
        VoxelIndex offset = HexDirectionUtility.Offsets[slot];
        return RectangularDirectionUtility.IsAxisFacingBoundary(voxelIndex.x, offset.x, width)
            && RectangularDirectionUtility.IsAxisFacingBoundary(voxelIndex.y, offset.y, height)
            && RectangularDirectionUtility.IsAxisFacingBoundary(voxelIndex.z, offset.z, length);
    }

    public void GetBoundaryRange(
        int slot,
        int width,
        int height,
        int length,
        out int xStart,
        out int xEnd,
        out int yStart,
        out int yEnd,
        out int zStart,
        out int zEnd)
    {
        VoxelIndex offset = HexDirectionUtility.Offsets[slot];
        (xStart, xEnd) = RectangularDirectionUtility.GetBoundaryRange(offset.x, width);
        (yStart, yEnd) = RectangularDirectionUtility.GetBoundaryRange(offset.y, height);
        (zStart, zEnd) = RectangularDirectionUtility.GetBoundaryRange(offset.z, length);
    }

    public Vector3d FloorToGrid(
        Vector3d boundsMin,
        Vector3d boundsMax,
        int width,
        int height,
        int length,
        Vector3d position)
    {
        VoxelIndex index = ClampToGrid(boundsMin, width, height, length, position);
        return GetWorldPosition(boundsMin, index);
    }

    public Vector3d CeilToGrid(
        Vector3d boundsMin,
        Vector3d boundsMax,
        int width,
        int height,
        int length,
        Vector3d position)
    {
        VoxelIndex index = ClampToGrid(boundsMin, width, height, length, position);
        return GetWorldPosition(boundsMin, index);
    }

    public (int x, int y, int z) SnapToScanCell(Vector3d boundsMin, Vector3d position, int scanCellSize)
    {
        VoxelIndex index = GetVoxelIndex(boundsMin, position);
        return (index.x / scanCellSize, index.y / scanCellSize, index.z / scanCellSize);
    }

    private VoxelIndex ClampToGrid(
        Vector3d boundsMin,
        int width,
        int height,
        int length,
        Vector3d position)
    {
        VoxelIndex rounded = GetVoxelIndex(boundsMin, position);
        return new VoxelIndex(
            FixedMath.Clamp(rounded.x, 0, width - 1),
            FixedMath.Clamp(rounded.y, 0, height - 1),
            FixedMath.Clamp(rounded.z, 0, length - 1));
    }

    private VoxelIndex GetVoxelIndex(Vector3d boundsMin, Vector3d position)
    {
        Vector3d offset = position - boundsMin;
        _basis.GetAxial(offset.X, offset.Z, out Fixed64 q, out Fixed64 r);
        HexCoordinateUtility.RoundCube(q, r, out int roundedQ, out int roundedR);
        return new VoxelIndex(roundedQ, GridLatticeAxis.FloorIndex(offset.Y, Metrics.LayerHeight), roundedR);
    }

    private VoxelIndex GetMaxIndex(Vector2d span, Fixed64 qMax, Fixed64 rMax)
    {
        // An odd raw width at an odd coupled index rounds its half-raw center to even.
        // Its continuous inverse can sit on either side of the integer address.
        // Preserve exact authored corners before applying outward rounding.
        HexCoordinateUtility.RoundCube(qMax, rMax, out int roundedQ, out int roundedR);
        VoxelIndex rounded = new VoxelIndex(roundedQ, 0, roundedR);
        Vector3d projected = _basis.GetOffset(rounded, Metrics.LayerHeight);
        if (roundedQ >= 0 && roundedR >= 0
            && projected.X == span.X
            && projected.Z == span.Y)
        {
            return rounded;
        }

        int maxQ = HexCoordinateUtility.CeilToIntWithTolerance(FixedMath.Max(qMax, Fixed64.Zero));
        int maxR = HexCoordinateUtility.CeilToIntWithTolerance(FixedMath.Max(rMax, Fixed64.Zero));

        return new VoxelIndex(
            maxQ,
            0,
            maxR);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsInsideCoarseBounds(Vector3d boundsMin, Vector3d boundsMax, Vector3d position) =>
        boundsMin.X <= position.X && position.X <= boundsMax.X
        && boundsMin.Y <= position.Y && position.Y <= boundsMax.Y
        && boundsMin.Z <= position.Z && position.Z <= boundsMax.Z;

    private static bool TryGetNeighborSlot(VoxelIndex neighborOffset, out int slot)
    {
        for (int i = 0; i < HexDirectionUtility.Offsets.Length; i++)
        {
            if (HexDirectionUtility.Offsets[i] == neighborOffset)
            {
                slot = i;
                return true;
            }
        }

        slot = -1;
        return false;
    }

    private static VoxelIndex NormalizePlanarOffset(int q, int r)
    {
        if (q > 0 && r == 0)
            return new VoxelIndex(1, 0, 0);
        if (q > 0 && r < 0)
            return new VoxelIndex(1, 0, -1);
        if (q == 0 && r < 0)
            return new VoxelIndex(0, 0, -1);
        if (q < 0 && r == 0)
            return new VoxelIndex(-1, 0, 0);
        if (q < 0 && r > 0)
            return new VoxelIndex(-1, 0, 1);
        if (q == 0 && r > 0)
            return new VoxelIndex(0, 0, 1);

        return default;
    }
}
