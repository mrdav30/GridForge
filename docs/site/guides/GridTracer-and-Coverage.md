# GridTracer and Coverage

`GridTracer` is the utility layer that translates world-space shapes into
grid-space coverage.

Several higher-level systems depend on the same answer:

"Which cells does this world-space region touch in this world?"

Ordinary sampled lines and voxel bounds resolve priority. A missing sparse cell
on the winning grid masks lower cells. Grouped results identify the actual owner
of each returned voxel. `GridTracer.Resident` searches every loaded grid that
matches the line or bounds, including grids hidden by an overlay. A sparse hole
has no physical voxel to return. Use this scope for blocker previews and
independent physics partitions. `GetCoveredScanCells` always returns coarse
resident buckets.
[Named grids and overlap](World-Changes-and-Composition.md#named-grids-and-overlap)

## The Core Outputs

`GridTracer` exposes world-scoped entry points such as:

- `TraceLine(GridWorld world, Vector3d start, Vector3d end, ...)`
- `TraceLine(GridWorld world, Vector2d start, Vector2d end, ..., layerY: ...)`
- `GetCoveredVoxels(GridWorld world, Vector3d boundsMin, Vector3d boundsMax, ...)`
- `GetCoveredVoxels(GridWorld world, Vector2d boundsMin, Vector2d boundsMax, layerY: ...)`
- `GetCoveredVoxelsInto(...)` for caller-owned flat voxel result storage
- `GridTracer.Resident.GetSegmentCandidatesInto(...)` for resident cell bounds
  touched by a closed segment
- `GetCoveredScanCells(GridWorld world, Vector3d boundsMin, Vector3d boundsMax, ...)`
- `GetCoveredScanCells(GridWorld world, Vector2d boundsMin, Vector2d boundsMax, layerY: ...)`
- `GetCoveredScanCellsInto(...)` for caller-owned scan-cell result storage
- `TraceNavigationBodyInto(...)` for bounded swept upright-body prism unions
  with reusable storage
- `TraceIntervalsInto(...)` for bounded canonical segment intervals, including
  missing addresses
- `TryTraceRectangularSlabsInto(...)` for observing complete X slabs of a
  qualified original segment

Sampled line queries throw `OverflowException` when the rectangular step count
reaches the fixed-point limit. This can happen with extreme padding. Discard
caller-owned output from the failed query, which can contain a prefix.

## Find candidates along a segment

Use
`GridTracer.Resident.GetSegmentCandidatesInto(world, start, end, results, scratch)`
to find physical voxels for a ray or another segment query. For example, two
unit cells centered at Z = 0 and Z = 1 share a face at Z = ½. A segment along
that face returns both voxels, even if they belong to separate grids. If one
side is a sparse hole, only the resident side can contribute. Hidden resident
layers participate too.

Both endpoints are included. Equal endpoints query a point, and endpoints can
span the full `Fixed64` range. Rectangular cells use their closed bounds with
half-cell extents rounded outward to the scalar lattice. Hex cells use a box
extending one radius from the center along X and Z and half a layer along Y. Its
corners can be outside the hexagon. Test the returned candidates against the
geometry your application cares about.

Each call clears the caller's result list and returns each matching voxel once.
A null or inactive world yields an empty list. Reuse a `GridTraceScratch` and a
result list across calls. Traversal order can change with storage and segment
direction. For nearest-hit or ordered-hit queries, compute and compare the
actual hit distances.

## Bounded exact queries

Choose the query contract before interpreting sparse holes or partial output:

| Need                                                                           | Guide                                                         |
| ------------------------------------------------------------------------------ | ------------------------------------------------------------- |
| Canonical segment intervals, missing addresses, or completed rectangular slabs | [Segment intervals and slabs](Segment-Intervals-and-Slabs.md) |
| Swept 3D body or explicit-layer native planar body coverage                    | [Navigation body coverage](Navigation-Body-Coverage.md)       |
| Physical voxel and scan-cell enumeration                                       | Continue with the coverage pipeline below                     |

## The Common Coverage Pipeline

```mermaid
flowchart LR
    Input[World-space input] --> Candidates[Candidate grids in GridWorld]
    Candidates -->|Ordinary lines and voxel bounds| Composition[Check supported overlap]
    Composition --> Visible[Emit physical voxels on winning cells]
    Candidates -->|Resident lines and bounds| Resident[Emit physical voxels per grid]
    Candidates -->|Scan-cell bounds| Buckets[Emit resident scan cells]
    Visible --> Results[Grouped or caller-owned results]
    Resident --> Results
    Buckets --> Results
```

## Topology-Aware Coverage

`GridTracer` keeps the public workflow topology-neutral: callers pass a
`GridWorld` plus world-space input and receive grouped grid/voxel or scan-cell
results.

On rectangular grids, bounds coverage rounds the lower endpoint down and
the upper endpoint up to lattice centers before clipping to the grid.
A query just outside the grid can therefore include the outermost row.
Dense ranges visit X, then Y, then Z, with Z changing fastest. Copying a
contiguous row preserves that order. Sparse grids retain their configured
block traversal.

For one known dense rectangular grid, use
`GridTracer.Resident.TryGetDenseVoxelRange` to get the same inclusive local
index bounds without collecting the voxels. The query uses only the supplied
grid, even if a higher-priority grid overlaps it. An empty range or a null,
inactive, sparse or hex grid returns false with both indices set to default.
Use `GridTracer.Resident.GetCoveredVoxelsInto` when you need every resident
grid, configured sparse voxels or the individual voxel objects.

Hex-prism grids use axial coordinates in the XZ plane. Hex line tracing snaps endpoints
through the grid topology, interpolates in axial/cube space, and rounds
deterministically to `VoxelIndex(q, layer, r)`.

Ordinary and resident voxel bounds queries expand X and Z by the hex radius
and include centers on either edge. They clip Y to the center span before
rounding outward to layers. This is a conservative cell test. A box corner
can lie outside the hexagon.

Unmetered queries select a contiguous R interval for each Q and reuse it
across layers. The staggered axis counts half columns (`2q + r` for pointy
tops and `q + 2r` for flat tops). Exact ties follow the same nearest-even
rounding as center placement relative to the first center. Both storage
kinds emit Q, then layer, then R. Scan cells and metered address queries
retain the padded corner projection and their existing traversal rules.

For one dense hex grid, `GridTracer.Resident.TryGetDenseHexCoverage` gives
the same local intervals without collecting voxel objects. Pass an optional
`centerBounds` to keep only centers inside a second inclusive world-space
box. This filter applies **after** radius expansion and layer rounding.
For example, to count covered addresses without walking every layer or R
coordinate, supply a grid and two world-space corners.

```csharp
int count = 0;
if (GridTracer.Resident.TryGetDenseHexCoverage(grid, min, max, out var coverage))
{
    int layers = coverage.LastLayer - coverage.FirstLayer + 1;
    for (int q = coverage.FirstQ; q <= coverage.LastQ; q++)
    {
        if (coverage.TryGetRow(q, out int firstR, out int lastR))
            count += layers * (lastR - firstR + 1);
    }
}
```

Check each row. A narrow center filter can skip alternating Q values on
a flat-top grid. Use `coverage.Contains(index)` for a single local address.
Keep the grid generation with any retained result. The range alone cannot
distinguish a replacement grid. Empty coverage and null, inactive, sparse
or rectangular grids return false and an empty range.

The shared axial inverse uses the same quantized width and row step as forward
center projection. Its remaining center-rounding error is bounded independently
of the address, so the existing one-address range padding is conservative for
representable unsaturated coordinates, including small raw radii. Native planar
body tracing retains its bounded forward-coordinate searches. See
[hex rounding and range limits](Determinism-Snapping-and-Pooling.md#hex-projection-and-rounding).

Candidate discovery is adaptive. Local queries use the world's internal spatial
index, while queries whose coordinate volume is more expensive than the loaded
world scan active grids and filter exact bounds. Candidates are sorted by
recyclable grid slot before topology traversal, so the selected discovery path
does not change observable ordering. Grid discovery therefore stays bounded
even when a sparse grid or query spans a large world-space range.

The result is intentionally practical for blockers and scans: coverage may
include every hex cell touched by a world-space region without asking callers to
branch on `GridTopologyKind`.

## 2D XZ Projection

The `Vector2d` overloads are convenience APIs over the same 3D world model:

- `Vector2d.X` maps to world X
- `Vector2d.Y` maps to world Z
- `layerY` maps to world Y and defaults to `0`

`TraceLine(Vector2d, Vector2d, ...)` accepts positional `padding` followed by
`includeEnd`. Supply `layerY` by name when using the 2D trace overload with
nonzero layers.

```csharp
Vector2d start = new Vector2d(-2, -2);
Vector2d end = new Vector2d(2, 2);

foreach (GridVoxelSet covered in GridTracer.TraceLine(world, start, end, layerY: Fixed64.Zero))
{
    foreach (Voxel voxel in covered.Voxels)
        Console.WriteLine(voxel.WorldPosition);
}
```

## Why Coverage Is Grouped By Grid

Coverage often crosses more than one grid. Returning grouped results preserves
that reality.

`GridVoxelSet` keeps:

- the `VoxelGrid` that owns the covered cells
- the list of covered voxels for that grid

Allocation-sensitive callers can use `GetCoveredVoxelsInto(...)` instead. It
clears and fills a caller-owned `SwiftList<Voxel>` with the same covered voxels
as the grouped enumerable path. Pass a reusable `GridTraceScratch` for the
candidate grids and any temporary storage needed to resolve overlapping
layers. A bounds query visits one range per candidate grid. Voxels in
different resident layers remain distinct even at the same world position.
Sampled lines still use scratch storage to suppress repeated visits.

Use `voxel.GridIndex` to find the owning grid while the result is current.
For longer lifetimes, copy `voxel.WorldIndex` and revalidate it through the
owning world because grid slots can be reused.

`GridWorld.CollectCoveredVoxelsBounded(...)` collects physical voxels into a
fixed span without waiting on world publication. It supports dense and sparse
rectangular, pointy-top hex, and flat-top hex grids. It charges one unit per
live grid in normalized configuration order, including fixed range setup, and
one per voxel address. Sparse addresses also reserve the maximum binary-search
comparisons based on the live voxel count of the storage block. Vacant blocks
need only the address inspection. Removed slots and recycled slot IDs have no
effect on that order or charge.

Hex coverage uses the same X/Z center bounds as conventional voxel coverage.
Planar mode also applies the grid's planar cell-edge padding at the supplied Y
layer. One additional unit per written reference reserves clearing it.
Insufficient work or a full span makes the result incomplete. Discard the
incomplete results and clear the written prefix.

Use `Voxel.TryGetPartitionBounded<T>(...)` to resolve a typed partition with an
inspection allowance and a non-waiting lock. The lookup reserves one unit for
the requested type and one per other attached partition, including overflow
entries. A missing requested type and an attached requested type cost the same
with the same other payloads. An exhausted lookup charges the supplied
allowance. Keep voxel and partition references within a serialized world phase.
`CheckBoundedVoxelSnapshot(...)` checks the collected sequence without waiting.

For a [scan-cell attachment](Occupants-and-Partitions.md#attach-a-scan-cell-partition),
pass the saved `WorldScanCellIndex` first to `ScanCell.TryGetPartitionBounded<T>`.
The same inspection charges and optional exclusions apply. A busy provider
returns `WorldNotReady` and a retired identity returns `Stale`. Both cost
zero. Only `Completed` with a null result establishes absence. These charges
cover typed lookup alone. They do not bound tracing the region or visiting
members of a payload.

If the caller owns independent partition caches, use
`Voxel.TryGetPartitionBounded<T, TFirstExcluded, TSecondExcluded>(...)` to
exclude up to two exact cache types from the allowance. Each excluded type can
add at most one fixed inspection. The requested type and all other attached
payloads keep their usual discovery charges. This allows equivalent queries to
reuse the same allowance regardless of which of those caches are attached.

## Traversal Padding And Duplicate Suppression

Consumers that build their own GridForge-backed broad phases can use
`GridTraversal` and `GridTraversalState` for duplicate-safe voxel traversal.
`GridTraversal.TryGetUniquePartition(...)` suppresses repeated voxel visits by
exact `WorldVoxelIndex` before resolving a typed partition. Callers provide a
reusable `SwiftHashSet<WorldVoxelIndex>`; clear it between independent
traversals. Object hash codes are never treated as unique voxel identities. The
world token and grid generation inside `WorldVoxelIndex` make it exact for the
current runtime, but the value is not a serialized or durable content ID.

`GridTraversalState` caches the selected topology edge per grid while walking
voxels. Use `GridTraversalPaddingMode.MaxCellEdge` for full 3D padding and
`GridTraversalPaddingMode.PlanarMaxCellEdge` for X/Z-plane systems that should
not inherit vertical layer height. `GridTopologyMetricUtility` exposes the same
3D, planar, and representative cell-edge measurements for callers that only need
the metrics.

## How Blockers Use Coverage

`Blocker`, `BoundsBlocker`, and `AreaBlocker` delegate region-to-voxel logic to
the tracer. Use `BoundsBlocker` for 3D `FixedBoundBox` regions and `AreaBlocker`
for `FixedBoundArea` footprints locked to one world Y layer.

```text
blocker bounds or area
  -> GridTracer.GetCoveredVoxels(world, ...)
  -> per-grid covered voxel sets
  -> obstacle mutation on each covered voxel
```

## Sparse Coverage

Sparse grids use their bounds as an address space, but coverage results only
include configured physical voxels.

That means:

- `GetCoveredVoxels(...)` skips missing sparse voxels instead of materializing
  them.
- `GetCoveredScanCells(...)` visits existing scan cells independently of
  [sparse block size](Sparse-Grid-Storage.md#choose-a-sparse-block-size).
- Rectangular voxel bounds skip absent blocks by storage key and visit
  configured voxels in index order within each block. Unmetered hex
  bounds seek the next configured row in the ordered voxel list and read
  only the requested R interval. A custom result list can run code during
  `Add`, so hex tracing checks each selected address against live storage
  and stops visiting the grid if it is removed or replaced.

This behavior is the same for 3D coverage and layer-locked `Vector2d` coverage.

## Result Lifetime And Pooling

This is one of the most important practical details:

- `GridVoxelSet.Voxels` is backed by pooled storage
- the tracer releases those pooled lists when the enumeration is disposed or
  completes
- `GetCoveredVoxelsInto(...)` writes directly to caller-owned storage
- `GridTraceScratch` can be reused across calls but should not be shared between
  concurrent queries
- `GridCoveredAddressCursor.RetainedBytes` reports deterministic logical
  retention for admission budgets, including its configured generation capacity

Callers should treat grouped voxel lists as transient and consume them
immediately inside the enumeration.
