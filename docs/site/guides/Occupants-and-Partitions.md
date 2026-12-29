# Occupants and Partitions

Use occupants for dynamic registrations. Use a [voxel partition](#the-partition-contract)
for state on one physical address or a [scan-cell partition](#attach-a-scan-cell-partition)
for state shared across a region. A partition can remain attached with
zero occupants.

## The Core Difference

### Occupants

Occupants answer "what dynamic thing is currently here?"

They are built for entities that move, enter and leave voxels, participate in
scan queries, and need runtime lookup by position, group, or ticket.

### Partitions

A terrain tag belongs to a voxel. An alarm covering a whole floor can
belong to a scan cell. The two parents have independent type slots and
callbacks, even when a scan cell contains only one voxel.

## The Occupant Contract

`IVoxelOccupant` is the interface that scan and occupant workflows depend on.

It requires:

- `GlobalId` for durable host-owned occupant identity
- `Position` as the world-space projection GridForge uses for resolution
- `OccupantGroupId` for grouped query filtering

For flat simulations, an occupant can store its native state as `Vector2d`
position plus `Fixed64` height, then compute `Position` from those values. The
2D APIs project query input onto the XZ plane with `layerY`, and GridForge uses
the projected world-space `Position` for registration and exact scan filtering.

GridForge owns occupancy bookkeeping internally. If you need to inspect what
GridForge is currently tracking for an occupant, use:

- `GridOccupantManager.GetOccupiedIndices(...)`
- `GridOccupantManager.TryGetOccupancyTicket(...)`

That keeps the tracked `WorldVoxelIndex` plus scan-cell ticket relationship
inside GridForge instead of forcing every consumer implementation to mirror it
manually.

Each `GridWorld` owns its registry, created on the first registration. A normal
`Reset()` clears its records for reuse; deactivation or disposal detaches it.
The static manager does not keep worlds alive through a process-wide registry.
Continue to dispose worlds explicitly to release grids and other owned
resources.

When you own a moving registration, keep its `WorldVoxelIndex` and the
`OccupantTicket` returned by
`grid.TryAddVoxelOccupant(voxel, occupant, out ticket)`. This ticket identifies
your add even if a synchronous handler replaces it. When retiring that
registration, pass both to
`GridOccupantManager.TryRemoveVoxelOccupant(world, index, occupant, ticket)` to
release the exact previous registration. A callback can remove and re-register
the same occupant at the same address between the two operations.

To avoid a gap in visibility, try adding the destination before removing
the old registration. Callbacks can see both addresses or replace the
new registration. If ownership matters after callbacks, compare the
returned ticket with the current one from `TryGetOccupancyTicket`.

If the add fails and you cancel the move, keep the original registration.
If the actor has already left, retire the old ticket even when the add
fails. Otherwise scans may still find the actor in the voxel it left.

Occupant tickets are `OccupantTicket` values, not raw bucket indices. Each
ticket combines a recyclable O(1) `Slot` with a nonzero process-wide
`Generation`. `default(OccupantTicket)` is invalid, and a ticket from a removed
registration, another world, a pooled scan cell, or a pre-reset grid cannot
resolve a later occupant that reuses the same slot.

The host supplies and owns `GlobalId`; GridForge uses it to enforce occupant
ownership in each world's registry. A ticket is only the transient handle for
one scan-cell registration and is never a replacement for that durable ID.

## How Occupants Are Stored

Occupants are managed through `GridOccupantManager` and stored indirectly
through `ScanCell`.

The flow looks like this:

1. resolve the target voxel
2. find the voxel's owning scan cell
3. insert the occupant into the scan cell bucket for that voxel's
   `WorldVoxelIndex`
4. record the returned ticket in GridForge's internal occupancy registry
5. increment the voxel's occupant count
6. ensure the scan cell is tracked in `grid.ActiveScanCells`
7. publish manager-level and voxel-level occupant events

That means occupants are both:

- voxel-local for exact placement
- scan-cell indexed for efficient query flow

The registry stores the first ticket directly. A second address uses a
small slot that successive moves in the same world can share. Overlapping
moves need separate slots. Adding a third address switches that actor to
a table until its last registration is removed. The world keeps at most
one spare slot and one small table for reuse. Reset releases both.

## Add And Remove Behavior

The direct `VoxelGrid` add and remove overloads require the physical voxel
currently stored at its address in the receiving grid. A foreign voxel,
including one with a copied address, is rejected before changing counts or
registration tickets. Store a `WorldVoxelIndex` and resolve it through its world
when a caller needs the address across grid changes.

Global occupant subscribers receive the captured address, ticket and count. The
owning world's diagnostics then record the cell. Voxel-local delivery requires
the same physical lifetime. A callback can remove a grid or recreate a sparse
voxel at the same address, and a subscriber on that replacement will receive
only changes from its own lifetime.

### Add behavior

The add path rejects a few important cases:

- null occupants
- duplicate registration to the same voxel identity
- a different occupant instance already using the same `GlobalId` in that world
- voxels without vacancy
- voxels whose scan cell cannot be resolved
- missing sparse voxels

If the add succeeds, the target voxel's `OccupantCount` increases and the owning
scan cell becomes active for later scans.

### Remove behavior

Removal uses GridForge's tracked occupancy record to recover the scan-cell
ticket that was assigned at add time.

If removal succeeds:

- the scan cell bucket entry is removed
- the tracked registry entry for that voxel is removed
- the voxel's `OccupantCount` decreases
- empty scan cells are dropped from `grid.ActiveScanCells`
- the active scan-cell set itself is released back to a pool when the grid
  becomes unoccupied

That last point is worth calling out because it is easy to forget: active
scan-cell tracking is intentionally allocation-conscious and can disappear
entirely when no occupants remain.

Tickets identify one runtime registration lifetime only. Obtain the current
value from `TryGetOccupancyTicket(...)` or an occupant event, and do not persist
it as a content identifier or use it for authoritative simulation ordering.

## Sparse Grid Behavior

Sparse grids require the target physical voxel to exist before occupant or
partition state can attach to it.

That means:

- occupant registration fails cleanly for missing sparse voxels
- sparse scan queries inspect only configured scan cells that overlap the query
  region
- voxel partitions attach only to configured physical addresses
- occupants and voxel partitions prevent removal of their own voxel
- a scan-cell partition lives until detached or its cell retires

GridForge does not configure missing sparse voxels as a side effect of occupant
registration, partition attachment, tracing, or scans.

## Topology Behavior

Occupant registration starts from world space and resolves through the owning
grid's topology. Rectangular grids resolve to `VoxelIndex(x, y, z)`. Hex grids
resolve to axial `VoxelIndex(q, layer, r)` stored in the same `x`, `y`, and `z`
fields.

Occupants themselves do not need topology-specific storage. They expose a
world-space `Position`, and GridForge handles topology projection, scan-cell
ticketing, and exact distance checks internally. When you inspect
`WorldVoxelIndex` values for a hex grid, read the embedded `VoxelIndex` as
`(q, layer, r)`.

## Why Group Ids Exist

`OccupantGroupId` is the lightweight grouping hook used by scan queries.

Typical examples:

- ally vs enemy teams
- factions or ownership groups
- sensor or channel ids
- simulation categories

This lets query code filter cheaply without forcing every caller to bolt on its
own secondary indexing scheme.

## Occupants And Scan Queries

Occupants matter architecturally because they are what give `ScanCell` its
purpose.

Instead of scanning every voxel in a region and then asking each voxel for a
list of entities, GridForge can:

1. find relevant scan cells
2. inspect only active cells
3. enumerate occupants from those cells
4. apply optional group or occupant predicates

That is why the occupant system is tightly coupled to scan-cell activation
state.

## Common Occupant Entry Points

Use `GridOccupantManager.TryRegister(world, occupant)` when:

- you have the owning `GridWorld`
- the occupant already knows its world-space `Position`
- you want the manager to resolve the correct grid and voxel automatically

Use `grid.TryAddVoxelOccupant(...)` overloads when:

- you already know the target grid
- you already know the target `Voxel` or `VoxelIndex`
- you want to avoid repeating global lookup

Use `GridOccupantManager.TryDeregister(world, occupant)` or
`TryRemoveVoxelOccupant(...)` when:

- you have the owning `GridWorld`
- cleaning up an entity
- moving an occupant from one voxel to another
- unloading game state tied to a grid

`TryDeregister(world, occupant)` is especially useful when an occupant has
already moved in world space. GridForge removes the occupant from the voxel
registrations it is actually tracking rather than relying on the occupant's
current `Position`.

## The Partition Contract

Derive a class from `VoxelPartition` to attach metadata or behavior to a voxel.
A partition instance can belong to one voxel at a time across all worlds. Each
voxel can hold a separate instance of the same concrete class.

GridForge assigns the read-only `WorldIndex` before calling the protected
`OnAddToVoxel` hook. Removal preserves the last assigned index. Use
`IsPartitioned` to tell whether the current voxel publishes the instance.
Override the add or removal hook when the payload needs lifecycle work.

## How Partitions Are Stored

The voxel's `PartitionProvider<VoxelPartition>` stores one instance per exact
concrete type. Distinct concrete types can coexist, including types with the
same simple name. Use the concrete type when looking up or removing a partition.

## Partition Lifecycle Behavior

`Voxel.TryAddPartition(partition)` returns false when the type slot is occupied
or the instance is already in use. In either case, the existing parent and
memberships are preserved and no hook runs. After successful storage, the add
hook can look up the partition through its voxel.

If the add hook throws, GridForge logs the error and withdraws its entry. A hook
can also remove its own partition and install a different instance of the same
type. The outer add returns false and preserves that replacement.

`Voxel.TryRemovePartition<T>()` withdraws the entry before calling
`OnRemoveFromVoxel`. A throwing removal hook is logged and removal remains
successful. Another voxel can attach the instance after removal and any
enclosing add finish. An add hook and a removal hook can overlap when different
threads mutate the same voxel. Serialize those operations in the host if hook
side effects depend on execution order.

During bulk teardown, each original partition receives its removal hook in
registration order. Every original entry remains observable and reserved through
the last hook. Attempts to add or remove a partition on the same voxel during
those hooks return false. A diagnostic sink failure is delivered after teardown.
See [world reset and change stamps](World-Changes-and-Composition.md).

## Attach a scan-cell partition

By default, a scan cell reserves storage when its first partition arrives.
If a moving payload must enter a fresh cell without allocating that storage,
call `world.PrewarmScanCellPartitions()` once during setup. This reserves
two exact type slots on each resident cell and on later cells as they
materialize, including after an ordinary world reset. A sparse grid pays
only for cells with resident voxels. Prewarming creates no payloads or
occupants. The third distinct type can still allocate overflow storage.

The two voxels below occupy separate storage blocks and share one scan
cell. Removing the higher voxel empties its block. The remaining floor
keeps the region and its attachment alive.

```csharp
using System;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Spatial;
using GridForge.Utility;
using SwiftCollections;

using var world = new GridWorld();
var layout = new GridLayout(new GridDimensions(8, 3, 8),
    GridStorageKind.Sparse, sparseBlockSize: 16);
var config = new GridConfiguration(Vector3d.Zero, new Vector3d(7, 16, 7), layout);
var floor = new VoxelIndex(0, 15, 0);
var above = new VoxelIndex(0, 16, 0);

if (!world.TryAddGrid(config, new[] { floor, above }, out ushort slot))
    throw new InvalidOperationException("Could not build the tower.");

var grid = world.ActiveGrids[slot];
var cells = new SwiftList<ScanCell>();
var scratch = new GridScanScratch();
GridTracer.GetCoveredScanCellsInto(world, grid.BoundsMin, grid.BoundsMax, cells, scratch);

if (cells.Count != 1)
    throw new InvalidOperationException("Expected one group spanning two blocks.");

var cell = cells[0];
WorldScanCellIndex saved = cell.WorldIndex;
var alarms = new AlarmRegion();
if (!cell.TryAddPartition(saved, alarms))
    throw new InvalidOperationException("Could not attach the region.");

cells.Clear();
if (!grid.TryRemoveVoxel(above) || !world.TryGetScanCell(saved, out var current))
    throw new InvalidOperationException("The floor should keep its region.");

var status = current!.TryGetPartitionBounded<AlarmRegion>(
    saved, 1, out ulong work, out var found);
if (status != GridBoundedVoxelStatus.Completed || work != 1 || found != alarms)
    throw new InvalidOperationException("Expected the original region.");

if (!current.TryRemovePartition<AlarmRegion>(saved) ||
    !grid.TryRemoveVoxel(floor) || world.TryGetScanCell(saved, out _))
    throw new InvalidOperationException("The old region should be gone.");

if (!grid.TryAddVoxel(floor, out _) ||
    !grid.TryGetScanCell(floor, out var rebuilt) ||
    !rebuilt!.TryAddPartition(rebuilt.WorldIndex, alarms))
    throw new InvalidOperationException("Could not rebuild the region.");

sealed class AlarmRegion : ScanCellPartition { }
```

Keep the `WorldScanCellIndex` across operations. It includes the world and
grid lifetimes, grid slot, local key and the change that created this cell.
Initial cells use zero for that change. A key can return at the same location
after a sparse edit. The previous identity still fails. A surviving cell
keeps its identity when its first voxel is replaced while another remains.

- `TryGetPartition<T>` looks up the exact type. The [bounded lookup](GridTracer-and-Coverage.md#bounded-exact-queries)
  reports absence only when it returns `Completed` with a null result.
- `OnAddToScanCell` and `OnRemoveFromScanCell` follow the voxel rules
  for publication, failed adds, withdrawal, overlapping hooks and reuse.
  Bulk callbacks see all original entries on their own parent in registration
  order. A detached grid rejects new attachments before voxel cleanup begins.
  During grid removal or reset, voxel hooks run first. By the time scan-cell
  hooks run, the retiring grid is inactive. Voxel lookups and edits on that
  grid return false and enumeration is empty. Inspect the callback's own
  scan cell directly. Other grids may already be using the released voxels.
- On the last sparse removal the world commits the edit before notifying
  partitions. An old hook can resolve a newly created cell only with its
  new identity. A diagnostic sink failure is reported after cleanup and
  any queued changes owned by the operation have been published.
- Serialize host edits and payload mutation with simulation. Resolve cells
  again after an edit. Borrowed cells and payloads cannot be retained as
  proof of membership. Rebuild attachments after loading host inputs.
- A regional payload alone leaves physical edits legal. For [exact edit
  protection](Sparse-Grid-Storage.md#runtime-sparse-mutation), keep a
  voxel partition only on addresses that must stay present.

## When To Use An Occupant Vs A Partition

Use an occupant when:

- the thing is dynamic
- it should participate in scan queries
- it needs grouped runtime filtering
- it may move, register, deregister, or be tracked across more than one occupied
  voxel over time

Use a partition when:

- the data is voxel-local metadata or behavior
- you want typed retrieval directly from the voxel
- the concept does not belong in scan results
- the attachment should live with the voxel rather than with a moving entity

If you find yourself inventing a fake occupant just to tag a voxel with
metadata, that usually wants to be a partition instead.

## Common Pitfalls

- Treating occupants as durable metadata instead of dynamic runtime presence
- Forgetting that blocked voxels do not have vacancy for normal occupant
  registration
- Re-implementing your own occupancy bookkeeping when GridForge already tracks
  the voxel/ticket relationship
- Assuming `TryDeregister(...)` only works while `occupant.Position` still
  points at the registered voxel
- Assuming partitions are resolved by interface hierarchy instead of exact
  concrete type
- Expecting partition remove callbacks to keep the partition attached when they
  throw

## Read This Next

- [Scan Cells and Query Flow](Scan-Cells-and-Query-Flow.md) for the query side
  of occupant storage
- [VoxelGrid and Voxel Model](VoxelGrid-and-Voxel-Model.md) for voxel-local
  state and lifecycle
- [Diagnostics and Logging](Diagnostics-and-Logging.md) for how occupant and
  partition failures are surfaced
