# Sparse Grid Storage

Sparse storage lets a `VoxelGrid` use its registered bounds as an address space
without allocating every possible voxel inside those bounds.

## Dense Versus Sparse

Dense grid:

```text
bounds -> every topology-local voxel exists
```

Sparse grid:

```text
bounds -> address space
configured indices -> physical voxels that actually exist
```

This distinction is intentional. A missing in-bounds sparse voxel is not an
empty dense voxel. It is absent for lookup, tracing, blockers, occupants,
partitions, scan cells, and neighbor resolution.

## Create A Sparse Grid

Choose `GridStorageKind.Sparse` in `GridLayout`, then pass the
configured local voxel indices when registering the grid.

```csharp
using System;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;

using GridWorld world = new GridWorld();

GridConfiguration config = new GridConfiguration(
    new Vector3d(0, 0, 0),
    new Vector3d(7, 0, 7),
    layout: new GridLayout(GridStorageKind.Sparse));

VoxelIndex[] configuredVoxels =
{
    new VoxelIndex(0, 0, 0),
    new VoxelIndex(2, 0, 2),
    new VoxelIndex(7, 0, 7)
};

if (!world.TryAddGrid(config, configuredVoxels, out ushort gridIndex))
    throw new InvalidOperationException("Could not add sparse grid.");

VoxelGrid grid = world.ActiveGrids[gridIndex];
```

For rectangular authoring data, you can also pass a `bool[,,]` mask. The mask
uses `[x, y, z]` indexing and must match the grid's normalized `Width`,
`Height`, and `Length`.

```csharp
bool[,,] mask = new bool[8, 1, 8];
mask[0, 0, 0] = true;
mask[2, 0, 2] = true;
mask[7, 0, 7] = true;

using GridWorld maskWorld = new GridWorld();
if (!maskWorld.TryAddGrid(config, mask, out ushort maskGridIndex))
    throw new InvalidOperationException("Could not add the mask-authored grid.");
```

Configured indices outside the normalized grid dimensions fail grid
registration. The world takes a private copy of an input array and enumerates
other index sources once. It checks every admitted index against the grid
dimensions. An array in strictly increasing `VoxelIndex.CompareTo` order, as
returned by `RectangularWalker.Generate` and `HexWalker.Generate`, lets
registration skip sorting and duplicate removal. Other orders and duplicate
indices are also supported. A successful registration is independent of later
changes to the caller's array. Configured indices are topology-local:
rectangular grids read them as `(x, y, z)`, while hex-prism grids read them as
`(q, layer, r)`.

Sparse hex grids use the same storage rules. The grid bounds remain a
world-space address space, while the configured indices identify the physical
axial cells that exist. Choose bounds large enough for the authored axial range;
configuration normalization resolves the exact grid dimensions.

```csharp
using GridWorld sparseHexWorld = new GridWorld();

GridTopologyMetrics hexMetrics = GridTopologyMetrics.Hex(
    new Fixed64(2),
    Fixed64.One,
    HexOrientation.PointyTop);
GridConfiguration sparseHexConfig = new GridConfiguration(
    Vector3d.Zero,
    new Vector3d(24, 0, 16),
    topologyKind: GridTopologyKind.HexPrism,
    topologyMetrics: hexMetrics,
    layout: new GridLayout(GridStorageKind.Sparse));

VoxelIndex[] configuredHexes =
{
    new VoxelIndex(0, 0, 0),
    new VoxelIndex(1, 0, 0),
    new VoxelIndex(4, 0, 4)
};

if (!sparseHexWorld.TryAddGrid(sparseHexConfig, configuredHexes, out ushort sparseHexGridIndex))
    throw new InvalidOperationException("Could not add the sparse hex grid.");
```

## Choose a sparse block size

Use `GridLayout` when physical lookup and occupant scans need different
group sizes. For example, store a tall column in blocks of 16 addresses
per axis while grouping occupants every three vertical layers.

```csharp
using GridWorld tower = new GridWorld();
var column = new GridConfiguration(
    Vector3d.Zero, new Vector3d(0, 16, 0),
    layout: new GridLayout(
        new GridDimensions(8, 3, 8), GridStorageKind.Sparse, sparseBlockSize: 16));
var definition = new GridRegistrationDefinition(column, "tower");
VoxelIndex[] floors = { new(0, 14, 0), new(0, 15, 0), new(0, 16, 0) };

if (!tower.TryRegisterGrid(definition, floors, out ushort slot))
    throw new InvalidOperationException("Could not register the tower.");

VoxelGrid towerGrid = tower.ActiveGrids[slot];
// towerGrid.SparseBlockSize is 16 and towerGrid.ScanCellDimensions.Y is 3.
```

Both groupings start at local zero and clip at the grid edge. Removing
Y 16 empties the upper block. Y 15 keeps its scan cell alive. Starting
again, removing Y 14 retires its scan cell while Y 15 keeps the lower
block alive. Occupant tickets at Y 15 survive either edit. A borrowed
scan cell expires when its last physical voxel leaves or its grid unloads.

The same configuration works with a mask or an initially empty grid.
Omit `sparseBlockSize` to use eight addresses per block edge even with [per-axis scan counts](Scan-Cells-and-Query-Flow.md#choose-scan-dimensions). An
explicit edge must be positive and requires sparse storage. Both maps
use direct indexing, so memory depends on the largest key in use.
Normalization admits at most 2²⁹ possible keys per map. Dense grids
report a null `SparseBlockSize`.

Save the configuration or its registration definition. Both preserve
the immutable layout. Save the configured voxel addresses separately.
See [saving and upgrading configurations](Determinism-Snapping-and-Pooling.md#saving-grid-configurations).
The override leaves geometry, derived names, priority and scan keys unchanged. It can
change rectangular traversal order and the [bounded query work budget](GridTracer-and-Coverage.md#bounded-exact-queries).

## Generate connected floor with shared exits

### Rectangular regions along X

`GridForge.Generation.RectangularWalker` generates a single-layer rectangular
floor in local XZ coordinates. Use `WalkerExits.None` for a standalone region.
For adjacent regions along X, request `East` on the west side and `West` on the
east side. Both regions need the same world seed, Z length and aligned row
geometry. Each can be generated and loaded while its neighbor is absent.

```csharp
using System;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Generation;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Spatial;

using GridWorld world = new GridWorld();
const long anchor = 100_000_000;
AddRegion(world, anchor, anchor, WalkerExits.East);
AddRegion(world, anchor + 1, anchor, WalkerExits.West);

static void AddRegion(GridWorld world, long sectorX, long anchorX, WalkerExits exits)
{
    int x = checked((int)((sectorX - anchorX) * 32L));
    GridConfiguration config = new GridConfiguration(
        new Vector3d(x, 0, 0), new Vector3d(checked(x + 31), 0, 31),
        layout: new GridLayout(GridStorageKind.Sparse));
    if (!config.TryNormalize(out var region))
        throw new InvalidOperationException("Sector placement is outside the grid's range.");

    WalkerStatus status = RectangularWalker.Generate(
        worldSeed: 42, sectorX: sectorX, width: region.Width, length: region.Length,
        start: new VoxelIndex(16, 0, 16), targetCells: 96, maxSteps: 4096,
        exits: exits, out VoxelIndex[] floor, out int steps);
    if (status != WalkerStatus.Complete)
        throw new InvalidOperationException($"Sector {sectorX}: {status} after {steps} moves.");
    if (!world.TryAddGrid(config, floor, out _))
        throw new InvalidOperationException("Sparse registration failed.");
}
```

Each example grid contains exactly 96 physical cells. The two interiors connect
through west local `(31,0,1)` and east local `(0,0,1)`. An exit flag guarantees
a connection. The random walk may also reach other boundary cells. Hosts that
require sealed borders must account for those cells.

The walker can move north and south inside a region. Version 1 derives shared
exits only for west/east neighbors. The guaranteed corridor can be just one cell
wide. Check the unit's swept footprint along its approach and through the
opening when it needs more space. See
[navigation body coverage](Navigation-Body-Coverage.md).

The start is free and counts toward the fill. Required corridors are carved west
first, then east, each from the start along Z and then X. The random walk
resumes at the start. Every attempted move consumes one step, including revisits
and attempts to leave the grid. A zero budget can therefore complete a one-cell
floor at the start. Work limits govern moves.

### Hex regions along Q or R

`GridForge.Generation.HexWalker` walks in six directions on layer zero. Its
footprint spans four boundaries of an axial Q×R region. Q maps to `VoxelIndex.x`
and R to `VoxelIndex.z`. To join two sectors, give both the same world seed and
recipe version. Each sector supplies its own signed `(sectorQ, sectorR)` address
and requests its side of the shared edge.

| Adjacent sectors          | Exit on lower sector | Exit on higher sector | Extent both must share |
| ------------------------- | -------------------- | --------------------- | ---------------------- |
| `(q, r)` and `(q + 1, r)` | `QPositive`          | `QNegative`           | R length               |
| `(q, r)` and `(q, r + 1)` | `RPositive`          | `RNegative`           | Q width                |

The edge's axis and lower sector address determine which cell along that edge
must open. The regions can have different depths perpendicular to the edge. To
make their openings physical neighbors, use the same orientation, cell metrics
and layer, and place both on one normalized lattice so their tangent coordinates
line up. This example builds adjacent regions from cell centers on that lattice.
Either sector can load first.

```csharp
using System;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Generation;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;

using GridWorld world = new GridWorld();
GridTopologyMetrics metrics = GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, HexOrientation.PointyTop);
GridConfiguration chart = new GridConfiguration(new Vector3d(-32, 0, -32), new Vector3d(32, 0, 32),
    topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics);
if (!chart.TryNormalize(out var lattice))
    throw new InvalidOperationException("Could not normalize the host lattice.");

AddSector(-17, 0, 7, new VoxelIndex(2, 0, 4), HexWalkerExits.QPositive);
AddSector(-16, 7, 5, new VoxelIndex(3, 0, 3), HexWalkerExits.QNegative);

void AddSector(long sectorQ, int firstQ, int width, VoxelIndex start, HexWalkerExits exits)
{
    const int length = 9;
    if (!lattice.TryGetCellPrism(new VoxelIndex(firstQ, 0, 0), out var first) ||
        !lattice.TryGetCellPrism(new VoxelIndex(firstQ + width - 1, 0, length - 1), out var last))
        throw new InvalidOperationException("Sector lies outside the host lattice.");

    GridConfiguration config = new GridConfiguration(first.Center, last.Center,
        topologyKind: GridTopologyKind.HexPrism, topologyMetrics: metrics, layout: new GridLayout(GridStorageKind.Sparse));
    WalkerStatus status = HexWalker.Generate(42, sectorQ, -9, width, length, start,
        targetCells: 24, maxSteps: 4096, exits: exits, out VoxelIndex[] floor, out int steps);
    if (status != WalkerStatus.Complete)
        throw new InvalidOperationException($"Sector {sectorQ} ended with {status} after {steps} steps.");
    if (!world.TryAddGrid(config, floor, out _))
        throw new InvalidOperationException("Sparse registration failed.");
}
```

Version 1 produces two 24-cell floors here in 58 and 84 steps. The required
opening connects local `(6,0,2)` to `(0,0,2)` in either orientation. Other
boundary cells may open during the walk. A host moving a body with radius or
height must also provide clearance along the approach, through bends and across
the opening. [Navigation body coverage](Navigation-Body-Coverage.md)

With multiple flags, version 1 carves connectors in Q−, Q+, R−, R+ order. Each
starts at the supplied start cell and follows R, then Q. A shared corridor cell
counts once toward the fill. Every move along it counts toward the budget,
including retracing it for another exit. The interior walk resumes at the start
and spends one step per 64-bit random word. Words 0 through 3 leave the walker
in place so that the remaining words select all six directions uniformly.
Revisits and attempts to leave the domain also consume a step.

### Generation cost and results

For regions of up to 1,024 addresses (`width * length`), both walkers record
visits in at most 128 bytes on the stack. Each scans the bits in X/Z order to
produce the caller-owned floor array. For larger regions, the walker first
counts the required connector moves, including revisits, and adds one move for
each target cell still missing after the connectors. If the budget falls below
that minimum, the walker attempts the moves without allocating a floor. It
returns `WorkLimitReached` after exactly `maxSteps` attempts.

When the budget meets the minimum, the sparse set grows with the number of
distinct cells visited. Random revisits and boundary rejections can still
exhaust the budget. On completion the walker copies and sorts the N cells in O(N
log N) time.

| Status             | Output                                                                                                   |
| ------------------ | -------------------------------------------------------------------------------------------------------- |
| `Complete`         | Caller-owned array of distinct cells sorted by `VoxelIndex.CompareTo`.                                   |
| `InvalidSettings`  | Empty floor, zero steps. Check dimensions, layer-zero start, fill, budget, flags and neighbor key range. |
| `ExitDoesNotFit`   | Empty floor, zero steps. The required corridors alone exceed the unique-cell target.                     |
| `WorkLimitReached` | Empty floor after exactly `maxSteps` attempts. Increase the budget or reduce the requested work.         |

Check the status before registration because an empty cell array is valid sparse
input. For replay, save the walker name and its `AlgorithmVersion`, world seed,
signed sector address, dimensions, start, exit flags, target and budget. Persist
runtime terrain edits separately. Frame placement and world/grid generation
tokens have no part in the random stream.

### Give a generated region physical height

For a flying or swimming unit, register every Y layer its body can occupy. This
example repeats a nine-cell generated footprint over three layers. The 27
physical addresses leave room to ascend or descend within each column.

```csharp
using System;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Generation;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Spatial;

using GridWorld world = new GridWorld();
var config = new GridConfiguration(new Vector3d(0, 0, 0), new Vector3d(4, 2, 4),
    layout: new GridLayout(GridStorageKind.Sparse));
if (!config.TryNormalize(out var region))
    throw new InvalidOperationException("Invalid volume bounds.");

var status = RectangularWalker.Generate(42, 0, region.Width, region.Length,
    new VoxelIndex(2, 0, 2), 9, 4096, WalkerExits.None, out var floor, out _);
if (status != WalkerStatus.Complete)
    throw new InvalidOperationException($"Generation ended with {status}.");

var volume = new VoxelIndex[checked(floor.Length * region.Height)];
int count = 0;
foreach (var cell in floor)
    for (int y = 0; y < region.Height; y++)
        volume[count++] = new VoxelIndex(cell.x, y, cell.z);

Array.Sort(volume);
if (!world.TryAddGrid(config, volume, out _))
    throw new InvalidOperationException("Volume registration failed.");
```

A navigation consumer can bind a spatial map to the same normalized
configuration and assign air or water to the physical cells.

### Size a generated passage for its occupants

Decide which promise each passage makes. A main route usable by every unit needs
clearance for every required body. A low shortcut can require a crouch if the
unit can enter that posture before the low section, travel through it and return
to standing where the route requires it. Give both sectors the same opening,
foot line and posture requirement. Include the approaches, the inside of each
bend, and any shaft between elevations.

For a rectangular example, use unit prisms, cardinal moves between adjacent cell
centers and a foot fixed ¾ unit below each center. A standing cylinder of radius
¾ and height 1½ extends ¾ unit on either side of the center in Y. At every
waypoint, reserve the center column and its eight XZ neighbors on layers `y−1`,
`y` and `y+1`. A half-height crouch with the same radius still needs all nine
columns, but only layers `y−1` and `y`. A ball of diameter ¾ on that foot line
fits inside a cylinder occupying just the center column on those two layers. At
other radii, a rectangular stamp can reserve extra corner cells.

To derive the stamp for another size on this lattice, take the body's X/Z bounds
from its radius and its Y bounds from foot through foot plus height. Include the
cells whose interiors overlap those bounds. Count each candidate inspection
against the work budget, even when it repeats a cell or falls across a sector
face. Count each distinct emitted address once against the fill limit. At a
shared face, each sector emits its own side. A clipped outer boundary needs
another resident region to supply any space the body occupies beyond it.

After registration, sweep each leg in its required posture with
`GridTracer.TraceNavigationBodyInto`. This also checks coverage between
waypoints and across the seam. On hex grids, diagonal moves and off-center
paths, use the actual projected prisms and foot path. A successful check at each
waypoint alone can miss a hole halfway between them. See
[crouching, rolling and changing size](Navigation-Body-Coverage.md#crouching-rolling-and-changing-size).

## Lookup Semantics

`TryGetGrid(...)` answers whether a world position falls inside a registered
grid's bounds. Sparse grids still have bounds, so this can succeed for missing
sparse cells.

`TryGetVoxel(...)` and `TryGetGridAndVoxel(...)` require a physical voxel. They
return `false` when the addressed sparse voxel was not configured.

`TryGetClosestVoxel(...)` and `TryGetClosestGridAndVoxel(...)` snap to the
nearest physical voxel center. For sparse grids, missing address-space cells are
ignored and only configured voxels participate. `TryGetClosestGrid(...)` is
separate: it resolves the nearest registered grid bounds, even when that grid is
sparse and the nearest physical voxel belongs to another grid. In mixed-topology
worlds, `GridWorld` closest query methods can take an optional
`GridTopologyKind` filter so only rectangular-prism or hex-prism grids
participate.

```csharp
Vector3d missingPosition = new Vector3d(1, 0, 1);

bool gridFound = world.TryGetGrid(missingPosition, out VoxelGrid resolvedGrid);
bool voxelFound = world.TryGetGridAndVoxel(missingPosition, out _, out _);

Console.WriteLine(gridFound);  // true
Console.WriteLine(voxelFound); // false
```

Useful grid-level helpers:

- `grid.StorageKind` tells whether the grid uses dense or sparse storage.
- `grid.ConfiguredVoxelCount` reports physical voxels. Dense grids report
  `Size`; sparse grids report the configured count.
- `grid.ContainsVoxel(index)` checks whether a physical voxel exists at the
  local index.
- `grid.EnumerateVoxels()` iterates physical voxels in deterministic order
  without exposing the storage layout.

## Runtime Sparse Mutation

Sparse grids support explicit runtime configuration changes:

```csharp
if (grid.TryAddVoxel(new VoxelIndex(3, 0, 3), out Voxel? added))
    Console.WriteLine(added.WorldPosition);

grid.TryRemoveVoxel(new VoxelIndex(2, 0, 2));
```

These APIs are sparse-only. Dense grids already contain every in-bounds voxel.

Removal is deliberately conservative. It fails when the target voxel is missing
or carries state that would make removal unsafe, such as occupants, obstacle
tokens, partitions, or active voxel event subscribers. Successful add/remove
operations update grid versioning, keep stateless neighbor lookup current, and
notify active world-grid watchers.

A [scan-cell partition](Occupants-and-Partitions.md#attach-a-scan-cell-partition)
can represent a much larger region. It does not prevent edits within it.
To keep an address present, attach a small `VoxelPartition` to that voxel.
A host sharing the guard among several members should count those users
and remove the guard only when the last leaves. Keep sleeping and static
members protected too. Unrelated voxels in the group remain editable.

A successful edit can change exact coverage without replacing a scan cell.
Observe `GridWorld.OnChangeCommitted` and refresh affected physical coverage
before the next query or simulation step, including stationary members.
The last physical removal retires the region and its attachments. A later
addition at that address creates a new lifetime.

When a sparse voxel is added under an active blocker, blocker reconciliation
reapplies the overlapping blocker state so the new voxel is not left incorrectly
unblocked.

## Query Behavior

Sparse behavior is storage-neutral from the caller's point of view:

| Workflow                                                        | Sparse behavior                                                           |
| --------------------------------------------------------------- | ------------------------------------------------------------------------- |
| `GridTracer.GetCoveredVoxels(...)`                              | Returns configured voxels on the winning registration                     |
| `GridTracer.GetCoveredScanCells(...)`                           | Returns scan cells containing configured voxels                          |
| `BoundsBlocker.ApplyBlockage()` / `AreaBlocker.ApplyBlockage()` | Applies obstacle state only to covered configured voxels                  |
| Occupant registration                                           | Requires the target configured voxel to exist and have vacancy            |
| Partitions                                                      | Attach to configured voxels only                                          |
| Neighbor lookup                                                 | Missing sparse neighbors are absent                                       |
| Radius scans                                                    | Filter by registration visibility before occupant predicates and distance |

Sparse scan cells can contain holes. Use `grid.ContainsVoxel(...)`
or `grid.TryGetVoxel(...)` when code needs to know whether a specific sparse
voxel physically exists.

Coverage result lifetime is the same as dense coverage: grouped
`GridVoxelSet.Voxels` lists are backed by pooled storage and should be consumed
inside the enumeration that produced them.

## Diagnostic Sparse Holes

Runtime sparse queries stay configured-only by default. Diagnostic tooling can
opt into missing address-space descriptors through `GridDiagnostics` when it
needs to draw or inspect "where a sparse voxel could be" without materializing
one.

| Address Mode         | Sparse Diagnostic Behavior                                                                    |
| -------------------- | --------------------------------------------------------------------------------------------- |
| `PhysicalOnly`       | Returns configured physical voxels only. This is the default.                                 |
| `PhysicalAndMissing` | Returns configured physical voxels plus missing address cells inside the bounded query range. |
| `MissingOnly`        | Returns only missing sparse address cells inside the bounded query range.                     |

Missing sparse address cells use `GridDiagnosticCellKind.MissingSparseAddress`
and include the `MissingSparseAddress` state flag. They are descriptors only:
`GridDiagnostics.TryResolvePhysicalCell(...)` returns `false`, and ordinary
`GridWorld.TryGetVoxel(...)` or `VoxelGrid.TryGetVoxel(...)` lookup still fails
unless the sparse voxel is configured.

Sparse-hole diagnostics require world-space bounds or
`AllowFullAddressSpaceScan = true`. Queries also carry a `MaxCells` budget
(`65536` by default), so large address spaces must opt into their cost
explicitly.

## When To Choose Sparse

Use sparse storage when:

- the address space is much larger than the number of cells you need
- most coverage queries should skip unconfigured regions
- construction memory matters more than dense contiguous layout
- missing cells should mean "not part of the grid," not "empty"

Use dense storage when:

- most cells inside the bounds are meaningful
- you need every in-bounds coordinate to resolve to a voxel
- hot paths benefit from contiguous dense layout

The benchmark suite includes a `sparse-voxel-grid` alias covering sparse
construction, configured and missing lookup, coverage, blockers, scans, and
dense comparison scenarios:

```bash
dotnet run --project tests/GridForge.Benchmarks/GridForge.Benchmarks.csproj -c Release -- sparse-voxel-grid --filter '*SparseVoxelGridBenchmarks*'
```

## Read This Next

- [VoxelGrid and Voxel Model](VoxelGrid-and-Voxel-Model.md) for physical voxel
  ownership
- [Grid Diagnostics and Geometry](Grid-Diagnostics-and-Geometry.md) for
  sparse-hole diagnostic descriptors
- [GridTracer and Coverage](GridTracer-and-Coverage.md) for coverage result
  behavior
- [Blockers and Obstacles](Blockers-and-Obstacles.md) for blocker reconciliation
- [Occupants and Partitions](Occupants-and-Partitions.md) for runtime state
  rules
