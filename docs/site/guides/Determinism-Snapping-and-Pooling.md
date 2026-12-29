# Determinism, Snapping, and Pooling

This page covers the three invariants that shape most of GridForge's
implementation choices:

- deterministic math and ordering
- snapped spatial boundaries
- aggressive object and collection reuse

## Determinism Is A Design Goal

GridForge is built around fixed-point math and explicit ordering.

In practice that means:

- core spatial math uses `Fixed64`, `Vector2d`, and `Vector3d`
- grid creation and tracing logic work from snapped fixed-point bounds
- behavior must stay stable across both `netstandard2.1` and `net10.0`

`Vector2d` APIs use the same fixed-point math as the 3D APIs. They project XZ
coordinates onto a chosen `layerY` and then flow through the same world, grid,
voxel, tracer, scan, obstacle, and blocker systems.

## Snapping Starts At Registration Time

`GridConfiguration` orders incoming bounds on construction, and `GridWorld`
snaps them during registration.

That snapped result affects:

- grid dimensions
- canonical unnamed registration identity (geometry and priority)
- world-space containment tests
- tracer coverage
- blocker coverage
- local voxel index resolution

## Cell Metrics Are A Grid-Level Assumption

`GridConfiguration.TopologyMetrics` establishes deterministic cell geometry for
the grid being registered.

That means:

- grid configuration snapping depends on the normalized topology metrics
- voxel index math for that grid depends on those metrics
- changing cell geometry is a grid-configuration choice, not a hidden world-wide
  scalar

When tests or tools need different cell geometry, create the grid with explicit
topology metrics and keep expectations local to that grid.

### Finite coordinate ranges

On each rectangular axis and on the vertical layer axis of a hex grid,
`GridConfiguration.TryNormalize` snaps the minimum down and the maximum up to
exact multiples of the cell spacing. The snapped centers and their difference
must fit `Fixed64`. The dimensions include both end centers, and the total
address count must fit a positive `Int32` for dense and sparse grids alike. A
small grid can sit far from zero even when its absolute cell number exceeds
`Int32`. Its local cell indices still start at zero.

For example, X centers at −1,500,000,000 and +1,500,000,000 with width 128 would
need a center offset of 3,000,000,000. Normalization returns `false` and a
default descriptor. `GridWorld.TryAddGrid` rejects it before allocating a slot
or generation or publishing a change. Split a grid with this extent into smaller
regions with representable spans. If correcting an existing layout, normalize
its authored bounds again and rebuild derived keys and local indices.

Successful admission covers the center lattice. A unit cell centered at
`Fixed64.MinValue` can resolve to a voxel while `TryGetCellPrism` returns
`false` because the outer face lies beyond the numeric limit. Query padding and
geometry operations also have their own arithmetic limits.

### Streaming beyond the range of one world

A host can keep a large logical position as a signed sector key and a local
coordinate, while GridForge, physics and navigation operate on the same small
`GridWorld`. For example, a strip of 32-cell unit rectangular sectors uses local
X in [0, 32). Choose a resident sector as the anchor. Subtract the anchor key
before multiplying by the sector width:

```csharp
// localX is already canonical. A failed conversion leaves this sector outside the chart.
int originX = checked((int)((sectorX - anchorX) * 32L));
if (!Fixed64.TryAdd((Fixed64)originX, localX, out Fixed64 chartX))
    throw new OverflowException();
```

At sector 100,000,000, local X = 31.75 is just 31.75 in its own chart. It is
−0.25 in the next sector's chart. Use floor division when converting back so
this negative coordinate recovers the original sector. Check the complete cell
prism or query footprint at chart boundaries. Mixed cell metrics also need a
translation that preserves every participating lattice.

For a single actor following a known route, the current sector and the next one
can share an active world. At an arrived waypoint in the shared sector, commit a
stationary tick, prepare the next pair and its navigation maps, then bind the
actor at the saved logical position. Admit the next route before retiring the
outgoing world. Treat the new controller's initial occupancy notification as a
binding event when processing gameplay triggers. Update the camera and
presentation objects to the same anchor. Save sector keys and local indices, and
reacquire voxel handles, partitions and guides in the new world.

Logical sector ownership alone does not establish walkability. Between two
facing rectangular voxel centers, point lookup can miss while a collider
occupies both prisms. Check residency, physical cells and the swept body along
the intended path before accepting movement.

### Hex Projection And Rounding

Hex centers use a quantized fixed-point basis: the full width is
`CellRadius * Sqrt3`, and the row step is `CellRadius * 3 * Half`, evaluated in
that order. World-to-axial projection divides by these same quantized values. An
ideal irrational inverse is not interchangeable with this inverse, especially
for small positive raw radii or distant addresses.

The forward projection retains FixedMathSharp's round-half-to-even behavior. An
odd raw width on an odd row can round a center by half a raw unit, so the
continuous inverse need not be an exact integer. Lookup uses deterministic cube
rounding; bounds normalization recognizes exactly projected axial corners before
applying its existing outward ceiling/tolerance rule. Authored corners therefore
preserve their address dimensions when normalized repeatedly.

`TryNormalize` checks the horizontal basis, the displacement between authored
corners, the axial and cube range, and the offset and translated position of the
normalized far corner. The same checks apply to both orientations and to dense
and sparse grids. An 800,000,000-unit radius, for example, fails because the
intermediate tripled radius exceeds `Fixed64`, even for a singleton. A failure
returns a default descriptor and registration leaves the world untouched. Use a
smaller metric or a smaller region with representable intermediates. Rebuild
derived dimensions and configuration keys from the authored input when
migrating. Positive radii as small as one raw unit remain eligible. Exact prism
queries can have stricter requirements.

## Saving grid configurations

Save a `GridConfiguration` or a `GridRegistrationDefinition` for a named
grid. Both include the optional [sparse layout](Sparse-Grid-Storage.md#choose-a-sparse-block-size).
Keep configured voxel addresses and other host data separately. Validate
restored settings with `TryNormalize` or world registration. Reading a save
does not restore live grids or registration tokens.

- JSON uses the normalizing constructor in both profiles. Missing or null
  layouts follow the scan size. Writers omit a null layout.
- Standard MemoryPack restores the recorded fields. A serialized default
  configuration remains invalid through MemoryPack. JSON resolves the same
  default to unit rectangular metrics and scan size 8.
- Configuration, layout and registration use numbered MemoryPack fields.
  Readers skip unknown additions. Registration still requires schema
  version 1. Keep field numbers and their encoded types stable.

The numbered format starts with layout support. Recreate configurations
and registrations saved in the previous Standard binary format or export
them as JSON with the previous build. See the [migration guide](https://github.com/mrdav30/GridForge/blob/develop/docs/MIGRATION.md#unreleased--grid-configuration-and-binary-saves).

## Runtime Generations Validate Reuse

### Value defaults and topology distinctions

`VoxelIndex` stores X/Y/Z for rectangular grids and Q/layer/R for hex grids. Its
two-argument constructor sets Z/R to zero; it does not construct an X/Z planar
point. Equality, hashing, and ordering ignore `IsAllocated`, so a constructed
origin equals `default(VoxelIndex)`. Neither construction nor value comparison
validates grid bounds.

Explicit `GridConfiguration` construction resolves default rectangular metrics
and replaces nonpositive scan-cell sizes with 8. A default or parameterless
struct value bypasses that initialization and fails normalization because its
metrics are zero. Hex configurations require explicit positive radius and layer
height; omitted hex metrics remain invalid. Similarly, a default
`GridDiagnosticQuery` has a zero output budget; `AllPhysical()` supplies the
normal 65536-cell budget.

Positive coverage padding expands supplied corners before snapping. Null, zero,
and negative padding select zero expansion. Rectangular grid floor and ceiling
methods snap in their respective directions; hex floor and ceiling both select
the same rounded axial cell and floored layer, clamped to the address space.
Bounds and intermediate fixed-point calculations must remain representable.

These are documented implemented behaviors, preserved by the XML documentation
pass. The
[verification record](https://github.com/mrdav30/GridForge/blob/develop/docs/feature-work/done/2026-11-22-public-api-xml-documentation.md)
records their dispositions and the conditions for reopening API decisions.

Pooling makes storage slots reusable, so `GridIndex` and `OccupantTicket.Slot`
are never sufficient identities by themselves. An active world receives a
process-unique token, each grid registration receives a nonrepeating generation
local to that world, and each occupant registration receives a process-unique
generation. `WorldVoxelIndex` and `OccupantTicket` carry those values so stale
references fail instead of aliasing replacement state.

These generations are transient validation metadata. They are not serialized,
durable across processes, or authoritative ordering inputs. Persist host-owned
content identity such as `IVoxelOccupant.GlobalId`, then resolve fresh runtime
handles when rebuilding a world. To reproduce [occupant traversal order](Scan-Cells-and-Query-Flow.md#occupant-traversal-order),
replay the same registration and removal sequence on the same layout.
Use an explicit host tie-breaker when rebuilding from unordered snapshots.

World, grid, obstacle and occupant generation issuers reject exhausted positive
64-bit identity space before reusing a value. Ordinary reset retains the world's
grid-generation high-water mark. The 32-bit revisions have a different lifetime.
`GridWorld.Version` wraps through zero, and a live `VoxelGrid.Version` wraps to
one. Explicit `IncrementGridVersion` calls can repeat a revision without
advancing the committed sequence. Hosts that retain proofs across mutations
should use the owning generation and the relevant
[committed change contract](World-Changes-and-Composition.md).

## Pooling Is A First-Class Constraint

Pooling in GridForge is not an optimization sprinkled on top. It shapes the
object lifecycle.

The internal pools cover types such as:

- `VoxelGrid`
- `Voxel`
- `ScanCell`
- scan-cell maps
- neighbor arrays
- temporary query lists and hash sets

Every new mutable field introduced into a pooled type needs a matching reset
story.

## Practical Debugging Checklist

1. Was the grid created with the topology metrics you think it was?
2. What are the snapped bounds after normalization?
3. Is the queried world-space position exactly on a boundary?
4. Are you looking at a pooled object or temporary collection after its intended
   lifetime?
5. Did a previous test, tool run, or benchmark leave world state active longer
   than intended?
