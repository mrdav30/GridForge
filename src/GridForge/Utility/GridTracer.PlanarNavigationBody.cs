//=======================================================================
// GridTracer.PlanarNavigationBody.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp;
using GridForge.Grids;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;

namespace GridForge.Utility;

/// <content>Traces a planar navigation body across selected grid layers using caller-owned buffers.</content>
public static partial class GridTracer
{
    /// <summary>Writes bounded native planar upright-capsule coverage for one immediate neighbor leg.</summary>
    /// <remarks>
    /// Eligible generations must be strictly configuration-ordered, with one selected layer per generation.
    /// The positive-radius capsule has an upright Forward axis of <paramref name="axisLength"/>;
    /// total height is axis length plus twice the radius. World Y selects layers, not gameplay height.
    /// Closed endpoint contact admits identity; only strict swept interior overlap claims other cells.
    /// Existing scratch/output capacities are hard ceilings. Candidate work counts admitted generation
    /// and address inspections, not every geometry operation. Per selected grid, candidate range math
    /// uses at most four 31-step forward-lattice bounds. With N retained candidates, union closure
    /// visits at most eight planar neighbors per member; sorting and lookup are O(N log N), with
    /// duplicate-alternative scans bounded by O(N squared). No world-registry scan or storage growth occurs.
    /// The world read lock precedes the committed-change lock for the whole bounded proof.
    /// </remarks>
    /// <param name="world">The explicit world owning every selected generation.</param>
    /// <param name="eligibleLayers">Exact generations and one selected layer each, in strict configuration order.</param>
    /// <param name="embeddingY">World Y contained by every selected layer.</param>
    /// <param name="source">Pinned source identity in an eligible generation/layer.</param>
    /// <param name="target">Pinned target identity on the same footprint or an immediate planar neighbor.</param>
    /// <param name="startCenter">Capsule center at the start of the planar sweep.</param>
    /// <param name="endCenter">Capsule center at the end of the planar sweep.</param>
    /// <param name="axisLength">Nonnegative upright core segment length; zero represents a circle.</param>
    /// <param name="radius">Strictly positive capsule radius.</param>
    /// <param name="results">Pre-sized caller-owned evidence storage, cleared before writing.</param>
    /// <param name="scratch">Pre-sized caller-owned temporary storage, cleared on return.</param>
    /// <param name="gridCandidateLimit">Maximum charged generation inspections.</param>
    /// <param name="addressCandidateLimit">Maximum charged address inspections.</param>
    /// <param name="outputLimit">Maximum complete required and dependency-evidence cells.</param>
    /// <param name="candidateWorkLimit">Maximum combined generation and address inspections.</param>
    /// <returns>The completion status, exact candidate counts, and coherent evidence stamp.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="results"/>, <paramref name="scratch"/> is null.</exception>
    /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="gridCandidateLimit"/>, <paramref name="addressCandidateLimit"/>, <paramref name="outputLimit"/> is negative.</exception>
    public static GridNavigationBodyTraceReport TracePlanarNavigationBodyInto(
        GridWorld world, ReadOnlySpan<GridPlanarLayer> eligibleLayers, Fixed64 embeddingY,
        WorldVoxelIndex source, WorldVoxelIndex target, Vector2d startCenter, Vector2d endCenter,
        Fixed64 axisLength, Fixed64 radius, SwiftList<GridNavigationBodyTraceCell> results,
        GridNavigationBodyTraceScratch scratch, int gridCandidateLimit, int addressCandidateLimit,
        int outputLimit, long candidateWorkLimit) =>
        TracePlanarNavigationBodyCore(world, eligibleLayers, embeddingY, source, target, startCenter, endCenter, axisLength, radius,
            results, scratch, gridCandidateLimit, addressCandidateLimit, outputLimit, candidateWorkLimit, selectByPriority: false);

    /// <summary>Proves a planar capsule sweep on the winning rectangular footprints at the given world Y.</summary>
    /// <remarks>Discovers resident grids including sparse holes and grids without a navigation map.
    /// The embedding plane must cut the interior of each contributing layer. A horizontal face or
    /// incompatible contributing footprint returns InvalidOrUnrepresentableGeometry. Layer heights may differ.
    /// Both endpoints must identify winning cells. Grid work counts broad-phase candidates. Discovery can
    /// inspect other resident bounds. Address, work, scratch and output limits remain hard ceilings.</remarks>
    /// <param name="world">The explicit world owning every selected generation.</param>
    /// <param name="embeddingY">World Y of the planar simulation.</param>
    /// <param name="source">Exact source identity on the winning footprint.</param>
    /// <param name="target">Exact winning target identity on the same footprint or an immediate planar neighbor.</param>
    /// <param name="startCenter">Capsule center at the start of the planar sweep.</param>
    /// <param name="endCenter">Capsule center at the end of the planar sweep.</param>
    /// <param name="axisLength">Nonnegative upright core segment length; zero represents a circle.</param>
    /// <param name="radius">Strictly positive capsule radius.</param>
    /// <param name="results">Pre-sized caller-owned evidence storage, cleared before writing.</param>
    /// <param name="scratch">Pre-sized caller-owned temporary storage, cleared on return.</param>
    /// <param name="gridCandidateLimit">Maximum charged generation inspections.</param>
    /// <param name="addressCandidateLimit">Maximum charged address inspections.</param>
    /// <param name="outputLimit">Maximum complete required and dependency-evidence cells.</param>
    /// <param name="candidateWorkLimit">Maximum combined generation and address inspections.</param>
    /// <returns>The completion status, exact candidate counts, and coherent evidence stamp.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="results"/>, <paramref name="scratch"/> is null.</exception>
    /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="gridCandidateLimit"/>, <paramref name="addressCandidateLimit"/>, <paramref name="outputLimit"/> is negative.</exception>
    public static GridNavigationBodyTraceReport TraceEffectivePlanarNavigationBodyInto(
        GridWorld world, Fixed64 embeddingY,
        WorldVoxelIndex source, WorldVoxelIndex target, Vector2d startCenter, Vector2d endCenter,
        Fixed64 axisLength, Fixed64 radius, SwiftList<GridNavigationBodyTraceCell> results,
        GridNavigationBodyTraceScratch scratch, int gridCandidateLimit, int addressCandidateLimit,
        int outputLimit, long candidateWorkLimit) =>
        TracePlanarNavigationBodyCore(world, default, embeddingY, source, target, startCenter, endCenter, axisLength, radius,
            results, scratch, gridCandidateLimit, addressCandidateLimit, outputLimit, candidateWorkLimit, selectByPriority: true);

    private static GridNavigationBodyTraceReport TracePlanarNavigationBodyCore(
        GridWorld world, ReadOnlySpan<GridPlanarLayer> eligibleLayers, Fixed64 embeddingY,
        WorldVoxelIndex source, WorldVoxelIndex target, Vector2d startCenter, Vector2d endCenter,
        Fixed64 axisLength, Fixed64 radius, SwiftList<GridNavigationBodyTraceCell> results,
        GridNavigationBodyTraceScratch scratch, int gridCandidateLimit, int addressCandidateLimit,
        int outputLimit, long candidateWorkLimit, bool selectByPriority)
    {
        ChronicleGuard.ThrowIfNull(results, nameof(results));
        ChronicleGuard.ThrowIfNull(scratch, nameof(scratch));
        ChronicleGuard.ThrowIfNegative(gridCandidateLimit, nameof(gridCandidateLimit));
        ChronicleGuard.ThrowIfNegative(addressCandidateLimit, nameof(addressCandidateLimit));
        ChronicleGuard.ThrowIfNegative(outputLimit, nameof(outputLimit));
        ChronicleGuard.ThrowIfArgumentOutOfRange(candidateWorkLimit < 0L,
            actualValue: null, paramName: nameof(candidateWorkLimit));
        results.Clear();
        scratch.Clear();
        GridNavigationBodyTraceStatus invalid = GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry;
        if (world == null || !world.IsActive || axisLength < Fixed64.Zero || radius <= Fixed64.Zero)
            return CreateNavigationBodyTraceReport(invalid, 0, 0, results, default);
        if (!TryCreatePlanarBodyBounds(startCenter, endCenter, axisLength, radius, out Vector2d queryMin, out Vector2d queryMax))
            return CreateNavigationBodyTraceReport(GridNavigationBodyTraceStatus.ArithmeticOverflow, 0, 0, results, default);

        int gridCount = 0;
        int addressCount = 0;
        int gridCeiling = Math.Min(gridCandidateLimit, scratch.CandidateGrids.Capacity);
        world.EnterReadLock();
        try
        {
            // Match sparse edits: world lifetime lock before the publication lock. No grid
            // obstacle/occupant locks or host callbacks occur inside this bounded proof.
            lock (world.ChangeSyncRoot)
            {
                VoxelGrid? sourceGrid = null;
                VoxelGrid? targetGrid = null;
                int layerCount = eligibleLayers.Length;
                if (selectByPriority)
                {
                    (Vector3d min, Vector3d max) = GridPlane2d.ToWorldBounds(queryMin, queryMax, embeddingY);
                    if (!TryExpandNavigationBodyBounds(min, max, world.MaxTopologyCellEdge, out min, out max))
                        return FailNavigationBodyTrace(results, GridNavigationBodyTraceStatus.ArithmeticOverflow, 0, 0, default);
                    int limit = (int)Math.Min(gridCeiling, candidateWorkLimit);
                    if (!world.CollectGridCandidates(min, max, scratch.CandidateGrids, limit))
                        return FailNavigationBodyTrace(results, candidateWorkLimit < gridCeiling
                            ? GridNavigationBodyTraceStatus.CandidateWorkLimitExceeded : GridNavigationBodyTraceStatus.GridCandidateLimitExceeded,
                            scratch.CandidateGrids.Count, 0, default);
                    layerCount = scratch.CandidateGrids.Count;
                }

                for (int i = 0; i < layerCount; i++)
                {
                    if (gridCount >= gridCeiling || gridCount >= candidateWorkLimit)
                        return FailNavigationBodyTrace(results, candidateWorkLimit < gridCeiling
                            ? GridNavigationBodyTraceStatus.CandidateWorkLimitExceeded : GridNavigationBodyTraceStatus.GridCandidateLimitExceeded,
                            gridCount, addressCount, default);
                    gridCount++;
                    VoxelGrid? grid;
                    int layer;
                    if (selectByPriority)
                    {
                        grid = world.ActiveGrids[scratch.CandidateGrids[i]];
                        layer = ClosestEmbeddingLayer(grid, embeddingY);
                    }
                    else
                    {
                        GridPlanarLayer selected = eligibleLayers[i];
                        GridCoveredAddressGeneration generation = selected.Generation;
                        layer = selected.LayerIndex;
                        if ((i > 0 && eligibleLayers[i - 1].Generation.CompareTo(generation) >= 0)
                            || !world.TryGetGrid(generation.GridIndex, out grid)
                            || grid!.SpawnToken != generation.GridSpawnToken
                            || grid.LastChangeSequence != generation.GridLastChangeSequence
                            || grid.Configuration.ToGridKey() != generation.ConfigurationKey
                            || layer >= grid.Height
                            || !GridCellGeometry.TryCreatePrism(grid.Configuration.TopologyKind, grid.Configuration.TopologyMetrics,
                                grid.GetWorldPosition(new VoxelIndex(0, layer, 0)), default, out GridCellPrism layerPrism)
                            || embeddingY < layerPrism.VerticalMin || embeddingY > layerPrism.VerticalMax)
                            return FailNavigationBodyTrace(results, invalid, gridCount, addressCount, default);
                        scratch.CandidateGrids.Add(grid.GridIndex);
                    }
                    if (MatchesPlanarEndpoint(world, grid, layer, source))
                        sourceGrid = grid;
                    if (MatchesPlanarEndpoint(world, grid, layer, target))
                        targetGrid = grid;
                }
                if (sourceGrid == null || targetGrid == null
                    || !TryCreatePlanarProofPrism(sourceGrid.Topology, sourceGrid.GetWorldPosition(source.VoxelIndex), out GridCellPrism sourcePrism)
                    || !TryCreatePlanarProofPrism(targetGrid.Topology, targetGrid.GetWorldPosition(target.VoxelIndex), out GridCellPrism targetPrism)
                    || !HasClosedPlanarBodyContact(sourcePrism, startCenter, axisLength, radius)
                    || !HasClosedPlanarBodyContact(targetPrism, endCenter, axisLength, radius))
                    return FailNavigationBodyTrace(results, invalid, gridCount, addressCount, default);

                Span<GridCellPrism> closure = stackalloc GridCellPrism[4];
                int closureCount = GetPlanarNavigationClosure(sourceGrid.Topology, sourcePrism, targetPrism, closure);
                if (closureCount == 0)
                    return FailNavigationBodyTrace(results, invalid, gridCount, addressCount, default);

                GridNavigationBodyTraceStatus candidates = CollectPlanarBodyAddresses(world, eligibleLayers, embeddingY, selectByPriority,
                    sourceGrid, sourcePrism, targetPrism, startCenter, endCenter, axisLength, radius, queryMin, queryMax,
                    closure[..closureCount], scratch, addressCandidateLimit, candidateWorkLimit - gridCount, out addressCount);
                if (candidates != GridNavigationBodyTraceStatus.Complete)
                    return FailNavigationBodyTrace(results, candidates, gridCount, addressCount, default);

                scratch.AddressCandidates.SortInPlace(default(GridNavigationBodyTraceCandidateComparer));
                if (!TryResolveNavigationBodyEndpoints(scratch.AddressCandidates, source, target, selectByPriority,
                        out int sourceCandidate, out int targetCandidate))
                    return FailNavigationBodyTrace(results, invalid, gridCount, addressCount, default);
                GridCoveredAddressRunStamp stamp = SnapshotNavigationBodyCandidates(world, scratch.AddressCandidates);
                GridNavigationBodyTraceStatus unionStatus = ClosePlanarBodyUnion(sourceGrid, sourceCandidate, targetCandidate,
                    startCenter, endCenter, axisLength, radius, queryMin, queryMax, scratch);
                if (unionStatus != GridNavigationBodyTraceStatus.Complete)
                    return FailNavigationBodyTrace(results, unionStatus, gridCount, addressCount, default);
                return WriteNavigationBodyEvidence(world, sourceGrid, source.VoxelIndex, targetGrid, target.VoxelIndex,
                    results, scratch, selectByPriority, Math.Min(outputLimit, results.Capacity), addressCount, stamp);
            }
        }
        finally
        {
            scratch.Clear();
            world.ExitReadLock();
        }
    }

    private static GridNavigationBodyTraceStatus CollectPlanarBodyAddresses(GridWorld world,
        ReadOnlySpan<GridPlanarLayer> eligibleLayers, Fixed64 embeddingY, bool selectByPriority, VoxelGrid sourceGrid,
        in GridCellPrism sourcePrism, in GridCellPrism targetPrism, Vector2d startCenter, Vector2d endCenter,
        Fixed64 axisLength, Fixed64 radius, Vector2d queryMin, Vector2d queryMax, ReadOnlySpan<GridCellPrism> closure,
        GridNavigationBodyTraceScratch scratch, int addressCandidateLimit, long remainingWork, out int addressCount)
    {
        addressCount = 0;
        for (int i = 0; i < scratch.CandidateGrids.Count; i++)
        {
            VoxelGrid grid = world.ActiveGrids[scratch.CandidateGrids[i]];
            int layer = selectByPriority ? ClosestEmbeddingLayer(grid, embeddingY) : eligibleLayers[i].LayerIndex;
            bool compatible = true;
            if (selectByPriority)
            {
                Fixed64 centerY = grid.GetWorldPosition(new VoxelIndex(0, layer, 0)).Y;
                Fixed64 distance = FixedMath.Max(centerY, embeddingY) - FixedMath.Min(centerY, embeddingY);
                // Compare to the complementary distance to avoid rounding an odd raw half-height.
                Fixed64 complement = grid.Topology.Metrics.LayerHeight - distance;
                if (distance > complement)
                    continue;
                compatible = distance < complement && grid.Topology.Kind == GridTopologyKind.RectangularPrism
                    && grid.Topology.Metrics.CellWidth == sourceGrid.Topology.Metrics.CellWidth
                    && grid.Topology.Metrics.CellLength == sourceGrid.Topology.Metrics.CellLength;
            }
            if (!TryExpandPlanarCandidateBounds(grid, queryMin, queryMax, out Vector2d candidateMin, out Vector2d candidateMax))
                return GridNavigationBodyTraceStatus.ArithmeticOverflow;
            if (!TryGetPlanarCandidateRange(grid, candidateMin, candidateMax, out VoxelIndex minimum, out VoxelIndex maximum))
                continue;
            for (int x = minimum.x; x <= maximum.x; x++)
            {
                for (int z = minimum.z; z <= maximum.z; z++)
                {
                    if (addressCount >= addressCandidateLimit || addressCount >= remainingWork)
                        return remainingWork < addressCandidateLimit
                            ? GridNavigationBodyTraceStatus.CandidateWorkLimitExceeded : GridNavigationBodyTraceStatus.AddressLimitExceeded;
                    addressCount++;
                    VoxelIndex index = new VoxelIndex(x, layer, z);
                    if (!TryCreatePlanarProofPrism(grid.Topology, grid.GetWorldPosition(index), out GridCellPrism prism))
                        return GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry;
                    bool overlaps = HasStrictPlanarBodyOverlap(prism, startCenter, endCenter, axisLength, radius, queryMin, queryMax);
                    bool isClosure = IsNavigationClosurePrism(prism, closure, closure.Length);
                    if (!compatible && (overlaps || isClosure
                        || MasksPlanarEndpoint(prism, sourcePrism, startCenter, axisLength, radius)
                        || MasksPlanarEndpoint(prism, targetPrism, endCenter, axisLength, radius)))
                        return GridNavigationBodyTraceStatus.InvalidOrUnrepresentableGeometry;
                    if (!overlaps && !isClosure)
                        continue;
                    if (scratch.AddressCandidates.Count == scratch.AddressCandidates.Capacity)
                        return GridNavigationBodyTraceStatus.AddressLimitExceeded;
                    scratch.AddressCandidates.Add(new GridNavigationBodyTraceCandidate(grid, index, prism, overlaps, isClosure));
                }
            }
        }
        return GridNavigationBodyTraceStatus.Complete;
    }

    private static bool MasksPlanarEndpoint(in GridCellPrism candidate, in GridCellPrism endpoint,
        Vector2d center, Fixed64 axisLength, Fixed64 radius) =>
        HasClosedPlanarBodyContact(candidate, center, axisLength, radius)
        && GridCellGeometry.HaveOverlappingPrismInteriors(candidate, endpoint);

    private static int ClosestEmbeddingLayer(VoxelGrid grid, Fixed64 embeddingY) =>
        GridLatticeAxis.ClosestIndex(embeddingY - grid.BoundsMin.Y, grid.Topology.Metrics.LayerHeight, grid.Height);
}
