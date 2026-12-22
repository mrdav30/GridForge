# Deterministic Procedural Grid Generation Plan

**Opened:** 2026-11-26

## Purpose And Status

**Status: complete on develop, 2026-11-29.** GridForge supplies the bounded
rectangular walker and shared X exits. A host combined that walker with
body-sized passages across both XZ axes and a shaft through physical Y layers.
The [volume handoff](#generated-volume-handoff) records the tests and links to
Trailblazer's navigation-map plan. The 3×3 room experiment remains an option for
hosts that need more space inside a region.

Provide a reproducible way to create useful layout data and materialize it
through existing GridForge ownership. The first recipe is a bounded rectangular
planar walker with connected floor output. Engine placement, visual dressing,
physics and navigation policy remain with their existing owners.

## Existing Owners

| Owner                                                                                                                                                                                 | Existing responsibility                                                      | Consequence for this feature                                                                             |
| ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------- |
| [GridConfiguration](../../../src/GridForge/Configuration/GridConfiguration.cs) and [NormalizedGridConfiguration](../../../src/GridForge/Configuration/NormalizedGridConfiguration.cs) | Offline normalization, local address validation and cell-prism queries       | Validate the generation domain before materializing a world.                                             |
| [GridWorld](../../../src/GridForge/Grids/Managers/GridWorld.cs)                                                                                                                       | Registration, unique normalized configuration keys, identity and publication | Register complete local floor addresses through the existing sparse overload.                            |
| [Sparse storage](../../site/guides/Sparse-Grid-Storage.md)                                                                                                                            | Bounds as address space, explicitly configured physical cells                | Missing cells are absent, not implicit blocked walls or empty dense cells.                               |
| FixedMathSharp `Random/DeterministicRandom.cs`                                                                                                                                        | Explicitly seeded deterministic random streams                               | Reuse the existing PRNG; do not add a local random implementation.                                       |
| [Partition contract](../../../src/GridForge/Spatial/VoxelPartition.cs)                                                                                                                | Host-defined voxel-local data and lifecycle                                  | Generation tags may drive host partition creation, without imposing a universal floor/wall partition.    |
| GridForge-Unity, Gravitas and Trailblazer                                                                                                                                             | Presentation, collision and navigation policy                                | Keep prefab/Tilemap placement, collider construction and traversal authoring outside the core generator. |

Use the existing [world/grid model](../../site/guides/Core-Concepts.md) and
[determinism rules](../../site/guides/Determinism-Snapping-and-Pooling.md). The
[coordinate-range plan](grid-coordinate-ranges-and-sectors-plan.md) owns broader
admission and sector design. This first recipe stays within an already
representable bounded domain; it does not wait for a sector system.

## Decisions And Scope

- **Selected:** one data-only rectangular planar recipe, followed by one sparse
  registration consumer and an engine-neutral usage example. A 32x1x32 region is
  the initial representative fixture, not a universal supported-size limit.
- **Selected:** explicit seed, algorithm/version identity and validated
  settings. A seed is not a complete persistence format for edited terrain or
  future algorithm versions.
- **Evaluated:** a second walker tip and small room chunks. Phase 2 below
  records the layout differences, costs and criteria for adopting either.
- **Selected for streamed regions:** generate a traversable connection across
  each edge designated open by the recipe. Start with two adjacent regions and
  one open edge. The standalone walker remains a useful single-region fixture.
- **Public contract:** `GridForge.Generation.RectangularWalker` lives in the
  existing GridForge package. Callers supply every setting and own the
  completed, sorted array.
  [Sparse grid storage](../../site/guides/Sparse-Grid-Storage.md#generate-connected-floor-with-shared-exits)
  shows the complete generation and registration calls.

- **Deferred:** hex, stacked 3D rooms, noise/biomes, world-scale route planning,
  progressive regeneration and runtime scheduling. Reopen each for a concrete
  consumer with a representative workload.
- **Excluded:** Unity engine APIs, rendering, arbitrary host callbacks while
  generating, simulation clocks, alternate occupancy indexes and duplicate
  active grid Names.

## Version 1 Caller Contract

`RectangularWalker.Generate` accepts a world seed, signed X sector, positive
width and length, layer-zero start, integer unique-cell target, move limit and
required west/east exits. The rectangular area must fit an Int32. A target of
one includes the start and can complete with zero moves. Generation uses local
indices. The caller normalizes its sparse grid configuration to validate
geometry at the chosen frame origin before publication.

Version 1 uses FixedMathSharp's `DeterministicRandom.FromWorldFeature`. Interior
feature key 1 takes the signed sector X reinterpreted as an unsigned 64-bit
index. Feature key 2 takes the lower signed sector of the shared X edge in the
same encoding. One unsigned 64-bit edge draw modulo the shared Z length selects
the exit row. Opening west at Int64.MinValue or east at Int64.MaxValue is
invalid. Matching seed, version, row length and aligned geometry let neighbors
agree independently of load order. Requested exits guarantee connectivity. The
walk can also reach other boundary cells.

The walker preflights the number of unique cells in the required corridors. Each
required corridor starts at the authored start and travels along Z then X, west
before east. The random walk starts again at the authored start, making one
cardinal proposal per draw in the order −X, +X, −Z, +Z. Rejected proposals stay
in place. Every attempted move costs one step, including connector revisits. The
successful result is copied and sorted by `VoxelIndex.CompareTo`.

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
Adopt the
[named-grid replacement rules](named-grids-and-priority-lookup-plan.md) when
implemented. Name and Priority remain independent of generation inputs. Record
failure behavior through registration and host callbacks before promising atomic
replacement.

A generated layout may be persisted with its algorithm version/settings and
actual edited data. Do not serialize transient world identities as generation
seeds or promise that an unversioned seed regenerates identically after an
algorithm change. Teardown follows existing world/partition/pool lifetimes.

## Implementation Phases

### Review probe on develop, 2026-11-28

The [coordinate review](grid-coordinate-ranges-and-sectors-plan.md) records the
local source graph and placement checks. For a reproducible one-axis probe, use
`FromWorldFeature(42, 1, sectorX)` with sector X = 100,000,000 and 100,000,001.
Start at local `(0,0,0)` in a 32×1×32 rectangular region. Each `Next(4)` draw
selects −X, +X, −Z, +Z in that order. Stay in place on an out-of-bounds step.
Count every draw and stop at 24 distinct cells including the start, or 4,096
draws. Sort by `VoxelIndex.CompareTo` and hash the sequence of unsigned one-byte
X, Z pairs with SHA-256.

| Sector X    | Draws | SHA-256 of the 24 local floor addresses                            |
| ----------- | ----: | ------------------------------------------------------------------ |
| 100,000,000 |   149 | `9ec830bf369a53c48504f15f01fbeddfd1469f25b64b3087d5bd5adcd73ca9af` |
| 100,000,001 |    59 | `2a72ac7cb05f6c95f572263d7e70ea9e7be38b093b7c2c538b05ce50c23338a5` |

Release and ReleaseLean on net10.0 agreed. Sparse registration resolved all
floor addresses under either load order and both frame origins. Regenerating the
west region after unload reproduced the layout. These hashes describe the
original probe and now serve as regression controls for version 1.

### Phases 0 and 1 — Bounded walker and shared exits

[Generator regressions](../../../tests/GridForge.Tests/Generation/RectangularWalkerTests.cs)
pin canonical standalone and streamed layouts and the exact move counts,
including the last permitted move. Cases include signed sector endpoints,
non-power-of-two lengths, overlapping connectors, rejected boundary moves,
impossible targets and an Int32.MaxValue-wide strip with a tiny budget.

[Materialization regressions](../../../tests/GridForge.Tests/Generation/RectangularWalkerWorldTests.cs)
register adjacent sparse floors in both orders and two working frames. They
follow cardinal neighbors from interior to interior, trace the seam, remove and
regenerate a side and verify the route again. A failed generation leaves the
existing registration intact. The earlier
[live Gravitas fixture](grid-coordinate-ranges-and-sectors-plan.md#live-gravitas-handoff)
covers actor movement on authored corridors. The maintained walker test
exercises the GridForge consumer with generated floors.

The measured fixture uses seed 42, width and length 32, start (16,0,16), 96
floor cells per region and 4,096 moves per region. West sector X=100,000,000 and
its eastern neighbor choose row 1 and take 171 and 196 moves respectively. At
west sector X=−100,000,001 the seam row is 24 and the counts are 164 and 189.

### Phase 2 — Compare bounded branching and room chunks

The production control and both experimental recipes use the two 32×1×32 regions
above, 96 cells per side, the same exit rule and the same 4,096-unit budget per
side. Only interior carving changed.

- **Branch.** After eight ordinary proposals, fork at the current tip. Give the
  second tip its own `FromWorldFeature(seed, 3, sectorX)` stream, using the same
  signed-key encoding as v1. Alternate one proposal per tip, starting with the
  second. Both tips carve the same floor.
- **Room.** At the start and after every eight ordinary proposals, inspect a
  centered 3×3 footprint in increasing Z, then X. Charge one unit per cell
  inspected, including revisits and the first rejection. Buffer the missing
  cells and insert them together only when all nine fit the bounds, remaining
  fill and budget. After a rejection the walker can use any remaining budget.
  The unit count describes recipe work. Elapsed time includes the successful
  insertions.

The seed sweep used seeds 0 through 31 and both sides of the positive shared
edge. Each of the resulting 64 regions reached exactly 96 unique connected cells
in canonical order for all three recipes. Regenerating at the exact work count
reproduced the layout. One unit below returned an empty floor. Every
materialized seed-42 variant passed the original cell lookup and seam checks.
For replay, hash each region's ordered X,Z byte pairs as in the original probe,
concatenate the 64 binary digests in seed order (west first), then take SHA-256.

| Recipe    | Corpus SHA-256                                                     |
| --------- | ------------------------------------------------------------------ |
| Version 1 | `c2aaa2ef02863663b381938d4b3f9816a610a47cc7802854f08502ae4a27c713` |
| Branch    | `dc2caa6e87bdc4cfadb636928f5b439f4ba52a31c8065a378e90638dfce52b5b` |
| Room      | `5ed00bd77e7712744aa38a31cd51397ac434597d8d631983a3d2118dccffeb88` |

| Median per 96-cell region                                     | Version 1 | Branch |  Room |
| ------------------------------------------------------------- | --------: | -----: | ----: |
| Charged work units                                            |     181.5 |    183 | 235.5 |
| Centers with a complete 3×3 floor                             |         8 |   11.5 |    24 |
| Cells with just one cardinal neighbor                         |         5 |      5 |     2 |
| Farthest cell from the required corridor (Manhattan distance) |        14 |     13 |    12 |

Branching extended the farthest reach in 20 of 64 regions and reduced it in 32.
Rooms increased the count of 3×3 centers in 62 of 64 regions and reduced dead
ends in 58. They consumed more work in 61. Required corridors count towards the
same fill, so wider interiors spend cells that could otherwise extend the
layout.

**Decision.** Keep version 1 as the production walker. This fork schedule gave
no consistent gain in reach. Retain the 3×3 room recipe as the first candidate
for a host that needs local turning or encounter space. A host that needs to
move a wider unit between regions also needs an explicit corridor and opening
width. None of the 32 seed pairs offered a cardinal center-to-center route
between starts for a 3×3 footprint, across any of the three recipes.

#### Body clearance on the generated floors

On the positive and negative seed-42 pairs, register both regions and run
`GridTracer.TraceNavigationBodyInto` for stationary placements and for cardinal
moves from the west start. Use unit cell spacing and a vertically centered
cylinder of height ½. At radius ¼ the unit could reach all 192 cell centers and
cross the seam in every case. At radius ¾ the positive pair admitted 12
stationary centers for v1, 14 for the branch and 37 for rooms. The negative pair
admitted 7, 22 and 49 respectively. All six wider-body seam sweeps returned
`IncompletePhysicalCoverage`. These sweeps exercise physical coverage along the
tested segments. A host still owns movement and media.

![Seed 42 layouts with the same shared exit. The wider unit fits at 12 centers in version 1, 14 with a fork and 37 with rooms.](../figures/walker-shared-exit-comparison.png)

#### Cost on the shared-exit fixture

GridForge `f9d380ef1791`, FixedMathSharp `8fdf889322f1`, SwiftCollections
`4d22e574c8de`, Chronicler `0281469ecc40` and Trailblazer `85c123a32212` were on
develop. Builds used `UseLocalLsfStack=true`, global
`DisableTransitiveProjectReferences=true` and serial sibling builds. The .NET 10
comparison host reproduced the same addresses and work counts with each of the
four library payloads (Release/Lean × net10.0/netstandard2.1). The additional
816-case check covered strips, small domains, every X exit mask, zero seed,
exact budgets and connected, complete floor or empty failure. Both local
variants passed all 1,418 GridForge tests and the strict line, branch and
executable-method coverage gate (1,188 methods). The sparse-grid guide built
with DocFX warnings treated as errors.

Timing used the same host, inputs and lifecycle as the first slice below. Each
recipe and family ran in three fresh processes with five warmups and eleven
measured pairs per process. Recipe order rotated. All 198 samples completed.
Values are nearest-rank p95 in µs, using the net10.0 payloads.

| Phase per pair             | Version 1 | Branch |  Room |
| -------------------------- | --------: | -----: | ----: |
| Release generation         |      23.0 |   23.2 |  28.9 |
| Release full lifecycle     |     199.3 |  232.6 | 212.5 |
| ReleaseLean generation     |      23.6 |   25.3 |  45.7 |
| ReleaseLean full lifecycle |     205.7 |  220.1 | 249.1 |

All met the existing 1 ms generation and 5 ms lifecycle p95 gates. The slowest
full sample was 268.5 µs (Lean branch). Generation allocated 11,472 B per pair
for every recipe. The full lifecycle allocated 112,008 B for v1 and branch, and
112,072 B for rooms. The respective prebuilt controls allocated 100,536 B,
100,536 B and 100,600 B. All layouts retained 3,120 B per pair. With both sparse
grids resident the corresponding world and layouts retained 111,162 B, 111,162 B
and 111,258 B. All 18 retention runs returned to their warmed baseline after
disposal and release of the layout arrays.

#### North/south and free movement

The v1 walk already takes ±Z steps inside a region. Its sector address and
guaranteed exits cover only X. For north/south streaming, the adjoining sectors
need to agree on a **column** at the Z seam, just as west/east sectors agree on
a row. Rotating a one-axis strip alone cannot generate the middle region of an
east-then-north route.

A host probe placed three 16×1×16 sparse regions at signed sector addresses
(−1,−1), (0,−1), (0,0). With seed 42, both sides of each edge independently
selected X-seam row 10 and Z-seam column 13. To reproduce the private probe key,
draw one word from `FromWorldFeature(42, axis, lowerX)` (axis 3 for X, 4 for Z),
then one from `FromWorldFeature(word, 0, lowerZ)`. Reinterpret signed
coordinates as UInt64. The offset is one plus the second word modulo 14, keeping
the exit clear of corners. The probe joined each opening to its local center
with a one-cell corridor. All 92 forward and return sweeps of a radius-¼,
height-1 body succeeded in each registration order in both build families. A
radius-¾ sweep at the Z seam reported incomplete physical coverage. At a
separate four-sector corner a diagonal sweep required a cell from each sector;
unloading a side sector invalidated the crossing while both endpoints were still
present.

This one-cell turn motivated the
[multilayer fixture](#generated-volume-handoff). The
[two-sector window](grid-coordinate-ranges-and-sectors-plan.md#resident-window-and-handoff-policy)
was measured for an actor with a known next leg. Free movement requires
residency for the possible next swept footprint and time to prepare it.

### Verification of the first slice

Source-mode validation on develop used GridForge `7f929b7ec0ec` plus this
change, FixedMathSharp `8fdf889322f1`, SwiftCollections `4d22e574c8de` and
Chronicler `0281469ecc40`. Restore, build and test selected
`UseLocalLsfStack=true` and global `DisableTransitiveProjectReferences=true`,
with serialized sibling builds. The user guide contains the runnable
[registration example](../../site/guides/Sparse-Grid-Storage.md#generate-connected-floor-with-shared-exits).

Each of the four library builds (netstandard2.1 and net10.0, Release and
ReleaseLean) reproduced all six replay fixtures on the .NET 10 runtime. The
net10.0 suites each passed 1,418 tests with 100% reported line, branch and
executable-method coverage (1,188 methods). DocFX built with warnings treated as
errors, and the guide example ran against the Release assembly. Independent
review checked the corridor count, PRNG state ownership, integer limits, output
lifetime and runtime version identity.

### Complete cost for two resident regions

On an i7-9700K running Windows x64 and .NET 10.0.10, three fresh processes per
variant ran five warmups and eleven measured pairs each. Timing used the net10.0
DLLs with tiered compilation disabled and blocking workstation GC. The fixtures
used the positive sector pair above. Each sample generated both layouts, created
a world, registered both sparse grids, looked up all 192 cell centers, traced
the shared edge, verified its neighbor, removed both grids and disposed the
world. The control performed the same lifecycle with prebuilt floor arrays. Each
p95 is nearest-rank over 33 samples.

| Operation per pair           | Release p50 / p95 (µs) | ReleaseLean p50 / p95 (µs) | Allocated bytes |
| ---------------------------- | ---------------------: | -------------------------: | --------------: |
| Generate layouts             |            20.7 / 27.9 |                20.9 / 44.8 |          11,472 |
| Create world and register    |          111.6 / 219.2 |              114.7 / 318.7 |          95,632 |
| Look up cells and check seam |            30.1 / 34.2 |                30.3 / 48.2 |             192 |
| Remove and dispose           |            27.6 / 31.3 |                27.8 / 62.9 |           4,712 |
| Full lifecycle               |          198.5 / 307.6 |              196.3 / 418.9 |         112,008 |
| Prebuilt control             |          155.9 / 236.3 |              152.4 / 239.3 |         100,536 |

Both variants met the predeclared generation gates (1 ms p95, 128 KiB allocated)
and full-lifecycle gates (5 ms p95, 1 MiB allocated). The slowest Lean sample
took 3.50 ms end to end, including 2.91 ms in generation. Sparse registration
accounted for most of the median time and allocations.

Retention used 16 simultaneous pairs per process with two warm cycles and full
GC at each checkpoint. Median incremental retained memory was 3,120 bytes per
pair of floor arrays and 111,162 bytes per world with its arrays and grids. All
16 worlds and 32 arrays became collectible after each disposal cycle. The final
process-wide delta was zero bytes in all six processes, within the 64 KiB warmed
allowance. The first 16-pair cycle left 146,360–155,376 bytes above its cold
baseline. These results support keeping caller-owned arrays for this fixture.

## Generated volume handoff

Three 16×7×16 sparse regions gave a unit room to move east, climb four cell
heights, turn north and descend. The recipe lives in the host. Its signed sector
address, passage cross-section and elevations can vary independently of the
public walker version. The
[three-layer registration example](../../site/guides/Sparse-Grid-Storage.md#give-a-generated-region-physical-height)
shows the smaller case using only public APIs.

![Physical cells at Y=1 and Y=5, with the unit's elevation over the generated east-then-north route.](../figures/generated-volume-route.png)

### Reproduce the physical fixture

1. Use seed 42 and local center (8,1,8). For the host's volume recipe version 1,
   take one word from `FromWorldFeature(42, 5, unchecked((ulong)sectorZ))`.
   Supply that word as the world seed to walker v1 with the signed sector X,
   local start (8,0,8), a 24-cell target and no v1 exit flags. Repeat the
   completed floor at local Y=0,1,2.
2. Derive the openings with the lower-sector and axis rule in
   [north/south and free movement](#northsouth-and-free-movement). X faces meet
   at Y=1, Z faces at Y=5. Visit the requested faces in west, east, south, north
   order. Start each leg at the local center, change elevation first, then move
   to its tangent offset, then to the face. Around every center on the leg,
   visit a 3×3×3 cube of addresses (Z, Y, X in ascending order). Clip at region
   bounds.
3. Charge the original walker moves and one work unit per visited address,
   including duplicates and clipped cells. Count only the distinct in-bounds
   addresses towards capacity. Return the sorted union only after successful
   completion. The fixture allowed 16,384 work units and 1,792 output cells per
   region. Forty valid coordinate/mask cases reproduced the exact union and
   accepted their exact limits. One unit or one cell below yielded empty output.
   All 24 outward masks at the tested signed limits failed before work.

| Sector (X,Z) | Required faces | Physical cells | Work units | SHA-256 of sorted X,Y,Z byte triples                               |
| ------------ | -------------- | -------------: | ---------: | ------------------------------------------------------------------ |
| (−1,−1)      | East           |            123 |        385 | `5d8b76e5ae81cb39939ccf48a387c5fedd44d30e75a668f33623b676ade1e5ea` |
| (0,−1)       | West, north    |            303 |        884 | `b7e50334ef93762f8f82b3662558e4ffa39dac3cda5fb7ba6ab7c119fe3ca462` |
| (0,0)        | South          |            231 |        604 | `f332f18beb54d9e8a9b3142afd46ea935497bebbb094cd4eef1c7581cea8233d` |

### What crossed the seams

A centered upright body of radius ¾ and height 1½ completed all 54 cardinal
moves and the return trip. Starting instead at sector (99,999,999,−100,000,001)
gave 56 moves each way. Both registration orders and a regenerated middle sector
passed. Across those cases, each of the four local GridForge assemblies
completed 880 swept steps, including 128 vertical steps, on the .NET 10 host.
Restricting a six-neighbor search to Y≤2 disconnected the endpoints in both
fixtures, even for a point-sized unit.

Removing middle-sector local cell (9,3,8) broke the ascent while its two
centerline endpoints remained present. A radius-1¾ body at the northern seam
also reported `IncompletePhysicalCoverage`. A height-3½ body extended beyond the
resident prisms. Together these cases make the approach width, turn and headroom
part of the generation contract for a given unit. The earlier two-sector
residency result applies to its guided horizontal route. These three regions
demonstrate the turn and climb without selecting a general resident-window size
or a six-face XYZ sector recipe.

### Consumer ownership

**Trailblazer.** Bind a spatial navigation map to the registered configuration.
The host assigns compatible Gas/Fly or Liquid/Swim semantics, policy and body
clearances. Trailblazer owns publication, guide acquisition, controller motion
and invalidation on unload. Its
[generated-grid navigation-map plan](https://github.com/mrdav30/Trailblazer/blob/develop/docs/feature-work/generated-grid-navigation-map-plan.md)
defines the runnable example, A*/Flow and streaming acceptance cases.

In the smaller guide example, seed 42 yielded nine columns and 27 physical
cells. A spatial map with a uniform Gas/Fly or Liquid/Swim default gave A* a
valid ascent and descent for a radius-¼, height-½ body. Removing the middle
layer left 18 physical cells and both algorithms reported `NoPath`. With the
middle layer present, Flow reported `Stale` for that same connected map in both
families. Trailblazer traced this to an absent sparse coverage address on a
candidate edge.
[TRB-Issue-162](https://github.com/mrdav30/Trailblazer/blob/develop/docs/feature-work/issue-tracker.md#trb-issue-162---an-absent-sparse-coverage-cell-makes-volume-search-report-stale)
tracks the defect at the navigation owner.

**Gravitas.** The 3D partition provider indexed a dynamic radius-¾ sphere on the
same 657 physical cells. Starting empty, partitions acquired collider membership
as the body moved. In either load order, the sphere completed the outward and
return route in 216 simulation ticks, including both horizontal seams and the
vertical legs. Deactivation cleared the memberships. Grid unload detached the
retained empty partitions. The host supplies collision geometry and movement
forces when the scenario calls for them.

The parallel-ray control exposed a separate query defect. A ray through the
sphere center and parallel to the sector face can miss even while both adjacent
partitions hold the collider. A perpendicular ray hits. One dense grid with the
same cells also hits. The minimized two-grid case and acceptance controls are
tracked by
[Gravitas GRV-Issue-160](https://github.com/mrdav30/Gravitas/blob/develop/docs/feature-work/issue-tracker.md#grv-issue-160).

The wrap-up ran on Windows with local develop sources for GridForge
`537c66d3f3a3`, Trailblazer `85c123a32212`, Gravitas `b100bc9cd221`,
FixedMathSharp `8fdf889322f1`, SwiftCollections `4d22e574c8de` and Chronicler
`0281469ecc40`. Source builds used `UseLocalLsfStack=true`, global
`DisableTransitiveProjectReferences=true` and serial sibling builds. GridForge
passed 1,418 tests and strict line, branch and executable-method coverage in
each Release family. The three-layer example ran against the Release assembly
and DocFX built with warnings treated as errors.
