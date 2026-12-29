# GridForge Migration Guide

## Unreleased — Hex navigation portals

Recompile retained portals from the original cell prisms. A vertical
`GridNavigationPortal` can now [resolve two distinct foot anchors](site/guides/Cell-Geometry-and-Navigation.md#crossing-a-sloping-hex-face)
for a positive-radius body. Follow both outputs of `TryResolveProfile`
in order. Keep space for two waypoints per crossing, including vertical
faces. Update lockstep peers together. This correction changes reachable
routes and their costs without changing saved grid inputs.

## Unreleased — Grid configuration and binary saves

**Breaking change.** Rebuild hosts and adapters together. Bounds and
topology still describe geometry. `GridConfiguration.Layout` now owns
storage and scans. A two-corner construction uses dense storage and
8 × 8 × 8 scans.

| Previous setting or read | Replacement |
| --- | --- |
| `scanCellSize: 4` on a dense grid | `layout: new GridLayout(new GridDimensions(4))` |
| `storageKind: GridStorageKind.Sparse` | `layout: new GridLayout(GridStorageKind.Sparse)` |
| Sparse grid with scalar 4 for both maps | `layout: new GridLayout(new GridDimensions(4), GridStorageKind.Sparse, sparseBlockSize: 4)` |
| `configuration.StorageKind` | `configuration.Layout.StorageKind` |
| `GridConfiguration.DefaultScanCellSize` | `GridLayout.DefaultScanCellDimensions` |
| `configuration.ScanCellSize` | `configuration.Layout.ScanCellDimensions` |
| `grid.ScanCellSize` | `grid.ScanCellDimensions` with `X`, `Y` and `Z` |

Choose both sizes explicitly to keep a previously coupled nondefault
sparse layout. Omitting the block edge gives sparse grids an edge of 8,
independent of scan counts. Use `new GridDimensions(8, 3, 8)` for
[per-axis scans](site/guides/Scan-Cells-and-Query-Flow.md#choose-scan-dimensions).
Nonpositive counts and maps with more than 2²⁹ possible keys fail
normalization. `GetScanCellKey` returns −1 for addresses outside the
grid, including those in the last clipped group.

Copy the complete immutable layout when converting host models.
Configurations contain a managed reference. Replace unmanaged constraints,
raw copies and stack allocation of these values or containing types.

**Recreate previous JSON and Standard MemoryPack configurations and
registrations from host inputs.** Retain configured voxel addresses
separately. Advance your save version and upgrade all peers together.
Registration schema version 1 does not identify the wire format. JSON
requires a layout and normalization requires valid scan dimensions.
The numbered binary format reserves retired field numbers. Skipping
unknown additions cannot restore settings from the previous contract.

## Unreleased — Occupant scan order

Upgrade lockstep peers together. Radius results, predicate calls and
whole-cell enumeration can differ from earlier builds that visited
voxel buckets in hash order. [Traversal now follows ordered mutations](site/guides/Scan-Cells-and-Query-Flow.md#occupant-traversal-order).
Review first-match choices and replay baselines. The scan order change itself preserves
public signatures and serialized formats.

## Migrating from GridForge 12.0.2 to 12.0.3

Keep one profile across the stack. If you pin dependencies directly, use
FixedMathSharp `10.0.0`, SwiftCollections and SwiftCollections.FixedMathSharp
`9.1.3`, and Chronicler `2.1.1`. Standard uses MemoryPack `1.22.0`. For
`GridForge.Lean`, choose the matching Lean packages and
`Chronicler.MemoryPackShim`. Both profiles use `Chronicler.Diagnostics`.

If you bundle DLLs, refresh the full set for the same profile and target
framework, then rebuild the host and adapters. FixedMathSharp changed `Identity`
and `Zero` on `Fixed3x3` and `Fixed4x4`, and `MinRange` and `MaxRange` on
`FixedRange`, from fields to properties. Recompile binaries that read those
members to avoid `MissingFieldException`. See the
[FixedMathSharp migration guide](https://github.com/mrdav30/FixedMathSharp/blob/v10.0.0/docs/MIGRATION.md#migrating-to-v1000).

This dependency update preserves GridForge's public APIs and saved data formats.
If your host uses custom MemoryPack array formatters, verify a known save before
migrating. Older raw arrays can decode to incorrect values without an error. See
the
[Chronicler upgrade notes](https://github.com/mrdav30/Chronicler/releases/tag/v2.1.1)
for migration steps. Run the host's query and save/load checks after rebuilding.

## Migrating from GridForge 12.0.1 to 12.0.2

If you pin dependencies directly, update FixedMathSharp to 9.2.0 and both
`SwiftCollections` and `SwiftCollections.FixedMathSharp` to 9.1.2. For
`GridForge.Lean`, use the corresponding `.Lean` packages at those versions.
Chronicler stays at 2.0.1.

Hosts that bundle DLLs should refresh GridForge and all three upstream
assemblies together for the same profile and target framework, then rebuild the
adapter. GridForge's public APIs and saved data formats are unchanged.

## Migrating from GridForge 11.0.0 to 12.0.0

### Dependencies and rebuilds

Upgrade within one package profile:

| Profile  | GridForge               | FixedMathSharp              | SwiftCollections core and fixed-point queries                            | Chronicler                                                                                         |
| -------- | ----------------------- | --------------------------- | ------------------------------------------------------------------------ | -------------------------------------------------------------------------------------------------- |
| Standard | `GridForge` 12.0.0      | `FixedMathSharp` 9.1.1      | `SwiftCollections` and `SwiftCollections.FixedMathSharp` 9.1.0           | `Chronicler.Diagnostics` and transitive `Chronicler.Core` 2.0.0                                    |
| Lean     | `GridForge.Lean` 12.0.0 | `FixedMathSharp.Lean` 9.1.1 | `SwiftCollections.Lean` and `SwiftCollections.FixedMathSharp.Lean` 9.1.0 | `Chronicler.Diagnostics`, `Chronicler.MemoryPackShim`, and transitive `Chronicler.Core.Lean` 2.0.0 |

Update explicit upstream pins. Hosts that bundle DLLs should refresh
`GridForge.dll`, `FixedMathSharp.dll`, `SwiftCollections.dll`,
`SwiftCollections.FixedMathSharp.dll`, `Chronicler.dll`, and
`Chronicler.Diagnostics.dll` together. Include the matching MemoryPack runtime
in Standard or `Chronicler.MemoryPackShim.dll` in Lean. Replace the old plugin
output with the full set for the host's target framework, then rebuild the
adapter and host and run their query and save/load checks. Unity hosts should
use matching
[Unity adapter releases](https://github.com/mrdav30/GridForge-Unity) to retain
Unity serialization support.

### Affected calls

GridForge has no calls to the removed `ChronicleGuard.ThrowIfArrayIndexInvalid`.
Update direct calls in hosts and adapters to
`ThrowIfElementIndexInvalid(index, count)` for existing elements or
`ThrowIfCopyOffsetInvalid(offset, destination.Length)` for copy positions. For a
copy, also require `count >= 0 && count <= destination.Length - offset`. An
empty copy can start at the end. Rebuild any assembly that called the old guard
and replace older SwiftCollections binaries with the matching 9.1.0 packages.

Seed `DeterministicRandom` before bounded draws in host code. FixedMathSharp
9.1.1 throws for unseeded bounded draws. GridForge's walkers already seed their
draws.
[Chronicler guard migration](https://github.com/mrdav30/Chronicler/blob/v2.0.0/docs/MIGRATION.md#migrating-to-v200)
·
[FixedMathSharp 9.1.1](https://github.com/mrdav30/FixedMathSharp/releases/tag/v9.1.1)
·
[SwiftCollections migration](https://github.com/mrdav30/SwiftCollections/blob/v9.1.0/docs/MIGRATION.md#migrating-to-v910)

`GridTracer.Resident.GetSegmentCandidatesInto` adds closed-segment queries for
candidates in resident physical cells, including overlapping grids. See the
[trace contract](site/guides/GridTracer-and-Coverage.md).

Navigation sweeps report `InvalidOrUnrepresentableGeometry` when an endpoint is
absent from the retained candidates. Sampled rectangular line traces throw
`OverflowException` if the step count saturates. Discard caller-owned output
from that failed trace because it can contain a prefix.

### Custom voxel partitions

Replace implementations of `IVoxelPartition` with classes derived from
`GridForge.Spatial.VoxelPartition` and rebuild extensions against GridForge.
Convert struct payloads to classes, or store the struct in a partition class.
For a payload with another base class, wrap it in a partition class. To copy a
partition, create a fresh instance and copy the payload fields. Shallow cloning
an attached partition also copies its lifecycle state.

Remove the custom `WorldIndex` storage and `SetParentIndex` method. The base
class records the parent before invoking `OnAddToVoxel(Voxel voxel)`. Use
protected overrides for this hook and `OnRemoveFromVoxel(Voxel voxel)` when
needed. Call the voxel's add and remove methods to drive the hooks. After
removal, the inherited `WorldIndex` keeps its last value and `IsPartitioned`
reports withdrawal. A partition can belong to one voxel at a time. Remove it
from its current voxel and let its lifecycle hooks finish before reusing it. See
the
[partition contract](site/guides/Occupants-and-Partitions.md#the-partition-contract).

### Saved data

GridForge 11.0.0 `GridConfiguration` and `GridRegistrationDefinition` records
carry forward in JSON for both profiles and in MemoryPack for Standard. Load
authored data and recreate live world registrations. If your application
serialized a custom partition implementation, recreate the new partition from
its saved payload fields and reattach it through the voxel API. Validate any
application-owned serializers or stored CLR type names.

<a id="named-registrations-on-develop"></a>

## Migrating From GridForge v10 To v11

For projects upgrading from v10.2.0, keep the same Standard or Lean dependency
family. Review callers that trace, scan or bind overlapping grids, especially
blockers, physics and editor previews.

### Named registrations and grid priority

Existing `GridConfiguration` JSON and Standard MemoryPack records keep their
original schema. Read those records as `GridConfiguration`. To persist an
authored name or priority, serialize the separate v1
`GridRegistrationDefinition` and read it with its own typed reader. Lean
supports JSON. Generated names include chart-local snapped coordinates; use an
explicit name for a durable host binding that must survive a change of
coordinate frame.

`BoundsTracker` now contains only geometry keys with exactly one resident.
Snapshot and cursor consumers should keep the world token and exact grid
generation for each binding. `GridEventInfo` carries a managed name reference
for registration lifecycle changes. Consumers that stored events in unmanaged
memory must use managed storage or copy the fields they need into their own
unmanaged record. See
[named grids and overlap](site/guides/World-Changes-and-Composition.md#named-grids-and-overlap).

Point lookup selects the highest-priority containing grid. Equal priority
selects the lowest live slot, so assign distinct priorities when load order can
vary and the same layer must win. World-space sampled lines, voxel bounds and
occupant radius scans also select the visible registration. This includes 2D and
3D, enumerable, caller-owned and scratch overloads. A hole on the winning sparse
layer masks the address. Grids with different lattices can still be registered.
An effective sampled trace or radius scan throws `NotSupportedException` before
returning results if its query region can include unsupported overlap. For the
previous all-layer behavior use `GridTracer.Resident` or
`GridScanManager.Resident.ScanRadiusInto`. Coarse scan-cell enumeration
continues to return buckets from every resident grid.

When upgrading GridForge-Unity's DLLs, switch both
`BlockerComponent.GetPreviewCoverage` and
`BlockerComponent2d.GetPreviewCoverage` in `Build/Base` to
`GridTracer.Resident.GetCoveredVoxels` so previews match runtime blockers. The
trace visualizer can keep the ordinary API to show the visible surface.

For priority-aware physical seams, reuse a `GridEffectiveBoundaryContactCursor`
and begin it with `BeginEffectiveBoundaryContacts`. Commit its contacts only
after `Complete`. Discard the entire run on `UnsupportedGeometry` or `Stale`,
including contacts received in earlier chunks. The existing
`BeginBoundaryContacts` still enumerates resident topology addresses, including
sparse holes. For horizontal faces, check `IsPositiveAreaFace` before compiling
a portal. A positive intersection can be too small to supply a fixed-point
polygon or area. See
[bounded contacts](site/guides/World-Changes-and-Composition.md#bounded-boundary-contacts).

### Finite grid ranges and world lifetimes

`GridConfiguration.TryNormalize` and `GridWorld.TryAddGrid` can reject a layout
that v10.2.0 accepted when its snapped center span or address count cannot be
represented. Split oversized extents into smaller local grids. For a corrected
layout, normalize the original authored bounds and rebuild derived geometry keys
and local indices. See
[finite coordinate ranges](site/guides/Determinism-Snapping-and-Pooling.md#finite-coordinate-ranges).

An ordinary world reset keeps its change sequence. If a long-running simulation
exhausts that sequence, continue in a fresh `GridWorld` and bind observers to
the replacement world. See
[change-sequence exhaustion](site/guides/World-Changes-and-Composition.md#when-the-change-sequence-is-exhausted).

## Migrating From GridForge v9 To v10

This section covers upgrades from the v9 release line, including v9.1, to v10.
Update the lower-stack packages together and rebuild consumers and adapters for
the new collection and diagnostics type identities. Projects upgrading from v8
or earlier should also apply the historical sections below.

### Package And Framework Alignment

Use the following dependency versions with GridForge v10:

| Dependency              | Standard                          | Lean                                   | Version        |
| ----------------------- | --------------------------------- | -------------------------------------- | -------------- |
| Math                    | `FixedMathSharp`                  | `FixedMathSharp.Lean`                  | `9.0.0`        |
| Collections             | `SwiftCollections`                | `SwiftCollections.Lean`                | `9.0.1`        |
| Fixed-point collections | `SwiftCollections.FixedMathSharp` | `SwiftCollections.FixedMathSharp.Lean` | `9.0.1`        |
| Shared diagnostics      | `Chronicler.Diagnostics`          | `Chronicler.Diagnostics`               | `1.0.0`        |
| MemoryPack annotations  | Included with `MemoryPack`        | `Chronicler.MemoryPackShim`            | `1.0.0` (shim) |

Update any direct references in consuming projects to match the selected package
variant. `Chronicler.Diagnostics` is independent of `Chronicler.Core`; the
diagnostics dependency does not require adopting Chronicler serialization.

The library now targets `netstandard2.1` and `net10.0`, replacing the `net8.0`
target. Compatible consumers can continue using the `netstandard2.1` asset.
Building this repository requires the .NET 10 SDK selected by `global.json`;
tests and benchmarks require the .NET 10 runtime. Source builds use C# 14 for
`net10.0` and C# 11 for `netstandard2.1`.

### Source Build Dependencies

The Lean shim package reference now uses Chronicler v1.0.0. Coordinated
Chronicler and shim source references use the evergreen identities centralized
in `Directory.Build.props` across the library, tests, and benchmarks. Keep
sibling references aligned to prevent runtime assembly-load failures. Keep
immutable sibling CI pins aligned with the source APIs used by GridForge.
Validate both configurations against released upstream packages before
publishing; source-mode packages remain development artifacts.

The FixedMathSharp references with `ExcludeAssets="compile;runtime"` in the
library, tests, and benchmarks now also use `9.0.0`. These suppress competing
package binaries in source mode; keep them aligned with the released dependency
version while retaining the sibling project references. Pass
`-p:UseLocalLsfStack=true -p:DisableTransitiveProjectReferences=true -m:1`
through source-mode restore, build, and test commands. For release validation,
use `-p:UseLocalLsfStack=false` to select published packages explicitly.

### FixedMathSharp v9

Standard and Lean now require the matching FixedMathSharp v9 package family.
Rebuild consumers and keep direct test/benchmark references aligned, including
source-mode references that suppress package compile/runtime assets. Local
source-mode success does not verify the released dependency graph.

FixedMathSharp v9 rejects zero rotation inputs, removes
`FixedQuaternion.ToDirection()`, and changes the Vector4 epsilon predicate to
compare magnitudes. Its geometry/numeric corrections can change replay results.
See the
[upstream v9 migration guide](https://github.com/mrdav30/FixedMathSharp/blob/v9.0.0/docs/MIGRATION.md#migrating-from-v8x-to-v9x).
GridForge remains axis-aligned; apply any legacy rotation migration at the
application or adapter load boundary rather than adding grid-side fallbacks.

### SwiftCollections v9

Use SwiftCollections 9.0.1 and its matching FixedMathSharp companion, or both
Lean variants. Rebuild consumers against the resolved package graph; successful
`UseLocalLsfStack=true` builds do not establish published-package compatibility.

Hosts that serialize SwiftCollections comparer-owning collections directly must
upgrade readers and writers together. Their JSON and Standard MemoryPack owner
records now include comparison metadata and reject the previous state-only
format. Custom comparers require a registered codec and reconstruction factory.
Raw state constructors remain trusted-state APIs, not legacy payload readers.

BVH insertion now updates an existing key's bounds and returns `false`; a new
key returns `true`, and null keys throw before mutation. Use distinct keys for
independently indexed entries. See the
[SwiftCollections v9 migration guide](https://github.com/mrdav30/SwiftCollections/blob/v9.0.0/docs/MIGRATION.md#migrating-from-v8-to-v9)
for affected collection types and persistence contracts.

### Active Grid Collection

`GridWorld.ActiveGrids` now returns `SwiftSlotMap<VoxelGrid>` instead of
`SwiftBucket<VoxelGrid>`. Update explicitly typed variables and helper
signatures that receive this collection, and migrate direct uses of
`SwiftBucket<T>` to SwiftCollections v8's `SwiftSlotMap<T>`. Grid slots remain
recyclable; continue using `WorldVoxelIndex` for exact runtime voxel identity.

### Shared diagnostics extraction

Shared logging and exception guards now come from the independent
`Chronicler.Diagnostics` package (v1.0.0), in both standard and Lean builds.
Replace imports of `SwiftCollections.Diagnostics` for shared types with
`Chronicler.Diagnostics`. Rename `SwiftThrowHelper` to `ChronicleGuard` and
`SwiftThrowInterpolatedStringHandler` to `ThrowInterpolatedStringHandler`.
`SwiftCollections.Diagnostics.SwiftCollectionDiagnostics.Shared` stays in
SwiftCollections; library-specific logger facades and channel names stay intact.

Rebuild consumers and adapters together: moved types have new CLR identities,
including types exposed in logger signatures. There are no forwarding wrappers.
This extraction does not change recorded fields or record-hash identities.
Chronicler v1, FixedMathSharp v9 and SwiftCollections v9 are the upstream
baseline; validate against these released packages before publishing GridForge
v10. Local-stack builds alone do not prove the published package graph is
compatible.

### Bounded Tracing Additions

Existing interval and 3D body coverage APIs remain available. The new
`TryTraceRectangularSlabsInto(...)` observer path and
`TracePlanarNavigationBodyInto(...)` explicit-layer coverage API are optional.
Planar tracing treats existing scratch and output capacities as hard ceilings;
pre-size them and inspect the returned status before consuming coverage. See
[Segment Intervals and Slabs](site/guides/Segment-Intervals-and-Slabs.md) and
[Navigation Body Coverage](site/guides/Navigation-Body-Coverage.md) for the
exact budget, lifetime, and locking contracts.

---

## Migrating From GridForge v8 To v9

This block is for projects moving from the v8 release line to the v9 release
line. The v9 release is intentionally breaking because runtime identity,
traversal, obstacle registration, and occupant lookup contracts are now exact
across pooled reuse.

### FixedMathSharp Geometry Namespace

FixedMathSharp bounds and geometry primitives moved from `FixedMathSharp.Bounds`
to `FixedMathSharp.Geometry`. Type names are unchanged; update the namespace
import:

```csharp
using FixedMathSharp.Geometry;
```

### Top-Level Grid Lookup

`GridWorld` now chooses its internal top-level lookup strategy automatically.
Remove direct use of these v8 implementation APIs:

- `GridWorld.SpatialGridHash`
- `GridWorld.GetSpatialGridCells(...)`
- `GridWorld.GetSpatialGridKey(...)`
- `VoxelGrid.IsGridOverlapValid(...)`

Use `TryGetGrid(...)`, `TryGetGridAndVoxel(...)`, `GridTracer`, neighbor APIs,
or `FindOverlappingGridsInto(...)` instead. `SpatialGridCellSize` remains
optional tuning for ordinary similarly sized grids; it no longer needs to match
the largest grid a world may stream.

### Runtime Identity And Traversal

World and grid allocation tokens are now signed 64-bit runtime identities.
Update code that stores `GridWorld.SpawnToken`, `VoxelGrid.SpawnToken`,
`WorldVoxelIndex.WorldSpawnToken`, or `WorldVoxelIndex.GridSpawnToken` from
`int` to `long`.

The identity categories are intentionally different:

- `GridConfigurationKey` and `BoundsKey` are exact value keys for configuration
  and geometry.
- `GridIndex` and `OccupantTicket.Slot` are recyclable storage slots, not
  identities by themselves.
- A world token is process-unique, a grid generation is unique within its world,
  and `WorldVoxelIndex` combines both with the slot and voxel coordinate for
  exact current-runtime resolution.
- `ObstacleToken` and the complete generation-aware `OccupantTicket` identify
  one transient registration lifetime.
- `IVoxelOccupant.GlobalId` remains the durable identifier supplied and owned by
  the host.

Runtime tokens and generations are not serialized state or authoritative
ordering inputs. Process-unique means unique among allocations in the current
process, not durable across a save, reload, or later process.

`GridTraversalState.TryVisitUnique(...)` and
`GridTraversal.TryGetUniquePartition(...)` now accept
`SwiftHashSet<WorldVoxelIndex>` instead of `SwiftHashSet<int>`. The exact world,
grid generation, and voxel coordinate prevent both hash collisions and stale
grid generations from suppressing or aliasing live voxels.

`Voxel.SpawnToken` and `ScanCell.SpawnToken` were hash-derived and have been
removed. Use `Voxel.WorldIndex` for exact cross-system voxel identity. Scan
cells have no separate public allocation identity; use their owning world, grid,
and `CellKey` when addressing current runtime state.

Obstacle mutation no longer accepts `BoundsKey` as registration identity.
`BoundsKey` remains a geometry value; direct obstacle callers must allocate one
opaque `ObstacleToken` per logical registration and reuse it for every voxel
owned by that registration:

```csharp
ObstacleToken obstacleToken = world.AllocateObstacleToken();

grid.TryAddObstacle(voxel, obstacleToken);
grid.TryRemoveObstacle(voxel, obstacleToken);
```

`Blocker` allocates and manages its own token. Two blockers with identical
bounds now stack independently. `Blocker.BlockageToken` and
`ObstacleEventInfo.ObstacleToken` changed from `BoundsKey` to `ObstacleToken`;
use the bounds fields on `BlockageEventInfo` when event consumers need geometry.
Obstacle tokens are transient process-unique runtime identities allocated
through an active `GridWorld`; they should not be serialized as durable content
IDs or used for authoritative ordering.

Occupant lookup and event APIs now use `OccupantTicket` instead of `int` bucket
slots. Migrate stored ticket variables and `out` arguments directly:

```csharp
if (GridOccupantManager.TryGetOccupancyTicket(
        world,
        occupant,
        voxel.WorldIndex,
        out OccupantTicket ticket))
{
    grid.TryGetVoxelOccupant(voxel, ticket, out IVoxelOccupant? resolved);
}
```

`OccupantEventInfo.Ticket`, `ScanCell.TryGetOccupantAt(...)`, and all
`GridScanManager.TryGetVoxelOccupant(...)` overloads use the same value type.
`default(OccupantTicket)` is invalid. Construction is internal; obtain current
tickets from GridForge rather than rebuilding them from `Slot` and `Generation`.
Tickets are transient process runtime handles and must not be serialized or used
for authoritative ordering. A ticket retained after removal, grid replacement,
scan-cell pooling, or reset cannot resolve a replacement occupant.

---

## Migrating From GridForge v7 To v8

This block is for projects moving from the v7 release line to the v8 release
line after the FixedMathSharp v6 bounds and 2D geometry hardening work.

The important blocker and coverage distinction is now explicit:

- Use `FixedBoundBox` and `BoundsBlocker` for world-space 3D box regions.
- Use `FixedBoundArea` and `AreaBlocker` for X/Z-plane footprints locked to a
  single world Y layer.
- Use the new `GridTracer` `FixedBoundArea` overloads when tracing covered
  voxels or scan cells from a true 2D area.

Example:

```csharp
using FixedMathSharp;
using FixedMathSharp.Bounds;
using GridForge.Blockers;

Fixed64 layerY = Fixed64.Zero;

BoundsBlocker volumeBlocker = new BoundsBlocker(
    world,
    FixedBoundBox.FromMinMax(
        new Vector3d(0, 0, 0),
        new Vector3d(5, 2, 5)));

AreaBlocker footprintBlocker = new AreaBlocker(
    world,
    FixedBoundArea.FromMinMax(
        new Vector2d(0, 0),
        new Vector2d(5, 5)),
    layerY: layerY);
```

`FixedBoundArea` is no longer a 3D XZ-area convenience type. It represents a
true 2D axis-aligned area from FixedMathSharp. If you need world-space Y extent,
use `FixedBoundBox`.

---

## Migrating From GridForge v6 To v7

This guide is for projects moving from `v6.0.6` to the v7 release line. The v7
release is intentionally breaking because GridForge now supports per-grid
topology, sparse storage, hex-prism grids, 2D-friendly projection helpers,
topology-aware neighbor queries, closest-voxel helpers, and engine-agnostic
diagnostics.

The short version:

1. Move voxel cell geometry from `GridWorld` to `GridConfiguration`.
2. Replace dense-array access with storage-neutral traversal.
3. Replace `SpatialDirection`/cached neighbor APIs with contact queries or
   topology-specific directed lookup.
4. Decide whether each grid is dense or sparse, rectangular or hex.
5. Move debug/render adapter loops to `GridDiagnostics`.
6. Re-run coverage, blocker, scan, and neighbor tests because sparse and hex
   behavior is more precise than the old dense rectangular model.

### Package And Build Notes

At the v7 release, GridForge targeted `netstandard2.1` and `net8.0`.

Package dependencies moved to the v5 lower-stack family:

- `FixedMathSharp` / `FixedMathSharp.Lean` `5.0.1`
- `SwiftCollections` / `SwiftCollections.Lean` `5.0.1`
- `SwiftCollections.FixedMathSharp` / `.Lean` `5.0.1`
- `System.Text.Json` `10.0.9` for the `netstandard2.1` target

If you build GridForge from source, the repository now includes `global.json`
with the .NET 10 SDK line and uses platform-scoped `obj` folders through
`Directory.Build.props`. Package consumers do not need to mirror the repo
layout; they only need compatible target frameworks and package dependencies.

### Grid Cell Size Moved Out Of `GridWorld`

In v6, a `GridWorld` owned one voxel size for every grid in that world:

```csharp
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids;

using GridWorld world = new GridWorld(voxelSize: new Fixed64(2));
GridConfiguration config = new GridConfiguration(boundsMin, boundsMax);
```

In v7, each grid owns its topology metrics through `GridConfiguration`. Default
dense rectangular grids still use 1x1x1 cells, so many simple configurations
continue to work unchanged.

For a rectangular grid with a custom cubic cell size:

```csharp
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids;
using GridForge.Grids.Topology;

using GridWorld world = new GridWorld();

GridConfiguration config = new GridConfiguration(
    boundsMin,
    boundsMax,
    topologyMetrics: GridTopologyMetrics.Rectangular(new Fixed64(2)));

world.TryAddGrid(config, out ushort gridIndex);
```

For rectangular cells with independent X, Y, and Z edges:

```csharp
GridConfiguration config = new GridConfiguration(
    boundsMin,
    boundsMax,
    topologyMetrics: GridTopologyMetrics.Rectangular(
        cellWidth: new Fixed64(2),
        layerHeight: Fixed64.One,
        cellLength: new Fixed64(3)));
```

Replace these v6 world-level APIs:

| v6                                                     | v7                                                                             |
| ------------------------------------------------------ | ------------------------------------------------------------------------------ |
| `new GridWorld(voxelSize: ...)`                        | `new GridWorld(spatialGridCellSize: ...)` plus per-grid `GridTopologyMetrics`  |
| `GridWorld.DefaultVoxelSize`                           | `GridWorld.DefaultRectangularCellSize`                                         |
| `world.VoxelSize`                                      | `grid.Configuration.TopologyMetrics`                                           |
| `world.VoxelResolution`                                | derive from the relevant grid topology metrics only if your app still needs it |
| `world.FloorToVoxelSize(...)` / `CeilToVoxelSize(...)` | `grid.FloorToGrid(...)` / `grid.CeilToGrid(...)` after resolving a grid        |
| `world.SnapBoundsToVoxelSize(...)`                     | let `GridWorld.TryAddGrid(...)` normalize bounds through the selected topology |

`GridConfiguration.ToBoundsKey()` still exists, but v7 duplicate-grid detection
uses the topology-aware `GridConfigurationKey` value internally. Two grids with
matching bounds but different topology or metrics are not the same grid
configuration. If you accessed `world.BoundsTracker` directly, its key type is
now `GridConfigurationKey`; use `configuration.ToGridKey()` for matching
topology-aware configuration values.

### Dense Storage Is No Longer The Public Model

`VoxelGrid.Voxels` is no longer public. It was dense-only and does not describe
sparse grids or future storage strategies.

Replace direct dense-array access:

```csharp
// v6
for (int x = 0; x < grid.Width; x++)
{
    for (int y = 0; y < grid.Height; y++)
    {
        for (int z = 0; z < grid.Length; z++)
        {
            Voxel voxel = grid.Voxels[x, y, z];
            Process(voxel);
        }
    }
}
```

with storage-neutral traversal:

```csharp
// v7
foreach (Voxel voxel in grid.EnumerateVoxels())
{
    Process(voxel);
}
```

Use these properties and methods instead of assuming dense storage:

| Need                     | v7 API                                                  |
| ------------------------ | ------------------------------------------------------- |
| physical voxel count     | `grid.ConfiguredVoxelCount`                             |
| address-space dimensions | `grid.Width`, `grid.Height`, `grid.Length`, `grid.Size` |
| storage kind             | `grid.StorageKind`                                      |
| physical voxel check     | `grid.ContainsVoxel(index)`                             |
| physical voxel lookup    | `grid.TryGetVoxel(index, out Voxel? voxel)`             |
| physical voxel traversal | `grid.EnumerateVoxels()`                                |

For dense grids, `ConfiguredVoxelCount == Size`. For sparse grids, `Size` is the
address-space size and `ConfiguredVoxelCount` is the number of physical voxels
that exist.

### Sparse Grid Storage

Dense storage remains the default. Sparse storage is opt-in:

```csharp
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Spatial;

GridConfiguration sparseConfig = new GridConfiguration(
    boundsMin,
    boundsMax,
    layout: new GridLayout(GridStorageKind.Sparse));

VoxelIndex[] configuredVoxels =
{
    new VoxelIndex(0, 0, 0),
    new VoxelIndex(2, 0, 1),
    new VoxelIndex(4, 0, 4)
};

world.TryAddGrid(sparseConfig, configuredVoxels, out ushort gridIndex);
```

Sparse grids use bounds as an address space. Only configured voxels physically
exist.

Important behavior changes when you choose sparse storage:

- `world.TryGetGrid(position, out grid)` may succeed for an in-bounds sparse
  address.
- `world.TryGetGridAndVoxel(position, out grid, out voxel)` returns `false` when
  that sparse address is not configured.
- `GridTracer.GetCoveredVoxels(...)` returns configured sparse voxels only.
- blockers affect covered configured voxels only.
- occupants and partitions require a configured physical voxel.
- missing sparse neighbors are absent.
- reads never materialize missing sparse voxels.

Runtime sparse mutation is explicit:

```csharp
if (grid.TryAddVoxel(new VoxelIndex(3, 0, 3), out Voxel? added))
{
    // The physical voxel now exists.
}

bool removed = grid.TryRemoveVoxel(new VoxelIndex(2, 0, 1));
```

Removal fails when the voxel has occupants, obstacle state, partitions, or
active voxel event subscribers. Adding a sparse voxel under an active blocker
reconciles blocker coverage so the new voxel receives the correct obstacle
state.

For sparse authoring masks, use:

```csharp
bool[,,] mask = new bool[gridWidth, gridHeight, gridLength];
mask[0, 0, 0] = true;
mask[2, 0, 1] = true;

world.TryAddGrid(sparseConfig, mask, out ushort maskGridIndex);
```

The mask dimensions must match the normalized grid dimensions.

### Hex-Prism Topology

Rectangular-prism topology remains the default. Hex-prism grids are configured
per grid:

```csharp
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids.Topology;

GridConfiguration hexConfig = new GridConfiguration(
    boundsMin,
    boundsMax,
    topologyKind: GridTopologyKind.HexPrism,
    topologyMetrics: GridTopologyMetrics.Hex(
        cellRadius: new Fixed64(2),
        layerHeight: Fixed64.One,
        hexOrientation: HexOrientation.PointyTop));
```

Hex-prism `VoxelIndex` values use axial coordinates in the XZ plane:

| Field          | Meaning        |
| -------------- | -------------- |
| `VoxelIndex.x` | axial `q`      |
| `VoxelIndex.y` | vertical layer |
| `VoxelIndex.z` | axial `r`      |

Both `HexOrientation.PointyTop` and `HexOrientation.FlatTop` are supported.
Orientation affects fixed-point world projection only. It is not a renderer or
engine setting.

A single `GridWorld` can own rectangular and hex grids together. Lookup,
tracing, coverage, blockers, occupants, scans, closest queries, and diagnostic
queries stay world/grid/voxel based.

Sparse hex grids are supported too. Configure sparse hex voxels with
topology-local axial `(q, layer, r)` `VoxelIndex` values.

### Neighbor API Changes

v6 exposed rectangular-only neighbor APIs around `SpatialDirection`,
`SpatialAwareness`, cached enumerable results, and public `useCache` arguments.

v7 splits neighbor queries by intent:

- Contact queries answer: which physical voxels touch this voxel?
- Directed lookups answer: which same-topology voxel exists in this direction?

### Contact Queries

Use `GetNeighborsInto(...)` for topology-neutral contact discovery:

```csharp
using GridForge.Spatial;
using SwiftCollections;

SwiftList<Voxel> neighbors = new SwiftList<Voxel>();

voxel.GetNeighborsInto(
    ownerGrid,
    neighbors,
    VoxelNeighborScope.All);
```

`VoxelNeighborScope` lets you choose source-grid, same-topology-grid,
mixed-topology-grid, or all contact candidates. Results are written into
caller-owned storage and are deterministic.

### Directed Same-Topology Lookup

For exact rectangular-prism directions:

```csharp
if (voxel.TryGetNeighbor(
        ownerGrid,
        RectangularDirection.East,
        out Voxel? east))
{
    Use(east);
}
```

For exact hex-prism directions:

```csharp
if (voxel.TryGetNeighbor(
        ownerGrid,
        HexDirection.QPositive,
        out Voxel? qPositive))
{
    Use(qPositive);
}
```

For direction-labeled no-allocation enumeration:

```csharp
SwiftList<(RectangularDirection Direction, Voxel Voxel)> rectangular = new();
voxel.GetRectangularNeighborsInto(ownerGrid, rectangular);

SwiftList<(HexDirection Direction, Voxel Voxel)> hex = new();
voxel.GetHexNeighborsInto(ownerGrid, hex);
```

#### Direction Type Replacements

| v6                                        | v7                                                                                           |
| ----------------------------------------- | -------------------------------------------------------------------------------------------- |
| `SpatialDirection`                        | `RectangularDirection` for rectangular grids                                                 |
| `SpatialAwareness`                        | `RectangularDirectionUtility`                                                                |
| mutable direction arrays                  | `ReadOnlySpan` utility properties                                                            |
| `GridDirectionUtility`                    | `VoxelGrid.GetRectangularNeighborDirection(...)` or `VoxelGrid.GetHexNeighborDirection(...)` |
| `voxel.GetNeighbors(ownerGrid, useCache)` | `voxel.GetNeighborsInto(ownerGrid, results, scope)`                                          |
| `voxel.TryGetNeighborFromDirection(...)`  | `voxel.TryGetNeighbor(ownerGrid, RectangularDirection/HexDirection, out voxel)`              |
| public neighbor cache controls            | removed; caching is internal implementation detail only when justified                       |

Hex direction names are axial and orientation-neutral. For example,
`HexDirection.QPositive` and `HexDirection.RNegative` describe axial offsets for
both pointy-top and flat-top grids.

### 2D-Friendly Query APIs

v7 adds `Vector2d` convenience overloads for flat XZ simulations. GridForge is
still a 3D runtime internally.

The mapping is:

```text
Vector2d.X -> world X
Vector2d.Y -> world Z
layerY     -> world Y
```

Examples:

```csharp
using FixedMathSharp;
using GridForge;
using GridForge.Blockers;
using GridForge.Grids;
using GridForge.Spatial;
using GridForge.Utility;
using SwiftCollections;

Vector2d position = new Vector2d(10, 20);
Fixed64 layerY = Fixed64.Zero;

world.TryGetVoxel(position, layerY, out Voxel? voxel);

foreach (GridVoxelSet covered in GridTracer.TraceLine(
             world,
             new Vector2d(0, 0),
             new Vector2d(10, 10),
             layerY: layerY))
{
    // Consume covered.Voxels immediately; it is pooled query storage.
}

SwiftList<IVoxelOccupant> occupants = new SwiftList<IVoxelOccupant>();
GridScanScratch scratch = new GridScanScratch();

GridScanManager.ScanRadiusInto(
    world,
    position,
    new Fixed64(5),
    occupants,
    scratch,
    layerY);

BoundsBlocker blocker = new BoundsBlocker(
    world,
    new Vector2d(0, 0),
    new Vector2d(5, 5),
    layerY);
```

`GridPlane2d` is available when you need explicit projection helpers:

```csharp
Vector3d worldPosition = GridPlane2d.ToWorld(position, layerY);
Vector2d flatPosition = GridPlane2d.FromWorld(worldPosition);
```

`GridTracer.TraceLine(Vector2d, Vector2d, ...)` preserved the old `padding` and
`includeEnd` positional argument order. The new `layerY` argument is appended at
the end, so prefer named `layerY:` calls when you use it.

2D radius scans are layer-locked XZ circle scans. They reject occupants on other
world-Y layers before applying the XZ distance check.

### Closest Grid And Voxel Queries

Sparse grids make strict lookup and closest lookup different in useful ways.

Use strict lookup when the position must resolve to an existing physical voxel:

```csharp
bool found = world.TryGetGridAndVoxel(position, out VoxelGrid? grid, out Voxel? voxel);
```

Use closest lookup when the query should snap to nearest bounds or nearest
physical voxel:

```csharp
world.TryGetClosestGrid(position, out VoxelGrid? closestGrid);
world.TryGetClosestVoxel(position, out Voxel? closestVoxel);
world.TryGetClosestGridAndVoxel(position, out VoxelGrid? resolvedGrid, out Voxel? resolvedVoxel);
```

Closest queries can take an optional `GridTopologyKind` filter when a mixed
rectangular/hex world should consider only one topology family.

### Tracing, Coverage, Blockers, And Scans

These workflows are now topology-aware and storage-neutral:

- rectangular dense grids preserve the old behavior
- sparse grids return configured voxels only
- hex grids use topology-aware projection, line tracing, and conservative bounds
  coverage
- mixed rectangular/hex worlds can be queried through the same world APIs

For downstream broad-phase code that previously called
`SnapBoundsToVoxelSize(...)`, `FloorToVoxelSize(...)`, or
`CeilToVoxelSize(...)`, prefer the highest-level API that fits the job:

- Use `GridTracer.GetCoveredVoxels(...)` or `GetCoveredVoxelsInto(...)` when you
  need the actual covered physical voxels across a `GridWorld`.
- Use `VoxelGrid.NormalizeBounds(...)` when you already own a specific grid and
  need topology-aligned bounds for cache keys, diagnostics, or custom traversal.
- Use `VoxelGrid.FloorToGrid(...)` and `CeilToGrid(...)` for individual
  topology-aligned positions.

Hot-path callers should prefer `GetCoveredVoxelsInto(...)` with a reusable
`SwiftList<Voxel>` and `GridTraceScratch` to avoid enumerable and pooled
grouped-list lifetime costs.

If your v6 tests asserted exact trace or blocker coverage near grid
intersections, boundaries, or sparse-style missing regions, re-run them. v7
includes fixes for trace-line candidate filtering, clamped boundary voxel
inclusion, and snapping intersected grids from the global trace start.

`GridVoxelSet.Voxels` is still pooled query storage. Consume it inside the
enumeration that produced it.

### Diagnostics And Adapter Migration

v7 adds `GridForge.Diagnostics` for tools, tests, editor overlays, and renderer
adapters. Diagnostics are descriptors and geometry helpers only. Rendering stays
outside GridForge core.

Replace dense debug loops like this:

```csharp
// v6-style dense debugger loop
for (int x = 0; x < grid.Width; x++)
{
    for (int y = 0; y < grid.Height; y++)
    {
        for (int z = 0; z < grid.Length; z++)
        {
            if (grid.TryGetVoxel(x, y, z, out Voxel? voxel))
            {
                Draw(voxel);
            }
        }
    }
}
```

with a diagnostic query:

```csharp
using GridForge.Diagnostics;

GridDiagnosticScratch scratch = new GridDiagnosticScratch();
GridDiagnosticQuery query = GridDiagnosticQuery.AllPhysical();
DrawCellVisitor visitor = new DrawCellVisitor();

GridDiagnostics.VisitCells(world, query, ref visitor, scratch);
```

Example visitor:

```csharp
using System;
using FixedMathSharp;
using GridForge.Diagnostics;

private struct DrawCellVisitor : IGridDiagnosticCellVisitor
{
    public bool Visit(in GridDiagnosticCell cell)
    {
        Span<Vector3d> vertices = stackalloc Vector3d[
            GridDiagnosticGeometry.HexPrismVertexCount];

        int vertexCount = GridDiagnosticGeometry.WriteVertices(in cell, vertices);
        ReadOnlySpan<GridDiagnosticEdge> edges =
            GridDiagnosticGeometry.GetEdges(cell.TopologyKind);

        WriteAdapterCell(in cell, vertices.Slice(0, vertexCount), edges);
        return true;
    }

    private static void WriteAdapterCell(
        in GridDiagnosticCell cell,
        ReadOnlySpan<Vector3d> vertices,
        ReadOnlySpan<GridDiagnosticEdge> edges)
    {
        // Convert into adapter-owned buffers here.
    }
}
```

Use `GetCellsInto(...)` when a test or tool wants a materialized list:

```csharp
using GridForge.Diagnostics;
using SwiftCollections;

SwiftList<GridDiagnosticCell> cells = new SwiftList<GridDiagnosticCell>();
GridDiagnosticScratch scratch = new GridDiagnosticScratch();

GridDiagnostics.GetCellsInto(
    world,
    GridDiagnosticQuery.AllPhysical(),
    cells,
    scratch);
```

For sparse-hole visualizers, opt in explicitly and bound the query:

```csharp
GridDiagnosticQuery query = new GridDiagnosticQuery(
    addressMode: GridDiagnosticAddressMode.PhysicalAndMissing,
    boundsMin: boundsMin,
    boundsMax: boundsMax,
    maxCells: 4096);
```

Missing sparse address cells are descriptors only. They are not runtime `Voxel`
instances and do not resolve through `TryResolvePhysicalCell(...)`.

For incremental adapters, use `GridDiagnosticSession` to capture grid, sparse,
obstacle, and occupant changes:

```csharp
using GridForge.Diagnostics;
using SwiftCollections;

using GridDiagnosticSession session = new GridDiagnosticSession(world);
SwiftList<GridDiagnosticChange> changes = new SwiftList<GridDiagnosticChange>();

session.GetDirtyChangesInto(changes);
session.ClearDirtyChanges();
```

`GridEventInfo` now also exposes `ChangeKind`, `VoxelIndex`,
`AffectedBoundsMin`, and `AffectedBoundsMax`. Existing subscribers can keep
using grid identity and bounds, while adapters that track sparse add/remove or
dirty regions can use the new fields.

### Serialization Notes

`GridConfiguration` now serializes:

- `TopologyKind`
- `TopologyMetrics`
- `StorageKind`

If you persist `GridConfiguration` values from v6, add defaults during your own
save migration:

```csharp
GridTopologyKind topologyKind = GridTopologyKind.RectangularPrism;
GridTopologyMetrics topologyMetrics =
    GridTopologyMetrics.Rectangular(GridWorld.DefaultRectangularCellSize);
GridStorageKind storageKind = GridStorageKind.Dense;
```

For sparse grids, persist your configured voxel set separately from
`GridConfiguration`, then pass it to the sparse `TryAddGrid(...)` overload when
reconstructing the world.

### Recommended Migration Order

1. Update package references and restore.
2. Replace `GridWorld` voxel-size construction with per-grid topology metrics.
3. Replace `VoxelGrid.Voxels` access with `EnumerateVoxels()`,
   `TryGetVoxel(...)`, `ContainsVoxel(...)`, or diagnostics.
4. Replace `SpatialDirection` and cached neighbor APIs with contact queries and
   topology-specific directed lookup.
5. Keep existing grids dense rectangular unless you intentionally opt into
   sparse storage or hex topology.
6. Migrate debug/render adapters to `GridDiagnostics.VisitCells(...)`.
7. Re-run blocker, trace, scan, occupant, sparse, and neighbor tests in Debug,
   Release, and ReleaseLean.

### Related Documentation

- [Sparse Grid Storage](site/guides/Sparse-Grid-Storage.md)
- [VoxelGrid and Voxel Model](site/guides/VoxelGrid-and-Voxel-Model.md)
- [GridTracer and Coverage](site/guides/GridTracer-and-Coverage.md)
- [Scan Cells and Query Flow](site/guides/Scan-Cells-and-Query-Flow.md)
- [Grid Diagnostics and Geometry](site/guides/Grid-Diagnostics-and-Geometry.md)
