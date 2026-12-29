using System;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using FixedMathSharp;
using FixedMathSharp.Geometry;
using GridForge.Configuration;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public sealed class GridCellGeometryTests : IDisposable
{
    private readonly GridWorld _world = GridWorldTestFactory.CreateWorld(spatialGridCellSize: 16);

    public void Dispose()
    {
        _world.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void RectangularPrism_ShouldExposeExactFootprintVerticalBoundsAndInradius()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(
            new Fixed64(4),
            new Fixed64(6),
            new Fixed64(8));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                new Vector3d(10, 20, 30),
                new Vector3d(10, 20, 30),
                topologyMetrics: metrics),
            out ushort gridIndex));

        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Assert.True(GridCellGeometry.TryGetPrism(grid, new VoxelIndex(0, 0, 0), out GridCellPrism prism));

        Assert.Equal(GridTopologyKind.RectangularPrism, prism.TopologyKind);
        Assert.Equal(new Fixed64(15), prism.VerticalMin);
        Assert.Equal(new Fixed64(21), prism.VerticalMax);
        Assert.Equal(new Fixed64(2), prism.PlanarInradius);
        Assert.Equal(
            new[]
            {
                new Vector2d(6, 20),
                new Vector2d(10, 20),
                new Vector2d(10, 28),
                new Vector2d(6, 28)
            },
            GetFootprint(prism));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void RectangularContainment_ShouldKeepClosedFacesAndRejectOneRawUnitOutside(int translation)
    {
        Fixed64 offset = translation < 0 ? Fixed64.MinValue + new Fixed64(4)
            : translation > 0 ? Fixed64.MaxValue - new Fixed64(4) : Fixed64.Zero;
        Vector3d center = new(offset, offset, offset);
        GridCellPrism prism = CreateOfflinePrism(GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(4), new Fixed64(2), new Fixed64(6)), center);

        Assert.True(prism.Contains(center));
        for (int corner = 0; corner < 8; corner++)
            Assert.True(prism.Contains(center + new Vector3d(
                (corner & 1) == 0 ? -2 : 2,
                (corner & 2) == 0 ? -1 : 1,
                (corner & 4) == 0 ? -3 : 3)));

        foreach (int sign in new[] { -1, 1 })
        {
            Assert.False(prism.Contains(center + new Vector3d(
                sign * (new Fixed64(2) + Fixed64.MinIncrement), Fixed64.Zero, Fixed64.Zero)));
            Assert.False(prism.Contains(center + new Vector3d(
                Fixed64.Zero, sign * (Fixed64.One + Fixed64.MinIncrement), Fixed64.Zero)));
            Assert.False(prism.Contains(center + new Vector3d(
                Fixed64.Zero, Fixed64.Zero, sign * (new Fixed64(3) + Fixed64.MinIncrement))));
        }

        // Do not narrow point-center differences before rejecting distant points.
        Fixed64 distant = translation > 0 ? Fixed64.MinValue : Fixed64.MaxValue;
        Assert.False(prism.Contains(new Vector3d(distant, center.Y, center.Z)));
        Assert.False(prism.Contains(new Vector3d(center.X, center.Y, distant)));
    }

    [Fact]
    public void TryGetPrism_ShouldRejectMissingAndInactiveCells()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, Vector3d.Zero),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];

        Assert.False(GridCellGeometry.TryGetPrism(grid, new VoxelIndex(1, 0, 0), out _));
        Assert.True(_world.TryRemoveGrid(gridIndex));
        Assert.False(GridCellGeometry.TryGetPrism(grid, default, out _));
    }

    [Theory]
    [InlineData(GridTopologyKind.RectangularPrism, HexOrientation.PointyTop)]
    [InlineData(GridTopologyKind.RectangularPrism, (HexOrientation)42)]
    [InlineData(GridTopologyKind.HexPrism, HexOrientation.PointyTop)]
    [InlineData(GridTopologyKind.HexPrism, HexOrientation.FlatTop)]
    public void TryCreatePrism_ShouldIgnoreMetricsUnusedByItsTopology(
        GridTopologyKind kind, HexOrientation orientation)
    {
        bool rectangular = kind == GridTopologyKind.RectangularPrism;
        GridTopologyMetrics canonical = rectangular
            ? GridTopologyMetrics.Rectangular(new Fixed64(4), new Fixed64(6), new Fixed64(8))
            : GridTopologyMetrics.Hex(new Fixed64(2), new Fixed64(6), orientation);
        GridTopologyMetrics supplied = new GridTopologyMetrics(
            rectangular ? Fixed64.MinValue : canonical.CellRadius,
            rectangular ? canonical.CellWidth : Fixed64.MinValue,
            canonical.LayerHeight,
            rectangular ? canonical.CellLength : Fixed64.MaxValue,
            orientation);
        Vector3d center = new Vector3d(10, -20, 30);
        WorldVoxelIndex cell = new WorldVoxelIndex(7, 3, 11, new VoxelIndex(2, 4, 6));

        Assert.True(GridCellGeometry.TryCreatePrism(kind, canonical, center, cell, out GridCellPrism expected));
        Assert.True(GridCellGeometry.TryCreatePrism(kind, supplied, center, cell, out GridCellPrism actual));

        Assert.Equal(cell, actual.Cell);
        Assert.Equal(kind, actual.TopologyKind);
        Assert.Equal(center, actual.Center);
        Assert.Equal(expected.VerticalMin, actual.VerticalMin);
        Assert.Equal(expected.VerticalMax, actual.VerticalMax);
        Assert.Equal(expected.PlanarInradius, actual.PlanarInradius);
        Assert.Equal(GetFootprint(expected), GetFootprint(actual));
    }

    [Fact]
    public void TryCreatePrism_ShouldFailWhenExactBoundsCannotBeRepresented()
    {
        GridTopologyMetrics rectangular = GridTopologyMetrics.Rectangular(new Fixed64(2));
        GridTopologyMetrics hex = GridTopologyMetrics.Hex(
            new Fixed64(2),
            new Fixed64(2),
            HexOrientation.PointyTop);

        Assert.False(GridCellGeometry.TryCreatePrism(
            GridTopologyKind.RectangularPrism,
            rectangular,
            new Vector3d(Fixed64.MaxValue, Fixed64.Zero, Fixed64.Zero),
            default,
            out _));
        Assert.False(GridCellGeometry.TryCreatePrism(
            GridTopologyKind.RectangularPrism,
            rectangular,
            new Vector3d(Fixed64.Zero, Fixed64.MinValue, Fixed64.Zero),
            default,
            out _));
        Assert.False(GridCellGeometry.TryCreatePrism(
            GridTopologyKind.HexPrism,
            hex,
            new Vector3d(Fixed64.Zero, Fixed64.Zero, Fixed64.MaxValue),
            default,
            out _));
        Assert.False(GridCellGeometry.TryCreatePrism(
            GridTopologyKind.HexPrism,
            GridTopologyMetrics.Hex(new Fixed64(2), new Fixed64(2), HexOrientation.FlatTop),
            new Vector3d(Fixed64.MaxValue, Fixed64.Zero, Fixed64.Zero),
            default,
            out _));
    }

    [Fact]
    public void TryCreatePrism_ShouldRejectInvalidAndOverflowingMetrics()
    {
        Assert.False(GridCellGeometry.TryCreatePrism(
            (GridTopologyKind)byte.MaxValue,
            GridTopologyMetrics.Rectangular(new Fixed64(2)),
            Vector3d.Zero,
            default,
            out _));
        Assert.False(GridCellGeometry.TryCreatePrism(
            GridTopologyKind.RectangularPrism,
            default,
            Vector3d.Zero,
            default,
            out _));
        Assert.False(GridCellGeometry.TryCreatePrism(
            GridTopologyKind.HexPrism,
            GridTopologyMetrics.Hex(Fixed64.MaxValue, new Fixed64(2)),
            Vector3d.Zero,
            default,
            out _));
    }

    [Fact]
    public void ConvexContactPolygon_ShouldPreserveEveryBoundaryVertexAndRejectInvalidBuffers()
    {
        Vector2d[] vertices =
        {
            new(0, 0), new(1, 0), new(2, 0), new(3, 0),
            new(4, 0), new(5, 0), new(6, 0), new(7, 0),
            new(8, 0), new(9, 0), new(10, 0), new(11, 0)
        };
        var polygon = new GridConvexPolygon2d(vertices);
        var copied = new Vector2d[vertices.Length];

        polygon.CopyTo(copied);

        Assert.Equal(vertices, copied);
        Assert.Equal(vertices[6], polygon.GetVertex(6));
        Assert.Equal(vertices[11], polygon.GetVertex(11));
        Assert.Throws<ArgumentOutOfRangeException>(() => polygon.GetVertex(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => polygon.GetVertex(vertices.Length));
        Assert.Throws<ArgumentException>(() => polygon.CopyTo(new Vector2d[vertices.Length - 1]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new GridConvexPolygon2d(new Vector2d[GridConvexPolygon2d.MaxVertexCount + 1]));
    }

    [Fact]
    public void CellPrism_ShouldRejectMalformedFootprintsAndContainOnlyItsClosedVerticalSpan()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new GridCellPrism(
            default,
            GridTopologyKind.RectangularPrism,
            Vector3d.Zero,
            -Fixed64.One,
            Fixed64.One,
            Fixed64.One,
            new Vector2d[3]));

        GridCellPrism prism = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(2), new Fixed64(2), new Fixed64(2)),
            Vector3d.Zero);

        Assert.True(prism.Contains(new Vector3d(0, -1, 0)));
        Assert.True(prism.Contains(new Vector3d(0, 1, 0)));
        Assert.False(prism.Contains(new Vector3d(0, -2, 0)));
        Assert.False(prism.Contains(new Vector3d(0, 2, 0)));
        Assert.False(default(GridCellPrism).Contains(Vector3d.Zero));
        Assert.Throws<ArgumentException>(() => prism.CopyFootprintTo(new Vector2d[3]));
        Assert.Throws<ArgumentOutOfRangeException>(() => prism.GetFootprintVertex(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => prism.GetFootprintVertex(prism.FootprintVertexCount));
    }

    [Fact]
    public void NavigationPortal_ShouldFailClosedForDegenerateCapacityDirectionAndTranslation()
    {
        var vertical = new GridNavigationPortal(
            VoxelContactFaceKind.Vertical,
            new Vector3d(1, 0, 0),
            Vector3d.Zero,
            Fixed64.One,
            Fixed64.One,
            new Vector2d(Fixed64.Zero, Fixed64.Zero),
            new Vector2d(Fixed64.One, Fixed64.Zero));
        var horizontalWithoutDirection = new GridNavigationPortal(
            VoxelContactFaceKind.Horizontal,
            Vector3d.Zero,
            Vector3d.Zero,
            Fixed64.One,
            Fixed64.One,
            default,
            default);

        Assert.True(vertical.IsValid);
        Assert.False(new GridNavigationPortal(
            VoxelContactFaceKind.Vertical,
            Vector3d.Zero,
            Vector3d.Zero,
            Fixed64.One,
            Fixed64.One,
            default,
            default).IsValid);
        Assert.False(new GridNavigationPortal(
            VoxelContactFaceKind.None,
            Vector3d.Zero,
            Vector3d.Zero,
            Fixed64.One,
            Fixed64.One,
            default,
            default).IsValid);
        Assert.False(new GridNavigationPortal(
            VoxelContactFaceKind.Horizontal,
            Vector3d.Zero,
            Vector3d.Zero,
            -Fixed64.One,
            Fixed64.One,
            default,
            default).IsValid);
        Assert.False(new GridNavigationPortal(
            VoxelContactFaceKind.Horizontal,
            Vector3d.Zero,
            Vector3d.Zero,
            Fixed64.One,
            Fixed64.Zero,
            default,
            default).IsValid);
        Assert.False(horizontalWithoutDirection.TryResolveProfile(
            Fixed64.Zero,
            Fixed64.One,
            out _,
            out _));

        var firstEndpointOverflow = new GridNavigationPortal(
            VoxelContactFaceKind.Vertical,
            new Vector3d(1, 0, 0),
            Vector3d.Zero,
            Fixed64.One,
            Fixed64.One,
            new Vector2d(Fixed64.MaxValue, Fixed64.Zero),
            Vector2d.Zero);
        Assert.False(firstEndpointOverflow.TryTranslate(
            new Vector3d(Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero),
            out _));

        var secondEndpointOverflow = new GridNavigationPortal(
            VoxelContactFaceKind.Vertical,
            new Vector3d(1, 0, 0),
            Vector3d.Zero,
            Fixed64.One,
            Fixed64.One,
            Vector2d.Zero,
            new Vector2d(Fixed64.MaxValue, Fixed64.Zero));
        Assert.False(secondEndpointOverflow.TryTranslate(
            new Vector3d(Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero),
            out _));

        var horizontalUnderflow = new GridNavigationPortal(
            VoxelContactFaceKind.Horizontal,
            new Vector3d(0, 1, 0),
            new Vector3d(Fixed64.Zero, Fixed64.MinValue, Fixed64.Zero),
            Fixed64.One,
            Fixed64.One,
            default,
            default);
        Assert.False(horizontalUnderflow.TryResolveProfile(
            Fixed64.Zero,
            Fixed64.One,
            out _,
            out _));
    }

    [Fact]
    public void TryCreatePrism_ShouldFailClosedWhenMetricsCannotBeBisectedExactly()
    {
        Fixed64 oddRaw = Fixed64.FromRaw(Fixed64.One.m_rawValue + 1L);

        Assert.False(GridCellGeometry.TryCreatePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(oddRaw, Fixed64.One, Fixed64.One),
            Vector3d.Zero,
            default,
            out _));
        Assert.False(GridCellGeometry.TryCreatePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(Fixed64.One, oddRaw, Fixed64.One),
            Vector3d.Zero,
            default,
            out _));
        Assert.False(GridCellGeometry.TryCreatePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(Fixed64.One, Fixed64.One, oddRaw),
            Vector3d.Zero,
            default,
            out _));

        foreach (HexOrientation orientation in new[] { HexOrientation.PointyTop, HexOrientation.FlatTop })
        {
            Assert.False(GridCellGeometry.TryCreatePrism(
                GridTopologyKind.HexPrism,
                GridTopologyMetrics.Hex(oddRaw, Fixed64.One, orientation),
                Vector3d.Zero,
                default,
                out _));
            Assert.False(GridCellGeometry.TryCreatePrism(
                GridTopologyKind.HexPrism,
                GridTopologyMetrics.Hex(Fixed64.One, oddRaw, orientation),
                Vector3d.Zero,
                default,
                out _));
        }
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void HexPrism_ShouldExposeStrictlyConvexOrientationSpecificFootprint(HexOrientation orientation)
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(new Fixed64(2), new Fixed64(4), orientation);
        GridConfiguration configuration = CreateHexConfiguration(Vector3d.Zero, metrics, new VoxelIndex(0, 0, 0));
        Assert.True(_world.TryAddGrid(configuration, out ushort gridIndex));

        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        Assert.True(GridCellGeometry.TryGetPrism(grid, new VoxelIndex(0, 0, 0), out GridCellPrism prism));
        Vector2d[] footprint = GetFootprint(prism);

        Assert.Equal(6, footprint.Length);
        Assert.True(FixedMathSharp.Geometry.FixedConvex2dRelations.IsStrictlyConvex(footprint));
        Assert.Equal(new Fixed64(-2), prism.VerticalMin);
        Assert.Equal(new Fixed64(2), prism.VerticalMax);
        Assert.Equal(HexCoordinateUtility.Sqrt3, prism.PlanarInradius);
        if (orientation == HexOrientation.PointyTop)
        {
            Assert.Equal(new Vector2d(0, -2), footprint[0]);
            Assert.Equal(new Vector2d(HexCoordinateUtility.Sqrt3, new Fixed64(-1)), footprint[1]);
        }
        else
        {
            Assert.Equal(new Vector2d(-2, 0), footprint[0]);
            Assert.Equal(new Vector2d(new Fixed64(-1), -HexCoordinateUtility.Sqrt3), footprint[1]);
        }
    }

    [Fact]
    public void RectangularContacts_ShouldClassifyFaceEdgePointVolumeAndSeparation()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(2));
        GridCellPrism origin = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);

        Assert.Equal(VoxelContactKind.Face, ContactAt(new Vector3d(2, 0, 0)).Kind);
        Assert.Equal(VoxelContactKind.Edge, ContactAt(new Vector3d(2, 2, 0)).Kind);
        Assert.Equal(VoxelContactKind.Point, ContactAt(new Vector3d(2, 2, 2)).Kind);
        Assert.Equal(VoxelContactKind.VolumeOverlap, ContactAt(new Vector3d(1, 0, 0)).Kind);
        Assert.Equal(VoxelContactKind.Separated, ContactAt(new Vector3d(3, 0, 0)).Kind);
        Assert.Equal(VoxelContactKind.Separated, ContactAt(new Vector3d(0, 3, 0)).Kind);

        VoxelContactManifold face = ContactAt(new Vector3d(2, 0, 0));
        Assert.Equal(VoxelContactFaceKind.Vertical, face.FaceKind);
        Assert.Equal(new Fixed64(2), face.VerticalFaceWidth);
        Assert.Equal(new Fixed64(2), face.VerticalFaceHeight);
        Assert.Equal(new Fixed64(4), face.CheckedArea);
        Assert.True(face.IsPositiveAreaFace);

        VoxelContactManifold ContactAt(Vector3d targetCenter) =>
            GridCellGeometry.GetContact(
                origin,
                CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, targetCenter));
    }

    [Fact]
    public void RectangularHorizontalContact_ShouldCarryExactOverlapPolygon()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(2));
        GridCellPrism lower = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);
        GridCellPrism upper = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(0, 2, 0));

        VoxelContactManifold manifold = GridCellGeometry.GetContact(lower, upper);

        Assert.Equal(VoxelContactKind.Face, manifold.Kind);
        Assert.Equal(VoxelContactFaceKind.Horizontal, manifold.FaceKind);
        Assert.Equal(new Fixed64(1), manifold.VerticalMin);
        Assert.Equal(manifold.VerticalMin, manifold.VerticalMax);
        Assert.Equal(new Fixed64(4), manifold.CheckedArea);
        Assert.Equal(4, manifold.HorizontalPolygon.VertexCount);
        Assert.Equal(Fixed64.Zero, manifold.VerticalFaceWidth);
        Assert.Equal(Fixed64.Zero, manifold.VerticalFaceHeight);
    }

    [Fact]
    public void NavigationPortal_RectangularVerticalFace_ShouldExposeExactCapacityBoundary()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(
            new Fixed64(4),
            new Fixed64(6),
            new Fixed64(8));
        GridCellPrism source = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));

        Assert.True(GridCellGeometry.TryCreateNavigationPortal(source, target, out GridNavigationPortal portal));

        Assert.True(portal.IsValid);
        Assert.Equal(VoxelContactFaceKind.Vertical, portal.FaceKind);
        Assert.Equal(new Vector3d(4, 0, 0), portal.SourceToTarget);
        Assert.Equal(new Vector3d(2, -3, 0), portal.CanonicalFacePoint);
        Assert.Equal(new Fixed64(4), portal.MaximumHorizontalRadius);
        Assert.Equal(new Fixed64(6), portal.MaximumBodyHeight);
        Assert.Equal(new Vector2d(2, -4), portal.VerticalFaceSegmentStart);
        Assert.Equal(new Vector2d(2, 4), portal.VerticalFaceSegmentEnd);
        Assert.Equal(GridNavigationPortal.SizeInBytes, Unsafe.SizeOf<GridNavigationPortal>());
        Assert.True(portal.TryResolveProfile(
            new Fixed64(4),
            new Fixed64(6),
            out Vector3d sourceAnchor,
            out Vector3d targetAnchor));
        Assert.Equal(new Vector3d(2, -3, 0), sourceAnchor);
        Assert.Equal(sourceAnchor, targetAnchor);
        Assert.True(source.Contains(sourceAnchor));
        Assert.True(target.Contains(targetAnchor));

        Assert.False(portal.TryResolveProfile(
            new Fixed64(4) + Fixed64.MinIncrement,
            new Fixed64(6),
            out _,
            out _));
        Assert.False(portal.TryResolveProfile(
            new Fixed64(4),
            new Fixed64(6) + Fixed64.MinIncrement,
            out _,
            out _));
    }

    [Fact]
    public void NavigationPortal_HorizontalFace_ShouldResolveDirectedUpwardAndDownwardAnchors()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(
            new Fixed64(4),
            new Fixed64(6),
            new Fixed64(8));
        GridCellPrism lower = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);
        GridCellPrism upper = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(0, 6, 0));

        Assert.True(GridCellGeometry.TryCreateNavigationPortal(lower, upper, out GridNavigationPortal upward));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(upper, lower, out GridNavigationPortal downward));
        Assert.Equal(VoxelContactFaceKind.Horizontal, upward.FaceKind);
        Assert.Equal(new Fixed64(2), upward.MaximumHorizontalRadius);
        Assert.Equal(new Fixed64(6), upward.MaximumBodyHeight);
        Assert.Equal(upward.MaximumHorizontalRadius, downward.MaximumHorizontalRadius);
        Assert.Equal(upward.MaximumBodyHeight, downward.MaximumBodyHeight);
        Assert.Equal(default, upward.VerticalFaceSegmentStart);
        Assert.Equal(default, upward.VerticalFaceSegmentEnd);
        Assert.Equal(-upward.SourceToTarget, downward.SourceToTarget);

        Assert.True(upward.TryResolveProfile(
            new Fixed64(2),
            new Fixed64(2),
            out Vector3d upwardSource,
            out Vector3d upwardTarget));
        Assert.True(downward.TryResolveProfile(
            new Fixed64(2),
            new Fixed64(2),
            out Vector3d downwardSource,
            out Vector3d downwardTarget));
        Assert.Equal(new Vector3d(0, 1, 0), upwardSource);
        Assert.Equal(new Vector3d(0, 3, 0), upwardTarget);
        Assert.Equal(upwardTarget, downwardSource);
        Assert.Equal(upwardSource, downwardTarget);
        Assert.True(lower.Contains(upwardSource));
        Assert.True(upper.Contains(upwardTarget));
        Assert.True(upper.Contains(downwardSource));
        Assert.True(lower.Contains(downwardTarget));

        Assert.False(upward.TryResolveProfile(
            new Fixed64(2) + Fixed64.MinIncrement,
            new Fixed64(2),
            out _,
            out _));
        Assert.False(upward.TryResolveProfile(
            new Fixed64(2),
            new Fixed64(6) + Fixed64.MinIncrement,
            out _,
            out _));
    }

    [Fact]
    public void NavigationBodyAnchor_PartialVerticalPortalUsesOnlyItsCertifiedOpening()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 2, 2));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));
        Fixed64 half = Fixed64.One / new Fixed64(2);

        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            new Vector3d(
                new Fixed64(7) / new Fixed64(4),
                Fixed64.Zero,
                Fixed64.One),
            half,
            Fixed64.One,
            portal));
        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            portal.CanonicalFacePoint,
            half,
            Fixed64.One,
            portal));
        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            target,
            portal.CanonicalFacePoint,
            half,
            Fixed64.One,
            portal));
        Fixed64 threeEighths = new Fixed64(3) / new Fixed64(8);
        Fixed64 fiveEighths = new Fixed64(5) / new Fixed64(8);
        var exactOpeningBoundary = new Vector3d(
            new Fixed64(2) - threeEighths,
            Fixed64.Zero,
            half);
        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            exactOpeningBoundary,
            fiveEighths,
            Fixed64.One,
            portal));
        Assert.False(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            new Vector3d(
                exactOpeningBoundary.X,
                exactOpeningBoundary.Y,
                exactOpeningBoundary.Z - Fixed64.MinIncrement),
            fiveEighths,
            Fixed64.One,
            portal));
        Assert.False(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            new Vector3d(
                new Fixed64(7) / new Fixed64(4),
                Fixed64.Zero,
                Fixed64.One / new Fixed64(4)),
            half,
            Fixed64.One,
            portal));
        Assert.False(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            new Vector3d(2, 0, -1),
            half,
            Fixed64.One,
            portal));
        Assert.False(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            new Vector3d(2, -1, 1),
            half,
            Fixed64.One,
            portal));
        Assert.False(GridCellGeometry.IsNavigationBodyAnchorValid(
            target,
            new Vector3d(2, 2, 1),
            half,
            Fixed64.One,
            portal));
        Assert.False(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            new Vector3d(0, 0, 2),
            half,
            Fixed64.One,
            portal));

        Assert.True(portal.TryTranslate(new Vector3d(0, 0, -3), out GridNavigationPortal ambiguous));
        Assert.False(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            ambiguous.CanonicalFacePoint,
            half,
            Fixed64.One,
            ambiguous));
    }

    [Fact]
    public void NavigationBodyAnchor_HorizontalPortalProvidesNoPlanarWallExemption()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism lower = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism upper = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(0, 4, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            lower,
            upper,
            out GridNavigationPortal portal));
        Assert.True(portal.TryResolveProfile(
            Fixed64.One,
            Fixed64.One,
            out Vector3d sourceAnchor,
            out Vector3d targetAnchor));

        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            lower,
            sourceAnchor,
            Fixed64.One,
            Fixed64.One,
            portal));
        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            upper,
            targetAnchor,
            Fixed64.One,
            Fixed64.One,
            portal));
        Assert.False(GridCellGeometry.IsNavigationBodyAnchorValid(
            lower,
            new Vector3d(2, 1, 0),
            Fixed64.One,
            Fixed64.One,
            portal));
    }

    [Fact]
    public void NavigationBodyAnchor_LargeSquaredOpeningUsesBoundedWideDomain()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(
            new Fixed64(200_000),
            new Fixed64(2),
            new Fixed64(200_000));
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(200_000, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));

        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            portal.CanonicalFacePoint,
            new Fixed64(100_000),
            Fixed64.One,
            portal));
    }

    [Fact]
    public void NavigationBodyAnchor_ExactWallBoundaryAcceptsEqualityAndRejectsOneRawPenetration()
    {
        GridCellPrism prism = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(4)),
            Vector3d.Zero);
        var exact = new Vector3d(1, -2, 0);
        var penetrated = new Vector3d(
            Fixed64.One + Fixed64.MinIncrement,
            new Fixed64(-2),
            Fixed64.Zero);

        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            prism,
            exact,
            Fixed64.One,
            Fixed64.One,
            default));
        Assert.False(GridCellGeometry.IsNavigationBodyAnchorValid(
            prism,
            penetrated,
            Fixed64.One,
            Fixed64.One,
            default));
    }

    [Fact]
    public void NavigationBodyAnchor_PointyHexExactPenetrationRejectsRoundedClearance()
    {
        GridCellPrism prism = CreateOfflinePrism(
            GridTopologyKind.HexPrism,
            GridTopologyMetrics.Hex(
                new Fixed64(2),
                new Fixed64(2),
                HexOrientation.PointyTop),
            Vector3d.Zero);
        var foot = new Vector3d(
            Fixed64.FromRaw(1_572_066_939L),
            Fixed64.FromRaw(-4_294_967_296L),
            Fixed64.FromRaw(-2_722_900_273L));

        Assert.False(GridCellGeometry.IsNavigationBodyAnchorValid(
            prism,
            foot,
            Fixed64.FromRaw(4_294_967_296L),
            Fixed64.One,
            default));
    }

    [Fact]
    public void NavigationBodyAnchor_TranslatedPortalCannotChangeItsCertifiedFace()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism north = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(0, 0, 4));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            north,
            out GridNavigationPortal northPortal));
        Assert.True(northPortal.TryTranslate(
            new Vector3d(2, 0, -2),
            out GridNavigationPortal translated));
        Assert.Equal(new Vector3d(2, -2, 0), translated.CanonicalFacePoint);
        Assert.Equal(new Vector2d(0, 0), translated.VerticalFaceSegmentStart);
        Assert.Equal(new Vector2d(4, 0), translated.VerticalFaceSegmentEnd);

        Assert.False(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            translated.CanonicalFacePoint,
            Fixed64.One,
            Fixed64.One,
            translated));
    }

    [Fact]
    public void NavigationBodyAnchor_ShouldAllocateNothingAfterWarmup()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));
        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            portal.CanonicalFacePoint,
            Fixed64.One,
            Fixed64.One,
            portal));

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool valid = GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            portal.CanonicalFacePoint,
            Fixed64.One,
            Fixed64.One,
            portal);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(valid);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void NavigationBodySegment_AdjacentSelectedPortalsRejectMidpointCornerClip()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism east = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        GridCellPrism north = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(0, 0, 4));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            east,
            out GridNavigationPortal eastPortal));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            north,
            out GridNavigationPortal northPortal));
        Fixed64 radius = new Fixed64(3) / new Fixed64(2);

        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            eastPortal.CanonicalFacePoint,
            radius,
            Fixed64.One,
            eastPortal));
        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            northPortal.CanonicalFacePoint,
            radius,
            Fixed64.One,
            northPortal));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            source,
            eastPortal.CanonicalFacePoint,
            northPortal.CanonicalFacePoint,
            radius,
            Fixed64.One,
            eastPortal,
            northPortal,
            GridNavigationBodySegmentEndpointAllowance.None));
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void NavigationBodySegment_HexAdjacentPortalsRejectVertexClip(
        HexOrientation orientation)
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
            new Fixed64(2),
            new Fixed64(2),
            orientation);
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.HexPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism firstTarget = CreateOfflinePrism(
            GridTopologyKind.HexPrism,
            metrics,
            HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(1, 0, 0), metrics));
        GridCellPrism secondTarget = CreateOfflinePrism(
            GridTopologyKind.HexPrism,
            metrics,
            HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(0, 0, 1), metrics));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            firstTarget,
            out GridNavigationPortal firstPortal));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            secondTarget,
            out GridNavigationPortal secondPortal));
        Fixed64 radius = Fixed64.Half + Fixed64.MinIncrement;

        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            firstPortal.CanonicalFacePoint,
            radius,
            Fixed64.One,
            firstPortal));
        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            secondPortal.CanonicalFacePoint,
            radius,
            Fixed64.One,
            secondPortal));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            source,
            firstPortal.CanonicalFacePoint,
            secondPortal.CanonicalFacePoint,
            radius,
            Fixed64.One,
            firstPortal,
            secondPortal,
            GridNavigationBodySegmentEndpointAllowance.None));
    }

    [Fact]
    public void NavigationBodySegment_DisjointSelectedOpeningsPreserveBlockedMiddleSpan()
    {
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                new Fixed64(4),
                new Fixed64(4),
                new Fixed64(8)),
            Vector3d.Zero);
        GridTopologyMetrics targetMetrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism southTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            targetMetrics,
            new Vector3d(4, 0, -3));
        GridCellPrism northTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            targetMetrics,
            new Vector3d(4, 0, 3));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            southTarget,
            out GridNavigationPortal southPortal));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            northTarget,
            out GridNavigationPortal northPortal));
        Fixed64 radius = new Fixed64(3) / new Fixed64(4);

        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            southPortal.CanonicalFacePoint,
            radius,
            Fixed64.One,
            southPortal));
        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            northPortal.CanonicalFacePoint,
            radius,
            Fixed64.One,
            northPortal));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            source,
            southPortal.CanonicalFacePoint,
            northPortal.CanonicalFacePoint,
            radius,
            Fixed64.One,
            southPortal,
            northPortal,
            GridNavigationBodySegmentEndpointAllowance.None));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            source,
            northPortal.CanonicalFacePoint,
            southPortal.CanonicalFacePoint,
            radius,
            Fixed64.One,
            northPortal,
            southPortal,
            GridNavigationBodySegmentEndpointAllowance.None));
    }

    [Fact]
    public void NavigationBodySegment_OverlappingSameWallOpeningsAreOrderIndependent()
    {
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                new Fixed64(4),
                new Fixed64(4),
                new Fixed64(8)),
            Vector3d.Zero);
        GridTopologyMetrics targetMetrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism southTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            targetMetrics,
            new Vector3d(4, 0, -1));
        GridCellPrism northTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            targetMetrics,
            new Vector3d(4, 0, 1));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            southTarget,
            out GridNavigationPortal southPortal));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            northTarget,
            out GridNavigationPortal northPortal));

        Assert.True(GridCellGeometry.IsNavigationBodySegmentValid(
            source,
            southPortal.CanonicalFacePoint,
            northPortal.CanonicalFacePoint,
            Fixed64.Half,
            Fixed64.One,
            southPortal,
            northPortal,
            GridNavigationBodySegmentEndpointAllowance.None));
        Assert.True(GridCellGeometry.IsNavigationBodySegmentValid(
            source,
            northPortal.CanonicalFacePoint,
            southPortal.CanonicalFacePoint,
            Fixed64.Half,
            Fixed64.One,
            northPortal,
            southPortal,
            GridNavigationBodySegmentEndpointAllowance.None));
    }

    [Fact]
    public void NavigationBodySegment_NestedOpeningDoesNotShrinkTheSelectedWallUnion()
    {
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                new Fixed64(4),
                new Fixed64(4),
                new Fixed64(8)),
            Vector3d.Zero);
        GridCellPrism wideTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                new Fixed64(4),
                new Fixed64(4),
                new Fixed64(6)),
            new Vector3d(4, 0, 0));
        GridCellPrism narrowTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                new Fixed64(4),
                new Fixed64(4),
                new Fixed64(2)),
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            wideTarget,
            out GridNavigationPortal widePortal));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            narrowTarget,
            out GridNavigationPortal narrowPortal));
        Assert.Equal(widePortal.CanonicalFacePoint, narrowPortal.CanonicalFacePoint);

        Assert.True(GridCellGeometry.IsNavigationBodySegmentValid(
            source,
            widePortal.CanonicalFacePoint,
            widePortal.CanonicalFacePoint,
            Fixed64.Half,
            Fixed64.One,
            widePortal,
            narrowPortal,
            GridNavigationBodySegmentEndpointAllowance.None));
    }

    [Fact]
    public void NavigationBodySegment_OverlappingOpeningsRetainIndependentVerticalBands()
    {
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                new Fixed64(4),
                new Fixed64(10),
                new Fixed64(8)),
            Vector3d.Zero);
        GridTopologyMetrics targetMetrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism lowTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            targetMetrics,
            new Vector3d(4, -3, -1));
        GridCellPrism highTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            targetMetrics,
            new Vector3d(4, 3, 1));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            lowTarget,
            out GridNavigationPortal lowPortal));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            highTarget,
            out GridNavigationPortal highPortal));

        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            source,
            lowPortal.CanonicalFacePoint,
            highPortal.CanonicalFacePoint,
            Fixed64.Half,
            Fixed64.One,
            lowPortal,
            highPortal,
            GridNavigationBodySegmentEndpointAllowance.None));
    }

    [Fact]
    public void NavigationBodySegment_ConservativelyRejectsCrossPortalVerticalHandoff()
    {
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                new Fixed64(4),
                new Fixed64(3),
                new Fixed64(4)),
            new Vector3d(
                Fixed64.Zero,
                new Fixed64(3) / new Fixed64(2),
                Fixed64.Zero));
        GridTopologyMetrics targetMetrics = GridTopologyMetrics.Rectangular(
            new Fixed64(4),
            new Fixed64(2),
            new Fixed64(4));
        GridCellPrism lowTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            targetMetrics,
            new Vector3d(4, 1, 0));
        GridCellPrism highTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            targetMetrics,
            new Vector3d(4, 2, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            lowTarget,
            out GridNavigationPortal lowPortal));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            highTarget,
            out GridNavigationPortal highPortal));
        Assert.Equal(lowPortal.VerticalFaceSegmentStart, highPortal.VerticalFaceSegmentStart);
        Assert.Equal(lowPortal.VerticalFaceSegmentEnd, highPortal.VerticalFaceSegmentEnd);

        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            source,
            new Vector3d(2, 0, 0),
            new Vector3d(2, 2, 0),
            Fixed64.Half,
            Fixed64.One,
            lowPortal,
            highPortal,
            GridNavigationBodySegmentEndpointAllowance.None));
    }

    [Fact]
    public void NavigationBodySegment_WallBoundaryAcceptsEqualityAndRejectsOneRawPenetration()
    {
        GridCellPrism prism = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(4)),
            Vector3d.Zero);
        Vector3d exactStart = new(Fixed64.One, new Fixed64(-2), -Fixed64.One);
        Vector3d exactEnd = new(Fixed64.One, new Fixed64(-2), Fixed64.One);
        Vector3d penetratedStart = new(
            Fixed64.One + Fixed64.MinIncrement,
            new Fixed64(-2),
            -Fixed64.One);
        Vector3d penetratedEnd = new(
            Fixed64.One + Fixed64.MinIncrement,
            new Fixed64(-2),
            Fixed64.One);

        Assert.True(GridCellGeometry.IsNavigationBodySegmentValid(
            prism,
            exactStart,
            exactEnd,
            Fixed64.One,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.None));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            prism,
            penetratedStart,
            penetratedEnd,
            Fixed64.One,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.None));
    }

    [Theory]
    [InlineData(true, -1, true)]
    [InlineData(true, -1, false)]
    [InlineData(true, 1, true)]
    [InlineData(true, 1, false)]
    [InlineData(false, -1, true)]
    [InlineData(false, -1, false)]
    [InlineData(false, 1, true)]
    [InlineData(false, 1, false)]
    public void NavigationBodySegment_InsetBoundaryRequiresBothEndpoints(
        bool xAxis, int sign, bool firstEndpoint)
    {
        foreach (Fixed64 translation in new[]
        {
            Fixed64.Zero,
            Fixed64.MinValue + new Fixed64(4),
            Fixed64.MaxValue - new Fixed64(4)
        })
        {
            Vector3d center = new(translation, Fixed64.Zero, translation);
            GridCellPrism prism = CreateOfflinePrism(GridTopologyKind.RectangularPrism,
                GridTopologyMetrics.Rectangular(new Fixed64(4), new Fixed64(4), new Fixed64(6)),
                center);
            // Radius one in a 4-by-6 footprint leaves closed X +/-1, Z +/-2.
            Vector3d interior = center + new Vector3d(0, -1, 0);
            Vector3d boundary = center + (xAxis
                ? new Vector3d(sign, 0, 0)
                : new Vector3d(0, 0, sign * 2));
            Vector3d penetration = boundary + (xAxis
                ? new Vector3d(sign * Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero)
                : new Vector3d(Fixed64.Zero, Fixed64.Zero, sign * Fixed64.MinIncrement));

            Assert.True(GridCellGeometry.IsNavigationBodySegmentValid(
                prism, firstEndpoint ? boundary : interior, firstEndpoint ? interior : boundary,
                Fixed64.One, Fixed64.One, default, default,
                GridNavigationBodySegmentEndpointAllowance.None));
            Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
                prism, firstEndpoint ? penetration : interior, firstEndpoint ? interior : penetration,
                Fixed64.One, Fixed64.One, default, default,
                GridNavigationBodySegmentEndpointAllowance.None));
        }
    }

    [Fact]
    public void NavigationBodyAnchor_BodyFillingTheFootprintAcceptsEqualityButNotLargerRadius()
    {
        GridCellPrism prism = CreateOfflinePrism(GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(4)), Vector3d.Zero);
        Vector3d foot = new(0, -2, 0);

        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            prism, foot, Fixed64.Two, Fixed64.One, default));
        Assert.False(GridCellGeometry.IsNavigationBodyAnchorValid(
            prism, foot, Fixed64.Two + Fixed64.MinIncrement, Fixed64.One, default));
    }

    [Theory]
    [InlineData(true, -1)]
    [InlineData(true, 1)]
    [InlineData(false, -1)]
    [InlineData(false, 1)]
    public void NavigationBodyAnchor_LargeRadiusNearCoordinateLimitCannotWrapIntoClearance(
        bool xAxis, int sign)
    {
        Fixed64 translation = sign < 0
            ? Fixed64.MinValue + new Fixed64(4)
            : Fixed64.MaxValue - new Fixed64(4);
        Vector3d center = xAxis
            ? new Vector3d(translation, Fixed64.Zero, Fixed64.Zero)
            : new Vector3d(Fixed64.Zero, Fixed64.Zero, translation);
        GridCellPrism prism = CreateOfflinePrism(GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(4)), center);

        Assert.False(GridCellGeometry.IsNavigationBodyAnchorValid(
            prism, center, new Fixed64(8), Fixed64.One, default));
    }

    [Fact]
    public void PositiveNavigationBodyPrismOverlap_ShouldExcludeExactTangencyAndIncludeOneRawPenetration()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(Fixed64.One);
        GridCellPrism east = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(Fixed64.One, Fixed64.Zero, Fixed64.Zero));
        GridCellPrism above = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(Fixed64.Zero, Fixed64.One, Fixed64.Zero));
        Vector3d foot = new(Fixed64.Zero, -Fixed64.Half, Fixed64.Zero);

        Assert.False(GridCellGeometry.HasPositiveNavigationBodyPrismOverlap(
            east,
            foot,
            foot,
            Fixed64.Half,
            Fixed64.One));
        Assert.True(GridCellGeometry.HasPositiveNavigationBodyPrismOverlap(
            east,
            foot,
            foot,
            Fixed64.FromRaw(Fixed64.Half.m_rawValue + 1L),
            Fixed64.One));

        Assert.False(GridCellGeometry.HasPositiveNavigationBodyPrismOverlap(
            above,
            foot,
            foot,
            Fixed64.Zero,
            Fixed64.One));
        Assert.True(GridCellGeometry.HasPositiveNavigationBodyPrismOverlap(
            above,
            foot,
            foot,
            Fixed64.Zero,
            Fixed64.FromRaw(Fixed64.One.m_rawValue + 1L)));
    }

    [Fact]
    public void NavigationBodySegment_EndpointAllowanceCertifiesOnlyDirectedFootprintCrossing()
    {
        GridCellPrism prism = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(4)),
            Vector3d.Zero);
        Vector3d outside = new(-3, -2, 0);
        Vector3d inside = new(0, -2, 0);

        Assert.True(GridCellGeometry.IsNavigationBodySegmentValid(
            prism,
            outside,
            inside,
            Fixed64.One,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.StartFootprintEdge));
        Assert.True(GridCellGeometry.IsNavigationBodySegmentValid(
            prism,
            inside,
            outside,
            Fixed64.One,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.EndFootprintEdge));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            prism,
            inside,
            outside,
            Fixed64.One,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.StartFootprintEdge));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            prism,
            new Vector3d(-3, -2, -3),
            inside,
            Fixed64.One,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.StartFootprintEdge));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            prism,
            new Vector3d(-3, -2, -2),
            new Vector3d(0, -2, -2),
            Fixed64.Zero,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.StartFootprintEdge));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            prism,
            new Vector3d(-2, -2, 0),
            new Vector3d(-2, -2, 0),
            Fixed64.One,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.StartFootprintEdge));
    }

    [Fact]
    public void NavigationBodySegment_EndpointAllowanceIgnoresSupportingLineOutsideEdge()
    {
        GridCellPrism prism = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(2)),
            Vector3d.Zero);

        Assert.True(GridCellGeometry.IsNavigationBodySegmentValid(
            prism,
            new Vector3d(new Fixed64(2), new Fixed64(-1), Fixed64.FromFraction(3, 2)),
            new Vector3d(0, -1, 0),
            Fixed64.Zero,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.StartFootprintEdge));
    }

    [Fact]
    public void PointFootprint_StillRequiresDirectedCrossingAndVerticalClearance()
    {
        var metrics = GridTopologyMetrics.Rectangular(Fixed64.Two);
        var source = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);
        var target = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, new Vector3d(2, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(source, target, out var portal));
        var start = new Vector3d(0, 0, 1);
        var end = new Vector3d(2, 0, 1);
        Assert.True(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source, target, portal, start, end, Fixed64.Zero, Fixed64.One, out var entry, out var exit));
        Assert.True(entry <= Fixed64.Half && exit >= Fixed64.Half);
        Assert.True(exit - entry <= Fixed64.MinIncrement * 2);
        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source, target, portal, end, start, Fixed64.Zero, Fixed64.One, out _, out _));
        end.Y = Fixed64.Quarter;
        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source, target, portal, start, end, Fixed64.Zero, Fixed64.One, out _, out _));
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void HexPointSweep_StillRequiresBothEndpointsInsideThePrism(HexOrientation orientation)
    {
        var prism = CreateOfflinePrism(GridTopologyKind.HexPrism,
            GridTopologyMetrics.Hex(Fixed64.Two, Fixed64.Two, orientation), Vector3d.Zero);
        var first = prism.GetFootprintVertex(0).ToVector3d(Fixed64.Zero);
        var last = prism.GetFootprintVertex(3).ToVector3d(Fixed64.Zero);
        Assert.True(Sweep(first, last));
        Assert.False(Sweep(first * 2, last));
        Assert.False(Sweep(first, last + Vector3d.Up * Fixed64.MinIncrement));

        bool Sweep(Vector3d start, Vector3d end) => GridCellGeometry.IsNavigationBodySegmentValid(
            prism, start, end, Fixed64.Zero, Fixed64.One, default, default, GridNavigationBodySegmentEndpointAllowance.None);
    }

    [Fact]
    public void LevelSweepThroughFullOpeningStillRequiresVerticalClearance()
    {
        // The entire east wall opens in plan view, but only between Y = -1 and Y = 1.
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(4)),
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(4), Fixed64.Two, new Fixed64(4)),
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(source, target, out GridNavigationPortal portal));

        Check(-Fixed64.One, true);
        Check(Fixed64.Zero, true);
        Check(-Fixed64.One - Fixed64.MinIncrement, false);
        Check(Fixed64.MinIncrement, false);

        void Check(Fixed64 footY, bool fits)
        {
            Vector3d start = new(Fixed64.Zero, footY, Fixed64.Zero);
            Vector3d face = new(Fixed64.Two, footY, Fixed64.Zero);
            Vector3d end = new(new Fixed64(4), footY, Fixed64.Zero);
            Assert.Equal(fits, GridCellGeometry.IsNavigationBodySegmentValid(
                source, start, face, Fixed64.Half, Fixed64.One, default, portal,
                GridNavigationBodySegmentEndpointAllowance.None));
            Assert.Equal(fits, GridCellGeometry.TryGetNavigationPortalTraversalParameters(
                source, target, portal, start, end, Fixed64.Half, Fixed64.One, out _, out _));
        }
    }

    [Fact]
    public void NavigationBodySegment_ChangingHeightUsesPortalOnlyDuringHorizontalOverlap()
    {
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                new Fixed64(4),
                new Fixed64(10),
                new Fixed64(4)),
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(4), new Fixed64(2), new Fixed64(4)),
            new Vector3d(4, 1, 2));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));
        Vector3d start = new(
            new Fixed64(-3) / new Fixed64(2),
            new Fixed64(4),
            Fixed64.One);
        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            start,
            Fixed64.Half,
            Fixed64.One,
            default));
        Assert.True(GridCellGeometry.IsNavigationBodyAnchorValid(
            source,
            portal.CanonicalFacePoint,
            Fixed64.Half,
            Fixed64.One,
            portal));
        FixedSegment2d path = new(
            new Vector2d(start.X, start.Z),
            new Vector2d(portal.CanonicalFacePoint.X, portal.CanonicalFacePoint.Z));
        FixedSegment2d opening = new(
            portal.VerticalFaceSegmentStart,
            portal.VerticalFaceSegmentEnd);
        Assert.True(path.TryGetCapsuleIntersectionParameterEnclosure(
            opening,
            Fixed64.Half,
            out Fixed64 entry,
            out Fixed64 exit));
        Fixed64 entryY = FixedMath.Lerp(start.Y, portal.CanonicalFacePoint.Y, entry);
        Fixed64 exitY = FixedMath.Lerp(start.Y, portal.CanonicalFacePoint.Y, exit);
        Assert.True(entryY >= portal.CanonicalFacePoint.Y);
        Assert.True(entryY <= portal.CanonicalFacePoint.Y + Fixed64.One);
        Assert.True(exitY >= portal.CanonicalFacePoint.Y);
        Assert.True(exitY <= portal.CanonicalFacePoint.Y + Fixed64.One);
        int overlappingWalls = 0;
        for (int edgeIndex = 0; edgeIndex < source.FootprintVertexCount; edgeIndex++)
        {
            FixedSegment2d wall = new(
                source.GetFootprintVertex(edgeIndex),
                source.GetFootprintVertex((edgeIndex + 1) % source.FootprintVertexCount));
            if (!path.IsDistanceAtLeast(wall, Fixed64.Half))
                overlappingWalls++;
        }
        Assert.Equal(1, overlappingWalls);

        Assert.True(GridCellGeometry.IsNavigationBodySegmentValid(
            source,
            start,
            portal.CanonicalFacePoint,
            Fixed64.Half,
            Fixed64.One,
            default,
            portal,
            GridNavigationBodySegmentEndpointAllowance.None));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NavigationPortalTraversal_VerticalFaceReturnsDirectedEnclosure(bool reverse)
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism left = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism right = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        GridCellPrism source = reverse ? right : left;
        GridCellPrism target = reverse ? left : right;
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));
        Vector3d start = reverse
            ? new Vector3d(4, -2, 0)
            : new Vector3d(0, -2, 0);
        Vector3d end = reverse
            ? new Vector3d(0, -2, 0)
            : new Vector3d(4, -2, 0);

        Assert.True(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            start,
            end,
            Fixed64.One,
            Fixed64.One,
            out Fixed64 sourceParameter,
            out Fixed64 targetParameter));
        Assert.Equal(Fixed64.FromRaw(Fixed64.Half.m_rawValue - 1L), sourceParameter);
        Assert.Equal(Fixed64.FromRaw(Fixed64.Half.m_rawValue + 1L), targetParameter);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NavigationPortalTraversal_HorizontalFaceReturnsOrderedProfileParameters(bool reverse)
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism lower = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism upper = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(0, 4, 0));
        GridCellPrism source = reverse ? upper : lower;
        GridCellPrism target = reverse ? lower : upper;
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));
        Vector3d start = reverse
            ? new Vector3d(0, 3, 0)
            : new Vector3d(0, 0, 0);
        Vector3d end = reverse
            ? new Vector3d(0, 0, 0)
            : new Vector3d(0, 3, 0);

        Assert.True(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            start,
            end,
            Fixed64.One,
            Fixed64.One,
            out Fixed64 sourceParameter,
            out Fixed64 targetParameter));
        Assert.Equal(Fixed64.One / new Fixed64(3), sourceParameter);
        Assert.Equal(new Fixed64(2) / new Fixed64(3), targetParameter);
    }

    [Fact]
    public void NavigationPortalTraversal_RejectsCrossingOutsidePartialOpening()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 2, 2));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));

        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            new Vector3d(0, 0, -1),
            new Vector3d(4, 0, -1),
            Fixed64.Half,
            Fixed64.One,
            out _,
            out _));
    }

    [Fact]
    public void NavigationPortalTraversal_RejectsOffLineHorizontalProfileAnchors()
    {
        const long scale = 65_536L;
        Fixed64 twoRaw = Fixed64.FromRaw(2L);
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(
            Fixed64.One,
            twoRaw,
            Fixed64.One);
        Vector3d lowerCenter = new(Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero);
        GridCellPrism lower = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            lowerCenter);
        GridCellPrism upper = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(Fixed64.MinIncrement, twoRaw, Fixed64.Zero));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            lower,
            upper,
            out GridNavigationPortal portal));

        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            lower,
            upper,
            portal,
            Vector3d.Zero,
            new Vector3d(
                Fixed64.FromRaw(3L * scale),
                Fixed64.FromRaw(2L * scale),
                Fixed64.Zero),
            Fixed64.Zero,
            Fixed64.MinIncrement,
            out _,
            out _));
    }

    [Fact]
    public void NavigationPortalTraversal_VerticalFaceRejectsReverseAndDegenerateMovement()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));

        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            new Vector3d(4, -2, 0),
            new Vector3d(0, -2, 0),
            Fixed64.One,
            Fixed64.One,
            out _,
            out _));
        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            portal.CanonicalFacePoint,
            portal.CanonicalFacePoint,
            Fixed64.One,
            Fixed64.One,
            out _,
            out _));
    }

    [Fact]
    public void NavigationPortalTraversal_VerticalFaceValidatesHeightAcrossRadiusOverlap()
    {
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                new Fixed64(4),
                new Fixed64(10),
                new Fixed64(4)),
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                new Fixed64(4),
                new Fixed64(2),
                new Fixed64(4)),
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));

        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            new Vector3d(
                Fixed64.Zero,
                new Fixed64(-3) / new Fixed64(2),
                Fixed64.Zero),
            new Vector3d(3, 0, 0),
            new Fixed64(3) / new Fixed64(2),
            Fixed64.One,
            out _,
            out _));
    }

    [Fact]
    public void NavigationPortalTraversal_VerticalFaceReturnsDirectedSplitEnclosure()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));
        Vector3d start = new(0, -2, 0);
        Vector3d end = new(6, -2, 0);

        Assert.True(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            start,
            end,
            Fixed64.One,
            Fixed64.One,
            out Fixed64 sourceParameter,
            out Fixed64 targetParameter));
        Assert.True(sourceParameter < targetParameter);
        Assert.True(source.Contains(Vector3d.Lerp(start, end, sourceParameter)));
        Assert.True(target.Contains(Vector3d.Lerp(start, end, targetParameter)));
    }

    [Fact]
    public void NavigationPortalTraversal_VerticalEnclosureChecksNonSelectedWalls()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));
        long oneRawUnit = Fixed64.One.m_rawValue;
        long startXRaw = long.MinValue + (10L * oneRawUnit);
        long endXRaw = long.MaxValue - (10L * oneRawUnit);
        Vector3d start = new(
            Fixed64.FromRaw(startXRaw),
            new Fixed64(-2),
            Fixed64.FromRaw(startXRaw - (2L * oneRawUnit)));
        Vector3d end = new(
            Fixed64.FromRaw(endXRaw),
            new Fixed64(-2),
            Fixed64.FromRaw(endXRaw - (2L * oneRawUnit)));

        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            start,
            end,
            new Fixed64(6) / new Fixed64(5),
            Fixed64.One,
            out _,
            out _));
    }

    [Fact]
    public void NavigationPortalTraversal_RequiresTheExactCompiledPortalAndAFittingProfile()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        GridCellPrism disconnected = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(8, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));
        Vector3d start = new(0, -2, 0);
        Vector3d end = new(4, -2, 0);

        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            disconnected,
            portal,
            start,
            end,
            Fixed64.One,
            Fixed64.One,
            out Fixed64 disconnectedSource,
            out Fixed64 disconnectedTarget));
        Assert.Equal(Fixed64.Zero, disconnectedSource);
        Assert.Equal(Fixed64.Zero, disconnectedTarget);

        GridNavigationPortal[] mismatches =
        {
            new(
                VoxelContactFaceKind.Horizontal,
                portal.SourceToTarget,
                portal.CanonicalFacePoint,
                portal.MaximumHorizontalRadius,
                portal.MaximumBodyHeight,
                portal.VerticalFaceSegmentStart,
                portal.VerticalFaceSegmentEnd),
            new(
                portal.FaceKind,
                portal.SourceToTarget + new Vector3d(Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero),
                portal.CanonicalFacePoint,
                portal.MaximumHorizontalRadius,
                portal.MaximumBodyHeight,
                portal.VerticalFaceSegmentStart,
                portal.VerticalFaceSegmentEnd),
            new(
                portal.FaceKind,
                portal.SourceToTarget,
                portal.CanonicalFacePoint + new Vector3d(Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero),
                portal.MaximumHorizontalRadius,
                portal.MaximumBodyHeight,
                portal.VerticalFaceSegmentStart,
                portal.VerticalFaceSegmentEnd),
            new(
                portal.FaceKind,
                portal.SourceToTarget,
                portal.CanonicalFacePoint,
                portal.MaximumHorizontalRadius - Fixed64.MinIncrement,
                portal.MaximumBodyHeight,
                portal.VerticalFaceSegmentStart,
                portal.VerticalFaceSegmentEnd),
            new(
                portal.FaceKind,
                portal.SourceToTarget,
                portal.CanonicalFacePoint,
                portal.MaximumHorizontalRadius,
                portal.MaximumBodyHeight - Fixed64.MinIncrement,
                portal.VerticalFaceSegmentStart,
                portal.VerticalFaceSegmentEnd),
            new(
                portal.FaceKind,
                portal.SourceToTarget,
                portal.CanonicalFacePoint,
                portal.MaximumHorizontalRadius,
                portal.MaximumBodyHeight,
                portal.VerticalFaceSegmentStart + new Vector2d(Fixed64.MinIncrement, Fixed64.Zero),
                portal.VerticalFaceSegmentEnd),
            new(
                portal.FaceKind,
                portal.SourceToTarget,
                portal.CanonicalFacePoint,
                portal.MaximumHorizontalRadius,
                portal.MaximumBodyHeight,
                portal.VerticalFaceSegmentStart,
                portal.VerticalFaceSegmentEnd + new Vector2d(Fixed64.MinIncrement, Fixed64.Zero))
        };
        foreach (GridNavigationPortal mismatch in mismatches)
        {
            Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
                source,
                target,
                mismatch,
                start,
                end,
                Fixed64.One,
                Fixed64.One,
                out Fixed64 mismatchSource,
                out Fixed64 mismatchTarget));
            Assert.Equal(Fixed64.Zero, mismatchSource);
            Assert.Equal(Fixed64.Zero, mismatchTarget);
        }

        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            start,
            end,
            portal.MaximumHorizontalRadius + Fixed64.MinIncrement,
            Fixed64.One,
            out Fixed64 profileSource,
            out Fixed64 profileTarget));
        Assert.Equal(Fixed64.Zero, profileSource);
        Assert.Equal(Fixed64.Zero, profileTarget);
    }

    [Fact]
    public void NavigationPortalTraversal_HorizontalProfileMustLieOnTheDirectedSegment()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism lower = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism upper = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(0, 4, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            lower,
            upper,
            out GridNavigationPortal portal));
        Assert.True(portal.TryResolveProfile(
            Fixed64.One,
            Fixed64.One,
            out Vector3d sourceAnchor,
            out Vector3d targetAnchor));

        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            lower,
            upper,
            portal,
            targetAnchor,
            sourceAnchor,
            Fixed64.One,
            Fixed64.One,
            out _,
            out _));
        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            lower,
            upper,
            portal,
            sourceAnchor,
            targetAnchor + new Vector3d(Fixed64.MinIncrement, Fixed64.Zero, Fixed64.Zero),
            Fixed64.One,
            Fixed64.One,
            out _,
            out _));
    }

    [Fact]
    public void NavigationPortalTraversal_AcceptsDirectedFaceEndpointsButRejectsTravelAlongTheFace()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));
        Vector3d sourceCenter = new(0, -2, 0);
        Vector3d targetCenter = new(4, -2, 0);

        Assert.True(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            portal.CanonicalFacePoint,
            targetCenter,
            Fixed64.Zero,
            Fixed64.One,
            out Fixed64 faceStart,
            out _));
        Assert.Equal(Fixed64.Zero, faceStart);
        Assert.True(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            sourceCenter,
            portal.CanonicalFacePoint,
            Fixed64.Zero,
            Fixed64.One,
            out _,
            out Fixed64 faceEnd));
        Assert.Equal(Fixed64.One, faceEnd);
        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            portal.CanonicalFacePoint - new Vector3d(Fixed64.Zero, Fixed64.Zero, Fixed64.One),
            portal.CanonicalFacePoint + new Vector3d(Fixed64.Zero, Fixed64.Zero, Fixed64.One),
            Fixed64.Zero,
            Fixed64.One,
            out _,
            out _));
    }

    [Fact]
    public void NavigationPortalTraversal_RejectsBothBlockedEndsOfAPartialOpening()
    {
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(4)),
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                new Fixed64(4),
                new Fixed64(4),
                new Fixed64(2)),
            new Vector3d(new Fixed64(4), Fixed64.Zero, Fixed64.Half));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));
        Fixed64 south = -Fixed64.Half;
        Fixed64 north = new Fixed64(3) / new Fixed64(2);

        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            new Vector3d(Fixed64.Zero, new Fixed64(-2), south),
            new Vector3d(new Fixed64(4), new Fixed64(-2), south),
            Fixed64.Half,
            Fixed64.One,
            out _,
            out _));
        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            new Vector3d(Fixed64.Zero, new Fixed64(-2), north),
            new Vector3d(new Fixed64(4), new Fixed64(-2), north),
            Fixed64.Half,
            Fixed64.One,
            out _,
            out _));
    }

    [Fact]
    public void NavigationPortalTraversal_RejectsTargetSideClearanceBeyondTheCellDepth()
    {
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(4)),
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                Fixed64.One,
                new Fixed64(4),
                new Fixed64(4)),
            new Vector3d(
                new Fixed64(5) / new Fixed64(2),
                Fixed64.Zero,
                Fixed64.Zero));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));

        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            new Vector3d(0, -2, 0),
            target.Center + new Vector3d(0, -2, 0),
            new Fixed64(3) / new Fixed64(2),
            Fixed64.One,
            out _,
            out _));
    }

    [Fact]
    public void NavigationBodySegment_VerticalOpeningCannotExceedItsCompiledHeight()
    {
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                new Fixed64(4),
                new Fixed64(10),
                new Fixed64(4)),
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(
                new Fixed64(4),
                new Fixed64(2),
                new Fixed64(4)),
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));

        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            source,
            portal.CanonicalFacePoint,
            portal.CanonicalFacePoint,
            Fixed64.Half,
            new Fixed64(3),
            portal,
            default,
            GridNavigationBodySegmentEndpointAllowance.None));
    }

    [Fact]
    public void NavigationPortalTraversal_HandlesConservativeInterpolationAtFixedPointExtremes()
    {
        Fixed64 verticalSize = Fixed64.FromRaw(2L);
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(
            new Fixed64(4),
            verticalSize,
            new Fixed64(4));
        Fixed64 minimumCenter = Fixed64.FromRaw(long.MinValue + 1L);
        GridCellPrism minimumSource = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(Fixed64.Zero, minimumCenter, Fixed64.Zero));
        GridCellPrism minimumTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(new Fixed64(4), minimumCenter, Fixed64.Zero));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            minimumSource,
            minimumTarget,
            out GridNavigationPortal minimumPortal));

        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            minimumSource,
            minimumTarget,
            minimumPortal,
            new Vector3d(Fixed64.Zero, Fixed64.MinValue, Fixed64.Zero),
            new Vector3d(
                new Fixed64(4),
                Fixed64.FromRaw(long.MinValue + 1L),
                Fixed64.Zero),
            Fixed64.Zero,
            Fixed64.MinIncrement,
            out _,
            out _));

        Fixed64 maximumCenter = Fixed64.FromRaw(long.MaxValue - 1L);
        GridCellPrism maximumSource = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(Fixed64.Zero, maximumCenter, Fixed64.Zero));
        GridCellPrism maximumTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(new Fixed64(4), maximumCenter, Fixed64.Zero));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            maximumSource,
            maximumTarget,
            out GridNavigationPortal maximumPortal));

        Assert.False(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            maximumSource,
            maximumTarget,
            maximumPortal,
            new Vector3d(Fixed64.Zero, Fixed64.MaxValue, Fixed64.Zero),
            new Vector3d(
                new Fixed64(4),
                Fixed64.FromRaw(long.MaxValue - 1L),
                Fixed64.Zero),
            Fixed64.Zero,
            Fixed64.MinIncrement,
            out _,
            out _));
    }

    [Fact]
    public void NavigationBodySegment_RejectsMalformedPrismsInvalidAllowancesAndSelectedEdgeExemptions()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism prism = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism east = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            prism,
            east,
            out GridNavigationPortal eastPortal));
        Vector3d outside = new(-3, -2, 0);
        Vector3d inside = new(0, -2, 0);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GridCellGeometry.IsNavigationBodySegmentValid(
                prism,
                inside,
                inside,
                Fixed64.Zero,
                Fixed64.One,
                default,
                default,
                (GridNavigationBodySegmentEndpointAllowance)byte.MaxValue));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            default,
            Vector3d.Zero,
            Vector3d.Zero,
            Fixed64.Zero,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.None));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            prism,
            outside,
            inside,
            Fixed64.Zero,
            Fixed64.One,
            eastPortal,
            default,
            GridNavigationBodySegmentEndpointAllowance.StartFootprintEdge));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            prism,
            inside,
            -outside,
            Fixed64.Zero,
            Fixed64.One,
            default,
            eastPortal,
            GridNavigationBodySegmentEndpointAllowance.EndFootprintEdge));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            prism,
            outside,
            inside,
            Fixed64.Zero,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.EndFootprintEdge));
    }

    [Fact]
    public void NavigationBodySegment_FailsClosedWhenEitherEndpointOrBodyTopIsOutsideThePrism()
    {
        Vector2d[] footprint =
        {
            new(-1, -1),
            new(1, -1),
            new(1, 1),
            new(-1, 1)
        };
        Fixed64 nearMaximum = Fixed64.MaxValue - new Fixed64(2);
        var highPrism = new GridCellPrism(
            default,
            GridTopologyKind.RectangularPrism,
            new Vector3d(Fixed64.Zero, nearMaximum + Fixed64.One, Fixed64.Zero),
            nearMaximum,
            Fixed64.MaxValue,
            Fixed64.One,
            footprint);
        Vector3d low = new(Fixed64.Zero, nearMaximum, Fixed64.Zero);
        Vector3d high = new(Fixed64.Zero, Fixed64.MaxValue, Fixed64.Zero);

        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            highPrism,
            high,
            low,
            Fixed64.Zero,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.None));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            highPrism,
            low,
            high,
            Fixed64.Zero,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.None));

        GridCellPrism ordinary = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(4)),
            Vector3d.Zero);
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            ordinary,
            new Vector3d(3, -2, 0),
            Vector3d.Zero,
            Fixed64.Zero,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.None));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            ordinary,
            Vector3d.Zero,
            new Vector3d(3, -2, 0),
            Fixed64.Zero,
            Fixed64.One,
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.None));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            ordinary,
            new Vector3d(0, 1, 0),
            new Vector3d(0, -2, 0),
            Fixed64.Zero,
            new Fixed64(2),
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.None));
        Assert.False(GridCellGeometry.IsNavigationBodySegmentValid(
            ordinary,
            new Vector3d(0, -2, 0),
            new Vector3d(0, 1, 0),
            Fixed64.Zero,
            new Fixed64(2),
            default,
            default,
            GridNavigationBodySegmentEndpointAllowance.None));
    }

    [Fact]
    public void NavigationBodySegmentAndTraversal_ShouldAllocateNothingAfterWarmup()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));
        Vector3d start = new(0, -2, 0);
        Vector3d end = new(4, -2, 0);
        Assert.True(GridCellGeometry.IsNavigationBodySegmentValid(
            source,
            start,
            portal.CanonicalFacePoint,
            Fixed64.One,
            Fixed64.One,
            default,
            portal,
            GridNavigationBodySegmentEndpointAllowance.None));
        Assert.True(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
            source,
            target,
            portal,
            start,
            end,
            Fixed64.One,
            Fixed64.One,
            out _,
            out _));

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool valid = false;
        for (int i = 0; i < 256; i++)
        {
            valid = GridCellGeometry.IsNavigationBodySegmentValid(
                source,
                start,
                portal.CanonicalFacePoint,
                Fixed64.One,
                Fixed64.One,
                default,
                portal,
                GridNavigationBodySegmentEndpointAllowance.None);
            valid &= GridCellGeometry.TryGetNavigationPortalTraversalParameters(
                source,
                target,
                portal,
                start,
                end,
                Fixed64.One,
                Fixed64.One,
                out _,
                out _);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(valid);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void NavigationPortal_ObliqueHorizontalFace_ShouldNotExceedWideEdgeClearance()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
            new Fixed64(20_000),
            new Fixed64(2),
            HexOrientation.PointyTop);
        GridCellPrism source = CreateOfflinePrism(GridTopologyKind.HexPrism, metrics, Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.HexPrism,
            metrics,
            new Vector3d(1_000, 2, 15_000));
        Span<Vector2d> polygon = stackalloc Vector2d[GridConvexPolygon2d.MaxVertexCount];

        Assert.True(GridCellGeometry.TryCreateNavigationPortal(source, target, out GridNavigationPortal portal));
        VoxelContactManifold contact = GridCellGeometry.GetContact(source, target);
        contact.HorizontalPolygon.CopyTo(polygon);
        ReadOnlySpan<Vector2d> footprint = polygon[..contact.HorizontalPolygon.VertexCount];
        Fixed64 exactClearance = GetExactConservativeClearance(
            new Vector2d(portal.CanonicalFacePoint.X, portal.CanonicalFacePoint.Z),
            footprint);

        Assert.Equal(exactClearance, portal.MaximumHorizontalRadius);
    }

    [Fact]
    public void NavigationPortal_ObliqueHexFace_ShouldRoundRadiusInward()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
            Fixed64.FromRaw(65_684),
            Fixed64.One,
            HexOrientation.PointyTop);
        GridCellPrism source = CreateOfflinePrism(
            GridTopologyKind.HexPrism,
            metrics,
            Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.HexPrism,
            metrics,
            new Vector3d(
                Fixed64.FromRaw(56_884),
                Fixed64.Zero,
                Fixed64.FromRaw(98_526)));

        Assert.True(GridCellGeometry.TryCreateNavigationPortal(source, target, out GridNavigationPortal portal));

        Fixed64 conservativeRadius = Fixed64.FromRaw(32_841);
        Assert.Equal(conservativeRadius, portal.MaximumHorizontalRadius);
        Assert.True(portal.TryResolveProfile(conservativeRadius, Fixed64.One, out _, out _));
        Assert.False(portal.TryResolveProfile(
            conservativeRadius + Fixed64.MinIncrement,
            Fixed64.One,
            out _,
            out _));
    }

    [Fact]
    public void TryCreateNavigationPortal_ShouldRejectNonFacesVolumeOverlapAndDefaults()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(2));
        GridCellPrism source = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);

        Assert.False(GridCellGeometry.TryCreateNavigationPortal(default, source, out _));
        Assert.False(GridCellGeometry.TryCreateNavigationPortal(source, default, out _));
        Assert.False(TryCreateAt(new Vector3d(3, 0, 0)));
        Assert.False(TryCreateAt(new Vector3d(2, 2, 2)));
        Assert.False(TryCreateAt(new Vector3d(2, 2, 0)));
        Assert.False(TryCreateAt(new Vector3d(1, 0, 0)));

        bool TryCreateAt(Vector3d targetCenter) => GridCellGeometry.TryCreateNavigationPortal(
            source,
            CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, targetCenter),
            out _);
    }

    [Fact]
    public void TryCreateNavigationPortal_ShouldFailClosedForNonRepresentableFaceArea()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(
            new Fixed64(1_000_000),
            new Fixed64(1_000_000),
            new Fixed64(1_000_000));
        GridCellPrism source = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(1_000_000, 0, 0));

        Assert.False(GridCellGeometry.TryCreateNavigationPortal(source, target, out GridNavigationPortal portal));
        Assert.False(portal.IsValid);
    }

    [Fact]
    public void NavigationPortal_ProfileResolution_ShouldRejectInvalidArgumentsAndAllocateNothingAfterWarmup()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(source, target, out GridNavigationPortal portal));
        Assert.False(default(GridNavigationPortal).TryResolveProfile(Fixed64.Zero, Fixed64.One, out _, out _));
        Assert.Throws<ArgumentException>(() =>
        {
            _ = portal.TryResolveProfile(-Fixed64.One, Fixed64.One, out _, out _);
        });
        Assert.Throws<ArgumentException>(() =>
        {
            _ = portal.TryResolveProfile(Fixed64.Zero, Fixed64.Zero, out _, out _);
        });
        Assert.True(portal.TryResolveProfile(Fixed64.One, Fixed64.One, out _, out _));

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool resolved = portal.TryResolveProfile(
            Fixed64.One,
            Fixed64.One,
            out Vector3d sourceAnchor,
            out Vector3d targetAnchor);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(resolved);
        Assert.Equal(sourceAnchor, targetAnchor);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void NavigationPortal_TryTranslate_ZeroOffsetShouldPreserveVerticalPortalExactly()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(
            new Fixed64(4),
            new Fixed64(6),
            new Fixed64(8));
        GridCellPrism source = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(source, target, out GridNavigationPortal portal));

        Assert.True(portal.TryTranslate(Vector3d.Zero, out GridNavigationPortal translated));

        Assert.Equal(portal, translated);
    }

    [Fact]
    public void NavigationPortal_TryTranslate_ShouldShiftHorizontalProfileAnchorsAndPreserveCapacity()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(
            new Fixed64(4),
            new Fixed64(6),
            new Fixed64(8));
        GridCellPrism lower = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);
        GridCellPrism upper = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(0, 6, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(lower, upper, out GridNavigationPortal portal));

        Assert.True(portal.TryTranslate(new Vector3d(5, -7, 9), out GridNavigationPortal translated));

        Assert.Equal(portal.FaceKind, translated.FaceKind);
        Assert.Equal(portal.SourceToTarget, translated.SourceToTarget);
        Assert.Equal(new Vector3d(5, -4, 9), translated.CanonicalFacePoint);
        Assert.Equal(portal.MaximumHorizontalRadius, translated.MaximumHorizontalRadius);
        Assert.Equal(portal.MaximumBodyHeight, translated.MaximumBodyHeight);
        Assert.True(translated.TryResolveProfile(
            new Fixed64(2),
            new Fixed64(2),
            out Vector3d sourceAnchor,
            out Vector3d targetAnchor));
        Assert.Equal(new Vector3d(5, -6, 9), sourceAnchor);
        Assert.Equal(new Vector3d(5, -4, 9), targetAnchor);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop, 1)]
    [InlineData(HexOrientation.FlatTop, 1)]
    [InlineData(HexOrientation.PointyTop, 3)]
    [InlineData(HexOrientation.FlatTop, 3)]
    public void HexCrossingsStraddleTheMidpointAndClearBothWalls(HexOrientation orientation, int scale)
    {
        // Radius 1 has no exact interior lattice point. At radius 3 the two
        // interior points are at thirds, still too close to a corner.
        var configuration = new GridConfiguration(
            new Vector3d(-24, 0, -24) * scale, new Vector3d(48, 0, 48) * scale,
            topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: GridTopologyMetrics.Hex((Fixed64)scale, Fixed64.One, orientation));
        Assert.True(configuration.TryNormalize(out var binding));
        Assert.True(binding.TryGetCellPrism(new VoxelIndex(6, 0, 5), out var source));
        for (HexDirection direction = HexDirection.QPositive; direction <= HexDirection.RPositive; direction++)
        {
            var offset = HexDirectionUtility.GetOffset(direction);
            Assert.True(binding.TryGetCellPrism(new VoxelIndex(6 + offset.x, 0, 5 + offset.z), out var target));
            Assert.True(GridCellGeometry.TryCreateNavigationPortal(source, target, out var portal));
            Fixed64 radius = portal.MaximumHorizontalRadius;
            long half = Fixed64.Half.m_rawValue * scale;
            Assert.InRange(radius.m_rawValue, half - 1, half);
            Assert.False(portal.TryResolveProfile(radius + Fixed64.MinIncrement, Fixed64.One, out _, out _));
            Assert.True(portal.TryResolveProfile(radius, Fixed64.One, out var entry, out var exit));
            Assert.True(source.Contains(entry));
            Assert.True(target.Contains(exit));
            Assert.True(GridCellGeometry.TryCreateNavigationPortal(target, source, out var reverse));
            Assert.True(reverse.TryResolveProfile(radius, Fixed64.One, out var backEntry, out var backExit));
            Assert.Equal(entry, backExit);
            Assert.Equal(exit, backEntry);

            Vector3d from = source.Center - Vector3d.Up * Fixed64.Half;
            Vector3d to = target.Center - Vector3d.Up * Fixed64.Half;
            var cursor = new GridNavigationCorridorValidationCursor(2, from, to, radius, Fixed64.One);
            var points = new Vector3d[2];
            Assert.Equal(GridNavigationCorridorValidationStatus.Complete,
                cursor.Advance(new[] { source, target }, points, 5));
            Assert.Equal(entry, points[0]);
            if (from.X == to.X || from.Z == to.Z)
            {
                Assert.Equal(1, cursor.PortalWaypointCount);
                Assert.Equal(entry, exit);
                continue;
            }

            Assert.Equal(2, cursor.PortalWaypointCount);
            Assert.Equal(exit, points[1]);
            Assert.Equal(portal.VerticalFaceSegmentStart + portal.VerticalFaceSegmentEnd,
                entry.ToVector2d() + exit.ToVector2d());
            Assert.True(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
                source, target, portal, entry, exit, radius, Fixed64.One, out var lo, out var hi));
            Assert.True(source.Contains(Vector3d.Lerp(entry, exit, lo)));
            Assert.True(target.Contains(Vector3d.Lerp(entry, exit, hi)));

            // A short step across the face can reconstruct both bounds
            // on the same side when only the parameter is rounded out.
            var middle = Vector3d.Lerp(from, to, Fixed64.Half);
            var step = (to - from) * Fixed64.FromFraction(1, 64);
            Assert.True(GridCellGeometry.TryGetNavigationPortalTraversalParameters(
                source, target, portal, middle - step, middle + step, Fixed64.FromFraction(3, 8), Fixed64.One,
                out lo, out hi));
            Assert.True(source.Contains(Vector3d.Lerp(middle - step, middle + step, lo)));
            Assert.True(target.Contains(Vector3d.Lerp(middle - step, middle + step, hi)));
        }
    }

    [Fact]
    public void NavigationPortal_HexCompilation_PreservesPointRouteAndTranslatesBodyCrossing()
    {
        Fixed64 radius = Fixed64.FromRaw(4_294_967_302L);
        var configuration = new GridConfiguration(
            new Vector3d(-8, 3, -20),
            new Vector3d(8, 5, -4),
            topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: GridTopologyMetrics.Hex(radius, (Fixed64)2, HexOrientation.PointyTop));
        Assert.True(configuration.TryNormalize(out NormalizedGridConfiguration binding));
        var templateSourceIndex = new VoxelIndex(1, 0, 0);
        var templateTargetIndex = new VoxelIndex(0, 0, 1);
        var sourceIndex = new VoxelIndex(1, 0, 1);
        var targetIndex = new VoxelIndex(0, 0, 2);
        Assert.True(binding.TryGetCellPrism(templateSourceIndex, out GridCellPrism templateSource));
        Assert.True(binding.TryGetCellPrism(templateTargetIndex, out GridCellPrism templateTarget));
        Assert.True(binding.TryGetCellPrism(sourceIndex, out GridCellPrism source));
        Assert.True(binding.TryGetCellPrism(targetIndex, out GridCellPrism target));

        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            templateSource,
            templateTarget,
            out GridNavigationPortal template));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            target,
            out GridNavigationPortal portal));
        Assert.True(Vector3d.TrySubtract(Vector3d.Zero, templateSource.Center, out Vector3d toOrigin));
        Assert.True(template.TryTranslate(toOrigin, out GridNavigationPortal originRelative));
        Assert.True(originRelative.TryTranslate(source.Center, out GridNavigationPortal translated));
        Assert.Equal(
            new Vector3d(
                Fixed64.FromRaw(-26_920_636_784L),
                source.VerticalMin,
                Fixed64.FromRaw(-77_309_411_316L)),
            portal.CanonicalFacePoint);
        Assert.True(portal.TryResolveProfile(
            Fixed64.MinIncrement, Fixed64.One, out var entry, out var exit));
        Assert.NotEqual(entry, exit);
        Assert.True(source.Contains(entry));
        Assert.True(target.Contains(exit));
        Assert.True(portal.TryResolveProfile(
            Fixed64.Zero,
            Fixed64.One,
            out Vector3d sourceAnchor,
            out Vector3d targetAnchor));
        Assert.True(source.Contains(sourceAnchor));
        Assert.True(target.Contains(targetAnchor));
        Assert.Equal(portal, translated);
    }

    [Fact]
    public void NavigationPortal_HorizontalHexCompilation_ShouldUseContainedOverlapVertex()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(
            Fixed64.FromRaw(4_294_967_302L),
            (Fixed64)2,
            HexOrientation.PointyTop);
        GridCellPrism source = CreateOfflinePrism(GridTopologyKind.HexPrism, metrics, Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.HexPrism,
            metrics,
            new Vector3d(
                Fixed64.FromRaw(-3_719_550_797L),
                Fixed64.FromRaw(8_589_934_592L),
                Fixed64.FromRaw(6_442_450_949L)));
        VoxelContactManifold contact = GridCellGeometry.GetContact(source, target);

        Assert.Equal(1L, contact.CheckedArea.m_rawValue);
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(source, target, out GridNavigationPortal portal));
        Assert.Equal(-3_719_550_792L, portal.CanonicalFacePoint.X.m_rawValue);
        Assert.Equal(2_147_483_650L, portal.CanonicalFacePoint.Z.m_rawValue);
        Assert.Equal(Fixed64.Zero, portal.MaximumHorizontalRadius);
        Assert.False(portal.TryResolveProfile(Fixed64.MinIncrement, Fixed64.One, out _, out _));
        Assert.True(portal.TryResolveProfile(
            Fixed64.Zero,
            Fixed64.One,
            out Vector3d sourceAnchor,
            out Vector3d targetAnchor));
        Assert.True(source.Contains(sourceAnchor));
        Assert.True(target.Contains(targetAnchor));
    }

    [Fact]
    public void NavigationPortal_TryTranslate_ShouldFailClosedForInvalidAndOverflowingValues()
    {
        Assert.False(default(GridNavigationPortal).TryTranslate(new Vector3d(1, 1, 1), out GridNavigationPortal invalid));
        Assert.Equal(default, invalid);

        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);
        GridCellPrism positiveTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        GridCellPrism negativeTarget = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(-4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            positiveTarget,
            out GridNavigationPortal positivePortal));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(
            source,
            negativeTarget,
            out GridNavigationPortal negativePortal));

        Assert.False(positivePortal.TryTranslate(
            new Vector3d(Fixed64.MaxValue, Fixed64.Zero, Fixed64.Zero),
            out GridNavigationPortal positiveOverflow));
        Assert.Equal(default, positiveOverflow);
        Assert.False(negativePortal.TryTranslate(
            new Vector3d(Fixed64.MinValue, Fixed64.Zero, Fixed64.Zero),
            out GridNavigationPortal negativeOverflow));
        Assert.Equal(default, negativeOverflow);
    }

    [Fact]
    public void NavigationPortal_TryTranslate_ShouldAllocateNothingAfterWarmup()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(new Fixed64(4));
        GridCellPrism source = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(4, 0, 0));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(source, target, out GridNavigationPortal portal));
        Assert.True(portal.TryTranslate(new Vector3d(1, 1, 1), out _));

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool translated = portal.TryTranslate(new Vector3d(1, 1, 1), out GridNavigationPortal result);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(translated);
        Assert.True(result.IsValid);
        Assert.Equal(0, allocated);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    public void SubQuantumHexSliver_ShouldKeepExactDimensionAndFailClosedOnWitness(int y, bool reverse)
    {
        GridCellPrism hex = CreateOfflinePrism(GridTopologyKind.HexPrism,
            GridTopologyMetrics.Hex(new Fixed64(2), Fixed64.One, HexOrientation.FlatTop), Vector3d.Zero);
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(
            Fixed64.FromRaw(2), Fixed64.One, Fixed64.FromRaw(2));
        GridCellPrism rectangle = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics,
            new Vector3d(Fixed64.FromRaw(8_589_934_590L), new Fixed64(y), Fixed64.FromRaw(6)));

        // This corner is strictly inside every counterclockwise hex edge. The two crossings
        // on its adjacent edges lie less than one coordinate quantum away.
        Vector2d corner = rectangle.GetFootprintVertex(0);
        for (int i = 0; i < hex.FootprintVertexCount; i++)
            Assert.Equal(1, Vector2d.OrientationSign(hex.GetFootprintVertex(i),
                hex.GetFootprintVertex((i + 1) % hex.FootprintVertexCount), corner));

        GridCellPrism source = reverse ? rectangle : hex;
        GridCellPrism target = reverse ? hex : rectangle;
        Assert.Equal(y == 0, GridCellGeometry.HaveOverlappingPrismInteriors(source, target));
        VoxelContactManifold contact = GridCellGeometry.GetContact(source, target);
        Assert.Equal(y == 0 ? VoxelContactKind.VolumeOverlap : VoxelContactKind.Face, contact.Kind);
        Assert.Equal(y == 0 ? VoxelContactFaceKind.None : VoxelContactFaceKind.Horizontal, contact.FaceKind);
        Assert.Equal(rectangle.VerticalMin, contact.VerticalMin);
        Assert.Equal(hex.VerticalMax, contact.VerticalMax);
        Assert.Equal(0, contact.HorizontalPolygon.VertexCount);
        Assert.Equal(Fixed64.Zero, contact.CheckedArea);
        Assert.False(contact.IsAreaRepresentable);
        Assert.False(contact.IsPositiveAreaFace);
        Assert.False(GridCellGeometry.TryCreateNavigationPortal(source, target, out _));

        // Move the rectangle's near X face to the rightmost hex vertex, then one quantum beyond.
        foreach (int gap in new[] { 0, 1 })
        {
            GridCellPrism control = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics,
                new Vector3d(Fixed64.FromRaw(8_589_934_593L + gap), new Fixed64(y), Fixed64.Zero));
            VoxelContactManifold boundary = reverse
                ? GridCellGeometry.GetContact(control, hex) : GridCellGeometry.GetContact(hex, control);
            Assert.Equal(gap == 1 ? VoxelContactKind.Separated :
                y == 0 ? VoxelContactKind.Edge : VoxelContactKind.Point, boundary.Kind);
            if (gap == 0)
            {
                Assert.Equal(new Vector2d(2, 0), boundary.HorizontalSegmentStart);
                Assert.Equal(boundary.HorizontalSegmentStart, boundary.HorizontalSegmentEnd);
            }
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    public void HexEdgeTangency_ShouldKeepExactRectangleCornerAsOnlyWitness(int y, bool reverse)
    {
        GridCellPrism hex = CreateOfflinePrism(GridTopologyKind.HexPrism,
            GridTopologyMetrics.Hex(new Fixed64(12), Fixed64.One, HexOrientation.FlatTop), Vector3d.Zero);
        GridCellPrism rectangle = CreateOfflinePrism(GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(Fixed64.One),
            new Vector3d(Fixed64.FromRaw(45_097_156_608L), new Fixed64(y), Fixed64.FromRaw(17_025_686_796L)));

        // The corner lies one third of the way along the hex edge. Rounding that parameter
        // before interpolating along the hex would introduce a second, spurious endpoint.
        Vector2d corner = rectangle.GetFootprintVertex(0);
        Assert.Equal(0, Vector2d.OrientationSign(hex.GetFootprintVertex(3), hex.GetFootprintVertex(4), corner));
        VoxelContactManifold contact = reverse
            ? GridCellGeometry.GetContact(rectangle, hex) : GridCellGeometry.GetContact(hex, rectangle);
        Assert.Equal(y == 0 ? VoxelContactKind.Edge : VoxelContactKind.Point, contact.Kind);
        Assert.Equal(corner, contact.HorizontalSegmentStart);
        Assert.Equal(corner, contact.HorizontalSegmentEnd);
        Assert.False(contact.IsPositiveAreaFace);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SubQuantumHexSliver_LargeHexCannotInflateThePortalArea(bool reverse)
    {
        GridCellPrism hex = CreateOfflinePrism(GridTopologyKind.HexPrism,
            GridTopologyMetrics.Hex(new Fixed64(600_000_000), Fixed64.One, HexOrientation.FlatTop), Vector3d.Zero);
        GridCellPrism square = CreateOfflinePrism(GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(Fixed64.One),
            new Vector3d(Fixed64.FromRaw(1_932_735_285_197_483_548L), Fixed64.One,
                Fixed64.FromRaw(1_115_865_238_507_291_169L)));
        Vector2d corner = square.GetFootprintVertex(0);
        Vector2d edgeStart = hex.GetFootprintVertex(3);
        Vector2d edgeEnd = hex.GetFootprintVertex(4);
        // Both crossings are within 1,024 coordinate quanta of the corner. Even the containing
        // 1,024 x 1,024 raw square has area far below half of one Q32.32 area quantum.
        Assert.True(Vector2d.OrientationSign(edgeStart, edgeEnd, corner) > 0);
        Assert.True(Vector2d.OrientationSign(edgeStart, edgeEnd, corner + new Vector2d(Fixed64.FromRaw(1024), Fixed64.Zero)) < 0);
        Assert.True(Vector2d.OrientationSign(edgeStart, edgeEnd, corner + new Vector2d(Fixed64.Zero, Fixed64.FromRaw(1024))) < 0);

        GridCellPrism source = reverse ? square : hex;
        GridCellPrism target = reverse ? hex : square;
        VoxelContactManifold contact = GridCellGeometry.GetContact(source, target);
        Assert.Equal(VoxelContactKind.Face, contact.Kind);
        Assert.Equal(VoxelContactFaceKind.Horizontal, contact.FaceKind);
        Assert.Equal(Fixed64.Zero, contact.CheckedArea);
        Assert.False(contact.IsAreaRepresentable);
        Assert.False(GridCellGeometry.TryCreateNavigationPortal(source, target, out _));
        for (int i = 0; i < contact.HorizontalPolygon.VertexCount; i++)
        {
            Vector2d vertex = contact.HorizontalPolygon.GetVertex(i);
            Assert.True(hex.Contains(new Vector3d(vertex.X, hex.Center.Y, vertex.Y)));
            Assert.True(square.Contains(new Vector3d(vertex.X, square.Center.Y, vertex.Y)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ContainedPointyHex_ShouldKeepCanonicalHorizontalFaceAtCoordinateLimits(bool reverse)
    {
        Fixed64 x = Fixed64.MaxValue - new Fixed64(4);
        Fixed64 z = Fixed64.MinValue + new Fixed64(4);
        GridCellPrism rectangle = CreateOfflinePrism(GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(8), Fixed64.One, new Fixed64(8)),
            new Vector3d(x, Fixed64.Zero, z));
        GridCellPrism hex = CreateOfflinePrism(GridTopologyKind.HexPrism,
            GridTopologyMetrics.Hex(new Fixed64(2), Fixed64.One, HexOrientation.PointyTop),
            new Vector3d(x, Fixed64.One, z));
        VoxelContactManifold contact = reverse
            ? GridCellGeometry.GetContact(hex, rectangle) : GridCellGeometry.GetContact(rectangle, hex);

        Assert.Equal(VoxelContactKind.Face, contact.Kind);
        Assert.Equal(VoxelContactFaceKind.Horizontal, contact.FaceKind);
        Assert.Equal(6, contact.HorizontalPolygon.VertexCount);
        // The pointy hex starts at its minimum Z. The canonical hull starts at minimum X, then Z.
        Assert.Equal(hex.GetFootprintVertex(5), contact.HorizontalPolygon.GetVertex(0));
        for (int i = 0; i < 5; i++)
            Assert.Equal(hex.GetFootprintVertex(i), contact.HorizontalPolygon.GetVertex(i + 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LongPerpendicularRectangles_ShouldRetainExactCrossingPolygon(bool reverse)
    {
        GridCellPrism horizontal = CreateOfflinePrism(GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(900_000_000), Fixed64.One, new Fixed64(2)), Vector3d.Zero);
        GridCellPrism vertical = CreateOfflinePrism(GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(2), Fixed64.One, new Fixed64(900_000_000)), Vector3d.Up);
        VoxelContactManifold contact = reverse
            ? GridCellGeometry.GetContact(vertical, horizontal) : GridCellGeometry.GetContact(horizontal, vertical);
        Assert.Equal(VoxelContactKind.Face, contact.Kind);
        Assert.True(contact.IsPositiveAreaFace);
        Assert.Equal(new Fixed64(4), contact.CheckedArea);
        Assert.Equal(4, contact.HorizontalPolygon.VertexCount);
        Assert.Equal(new Vector2d(-1, -1), contact.HorizontalPolygon.GetVertex(0));
        Assert.Equal(new Vector2d(1, -1), contact.HorizontalPolygon.GetVertex(1));
        Assert.Equal(new Vector2d(1, 1), contact.HorizontalPolygon.GetVertex(2));
        Assert.Equal(new Vector2d(-1, 1), contact.HorizontalPolygon.GetVertex(3));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void CrossingHexStrips_ShouldRetainNavigableInteriorInBothOrders(bool secondHex, bool reverse)
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(new Fixed64(2), Fixed64.One, HexOrientation.FlatTop);
        GridCellPrism hex = CreateOfflinePrism(GridTopologyKind.HexPrism, metrics, Vector3d.Zero);
        GridCellPrism upper = secondHex
            ? CreateOfflinePrism(GridTopologyKind.HexPrism, metrics,
                new Vector3d(Fixed64.FromFraction(1, 16), Fixed64.One, Fixed64.FromFraction(55, 16)))
            : CreateOfflinePrism(GridTopologyKind.RectangularPrism,
                GridTopologyMetrics.Rectangular(new Fixed64(9), Fixed64.One, Fixed64.FromFraction(1, 8)),
                new Vector3d(Fixed64.Zero, Fixed64.One, Fixed64.FromFraction(1, 16)));
        GridCellPrism source = reverse ? upper : hex;
        GridCellPrism target = reverse ? hex : upper;
        VoxelContactManifold contact = GridCellGeometry.GetContact(source, target);

        Assert.Equal(VoxelContactKind.Face, contact.Kind);
        Assert.Equal(VoxelContactFaceKind.Horizontal, contact.FaceKind);
        Assert.True(contact.IsPositiveAreaFace);
        Assert.True(contact.CheckedArea > Fixed64.FromFraction(secondHex ? 1 : 9, 20));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(source, target, out GridNavigationPortal portal));
        Assert.True(portal.MaximumHorizontalRadius > Fixed64.Zero);
        for (int i = 0; i < contact.HorizontalPolygon.VertexCount; i++)
        {
            Vector2d vertex = contact.HorizontalPolygon.GetVertex(i);
            Assert.True(source.Contains(new Vector3d(vertex.X, contact.VerticalMin, vertex.Y)));
            Assert.True(target.Contains(new Vector3d(vertex.X, contact.VerticalMin, vertex.Y)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SlopingHexEdges_ShouldRetainTheDiamondPortal(bool reverse)
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(new Fixed64(2), Fixed64.One, HexOrientation.FlatTop);
        GridCellPrism left = CreateOfflinePrism(GridTopologyKind.HexPrism, metrics, Vector3d.Zero);
        GridCellPrism right = CreateOfflinePrism(GridTopologyKind.HexPrism, metrics,
            new Vector3d(Fixed64.FromFraction(15, 4), Fixed64.One, Fixed64.Zero));
        VoxelContactManifold contact = reverse
            ? GridCellGeometry.GetContact(right, left) : GridCellGeometry.GetContact(left, right);
        Assert.True(contact.IsPositiveAreaFace);
        Assert.Equal(4, contact.HorizontalPolygon.VertexCount);
        Assert.True(contact.CheckedArea > Fixed64.FromFraction(1, 20));
        Assert.True(GridCellGeometry.TryCreateNavigationPortal(left, right, out GridNavigationPortal portal));
        Assert.True(portal.MaximumHorizontalRadius > Fixed64.Zero);
    }

    [Fact]
    public void CrossingHexes_ShouldKeepSharedCollinearEndpointsOnce()
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(new Fixed64(2), Fixed64.One, HexOrientation.FlatTop);
        GridCellPrism first = CreateOfflinePrism(GridTopologyKind.HexPrism, metrics, Vector3d.Zero);
        GridCellPrism second = CreateOfflinePrism(GridTopologyKind.HexPrism, metrics, new Vector3d(2, 0, 0));
        VoxelContactManifold contact = GridCellGeometry.GetContact(first, second);
        Assert.Equal(VoxelContactKind.VolumeOverlap, contact.Kind);
        Assert.Equal(4, contact.HorizontalPolygon.VertexCount);
        Assert.Equal(new Vector2d(0, 0), contact.HorizontalPolygon.GetVertex(0));
        Assert.Equal(first.GetFootprintVertex(2), contact.HorizontalPolygon.GetVertex(1));
        Assert.Equal(first.GetFootprintVertex(3), contact.HorizontalPolygon.GetVertex(2));
        Assert.Equal(first.GetFootprintVertex(4), contact.HorizontalPolygon.GetVertex(3));
    }

    [Fact]
    public void CrossingHexes_ShouldOmitUnwitnessableTipFromTinyOverlap()
    {
        GridCellPrism first = CreateOfflinePrism(GridTopologyKind.HexPrism,
            GridTopologyMetrics.Hex(Fixed64.FromRaw(28), Fixed64.One, HexOrientation.FlatTop), Vector3d.Zero);
        GridCellPrism second = CreateOfflinePrism(GridTopologyKind.HexPrism,
            GridTopologyMetrics.Hex(Fixed64.FromRaw(30), Fixed64.One, HexOrientation.FlatTop),
            new Vector3d(Fixed64.FromRaw(9), Fixed64.Zero, Fixed64.FromRaw(-15)));
        // The left crossing is raw (-7287/362, -2442/181). None of its four surrounding
        // lattice points lies in both hexes, so the retained hull starts at the next vertex.
        VoxelContactManifold contact = GridCellGeometry.GetContact(first, second);
        Assert.Equal(VoxelContactKind.VolumeOverlap, contact.Kind);
        Assert.Equal(5, contact.HorizontalPolygon.VertexCount);
        Assert.Equal(new Vector2d(Fixed64.FromRaw(-14), Fixed64.FromRaw(-24)), contact.HorizontalPolygon.GetVertex(0));
        Assert.False(contact.IsAreaRepresentable);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TinyVerticalFace_ShouldPreserveItsWidthAndCheckAreaAtTheRequestedHeight(bool fullHeight)
    {
        Fixed64 width = Fixed64.FromRaw(2);
        Fixed64 height = fullHeight ? Fixed64.One : width;
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(width, height, width);
        GridCellPrism source = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics,
            new Vector3d(width, Fixed64.Zero, Fixed64.Zero));
        VoxelContactManifold contact = GridCellGeometry.GetContact(source, target);

        Assert.Equal(VoxelContactKind.Face, contact.Kind);
        Assert.Equal(VoxelContactFaceKind.Vertical, contact.FaceKind);
        Assert.Equal(width, contact.VerticalFaceWidth);
        Assert.Equal(height, contact.VerticalFaceHeight);
        Assert.Equal(fullHeight ? width : Fixed64.Zero, contact.CheckedArea);
        Assert.Equal(fullHeight, contact.IsAreaRepresentable);
        Assert.Equal(fullHeight, contact.IsPositiveAreaFace);
        Assert.Equal(fullHeight, GridCellGeometry.TryCreateNavigationPortal(source, target, out _));
    }

    [Fact]
    public void UnderflowedPositiveArea_ShouldRemainFaceButFailAutomaticPortalCheck()
    {
        Fixed64 twoRawQuanta = Fixed64.FromRaw(2);
        GridTopologyMetrics metrics = GridTopologyMetrics.Rectangular(twoRawQuanta);
        GridCellPrism source = CreateOfflinePrism(GridTopologyKind.RectangularPrism, metrics, Vector3d.Zero);
        GridCellPrism target = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            metrics,
            new Vector3d(Fixed64.FromRaw(1), twoRawQuanta, Fixed64.Zero));

        VoxelContactManifold manifold = GridCellGeometry.GetContact(source, target);

        Assert.Equal(VoxelContactKind.Face, manifold.Kind);
        Assert.Equal(VoxelContactFaceKind.Horizontal, manifold.FaceKind);
        Assert.Equal(Fixed64.Zero, manifold.CheckedArea);
        Assert.False(manifold.IsAreaRepresentable);
        Assert.False(manifold.IsPositiveAreaFace);
        Assert.Equal(4, manifold.HorizontalPolygon.VertexCount);
        Assert.False(GridCellGeometry.TryCreateNavigationPortal(source, target, out _));
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void HexContacts_ShouldClassifyPrimaryFaceCornerAndVolume(HexOrientation orientation)
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(new Fixed64(2), new Fixed64(4), orientation);
        GridCellPrism source = CreateOfflinePrism(GridTopologyKind.HexPrism, metrics, Vector3d.Zero);
        Vector3d primaryOffset = HexCoordinateUtility.AxialToWorldOffset(new VoxelIndex(1, 0, 0), metrics);
        Vector2d corner = source.GetFootprintVertex(0);
        Vector3d cornerOffset = new Vector3d(corner.X * new Fixed64(2), Fixed64.Zero, corner.Y * new Fixed64(2));

        VoxelContactManifold primary = GridCellGeometry.GetContact(
            source,
            CreateOfflinePrism(GridTopologyKind.HexPrism, metrics, primaryOffset));
        VoxelContactManifold verticalEdge = GridCellGeometry.GetContact(
            source,
            CreateOfflinePrism(GridTopologyKind.HexPrism, metrics, cornerOffset));
        VoxelContactManifold point = GridCellGeometry.GetContact(
            source,
            CreateOfflinePrism(
                GridTopologyKind.HexPrism,
                metrics,
                cornerOffset + new Vector3d(0, 4, 0)));
        VoxelContactManifold volume = GridCellGeometry.GetContact(
            source,
            CreateOfflinePrism(GridTopologyKind.HexPrism, metrics, primaryOffset * Fixed64.Half));

        Assert.Equal(VoxelContactKind.Face, primary.Kind);
        Assert.Equal(VoxelContactFaceKind.Vertical, primary.FaceKind);
        Assert.Equal(new Fixed64(2), primary.VerticalFaceWidth);
        Assert.Equal(new Fixed64(4), primary.VerticalFaceHeight);
        Assert.Equal(new Fixed64(8), primary.CheckedArea);
        Assert.Equal(VoxelContactKind.Edge, verticalEdge.Kind);
        Assert.Equal(VoxelContactKind.Point, point.Kind);
        Assert.Equal(VoxelContactKind.VolumeOverlap, volume.Kind);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void HexDifferingMetrics_ShouldClassifyPositiveFace(HexOrientation orientation)
    {
        GridTopologyMetrics sourceMetrics = GridTopologyMetrics.Hex(new Fixed64(2), new Fixed64(4), orientation);
        GridTopologyMetrics targetMetrics = GridTopologyMetrics.Hex(new Fixed64(3), new Fixed64(6), orientation);
        GridCellPrism source = CreateOfflinePrism(GridTopologyKind.HexPrism, sourceMetrics, Vector3d.Zero);
        Fixed64 centerDistance = source.PlanarInradius
            + CreateOfflinePrism(GridTopologyKind.HexPrism, targetMetrics, Vector3d.Zero).PlanarInradius;
        Vector3d targetCenter = orientation == HexOrientation.PointyTop
            ? new Vector3d(centerDistance, Fixed64.Zero, Fixed64.Zero)
            : new Vector3d(Fixed64.Zero, Fixed64.Zero, centerDistance);

        VoxelContactManifold manifold = GridCellGeometry.GetContact(
            source,
            CreateOfflinePrism(GridTopologyKind.HexPrism, targetMetrics, targetCenter));

        Assert.Equal(VoxelContactKind.Face, manifold.Kind);
        Assert.Equal(VoxelContactFaceKind.Vertical, manifold.FaceKind);
        Assert.Equal(new Fixed64(2), manifold.VerticalFaceWidth);
        Assert.Equal(new Fixed64(4), manifold.VerticalFaceHeight);
        Assert.Equal(new Fixed64(8), manifold.CheckedArea);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void MixedTopologyEqualScale_ShouldClassifyPositiveFace(HexOrientation orientation)
    {
        GridCellPrism rectangular = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(2)),
            Vector3d.Zero);
        GridTopologyMetrics hexMetrics = GridTopologyMetrics.Hex(Fixed64.One, new Fixed64(2), orientation);
        GridCellPrism centeredHex = CreateOfflinePrism(GridTopologyKind.HexPrism, hexMetrics, Vector3d.Zero);
        Fixed64 centerDistance = Fixed64.One + centeredHex.PlanarInradius;
        Vector3d targetCenter = orientation == HexOrientation.PointyTop
            ? new Vector3d(centerDistance, Fixed64.Zero, Fixed64.Zero)
            : new Vector3d(Fixed64.Zero, Fixed64.Zero, centerDistance);

        GridCellPrism hex = CreateOfflinePrism(GridTopologyKind.HexPrism, hexMetrics, targetCenter);
        VoxelContactManifold manifold = GridCellGeometry.GetContact(rectangular, hex);
        VoxelContactManifold reverse = GridCellGeometry.GetContact(hex, rectangular);

        Assert.Equal(VoxelContactKind.Face, manifold.Kind);
        Assert.Equal(VoxelContactFaceKind.Vertical, manifold.FaceKind);
        Assert.True(manifold.IsPositiveAreaFace);
        Assert.Equal(VoxelContactKind.Face, reverse.Kind);
        Assert.Equal(-manifold.SourceToTarget, reverse.SourceToTarget);
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void MixedTopologyDifferingMetrics_ShouldRejectAabbCornerAndClassifyPositiveFace(HexOrientation orientation)
    {
        GridCellPrism rectangular = CreateOfflinePrism(
            GridTopologyKind.RectangularPrism,
            GridTopologyMetrics.Rectangular(new Fixed64(2), new Fixed64(3), new Fixed64(4)),
            Vector3d.Zero);
        GridTopologyMetrics hexMetrics = GridTopologyMetrics.Hex(new Fixed64(3), new Fixed64(5), orientation);
        Fixed64 hexHalfX = orientation == HexOrientation.FlatTop
            ? new Fixed64(3)
            : HexCoordinateUtility.Sqrt3 * new Fixed64(3) * Fixed64.Half;
        Fixed64 hexHalfZ = orientation == HexOrientation.FlatTop
            ? HexCoordinateUtility.Sqrt3 * new Fixed64(3) * Fixed64.Half
            : new Fixed64(3);
        GridCellPrism aabbCorner = CreateOfflinePrism(
            GridTopologyKind.HexPrism,
            hexMetrics,
            new Vector3d(new Fixed64(1) + hexHalfX, Fixed64.Zero, new Fixed64(8)));
        GridCellPrism overlapping = CreateOfflinePrism(
            GridTopologyKind.HexPrism,
            hexMetrics,
            orientation == HexOrientation.FlatTop
                ? new Vector3d(Fixed64.Zero, Fixed64.Zero, new Fixed64(2) + hexHalfZ)
                : new Vector3d(new Fixed64(1) + hexHalfX, Fixed64.Zero, Fixed64.Zero));

        VoxelContactManifold corner = GridCellGeometry.GetContact(rectangular, aabbCorner);
        VoxelContactManifold face = GridCellGeometry.GetContact(rectangular, overlapping);
        VoxelContactManifold reverseFace = GridCellGeometry.GetContact(overlapping, rectangular);

        Assert.Equal(VoxelContactKind.Separated, corner.Kind);
        Assert.Equal(VoxelContactKind.Face, face.Kind);
        Assert.True(face.IsPositiveAreaFace);
        Assert.Equal(VoxelContactKind.Face, reverseFace.Kind);
        Assert.Equal(-face.SourceToTarget, reverseFace.SourceToTarget);
        Assert.Equal(face.CheckedArea, reverseFace.CheckedArea);
    }

    [Fact]
    public void TryGetPrimaryFace_ShouldRejectDiagonalAndAcceptNativePrimaryDirections()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(1, 1, 1)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];

        Assert.True(GridCellGeometry.TryGetPrimaryFace(
            grid,
            new VoxelIndex(0, 0, 0),
            new VoxelIndex(1, 0, 0),
            out VoxelContactManifold primary));
        Assert.Equal(VoxelContactKind.Face, primary.Kind);
        Assert.False(GridCellGeometry.TryGetPrimaryFace(
            grid,
            new VoxelIndex(0, 0, 0),
            new VoxelIndex(1, 1, 0),
            out _));
    }

    [Fact]
    public void TryGetPrimaryFace_ShouldRejectNullAndMissingCells()
    {
        Assert.Throws<ArgumentNullException>(() =>
            GridCellGeometry.TryGetPrimaryFace(null!, default, default, out _));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, Vector3d.Zero),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];

        Assert.False(GridCellGeometry.TryGetPrimaryFace(
            grid,
            new VoxelIndex(1, 0, 0),
            default,
            out _));
        Assert.False(GridCellGeometry.TryGetPrimaryFace(
            grid,
            default,
            new VoxelIndex(1, 0, 0),
            out _));
    }

    [Theory]
    [InlineData(HexOrientation.PointyTop)]
    [InlineData(HexOrientation.FlatTop)]
    public void TryGetPrimaryFace_ShouldExposeAllHexPlanarAndVerticalFaces(HexOrientation orientation)
    {
        GridTopologyMetrics metrics = GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, orientation);
        Assert.True(_world.TryAddGrid(
            CreateHexConfiguration(Vector3d.Zero, metrics, new VoxelIndex(2, 1, 2)),
            out ushort gridIndex));
        VoxelGrid grid = _world.ActiveGrids[gridIndex];
        VoxelIndex source = new VoxelIndex(1, 0, 1);
        VoxelIndex[] primaryTargets =
        {
            new VoxelIndex(2, 0, 1),
            new VoxelIndex(2, 0, 0),
            new VoxelIndex(1, 0, 0),
            new VoxelIndex(0, 0, 1),
            new VoxelIndex(0, 0, 2),
            new VoxelIndex(1, 0, 2),
            new VoxelIndex(1, 1, 1)
        };

        foreach (VoxelIndex target in primaryTargets)
        {
            Assert.True(GridCellGeometry.TryGetPrimaryFace(grid, source, target, out VoxelContactManifold face));
            Assert.Equal(VoxelContactKind.Face, face.Kind);
            Assert.True(face.IsPositiveAreaFace);
        }

        Assert.True(GridCellGeometry.TryGetPrimaryFace(
            grid,
            new VoxelIndex(1, 1, 1),
            source,
            out VoxelContactManifold below));
        Assert.True(below.IsPositiveAreaFace);

        Assert.False(GridCellGeometry.TryGetPrimaryFace(
            grid,
            source,
            new VoxelIndex(2, 1, 1),
            out _));
    }

    [Fact]
    public void BulkContacts_ShouldBeCanonicalSparseAwareExactAndAllocationFreeAfterWarmup()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(1, 0, 0)),
            out ushort sourceIndex));
        GridConfiguration sparseTarget = new GridConfiguration(
            new Vector3d(2, 0, 0),
            new Vector3d(2, 0, 1),
            layout: new GridLayout(GridStorageKind.Sparse));
        Assert.True(_world.TryAddGrid(
            sparseTarget,
            new[] { new VoxelIndex(0, 0, 1), new VoxelIndex(0, 0, 0) },
            out ushort targetIndex));

        VoxelGrid source = _world.ActiveGrids[sourceIndex];
        VoxelGrid target = _world.ActiveGrids[targetIndex];
        SwiftList<VoxelContactManifold> results = new SwiftList<VoxelContactManifold>(4);
        GridContactQueryScratch scratch = new GridContactQueryScratch(4, 8);
        GridCellGeometry.GetExactBoundaryContactsInto(source, target, results, scratch);

        Assert.Equal(2, results.Count);
        Assert.Equal(
            new[] { VoxelContactKind.Face, VoxelContactKind.Edge },
            results.Select(result => result.Kind));
        Assert.Equal(new VoxelIndex(1, 0, 0), results[0].Source.VoxelIndex);
        Assert.Equal(new VoxelIndex(0, 0, 0), results[0].Target.VoxelIndex);
        Assert.Equal(new VoxelIndex(0, 0, 1), results[1].Target.VoxelIndex);

        long before = GC.GetAllocatedBytesForCurrentThread();
        GridCellGeometry.GetExactBoundaryContactsInto(source, target, results, scratch);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void BulkContacts_ShouldIncludeAllocatedInteriorSparseSourceVoxels()
    {
        GridConfiguration sparseSource = new GridConfiguration(
            Vector3d.Zero,
            new Vector3d(4, 4, 4),
            layout: new GridLayout(GridStorageKind.Sparse));
        Assert.True(_world.TryAddGrid(
            sparseSource,
            new[] { new VoxelIndex(2, 2, 2) },
            out ushort sourceIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(3, 2, 2), new Vector3d(3, 2, 2)),
            out ushort targetIndex));

        VoxelGrid source = _world.ActiveGrids[sourceIndex];
        VoxelGrid target = _world.ActiveGrids[targetIndex];
        SwiftList<VoxelContactManifold> results = new SwiftList<VoxelContactManifold>(1);
        GridContactQueryScratch scratch = new GridContactQueryScratch(1, 2);

        Assert.Equal(1, GridCellGeometry.GetExactBoundaryContactsInto(source, target, results, scratch));
        Assert.Equal(VoxelContactKind.Face, results[0].Kind);
        Assert.Equal(new VoxelIndex(2, 2, 2), results[0].Source.VoxelIndex);
    }

    [Fact]
    public void BulkContacts_ShouldIncludeEmbeddedDenseContactsInCanonicalOrderBothWays()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, new Vector3d(4, 4, 4)),
            out ushort largeGridIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(2, 2, 2), new Vector3d(2, 2, 2)),
            out ushort embeddedGridIndex));

        VoxelGrid largeGrid = _world.ActiveGrids[largeGridIndex];
        VoxelGrid embeddedGrid = _world.ActiveGrids[embeddedGridIndex];
        SwiftList<VoxelContactManifold> forward = new SwiftList<VoxelContactManifold>(32);
        SwiftList<VoxelContactManifold> reverse = new SwiftList<VoxelContactManifold>(32);
        GridContactQueryScratch forwardScratch = new GridContactQueryScratch(32, 32);
        GridContactQueryScratch reverseScratch = new GridContactQueryScratch(32, 32);

        Assert.Equal(27, GridCellGeometry.GetExactBoundaryContactsInto(
            largeGrid,
            embeddedGrid,
            forward,
            forwardScratch));
        Assert.Equal(27, GridCellGeometry.GetExactBoundaryContactsInto(
            embeddedGrid,
            largeGrid,
            reverse,
            reverseScratch));

        Assert.Contains(
            forward,
            contact => contact.Source.VoxelIndex == new VoxelIndex(2, 2, 2)
                && contact.Target.VoxelIndex == default
                && contact.Kind == VoxelContactKind.VolumeOverlap);
        AssertCanonicalOrder(forward);
        AssertCanonicalOrder(reverse);

        for (int i = 0; i < forward.Count; i++)
        {
            VoxelContactManifold forwardContact = forward[i];
            VoxelContactManifold reverseContact = reverse[i];
            Assert.Equal(forwardContact.Source.VoxelIndex, reverseContact.Target.VoxelIndex);
            Assert.Equal(forwardContact.Target.VoxelIndex, reverseContact.Source.VoxelIndex);
            Assert.Equal(forwardContact.Kind, reverseContact.Kind);
            Assert.Equal(-forwardContact.SourceToTarget, reverseContact.SourceToTarget);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        GridCellGeometry.GetExactBoundaryContactsInto(largeGrid, embeddedGrid, forward, forwardScratch);
        GridCellGeometry.GetExactBoundaryContactsInto(embeddedGrid, largeGrid, reverse, reverseScratch);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void BulkContacts_ShouldRejectAliasedInactiveAndForeignGridPairs()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, Vector3d.Zero),
            out ushort firstIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(1, 0, 0), new Vector3d(1, 0, 0)),
            out ushort secondIndex));
        VoxelGrid first = _world.ActiveGrids[firstIndex];
        VoxelGrid second = _world.ActiveGrids[secondIndex];
        var results = new SwiftList<VoxelContactManifold>(1);
        var scratch = new GridContactQueryScratch(1, 1);

        Assert.Equal(0, GridCellGeometry.GetExactBoundaryContactsInto(first, first, results, scratch));

        using GridWorld foreignWorld = GridWorldTestFactory.CreateWorld(spatialGridCellSize: 16);
        Assert.True(foreignWorld.TryAddGrid(
            new GridConfiguration(new Vector3d(2, 0, 0), new Vector3d(2, 0, 0)),
            out ushort foreignIndex));
        Assert.Equal(0, GridCellGeometry.GetExactBoundaryContactsInto(
            first,
            foreignWorld.ActiveGrids[foreignIndex],
            results,
            scratch));

        Assert.True(_world.TryRemoveGrid(secondIndex));
        Assert.Equal(0, GridCellGeometry.GetExactBoundaryContactsInto(first, second, results, scratch));
        Assert.Equal(0, GridCellGeometry.GetExactBoundaryContactsInto(second, first, results, scratch));
    }

    [Fact]
    public void BulkContacts_ShouldReturnEmptyForSeparatedGridBounds()
    {
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(Vector3d.Zero, Vector3d.Zero),
            out ushort sourceIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(100, 0, 0), new Vector3d(100, 0, 0)),
            out ushort targetIndex));
        var results = new SwiftList<VoxelContactManifold>(1);
        var scratch = new GridContactQueryScratch(1, 1);

        Assert.Equal(0, GridCellGeometry.GetExactBoundaryContactsInto(
            _world.ActiveGrids[sourceIndex],
            _world.ActiveGrids[targetIndex],
            results,
            scratch));
        Assert.Empty(results);
    }

    [Fact]
    public void BulkContacts_ShouldSkipCellsWhosePrismsAreNotExactlyRepresentable()
    {
        Fixed64 oddCellSize = Fixed64.FromRaw(Fixed64.One.m_rawValue + 1L);
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(
                Vector3d.Zero,
                Vector3d.Zero,
                topologyMetrics: GridTopologyMetrics.Rectangular(oddCellSize),
                layout: new GridLayout(GridStorageKind.Sparse)),
            new[] { default(VoxelIndex) },
            out ushort inexactIndex));
        Assert.True(_world.TryAddGrid(
            new GridConfiguration(new Vector3d(1, 0, 0), new Vector3d(1, 0, 0)),
            out ushort exactIndex));
        VoxelGrid inexact = _world.ActiveGrids[inexactIndex];
        VoxelGrid exact = _world.ActiveGrids[exactIndex];
        var results = new SwiftList<VoxelContactManifold>(1);
        var scratch = new GridContactQueryScratch(1, 1);

        Assert.Equal(0, GridCellGeometry.GetExactBoundaryContactsInto(inexact, exact, results, scratch));
        Assert.Equal(0, GridCellGeometry.GetExactBoundaryContactsInto(exact, inexact, results, scratch));
    }

    private static void AssertCanonicalOrder(SwiftList<VoxelContactManifold> contacts)
    {
        for (int i = 1; i < contacts.Count; i++)
        {
            VoxelContactManifold previous = contacts[i - 1];
            VoxelContactManifold current = contacts[i];
            int sourceComparison = previous.Source.VoxelIndex.CompareTo(current.Source.VoxelIndex);
            Assert.True(
                sourceComparison < 0
                || sourceComparison == 0
                && previous.Target.VoxelIndex.CompareTo(current.Target.VoxelIndex) < 0);
        }
    }

    private static GridCellPrism CreateOfflinePrism(
        GridTopologyKind kind,
        GridTopologyMetrics metrics,
        Vector3d center)
    {
        Assert.True(GridCellGeometry.TryCreatePrism(kind, metrics, center, default, out GridCellPrism prism));
        return prism;
    }

    private static Fixed64 GetExactConservativeClearance(
        Vector2d point,
        ReadOnlySpan<Vector2d> polygon)
    {
        long minimumRaw = long.MaxValue;
        for (int i = 0; i < polygon.Length; i++)
        {
            Vector2d start = polygon[i];
            Vector2d end = polygon[(i + 1) % polygon.Length];
            BigInteger edgeX = (BigInteger)end.X.m_rawValue - start.X.m_rawValue;
            BigInteger edgeY = (BigInteger)end.Y.m_rawValue - start.Y.m_rawValue;
            BigInteger pointX = (BigInteger)point.X.m_rawValue - start.X.m_rawValue;
            BigInteger pointY = (BigInteger)point.Y.m_rawValue - start.Y.m_rawValue;
            BigInteger cross = BigInteger.Abs((edgeX * pointY) - (edgeY * pointX));
            BigInteger edgeSquared = (edgeX * edgeX) + (edgeY * edgeY);
            BigInteger crossSquared = cross * cross;
            long low = 0;
            long high = minimumRaw;
            while (low < high)
            {
                long difference = high - low;
                long middle = low + (difference >> 1) + (difference & 1L);
                BigInteger scaledEdgeSquared = (BigInteger)middle * middle * edgeSquared;
                if (scaledEdgeSquared <= crossSquared)
                    low = middle;
                else
                    high = middle - 1L;
            }

            minimumRaw = low;
        }

        return Fixed64.FromRaw(minimumRaw);
    }

    private static Vector2d[] GetFootprint(GridCellPrism prism) =>
        Enumerable.Range(0, prism.FootprintVertexCount)
            .Select(prism.GetFootprintVertex)
            .ToArray();

    private static GridConfiguration CreateHexConfiguration(
        Vector3d boundsMin,
        GridTopologyMetrics metrics,
        VoxelIndex maxIndex)
    {
        Vector3d boundsMax = boundsMin + HexCoordinateUtility.AxialToWorldOffset(maxIndex, metrics);
        return new GridConfiguration(
            boundsMin,
            boundsMax,
            topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: metrics);
    }
}
