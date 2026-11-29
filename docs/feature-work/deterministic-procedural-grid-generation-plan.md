# Deterministic Procedural Grid Generation Plan

**Opened:** 2026-11-26

## Purpose And Status

**Status: bounded walker and shared X exits implemented on develop, 2026-11-29.**
The first consumer registers two independently generated regions as sparse floor.
Branching, room chunks and additional seam directions are deferred until a
consumer needs them.

Provide a reproducible way to create useful layout data and materialize it
through existing GridForge ownership. The first recipe is a bounded rectangular
planar walker with connected floor output. Engine placement, visual dressing,
physics and navigation policy remain with their existing owners.

## Existing Owners

| Owner                                                                                                                                                                           | Existing responsibility                                                      | Consequence for this feature                                                                                                |
| ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------- |
| [GridConfiguration](../../src/GridForge/Configuration/GridConfiguration.cs) and [NormalizedGridConfiguration](../../src/GridForge/Configuration/NormalizedGridConfiguration.cs) | Offline normalization, local address validation and cell-prism queries       | Validate the generation domain before materializing a world.                                                                |
| [GridWorld](../../src/GridForge/Grids/Managers/GridWorld.cs)                                                                                                                    | Registration, unique normalized configuration keys, identity and publication | Register complete local floor addresses through the existing sparse overload. |
| [Sparse storage](../api/guides/Sparse-Grid-Storage.md)                                                                                                                          | Bounds as address space, explicitly configured physical cells                | Missing cells are absent, not implicit blocked walls or empty dense cells.                                                  |
| FixedMathSharp `Random/DeterministicRandom.cs`                                                                                                                                  | Explicitly seeded deterministic random streams                               | Reuse the existing PRNG; do not add a local random implementation.                                                          |
| [Partition contract](../../src/GridForge/Spatial/IVoxelPartition.cs)                                                                                                            | Host-defined voxel-local data and lifecycle                                  | Generation tags may drive host partition creation, without imposing a universal floor/wall partition.                       |
| GridForge-Unity, Gravitas and Trailblazer                                                                                                                                       | Presentation, collision and navigation policy                                | Keep prefab/Tilemap placement, collider construction and traversal authoring outside the core generator.                    |

Use the existing [world/grid model](../api/guides/Core-Concepts.md) and
[determinism rules](../api/guides/Determinism-Snapping-and-Pooling.md). The
[coordinate-range plan](done/grid-coordinate-ranges-and-sectors-plan.md) owns broader
admission and sector design. This first recipe stays within an already
representable bounded domain; it does not wait for a sector system.

## Decisions And Scope

- **Selected:** one data-only rectangular planar recipe, followed by one sparse
  registration consumer and an engine-neutral usage example. A 32x1x32 region is
  the initial representative fixture, not a universal supported-size limit.
- **Selected:** explicit seed, algorithm/version identity and validated
  settings. A seed is not a complete persistence format for edited terrain or
  future algorithm versions.
- **Selected:** one seeded walker first. Branching walkers and small room chunks
  are conditional extensions after that complete slice is measured.
- **Selected for streamed regions:** generate a traversable connection across
  each edge designated open by the recipe. Start with two adjacent regions and
  one open edge. The standalone walker remains a useful single-region fixture.
- **Public contract:** `GridForge.Generation.RectangularWalker` lives in the
  existing GridForge package. Callers supply every setting and own the
  completed, sorted array. [Sparse grid storage](../api/guides/Sparse-Grid-Storage.md#generate-connected-floor-with-shared-exits)
  shows the complete generation and registration calls.

- **Deferred:** hex, stacked 3D rooms, noise/biomes, world-scale route planning,
  progressive regeneration and runtime scheduling. Reopen each for a concrete
  consumer after the first recipe passes behavior and complete-cost gates.
- **Excluded:** Unity engine APIs, rendering, arbitrary host callbacks while
  generating, simulation clocks, alternate occupancy indexes and duplicate
  active grid Names.

## Version 1 Caller Contract

`RectangularWalker.Generate` accepts a world seed, signed X sector, positive
width and length, layer-zero start, integer unique-cell target, move limit and
required west/east exits. The rectangular area must fit an Int32. A target of
one includes the start and can complete with zero moves. Generation uses local
indices. The caller normalizes its sparse grid configuration to validate geometry
at the chosen frame origin before publication.

Version 1 uses FixedMathSharp's `DeterministicRandom.FromWorldFeature`. Interior
feature key 1 takes the signed sector X reinterpreted as an unsigned 64-bit
index. Feature key 2 takes the lower signed sector of the shared X edge in the
same encoding. One unsigned 64-bit edge draw modulo the shared Z length selects
the exit row. Opening west at Int64.MinValue or east at Int64.MaxValue is
invalid. Matching seed, version, row length and aligned geometry let neighbors
agree independently of load order. Requested exits guarantee connectivity.
The walk can also reach other boundary cells.

The walker preflights the number of unique cells in the required corridors.
Each required corridor starts at the authored start and travels along Z then X,
west before east. The random walk starts again at the authored start, making
one cardinal proposal per draw in the order −X, +X, −Z, +Z. Rejected proposals
stay in place. Every attempted move costs one step, including connector revisits.
The successful result is copied and sorted by `VoxelIndex.CompareTo`.

Invalid settings and corridors exceeding the fill target return an empty array
and zero steps. Work exhaustion returns an empty array and the exact move limit.
Only `Complete` provides publishable floor, since an empty array itself is legal
sparse registration input. Save the full recipe version and settings with any
edits. If a future recipe changes the mapping, replay needs the matching
implementation or the saved floor.

### Publication, lifecycle and continuation

Generate and validate the complete layout before tearing down an existing grid.
The first consumer can register adjacent grids with distinct normalized bounds
today. Replacing an existing grid with the same normalized key requires removal
first. Failure to re-add leaves a gap and the old runtime handle stays stale.
Adopt the [named-grid replacement rules](named-grids-and-priority-lookup-plan.md)
when implemented. Name and Priority remain independent of generation inputs.
Record failure behavior through registration and host callbacks before promising
atomic replacement.

A generated layout may be persisted with its algorithm version/settings and
actual edited data. Do not serialize transient world identities as generation
seeds or promise that an unversioned seed regenerates identically after an
algorithm change. Teardown follows existing world/partition/pool lifetimes.

## Implementation Phases

### Review probe on develop, 2026-11-28

The [coordinate review](done/grid-coordinate-ranges-and-sectors-plan.md) records
the local source graph and placement checks. For a reproducible one-axis probe,
use `FromWorldFeature(42, 1, sectorX)` with sector X = 100,000,000 and
100,000,001. Start at local `(0,0,0)` in a 32×1×32 rectangular region. Each
`Next(4)` draw selects −X, +X, −Z, +Z in that order. Stay in place on an
out-of-bounds step. Count every draw and stop at 24 distinct cells including
the start, or 4,096 draws. Sort by `VoxelIndex.CompareTo` and hash the sequence
of unsigned one-byte X, Z pairs with SHA-256.

| Sector X | Draws | SHA-256 of the 24 local floor addresses |
| --- | ---: | --- |
| 100,000,000 | 149 | `9ec830bf369a53c48504f15f01fbeddfd1469f25b64b3087d5bd5adcd73ca9af` |
| 100,000,001 | 59 | `2a72ac7cb05f6c95f572263d7e70ea9e7be38b093b7c2c538b05ce50c23338a5` |

Release and ReleaseLean on net10.0 agreed. Sparse registration resolved all
floor addresses under either load order and both frame origins. Regenerating
the west region after unload reproduced the layout. These hashes describe the
original probe and now serve as regression controls for version 1.

### Phases 0 and 1 — Bounded walker and shared exits

[Generator regressions](../../tests/GridForge.Tests/Generation/RectangularWalkerTests.cs)
pin canonical standalone and streamed layouts and the exact move counts,
including the last permitted move. Cases include signed sector endpoints,
non-power-of-two lengths, overlapping connectors, rejected boundary moves,
impossible targets and an Int32.MaxValue-wide strip with a tiny budget.

[Materialization regressions](../../tests/GridForge.Tests/Generation/RectangularWalkerWorldTests.cs)
register adjacent sparse floors in both orders and two working frames. They
follow cardinal neighbors from interior to interior, trace the seam, remove and
regenerate a side and verify the route again. A failed generation leaves the
existing registration intact. The earlier [live Gravitas fixture](done/grid-coordinate-ranges-and-sectors-plan.md#live-gravitas-handoff)
covers actor movement on authored corridors. The maintained walker test
exercises the GridForge consumer with generated floors.

The measured fixture uses seed 42, width and length 32, start (16,0,16),
96 floor cells per region and 4,096 moves per region. West sector X=100,000,000
and its eastern neighbor choose row 1 and take 171 and 196 moves respectively.
At west sector X=−100,000,001 the seam row is 24 and the counts are 164 and 189.

### Phase 2 — Expand Only From Measured Need

- Evaluate bounded branching or room chunks using the same consumer. Preserve
  connectivity, deterministic ordering and hard work limits with all rejection
  work counted. Include their full generation and materialization costs.
- Record retain/defer decisions for other algorithms and representations. Remove
  superseded paths; do not keep comparison backends as permanent APIs.

### Verification of the first slice

Source-mode validation on develop used GridForge `7f929b7ec0ec` plus this
change, FixedMathSharp `8fdf889322f1`, SwiftCollections `4d22e574c8de` and
Chronicler `0281469ecc40`. Restore, build and test selected
`UseLocalLsfStack=true` and global `DisableTransitiveProjectReferences=true`,
with serialized sibling builds. The user guide contains the runnable
[registration example](../api/guides/Sparse-Grid-Storage.md#generate-connected-floor-with-shared-exits).

Each of the four library builds (netstandard2.1 and net10.0, Release and
ReleaseLean) reproduced all six replay fixtures on the .NET 10 runtime. The
net10.0 suites each passed 1,418 tests with 100% reported line, branch and
executable-method coverage (1,188 methods). DocFX built with warnings treated
as errors, and the guide example ran against the Release assembly. Independent
review checked the corridor count, PRNG state ownership, integer limits,
output lifetime and runtime version identity.

### Complete cost for two resident regions

On an i7-9700K running Windows x64 and .NET 10.0.10, three fresh processes
per variant ran five warmups and eleven measured pairs each. Timing used the
net10.0 DLLs with tiered compilation disabled and blocking workstation GC.
The fixtures used the positive sector pair above. Each sample generated both
layouts, created a world, registered both sparse grids, looked up all 192 cell
centers, traced the shared edge, verified its neighbor, removed both grids and
disposed the world. The control performed the same lifecycle with prebuilt
floor arrays. Each p95 is nearest-rank over 33 samples.

| Operation per pair | Release p50 / p95 (µs) | ReleaseLean p50 / p95 (µs) | Allocated bytes |
| --- | ---: | ---: | ---: |
| Generate layouts | 20.7 / 27.9 | 20.9 / 44.8 | 11,472 |
| Create world and register | 111.6 / 219.2 | 114.7 / 318.7 | 95,632 |
| Look up cells and check seam | 30.1 / 34.2 | 30.3 / 48.2 | 192 |
| Remove and dispose | 27.6 / 31.3 | 27.8 / 62.9 | 4,712 |
| Full lifecycle | 198.5 / 307.6 | 196.3 / 418.9 | 112,008 |
| Prebuilt control | 155.9 / 236.3 | 152.4 / 239.3 | 100,536 |

Both variants met the predeclared generation gates (1 ms p95, 128 KiB
allocated) and full-lifecycle gates (5 ms p95, 1 MiB allocated). The slowest
Lean sample took 3.50 ms end to end, including 2.91 ms in generation. Sparse
registration accounted for most of the median time and allocations.

Retention used 16 simultaneous pairs per process with two warm cycles and full
GC at each checkpoint. Median incremental retained memory was 3,120 bytes per
pair of floor arrays and 111,162 bytes per world with its arrays and grids.
All 16 worlds and 32 arrays became collectible after each disposal cycle.
The final process-wide delta was zero bytes in all six processes, within the
64 KiB warmed allowance. The first 16-pair cycle left 146,360–155,376 bytes
above its cold baseline. These results support keeping caller-owned arrays for
this fixture.
