# Scan Cells and Query Flow

This page covers the scan side of GridForge: why scan cells exist, how occupants
are indexed into them, and how query APIs use that structure to avoid expensive
whole-grid scans.

If voxels are the primary cell model, scan cells are the query acceleration
overlay built on top of that model.

## Choose a radius scan

| If you need to…                                                 | Call                                                                               |
| --------------------------------------------------------------- | ---------------------------------------------------------------------------------- |
| Enumerate nearby occupants on visible voxels                    | `GridScanManager.ScanRadius(world, center, radius)`                                |
| Fill a list you already own                                     | `GridScanManager.ScanRadiusInto(world, center, radius, results)`                   |
| Reuse both a list and query scratch every tick                  | `GridScanManager.ScanRadiusInto(world, center, radius, results, scratch)`          |
| Find independent agents even when an overlay hides their voxels | `GridScanManager.Resident.ScanRadiusInto(world, center, radius, results, scratch)` |

Pass a `Vector3d` center for a sphere or a `Vector2d` center and `layerY` for an
XZ circle on a world Y layer. To restrict the occupant type, use `ScanRadius<T>`
or pass a `SwiftList<T>` to an `Into` method. Optional occupant and group
predicates work in both scopes.

The ordinary scan checks the visibility of the registered voxel before invoking
host predicates. A resident scan includes matching registrations from every
loaded grid, even when a higher-priority sparse hole masks the lower voxel. Both
scopes preserve distinct registrations of the same occupant.
[Named grids and overlap](World-Changes-and-Composition.md#named-grids-and-overlap)

### Match a registration you already own

For a simulation that tracks its own tickets, pass a
`SwiftList<OccupantHit<T>>` and a `GridScanScratch` to
`GridScanManager.Resident.ScanRadiusHitsInto`. The same sphere and XZ
overloads return one hit per registration in resident scan order.
Read `hit.Occupant` and `hit.DistanceSquared` to rank candidates.
Use `hit.Matches(ticket)` to identify the particular registration that
produced a hit. A second registration of that body has its own ticket.

Keep poses and registrations stable while processing the results.
The occupant is a live reference. Distance and identity describe the
scan, so a saved hit can still match a ticket after removal. For a
current check, use `GridScanManager.TryGetVoxelOccupant` with the world,
registered address and ticket. Reuse both buffers on the next scan.

## Why Scan Cells Exist

A pure voxel-by-voxel occupant scan does not scale well. Many queries only need
to inspect regions that might contain occupants at all.

Scan cells solve that by grouping voxels into larger buckets:

- each axis counts local voxel addresses
- one scan cell represents a region of neighboring topology-local voxels
- occupants are indexed into the scan cell that contains their voxel
- the active set tracks scan cells with occupants

This lets many queries start with "which scan cells matter?" instead of "which
voxels exist?"

## Choose scan dimensions

For a building with three voxel layers per floor, group eight addresses
horizontally and three vertically. A group starting at local layer 0
ends at layer 2. Layer 3 starts the next group.

```csharp
var building = new GridConfiguration(
    Vector3d.Zero, new Vector3d(17, 6, 9),
    layout: new GridLayout(new GridDimensions(8, 3, 8)));
```

These bounds give 18 × 7 × 10 unit voxels. The last group contains
2 × 1 × 2 voxels. Unequal world-space voxel edges change the physical
span of a group. Hex grids count axial Q, layer and axial R respectively.

A default `GridLayout` uses dense storage and groups eight addresses
per axis. Use `new GridDimensions(4)` for four on every axis. Choosing
a different scan size leaves the [sparse block edge](Sparse-Grid-Storage.md#choose-a-sparse-block-size)
unchanged. It defaults to eight for sparse grids.

All three counts must be positive. Both storage kinds accept scan
dimensions. Only sparse grids accept a block override. Each map can
have up to 2²⁹ possible keys, including unmaterialized groups.

Read `grid.Dimensions` for the full grid and `grid.ScanCellDimensions`
for one group. Both expose `X`, `Y` and `Z` as local address counts.
Use `grid.SnapToScanCell(position)` for an in-grid position or
`grid.GetScanCellKey(position)` to return −1 outside the grid.
A sparse hole can share a group with a physical voxel. Looking up a
scan cell by voxel index requires a voxel there. Looking it up by
position checks whether the group exists.

Use `grid.TryGetScanCellRange(key, out var min, out var max)` to clip
work to one group. Both local voxel addresses are inclusive. The last
group in the building above spans (16, 6, 8) through (17, 6, 9).
This calculation also succeeds for empty groups on sparse grids.
Check physical residency separately before treating an address as present.

Changing scan dimensions can change visit order. Configure the same
dimensions on every lockstep peer. Physical voxel coverage and its work
budget stay the same when the storage settings are unchanged.

## How The Overlay Is Built

Each `VoxelGrid` prepares scan-cell storage at initialization time.

The grid derives:

- scan-cell width
- scan-cell height
- scan-cell length
- a linear `CellKey` for each scan cell

Dense grids create overlay cells for the whole grid address space. Sparse grids
create each scan cell with its first configured voxel. Every physical voxel
stores its `ScanCellKey`, which makes later occupant registration and scan
retrieval straightforward.

## What A `ScanCell` Stores

`ScanCell` keeps exact lookup and scan order separate.

| Member              | Purpose                                                                  |
| ------------------- | ------------------------------------------------------------------------ |
| `GridIndex`         | Recyclable world-local slot of the owning grid                           |
| `CellKey`           | Grid-local scan-cell value                                               |
| `CellOccupantCount` | How many occupants are currently indexed here                            |
| `_bucketIndices`    | Maps a grid-local voxel index to its position in the list                |
| `_voxelOccupants`   | Packed list of occupied voxels and their occupant buckets                |

### Occupant traversal order

For the same grid layout and ordered mutations, equivalent worlds visit
registrations in the same order. Within each scan cell, ordinary and
resident radius scans, their predicates and whole-cell queries follow
the same rules for eligible entries.

1. The first registration in a voxel appends a bucket. Emptying a bucket
   moves the last bucket into the gap. For example, removing A from
   A/B/C and filling A again gives C/B/A.
2. Within a voxel, entries follow ascending slot order. A new registration
   can reuse a hole while neighbors remain. An emptied bucket starts fresh
   on reuse. Moving a whole bucket leaves its occupants' tickets intact.

Cells in one grid share the world and grid generations. A cell also records
its own materialization for [typed partitions](Occupants-and-Partitions.md#attach-a-scan-cell-partition).
The active set only tracks occupancy. Use `GridTracer.GetCoveredScanCellsInto`
to find regions with static or retained payloads even when nobody occupies them.
Exact lookup verifies the full address before using local coordinates.
If different command histories must produce the same winner, break ties
with a stable host key. Recreating only the final membership set can change
which occupant appears first.

### Current retrieval scope

`GridScanManager.GetOccupants`, `GetVoxelOccupantsByType<T>`, and
`GetConditionalOccupants` select only the requested voxel's registration bucket.
Their position, local-address, world-identity, and direct-voxel overloads share
that scope. Typed and predicate queries inspect only that bucket; neighboring
voxels in the same scan cell do not contribute results or predicate calls.
Selection uses the registered `WorldVoxelIndex`, independently of an occupant's
current `Position`. Changing that position does not move its registration;
remove and re-register it when changing its occupied voxel.

`ScanCell.GetOccupants` and `ScanCell.GetConditionalOccupants` intentionally
query the entire scan cell. `ScanCell.GetOccupantsFor` and ticket-based lookup
select the exact voxel bucket, including its world and grid generations.

For voxel-specific queries, the bucket is selected at the query call; entries
and predicates are enumerated lazily in bucket slot order. The
returned sequence is a borrowed view: finish enumeration before any occupancy
mutation, grid reset, or reuse, including between creating the sequence and
starting enumeration. Copy results into caller-owned storage if they must be
retained.

Radius scans apply a squared-distance filter, including the radius boundary.
Planar scans select a Y layer and compare world X/Z distances. Supply a
nonnegative radius and representable arithmetic; negative radii are not rejected
and currently undergo squared-distance filtering after signed broad-phase bounds
are formed. Results are not distance-sorted or globally deduplicated across an
occupant's registrations. Caller-owned `Into` lists are cleared before filling;
predicate exceptions propagate and leave already-appended matches in the list.
Finish live enumeration before changing occupancy.

## The Occupant Registration Flow

When an occupant is added through `GridOccupantManager`, the flow looks like
this:

```text
occupant position or voxel target
  -> resolve target voxel
  -> resolve target scan cell
  -> add occupant into scan-cell bucket keyed by WorldVoxelIndex
  -> store occupant ticket
  -> increment voxel occupant count
  -> ensure the grid marks that scan cell as active
  -> publish occupant-added notifications
```

The `OccupantTicket` returned by the scan-cell bucket combines its O(1) slot
with a process-wide registration generation. This enables targeted retrieval
without rescanning the bucket while preventing a removed ticket from aliasing a
later occupant that reuses the slot.

Both components are runtime handles: `Slot` is recyclable, and `Generation` is
transient process safety data rather than serialized identity or an
authoritative ordering input.

## Active Scan Cells

`VoxelGrid.ActiveScanCells` is the summary structure that tells the grid which
scan cells currently matter.

This has two architectural benefits:

- the grid can quickly tell whether it is occupied at all
- later query flows can focus on scan cells with occupants instead of empty ones

When the last occupant leaves a scan cell, that scan cell is removed from the
active set. When the grid no longer has any active scan cells, the active-set
collection itself is released.

## Query Flow For Radius Scans

`GridScanManager.ScanRadius(...)` is the clearest example of the scan
architecture in action.

At a high level it does this:

1. derive a bounding box from center and radius
2. use `GridTracer.GetCoveredScanCells(...)` to find candidate scan cells
3. skip scan cells that are not occupied
4. enumerate occupants from the remaining scan cells
5. apply optional occupant and group filters
6. apply the final squared-distance check

`Vector2d` scan overloads use the same overlay, but they are layer-locked XZ
circle queries:

- `Vector2d.X` maps to world X
- `Vector2d.Y` maps to world Z
- `layerY` maps to world Y and defaults to `0`
- candidate bounds expand on X and Z only
- occupants from other resolved Y voxel layers are rejected before XZ distance
  checks

That means `ScanRadius(world, new Vector2d(...), radius, layerY: ...)` can
intentionally differ from a 3D sphere scan when an occupant is vertically close
but not on the selected layer.

So the query gets cheaper in layers:

- coarse world-space region
- candidate scan cells
- only occupied scan cells
- optional filters
- exact distance

Sparse scans visit cells with at least one configured voxel. A cell can
span several [storage blocks](Sparse-Grid-Storage.md#choose-a-sparse-block-size)
and a block can contain voxels from several scan cells.

For hex-prism grids, candidate scan cells are found through topology-aware hex
coverage. The broad phase uses axial candidate ranges, and the final scan still
applies the same exact fixed-point distance check to occupant positions. Callers
use the same `GridScanManager` entry points regardless of whether a candidate
grid is rectangular or hex.

## Query Types Built On The Overlay

`GridScanManager` exposes several flavors of occupant retrieval:

| Query Shape                            | Example                           |
| -------------------------------------- | --------------------------------- |
| Radius scan                            | `ScanRadius(...)`                 |
| Type-filtered radius scan              | `ScanRadius<T>(...)`              |
| Occupants at one voxel                 | `GetOccupants(...)`               |
| Type-filtered occupants at one voxel   | `GetVoxelOccupantsByType<T>(...)` |
| Predicate-based occupants at one voxel | `GetConditionalOccupants(...)`    |
| Ticket-based occupant lookup           | `TryGetVoxelOccupant(...)`        |

These all build on the same underlying relationship:

voxel -> scan cell -> occupant bucket -> optional filters

## Group Filtering

The scan system has a dedicated concept for occupant groups through
`OccupantGroupId`.

Architecturally, this means grouping is not an afterthought layered on top of
the results. It is part of the occupant contract itself and can be used directly
during scan-cell enumeration.

Good uses for group filtering:

- factions or teams
- sensor channels
- unit categories
- domain-specific query partitions

## Ticket-Based Retrieval

When an occupant is stored in a scan-cell bucket, it receives a ticket. That
ticket, combined with `WorldVoxelIndex`, can later be used to retrieve the exact
occupant directly.

Lookup and removal first perform `TryGetValue(ticket.Slot, ...)`, then require
the stored generation to equal `ticket.Generation`. Exact lookup and bucket
removal take expected constant time. Releasing the last registration also
clears the bucket up to its peak occupancy, at most 255 slots. Stale or
default tickets fail without mutating the live entry.
The generation domain is process-wide, so tickets cannot alias across worlds and
are not reset when a world is reset without deactivation.

GridForge tracks that relationship internally:

- it remembers the voxel identity
- it remembers the ticket used inside the scan-cell bucket

That design makes removal and exact lookup much cheaper than searching the whole
scan cell by value, without forcing every `IVoxelOccupant` implementation to
carry a parallel mutable map. When you need the tracked relationship explicitly,
use `GridOccupantManager.GetOccupiedIndices(...)` and
`GridOccupantManager.TryGetOccupancyTicket(...)`.

Tickets are transient runtime handles. Do not serialize them or treat slot or
generation order as authoritative query order.

## Why Query APIs Still Check Distance

Scan cells are acceleration structures, not exact geometry answers.

A scan-radius query first asks:

- which scan cells overlap the area?

Then it still asks:

- which occupants inside those scan cells are actually within the radius?

That second step matters because a scan cell can contain many voxels and
therefore many occupants that are nearby in bucket terms but not truly in range.

## Performance Characteristics

The scan architecture performs best when:

- scan dimensions fit your occupancy patterns
- occupancy is sparse enough that active scan cells are meaningfully fewer than
  all scan cells
- scans are common enough to benefit from the overlay

Tradeoffs to remember:

- smaller scan cells improve locality but increase overlay count
- larger scan cells reduce overlay count but increase per-query false positives

Choose scan dimensions per grid through `GridConfiguration.Layout`.

Exact ticket-based occupant lookup validates `Slot` plus `Generation` in O(1)
and uses the owning grid's existing occupant monitor, shared with mutation and
scan-cell reset. Use the `occupant-wave` benchmark to measure the current lookup
and allocation behavior on the target runtime. Live registration storage also
retains the generation needed to reject stale slots, so lookup results do not
describe registration-storage cost.

## Where Scan State Lives

It helps to keep the ownership split clear:

- `Voxel` owns whether it is occupied and how many occupants it has
- `ScanCell` owns occupant buckets and tickets
- `VoxelGrid` owns the set of active scan cells
- `GridScanManager` owns query orchestration
- `GridOccupantManager` owns add/remove mutation workflows

No single type does all of it, and that separation is intentional.

## Practical Design Notes

- Scan cells only exist inside one grid. Cross-grid scan queries are assembled
  by tracer coverage, not by shared scan-cell storage.
- Empty dense scan cells still exist as part of the grid overlay, but only
  occupied ones participate in active occupancy summaries.
- Removing the last configured voxel retires a sparse scan cell. Removing
  the last occupant only ends its active status.
- The same scan cell can contain occupants from multiple voxels, which is why
  voxel-bucket grouping still exists inside the scan cell.

## Common Mistakes

- Treating scan dimensions as world units
- Forgetting that radius scans still apply an exact distance check after
  scan-cell enumeration
- Assuming a scan cell corresponds to exactly one voxel
- Re-creating your own occupant ticket map instead of using GridForge's tracked
  occupancy helpers when you need precise removal or retrieval

## Read This Next

- [VoxelGrid and Voxel Model](VoxelGrid-and-Voxel-Model.md) for how scan cells
  relate back to voxels and grid-local keys
- [GridTracer and Coverage](GridTracer-and-Coverage.md) for how region coverage
  finds candidate scan cells
- [Common Workflows](Common-Workflows.md) for usage-oriented occupant and scan
  examples
