# Grid Coordinate Ranges And Sectors Plan

**Opened:** 2026-11-26

## Purpose And Status

**Completed:** 2026-11-28. GridForge enforces finite-grid admission for
rectangular grids and both hex orientations. The streamed-world consumer keeps
two adjacent unit rectangular sectors active for one actor on a known route.
Gravitas and top-down Trailblazer share the same bounded world. The host owns
the durable coordinates, residency choice and waypoint handoff. Existing public
APIs cover this workload. See the
[resident-window decision](#resident-window-and-handoff-policy) and the
[host guide](../../site/guides/Determinism-Snapping-and-Pooling.md#streaming-beyond-the-range-of-one-world).

## Existing Coordinate Contract

Each `VoxelGrid` already has topology-local indices and world-space bounds. Two
grids can contain local `(0,0,0)` at distinct world positions: rectangular
projection adds `BoundsMin` to the metric-scaled index, while hex projection
adds the quantized axial offset. Hosts can author grids around a local origin
and translate their configurations before registration while arithmetic fits.

[RectangularPrismTopology](../../../src/GridForge/Grids/Topology/RectangularPrismTopology.cs),
[HexPrismTopology](../../../src/GridForge/Grids/Topology/HexPrismTopology.cs)
and [WorldVoxelIndex](../../../src/GridForge/Spatial/WorldVoxelIndex.cs) are the
current owners. Voxel identity includes world allocation, grid slot, grid
generation and local index. Runtime tokens are not persistent sector or content
identifiers.

The [named-grid plan](named-grids-and-priority-lookup-plan.md) owns
Name/priority, registration identity and overlap precedence. Current runtime
registration still rejects duplicate normalized geometry keys; the selected
named configuration model will permit differently named grids with matching
geometry. Sector grouping must not independently bypass Name uniqueness or
invent another position-selection policy. Reuse the accepted contract when it is
implemented.

[GridConfiguration.TryNormalize](../../../src/GridForge/Configuration/GridConfiguration.cs)
checks topology, metrics, dimensions and the `Int32.MaxValue` address-count
ceiling. On uniform axes it also validates exact outward snapping and the full
center-to-center span. The
[determinism guide](../../site/guides/Determinism-Snapping-and-Pooling.md) makes
unsaturated intermediates an explicit condition for hex projection. The
rectangular path also uses finite intermediate spans. Accepted centers do not
automatically prove that complete prisms, padded bounds, query offsets or
distances fit.
[GridCellGeometry](../../../src/GridForge/Grids/Topology/GridCellGeometry.cs)
already rejects unrepresentable exact geometry through checked construction.

FixedMathSharp owns checked arithmetic. Reuse `Fixed64.TryAdd`, `TrySubtract`,
`TryMultiplyAdd` and other suitable existing operations before proposing a new
upstream primitive. Its anchors preserve geometry in explicit frames; they do
not establish a GridForge sector-routing or persistent-world contract.

## Separate The Decisions

| Need                                             | Candidate ownership                                                       | Decision before implementation                                                                                  |
| ------------------------------------------------ | ------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------- |
| Reject unsupported finite-grid arithmetic        | GridForge configuration/topology admission, using FixedMathSharp          | Define the supported operation domain and observable failure; do not silently clamp.                            |
| Group grids for loading, persistence or interest | Existing host/world orchestration unless a core consumer proves otherwise | Establish membership, lifecycle and routing needs; a sector label alone changes no numeric range.               |
| Represent positions beyond one Fixed64 chart     | Reusable arithmetic upstream; spatial identity/routing in GridForge       | Retain an integer sector address plus bounded local values; do not require a global Fixed64 sum.                |
| Translate a live simulation origin               | Coordinated host, GridForge and affected physics/navigation owners        | Specify atomic translation, invalidation and continuation; this is distinct from grouping or offline placement. |

Model the first consumer with a durable signed integer sector address, a stable
content/grid key and bounded local coordinates. Keep adjacent resident grids in
one bounded `GridWorld`, so existing queries, physics and navigation agree on
one frame. A host can prototype this mapping with the existing registration API.
It does not require a new parent object for every `VoxelGrid`.

### Review evidence on develop, 2026-11-28

The Windows net10.0 probes used GridForge `9bca97f4a161`, FixedMathSharp
`8fdf889322f1`, SwiftCollections `4d22e574c8de` and Chronicler `0281469ecc40`
with local source references. Results matched in Release and ReleaseLean. The
filtered normalized configuration, cell geometry, sparse grid and mixed topology
neighbor suites passed 153 tests per configuration.

| Probe                                                                                | Observed result                                                                                                                                                                                                                              |
| ------------------------------------------------------------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Rectangular sparse grid, X centers from −256 to +256, width 128, one Y and Z address | Normalization returned the expected five X addresses and the last center round-tripped.                                                                                                                                                      |
| Same setup, X centers from −1,500,000,000 to +1,500,000,000                          | Exact width is 23,437,501. Normalization returned 16,777,217. Registering only its reported last address succeeded. Lookup at +1,500,000,000 returned that cell, centered one Fixed64 raw unit below 647,483,648.                            |
| Unit singleton at X = `Fixed64.MinValue`, then at `MinValue + 1` world unit          | Both centers registered and resolved. Exact prism construction failed at the minimum and succeeded one unit inward. A singleton at zero with width one world unit plus one raw unit also registered, but its half-width was unrepresentable. |
| Width-two rectangular singleton with requested X bounds `0..0`, `1..1`, then `2..2`  | Normalized X counts were 1, 2 and 1. Translating bounds by one unit changes the lattice under outward snapping.                                                                                                                              |

The coarse rectangular span exceeds Fixed64 during endpoint subtraction even
though both endpoints and the exact cell count fit. It gives Phase 1 a
regression target for stronger admission. A successful descriptor should have
exact dimensions and round-trippable centers. Reject inputs before publication
when the whole mapping cannot meet that contract. Keep the existing checked
failure for exact prisms unless a consumer requires stricter geometry and the
narrower metric domain is explicitly adopted.

For the streaming probe, two 32×1×32 unit grids had logical X sector addresses
100,000,000 and 100,000,001. Their local origins denote logical X cell centers
3,200,000,000 and 3,200,000,032. For these adjacent keys the host computed
`(sectorX - anchorSectorX) * 32` as an integer. Anchoring at the west sector
placed the origins at X = 0 and 32. Reconstructing in a new world anchored at
the east sector placed them at −32 and 0. Each grid retained local `(0,0,0)`.
Both load orders resolved every
[generated floor cell](deterministic-procedural-grid-generation-plan.md).
Unloading and reloading the west grid reproduced its floor and rejected its
previous voxel handle. In a separate authored fixture, west local `(31,0,16)`
and east local `(0,0,16)` resolved as neighbors in both directions under both
anchors and load orders. [Phase 2](#live-gravitas-handoff) follows a moving
actor through a generated opening and a change of frame.

## Phase 0 — Numeric Admission And Scenario Selection

- [x] Inventory configuration normalization, center projection, exact cell
      prisms, spatial-index bounds, padded coverage, relative offsets and
      nearest/distance calculations. Follow rectangular and both hex
      orientations, dense/sparse storage and planar/spatial callers.
- [x] Separate documented unsupported arithmetic from desired stronger
      admission. Record which operations a successful configuration must support
      and which queries retain independent checked failure. Do not imply that
      arbitrary query radii or distances become safe merely because registration
      succeeds.
- [x] Capture a small ordinary baseline and boundary counterexamples without
      materializing enormous grids. Use normalized descriptors and explicit
      sparse addresses where suitable. Classify failures against the current
      supported contract before calling them implementation defects.
- [x] Reproduce the coarse rectangular span using a single physical sparse cell
      and compare the observed dimensions and endpoint with exact arithmetic.
- [x] Select and exercise adjacent streamed regions beyond absolute Fixed64
      range, including repeated local origins, seam lookup and grid reload.
- [x] Set limits for the selected host's resident window, largest query reach
      and simultaneous active regions. Specify the host state to persist at
      handoff.
- [x] Select stronger finite-grid admission as the first production slice. Reuse
      checked lower-stack operations and record any specific missing primitive
      discovered while implementing the contract.

## Phase 1 — Prove Supported Finite Grids

### Uniform axes

Rectangular X/Y/Z and hex layer Y share exact lattice snapping and inclusive
counts. Normalization orders restored corners before snapping. An out-of-range
endpoint, positive span beyond Fixed64, or address count beyond Int32 fails
before storage preparation, slot/generation allocation and change publication.
An admitted grid uses the same descriptor for sparse input validation and live
dimensions. The
[range guide](../../site/guides/Determinism-Snapping-and-Pooling.md#finite-coordinate-ranges)
describes the caller contract and migration.

The original coarse-span regressions failed on all three rectangular axes and
both hex layer orientations. At spacing 128, a point one raw unit below or above
a cell boundary also exposed premature rounding in floor/ceiling and lookup. The
runtime now uses exact uniform-axis floor and outward snapping for these
mappings. Center lookup and full prism construction still have distinct
representability requirements.

The spatial index registers center bounds and adds a contact envelope when
representable. Scan dimensions are bounded by the admitted address count. Padded
trace bounds and distance comparisons have query-specific intermediates. The
nearest-grid probe reproduced a separate squared-distance ordering failure,
tracked as
[GF-Issue-020](../issue-tracker.md#gf-issue-020--closest-grid-can-select-the-farther-of-two-distant-grids).

### Verification on local develop, 2026-11-28

The candidate was tested on Windows with .NET SDK 10.0.302 against GridForge
`b220bc3c9325` plus this change and the FixedMathSharp, SwiftCollections and
Chronicler revisions recorded above. Serial local-stack builds passed for
`netstandard2.1` and `net10.0` in Release and ReleaseLean. The full net10.0
suites passed 1,358 tests each. Fresh strict coverage in each variant covered
all 9,588 lines, 4,383 branches and 1,177 executable methods. DocFX built with
warnings treated as errors.

Independent arbitrary-precision comparisons checked exact admission, snapped
endpoints and dimensions in 20,810 rectangular cases. A separate 3,264-case
matrix checked rectangular and hex vertical inputs. Focused Release consumer
tests passed for Trailblazer context/binding (22, `ac2564bc9b2c`) and Gravitas
context/partition/extreme sparse sweeps (43, `7702d822c94c`).

The existing Release BenchmarkDotNet ShortRun workloads ran three measured
iterations each on the same local stack. Registering the 64 adjacent grids
averaged 4.077 ms before and 2.085 ms after, with 1.02 MB allocated per batch in
both runs. The warm `TraceLine` workload averaged 166.7 µs before and 79.43 µs
after, with 424 B allocated in both. These are short local measurements. Sharing
the uniform-axis arithmetic and removing repeated dimension calculation added
one internal source file and five net runtime source lines, including comments
and XML.

### Horizontal hex projection and GF-Issue-020

On GridForge `1d394c1ca344`, a query from zero with singleton grids at X =
100,000 and 50,000 selected the farther grid when it was registered first. Both
squared distances saturated. The same ordering error was reproduced for physical
voxels, including sparse tree queries and offsets whose squared distances round
to zero. Regression tests now exercise both registration orders, planar and
spatial queries, and genuine ties. Bounds queries compare the clamped points,
and voxel queries compare physical centers. The rounded squared distance can
rule out a candidate when the gap exceeds three raw units (at most half a unit
of rounding per component per candidate). FixedMathSharp's exact comparison
resolves closer scores and saturation ties.

Both hex orientations now validate the quantized basis and the furthest selected
axial corner during admission. Projected offsets increase monotonically over the
nonnegative local address rectangle. Checking the furthest offset and its
translation guarantees that all intermediate centers fit in the same frame. The
tolerance for a non-authored axial corner and the independent checked prism
contract remain applicable. The immutable topology reuses its basis for
subsequent inverse and forward projection.

Before the fix, both orientations admitted a radius of 800,000,000 despite an
unrepresentable tripled radius. They also admitted the ±1,500,000,000 span at
radius 128 and a translated far center 35 raw units beyond the maximum.
Independent integer oracles checked 17,880 authored corners and 38,792
non-authored inputs, including tiny radii, repeated normalization and translated
extrema. Before the fix 354 authored and 9,970 non-authored cases disagreed. The
candidate matched all 56,672.

Nearest lookup on a bounded hex grid also needs a physical-center comparison at
slanted edges. For example, with pointy-top radius two raw units and local
addresses Q = 0..6, R = 0..8, querying at horizontal raw offset (−99, 3) used to
select (0,1) although the origin was closer. The corrected lookup considers the
closest staggered rows and projects onto the exposed column edges. Odd raw
widths require at most four collinear row sequences per edge. The search cost is
bounded independently of the grid dimensions. Independent integer oracles
verified 12,600 queries against enumerated centers and 9,720 edge queries with
`Int32.MaxValue` possible rows. Maintained regressions cover a two-billion-row
edge without allocating its voxels.

### Horizontal projection and closest-query verification

Windows local-source builds on develop passed for both target frameworks.
Release and ReleaseLean each passed 1,384 tests and covered all 9,602 reported
lines, 4,437 branches and 1,178 executable methods. DocFX passed with warnings
treated as errors. The three new internal source files and the removal of
redundant storage distance outputs and projection arithmetic added 89 net
runtime source lines, including comments.

The following are local Release measurements against `1d394c1ca344` on the same
sibling revisions listed above. The first three rows use the existing
BenchmarkDotNet closest-query ShortRun workloads. The pointy lookup ran twice
per version with tiering disabled, alternating versions in the same benchmark
payload with only GridForge.dll exchanged. All four workloads measured zero
managed allocation. The final three rows show the range of median times across
both orientations on 32×64 and 1×512 dense grids, with zero allocation across
every 4,096-query batch.

| Warm operation                           |    Committed |    Candidate |
| ---------------------------------------- | -----------: | -----------: |
| Sparse closest configured voxel workload |      7.36 µs |      5.94 µs |
| World closest grid bounds workload       |       641 ns |       520 ns |
| World closest grid and voxel workload    |     1.892 µs |     1.894 µs |
| Pointy world-to-index, 65,536 lookups    | 6.69–6.74 ms | 5.62–5.64 ms |
| Dense hex closest, exact center          |   119–126 ns |   111–119 ns |
| Dense hex closest, interior offset       |   150–158 ns |   144–152 ns |
| Dense hex closest, exterior offset       |   152–167 ns |   643–649 ns |

For the dense closest probe use radius 2, unit layer height and a fixed seed
(31079). Draw resident cells uniformly for centers and near-interior offsets.
For exterior lookups alternate the two column edges and place the query 7–17
units outward along its row. Warm four batches and take the median of five with
tiering disabled. The old exterior lookup returned incorrect winners in all four
workloads. The initial exact edge search cost about 0.5 µs more per exterior
query.

Trailblazer passed 136 Release context, binding, hex and closest-query tests.
Gravitas passed all 43 focused world-context, partition and extreme sparse-span
tests. A broader Gravitas selection passed 165 of 174. Swapping only the
GridForge assembly back to the committed baseline reproduced all nine failures
at the same setup assertions. Those fixtures request unit rectangular grids
ending at `Fixed64.MaxValue`, whose outward-snapped positive endpoint cannot
fit. Their collider assertions never run. Gravitas tracks the fixture migration
as `GRV-Issue-159`.

### Exterior closest-query optimization

The follow-up used the same 4,096-query batches on both orientations and grid
shapes. Two runs per version alternated the committed `d745587d1ddd` assembly
and the candidate in an otherwise identical Release payload. The table gives the
range of batch medians in nanoseconds per query. Every batch allocated zero
managed bytes.

| Radius                 | Lookup        |   Committed |   Optimized |
| ---------------------- | ------------- | ----------: | ----------: |
| 2                      | Exterior      |     643–686 |     298–315 |
| 2                      | Center        |     110–118 |     104–113 |
| 2                      | Near interior |     144–160 |     139–158 |
| 2 plus three raw units | Exterior      | 1,783–1,856 | 1,139–1,236 |
| 2 plus three raw units | Center        |     117–123 |     113–122 |
| 2 plus three raw units | Near interior |     155–165 |     153–171 |

An exterior point can skip the candidate rows when it lies beyond each of their
endpoints on the same side. With even raw width the entire column edge is
straight. The search estimates the nearest row and accepts it when its distance
is strictly smaller than each existing neighbor's distance. Otherwise it
projects onto the exact edge direction using FixedMathSharp. Odd raw widths use
that projection for each of up to four straight sequences. Exact midpoint
comparisons preserve the original winner on ties.

An independent integer oracle verified the closest distance in 379,782 cases,
including 131,530 queries outside the grid bounds and 16,896 on billion-scale
grids. The selected cell indices also matched the committed build in every case,
including 14,279 ties.

The sparse nearest-voxel traversal now drains pending subtrees and descends the
nearer child until it reaches a leaf or can prune both children. The large
sparse closest-voxel BenchmarkDotNet ShortRun measured 6.54 µs per query,
compared with 6.55–6.61 µs in the committed runs. All runs reported zero
allocation.

Release and ReleaseLean each passed 1,386 GridForge tests on local develop with
full reported line, branch and executable-method coverage. The affected
Trailblazer seam, baseline rebuild, endpoint resolution and maintenance suites
passed all 217 Release tests.

- [x] Define success and failure for normalization and registration, including
      output validity and whether a checked failure returns false or throws.
      Preserve existing defaults and ordinary valid configurations. Make any
      intentional narrowing of supported input explicit and document migration.
- [x] Validate before publication. Rejected input must not consume a grid slot
      or generation, publish events, change versions/counts, retain storage or
      partially attach to the spatial index. Audit actual existing failure
      mutation before strengthening this into a new atomicity guarantee.
- [x] Reuse lower-stack arithmetic and topology owners. Check full cell extents,
      hex basis/projection and cube coordinates, snapping/padding and supported
      index conversions; checking only bounds endpoints or voxel centers is
      insufficient. Never make saturation an implicit coordinate mapping.
- [x] Add focused uniform-axis regressions with independent expected dimensions,
      positions and geometry. Exercise each axis, negative bounds, raw-unit
      neighbors, zero/invalid metrics, tiny/large metrics, dimension limits,
      extrema and restored configuration paths. Rejection must preserve world
      state; subsequent ordinary registration and queries must still work.
- [x] Review the first working slice independently before expanding. Run real
      lookup/coverage/index callers, preserve warm allocation and measure
      affected registration/query costs. Record net runtime growth, new files
      and removed duplicate arithmetic. Stop rather than spreading guards
      without a coherent supported-domain contract.

## Phase 2 — Prove A Streamed Large World

Start with the two-sector consumer above. Promote only the addressing and
routing that consumers need to share. Keep residency, content generation and
persistence policy with the host. Changing the active frame during a running
simulation requires an explicit handoff or a coordinated rebase.

### Rectangular working-frame contract

The host fixtures use a signed 64-bit sector X and a Q32.32 local X in the
half-open interval [0, 32). Z is a bounded row in the unit XZ grid and Y is
layer zero. The same scalar arithmetic applies independently to a rectangular
axis of width 32. The fixtures cross only X seams.

| Operation               | Exact rule for one axis                                                                                                                                                                                                                                                                                                                       |
| ----------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Normalize               | Carry the floor of local X divided by 32 into the sector using checked addition. Keep the nonnegative remainder. Thus −1, −32 and −33 from sector zero become (−1, 31), (−1, 0) and (−2, 31). One Fixed64 raw unit below local zero belongs to the preceding sector.                                                                          |
| Place a canonical point | Subtract the anchor sector from the point sector using checked integer arithmetic. A delta from −67,108,864 through +67,108,863 permits **every** canonical local X. Multiply by 32, convert the fitting integer origin to Fixed64 and use `Fixed64.TryAdd` to add local X. Reject an out-of-range delta before converting.                   |
| Admit an interaction    | Check the bounds of the actual request in the chart. At the minimum representable center, a unit cell's exact prism already fails. At the maximum point, adding one raw unit fails. Even two representable points can have an unrepresentable displacement. A neighboring sector key also needs checked addition at the signed 64-bit limits. |

This avoids ever forming the absolute Fixed64 position. In Q32.32, one sector is
`1L << 37` raw units. For a signed raw local value, an arithmetic shift right by
37 gives the floor carry and the low 37 bits give the remainder. The host can
reject overflow before publishing the new position. World and grid generation
tokens stay outside the durable address.

The Windows develop probe checked 165 normalizations and 2,310 projections in
each of Release and ReleaseLean. Its independent oracle formed the absolute raw
value in `BigInteger`, took the Euclidean quotient and remainder, and checked
the exact relative value against the signed 64-bit raw range. The inputs
included signed sector extrema, both relative-chart limits and their outer
neighbors, local raw extrema, and both sides of exact sector boundaries. Every
successful projection normalized back to the same durable point. GridForge's
exact prism query and FixedMathSharp's checked arithmetic supplied the
interaction-boundary controls. A production resident-window size still depends
on the host's largest query or movement.

### Live Gravitas handoff

The first consumer can use a **new world at a completed physics tick**. Keep an
application tick, logical sector and local actor state. Rebuild the resident
terrain, initialize the body in the new frame and reacquire partition and query
identities there. The new Gravitas context starts at frame zero. A consumer that
schedules work by physics frame needs an explicit epoch mapping.

**Portable fixture.** Use 32×1×32 sparse rectangular sectors with unit cells.
Choose west sector X = 100,000,000 or −100,000,001 and its eastern neighbor. In
either sector `k`, derive the west and east exit rows with
`DeterministicRandom.FromWorldFeature(42, 2, unchecked((ulong)lowerX)).Next(32)`,
using `lowerX = k - 1` and `k` respectively. Carve X = 0..16 on the west row, X
= 16..31 on the east row, and connect the rows at X = 16. Register the unique
local indices in sorted order. The two sides independently selected Z = 1 for
the positive seam and Z = 24 for the negative seam.

1. Place each grid using checked integer `(sectorX - anchorX) * 32` within the
   working chart. With the west anchor the two grid origins are 0 and 32. With
   the east anchor they are −32 and 0. For a bounded actor coordinate `x`, use
   floor division by 32 to carry into the signed sector address and retain local
   X in [0, 32). The point at west-frame X = 31.5 still belongs to the west
   logical sector. X = 32 belongs to the east.
2. Start a radius-¼, unit-mass `SolidBody2D` at west local (30, exit row),
   moving +X at one unit per second. Set 4 Hz, manual grounding, zero gravity
   and air density, and disable sleep. Each host tick calls `Simulate()` then
   `LateSimulate()`. Compare an uninterrupted run with an independently advanced
   original. Cut after tick 4, 6 or 8 (X = 31, 31.5 or 32).
3. Write six little-endian signed 64-bit values in order: sector X, local X raw,
   Z raw, X and Z velocity raw, host tick. Dispose the original context.
   Recreate both sectors in reverse registration order in an east-anchored
   world, recreate the circle and apply its velocity before continuing. Check
   both old voxel handles are rejected and the new exit voxels are neighbors in
   both directions.
4. Compare the restored state and uninterrupted state to the exact trajectory X
   = 30 + tick/4 through tick 14. Check the point result, exact collider
   membership by logical cell, and an `OverlapCircle` hit on the actual body. At
   tick 14 unload and regenerate the west sector while the actor is east. Its
   previous handle stays invalid. Continue to tick 15 (east local X = 1.75). A
   request to convert sector `long.MaxValue` failed checked frame conversion
   before changing the actor.

For the reverse control, start at east local X = 1 with X velocity −1. Tick 4
reaches east local zero. Tick 6 belongs to west local 31.5 under floor division.
Restore there in the west frame and continue to west local 29.5 with matching
membership and collider queries.

| West-frame actor X | GridForge point lookup | Gravitas partitions containing the circle | Nearby collider query                            |
| ------------------ | ---------------------- | ----------------------------------------- | ------------------------------------------------ |
| 31                 | West local 31          | West 31                                   | Hit                                              |
| 31.25, 31.5, 31.75 | No voxel               | West 31 and east 0                        | Hit, including immediately after restore at 31.5 |
| 32                 | East local 0           | East 0                                    | Hit                                              |

Rectangular point lookup uses inclusive first and last **centers**. The facing
cell prisms meet at X = 31.5. Physics registers the collider over its bounds.
Using a point lookup to decide whether the actor can continue would incorrectly
deny motion in this opening.

### Overlap at the live exit

For a controlled crossing from center 31 to 32, register a two-cell sparse
overlay on the exit row. Give it a host name and priority above the base
terrain. At each of the two touched cell centers select the highest priority
covering grid, breaking ties by lowest live slot **before** testing presence.
Capture the selected generations using `TryCaptureNavigationBaseline`, sort by
configuration key and pass their layers to `TracePlanarNavigationBodyInto` with
axis length zero and radius ¼. The axial sweep touches exactly these two prisms.
A host needs a winner on every touched cell for longer or wider motion.

| Fixture                                   | Host admission and observed physics                                                                                                                                                                                                          |
| ----------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Overlay contains both cells               | Both required cells belong to the overlay. The host admits the move. At the far center both the overlay and east base partition contain the collider.                                                                                        |
| Overlay omits its east cell               | The trace returns `IncompletePhysicalCoverage` with the missing overlay address. The host cancels the unit-mass body's velocity. Four physics ticks leave it at the west center and its collider remains queryable.                          |
| Overlay removed after refusal             | The base pair supplies both cells. Reissuing the impulse reaches the east center in four ticks and binds the collider to the east partition.                                                                                                 |
| Equal priorities                          | The lowest live slot wins each overlapping point. Registering the overlay first or last changes the selected cells. Native point lookup also follows slot order, including a miss when its first grid has a sparse hole.                     |
| East sector unloaded, or grid budget zero | With only the west base resident the host cannot select an eastern address. With both addresses resident a zero grid budget returns `GridCandidateLimitExceeded` and no trace cells. Both outcomes are distinct from a resident sparse hole. |

With the overlay present before body creation, reconstruct at tick 6 and
revalidate the crossing against the freshly registered generations. For an
accepted command, the circle at X = 31.5 immediately appeared in all four facing
partitions (two base, two overlay), then reached east base and east overlay at
tick 8. For a refused command, the restored body held X = 31 with membership in
west base and west overlay. These are host movement rules. Gravitas still
exposes the physical collider memberships across resident grids. Automatic
priority composition belongs to the
[named-grid plan](named-grids-and-priority-lookup-plan.md#streamed-seam-acceptance-case).

**Verification on Windows develop.** GridForge `878be646abf5`, Gravitas
`8f10ae90a2a1` with the reviewed GRV-159 fixture edits, FixedMathSharp
`8fdf889322f1`, SwiftCollections `4d22e574c8de` and Chronicler `0281469ecc40`.
Build the Gravitas test project serially with `UseLocalLsfStack=true` and
`DisableTransitiveProjectReferences=true`, then run a net10.0 console fixture
against that configuration's assemblies. Release and ReleaseLean each passed 16
unobstructed reconstructions (12 eastward across two seams, two original load
orders and three cuts, plus four westward midpoint cuts), 32 grid overlap
controls (two anchors, two base orders, overlay first/last, distinct/equal
priorities, intact/hole), eight paired live admission/removal cases and eight
paired in-flight/refused replays. These runs cover one force-free, contact-free
dynamic circle. The next fixture adds navigation publication and a guided
controller. Pending physics contacts and events, multi-body continuation and
retained-memory costs remain open.

### Trailblazer route and controller handoff

**For a planned streaming boundary, use an arrived waypoint between two treks.**
The host can rebuild the stationary circle and its controller from the logical
waypoint and issue the next goal through the ordinary public API. This preserved
every movement tick in the two-leg fixture and required no serialized controller
edits. An arbitrary mid-trek checkpoint can reach the same destination on a
different tick.

Use the two corridors and signed X seams above. Give each `NavigationMapBuilder`
a stable map ID derived from the signed sector key, the frame-relative grid
configuration and a top-down layer at Y = 0. Add the generated floor as Solid
cells with clearance 2. Admit both maps and policy `corridor` revision 1,
advance the navigation context and check the operation receipts and both
materialized maps before acquiring a guide. Use a radius-¼ circle, Solid
traversal, no special capabilities, and an immediate A* or Flow request. The
fixture's `NavigationWorkBudget` constructor arguments were
`(8192, 128, 128, 512, 512, 128, 128, 128, 1024, 4096, 0)`.

- **Route reacquisition.** From west-frame X = 29 through 34 (and in reverse),
  the guide returned six exact centers and cost five. At X = 31 or 32, retain
  the current and goal `NavigationCellAddress` values. Dispose the outgoing
  lease and context, publish the maps in opposite order under the new anchor,
  then request a new guide. Every remaining map ID, local index, translated
  center and remaining cost matched the uninterrupted route. The released lease
  was stale and the replacement world rejected the old voxel handle.
- **Missing terrain.** Removing east local (0, 0, exit row) immediately made the
  live lease stale. After publication, a new cross-seam request returned
  `NoPath`. Restoring the voxel and advancing recovered the six-center route.
  Unloading the east grid with its map still registered returned `Stale` after
  one tick in this fixture. Explicitly removing the map and waiting for its
  applied receipt yielded `NoMap` for the endpoint and the guide.
- **Which map owns the actor?** Resolving the same physical point against each
  named map accepted west only at 31.25, either map at 31.5, and east only at
  31.75. At 31.5 the live controller kept its incoming map and one occupancy
  ticket (west 31 eastbound, east 0 westbound). Both physics partitions
  contained the collider. At 31.75 the durable sector is still west. Retain the
  controller's accepted map separately from the sector key.

For live motion, attach both contexts to one world. Use a kinematic
`SolidBody2D`, top-down `GravitasNavigator2D`, speed one and 4 Hz. Each actor
tick runs navigation simulate, physics simulate, navigator prepare, physics late
simulate, navigator commit and navigation late simulate, in order. Compare the
accepted pose and velocity, committed logical cell, its occupancy ticket,
physics partition contents, collider query and arrival tick. Exercise both
travel directions and reverse registration order on reconstruction. Capture only
after commit. Saving while motion was prepared threw, and populating a prior
checkpoint invalidated the outstanding commit. A fresh shell also rejected a
commit until it had prepared a new frame.

| Handoff at a completed tick                          | Result against the uninterrupted controller                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               |
| ---------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Arrived waypoint between treks                       | From X = 30 eastbound or 33 westbound, finish the first trek at 31 or 32 respectively. Cancel guidance and commit one neutral tick before saving. Recreate the body and matching shell at that logical cell, then issue the second goal (34 or 29) on both runs. Every one of the 13 subsequent ticks matched, including facing and rotation. The fresh shell emitted one initial committed-cell notification for its existing waypoint; subsequent notifications matched. Hosts that trigger gameplay on cell entry must recognize this initial binding. |
| In flight at X = 31.5, default rechecks              | The reconstructed controller recovered the same accepted map, velocity and occupancy immediately. Its fresh guide returned to the incoming cell center. Eastbound, its next four X positions were 31.25, 31, 31.25 and 31.5. Uninterrupted movement reached 32.5 over those ticks. Arrival took 14 further ticks versus 10. Westbound mirrored the result. An unmodified checkpoint rebuilt at the **same anchor** incurred the same delay.                                                                                                               |
| Destination-side cell center with per-frame rechecks | Configure `ConfigurePathRechecks(1, 0)` on the outgoing controller from the start. After tick 8 at X = 32 eastbound or 31 westbound, populate the replacement and immediately reissue the same immutable goal before its next simulation step. The next eight quarter-unit commits and arrival matched the uninterrupted run. This establishes a specific reacquisition cadence for a straight, clear route.                                                                                                                                              |

The two in-flight controls translated the root `Center` of a schema-v2
`Navigator2D` JSON record into the new chart, restored the physical body at that
center, and populated a shell with the same global ID, initial map, layer,
profile and motor. The map-local goal, accepted map and velocity carry across
this particular translation. Rewriting a record field was a probe of ownership.
A general-purpose translated checkpoint would also have to account for carriers,
other frame-relative state and schema evolution.

**Windows local develop verification.** GridForge `1285a1487790`, Trailblazer
`ac2564bc9b2c`, Gravitas `5e1fcc5cfa99` and the three lower-stack revisions
recorded above. Build the Trailblazer core and Gravitas adapter test projects
serially using the source flags in the closeout section. In each of Release and
ReleaseLean, 32 route reconstructions, eight sparse mutation sequences, 48
explicit-map endpoint checks and 16 cases per live handoff in the table passed.
Four fresh-shell midpoint controls selected their explicitly configured initial
map on the first neutral commit, and two prepared-motion controls rejected stale
commits. The live matrix crossed positive and negative seams in both directions
and both original registration orders with A* and Flow. The existing seam,
publication, top-down and endpoint tests passed 388/388 in Release and 385/385
in Lean. The focused planar adapter tests passed 38/38 and 33/33 respectively.

### Resident window and handoff policy

Keep **two adjacent 32×1×32 unit rectangular sectors per active world** for the
measured host: one actor, a known next leg, and a stationary waypoint in the
sector shared by the outgoing and incoming pairs. The choice accounts for live
and dual-world memory and for the route when the pair actually slides. Preparing
the replacement before retiring the predecessor temporarily holds two worlds,
four grid registrations and three distinct logical sectors in a sliding handoff.

For the sliding control, register three consecutive sectors in an uninterrupted
reference world. Run the live navigator with only the first pair resident. Start
at local X = 30 eastbound or 1 westbound. Target the facing entrance of the
middle sector, cancel guidance at arrival and commit a neutral tick. Rebuild
with the middle and final sectors, anchor at the middle and reverse the
registration order. Recover the logical waypoint and publish the next route. The
final goal lies two cells in from the second seam (local X = 2 or 29). Both runs
follow the generated corridor, including its turn at X = 16.

The two exits were on rows 1 and 22 at the positive origin and 24 and 2 at the
negative origin. The first leg took nine movement ticks. The second took 221 or
225 respectively. A* and Flow matched the three-resident reference on every
accepted position, velocity, map/local cell and arrival tick. The actual
occupancy ticket and collider overlap query succeeded at each step. Both
directions, both original load orders and both signs passed (16 runs per
configuration). The outgoing pair could not admit the final goal; its map was
outside that window. In four additional failure controls, removing the incoming
seam cell yielded `NoPath`; the outgoing actor kept its accepted state and valid
handle. A correctly populated replacement then admitted the next leg before the
outgoing world was disposed.

If the next direction changes, admit a new pair before authorizing a leg into
the missing sector. Choose three centered sectors when immediate travel in
either direction is a requirement. Measure again for more actors, different
sector density, an XZ streaming surface, larger bodies or longer interactions.
The host also needs time and memory for a replacement that can coexist with the
active world. Production frame and heap budgets belong to the target host.

### Query scope for the selected window

For a radius-¼ circle moving between unit centers at layer zero, the resident X
centers range from 0 to 63 with the west anchor, or −32 to 31 with the east
anchor. Z ranges from 0 to 31. At an outermost center the body has ¼ unit of
headroom inside the outer prism. An axial row preview can reach 63 units and
produce 64 distinct centers. This is a bound on one straight preview. A routed
trek may turn and run over multiple ticks.

1. Check the complete touched interval against the resident directory before
   tracing. A missing sector makes the preview unavailable. Reject excessive
   reach or a directory/output budget shortfall before applying motion.
2. At one mutation-free host boundary, trace each stationary or immediate
   center-to-center leg with its exact selected generations in configuration
   order. For the base strip, the tested per-leg ceilings are two grids, two
   candidate addresses, two output cells and four combined work units. The
   longest row uses at most two directory probes and 252 combined native work
   units. Named overlays require their own layer selection and accounting.
3. Retain intermediate results privately. Publish the union of logical
   sector/local addresses in ascending order, once per address, after every leg
   succeeds. A resident sparse hole returns incomplete physical coverage; an
   exceeded native limit leaves the command unaccepted. This is a host preview
   contract; each navigation/physics step still commits accepted motion.

The oracle enumerated the full interval of integer centers independently of
travel direction. At a stationary fractional seam point, strict interior prisms
count; a merely tangent prism counts when pinned as an endpoint. For example,
the far prism is tangent at 31.25 and 31.75, and both prisms have interior
coverage at 31.5. A three-sector control asked for X = 31 through 64 with both
endpoints resident. An unloaded middle sector stopped the request before
tracing. Removing just its X = 48 voxel instead failed after earlier legs had
succeeded. Neither published a partial result. Per configuration, 160 complete
previews, 352 refusals, 96 fractional controls and 64 exact corner checks
passed.

### Lattice alignment, identity and presentation

- Shift the unit strip by exactly 32 units. As a control, a width-two singleton
  also retained its count under this shift. A width-three singleton centered at
  30 became two cells after translation by 32 in either direction. Its original
  east face at 31.5 touched the unit cell centered at 32. After shifting by −32,
  the local-zero face lay at −1.5 while the translated unit cell began at −0.5.
  Mixed metrics require a common lattice and proof of dimensions, centers and
  adjoining prisms before adoption.
- Preserve logical sector, content and map/local addresses across lifetimes.
  Reusing the slot, even for the original sector, produced a new grid
  generation. Ordinary reset kept the world's token and retired its grid
  registrations. Disposal invalidated the world token. Rebuilding an earlier
  checkpoint dropped the abandoned sparse edit; replaying the same edit in a
  fresh world produced a new handle. Within one _unchanged_ grid generation,
  removing and re-adding a sparse address made its previous address handle valid
  again. A voxel address cannot distinguish those two materializations.
- Apply the same frame translation to the actor, camera and authored scene
  markers. In the host transform control, shifting by ±32 retained the exact
  camera-relative marker offset (5.5, −1, −2). GridForge-Unity integration
  remains deferred until its DLL update. Verify a rendered scene, transform-
  based blockers and overlays there. Contact-bearing physics, other navigation
  modes, hex sector coordinates and arbitrary in-flight rebasing each require
  their own consumer proof.

## Verification and closeout

### Measuring the window

The Windows host used an Intel Core i7-9700K, .NET 10.0.10, workstation GC and
disabled tiered compilation. Run optimized net10.0 Release and ReleaseLean
harnesses against their respective local assemblies, serially with no competing
build or instrumentation. For each family and window size, run three fresh
processes, warm five complete lifecycles, collect once, then time eleven more
per process. The median and nearest-rank p95 summarize 33 samples. Measure
elapsed time with `Stopwatch` and allocations with
`GC.GetAllocatedBytesForCurrentThread` on the synchronous host thread.

- Setup constructs the world and both contexts, generates the floor, registers
  sparse grids and admits maps and policy. Publication advances the complete
  host frame until the receipts are applied and every map is materialized. Actor
  creation is timed separately. All tested windows published in one frame at the
  fixture's maintenance settings.
- Start a handoff at a committed stationary waypoint. Capture it, construct and
  publish the replacement, initialize the actor, admit its A* command, dispose
  the predecessor, and include the first new movement commit. Verify the old
  handle fails and the same collider is queryable, then run through arrival. The
  two-sector re-anchor retains the same logical pair; the three- and five-sector
  centered windows roll by one. A separate two-sector **slide** replaces the
  departing sector at east local zero and checks nine resumed commits. The
  sliding-route comparison above also exercises both different exits end to end.
- Warm a collider overlap and time 256 further hit queries per sample. For
  mutation, remove the east exit cell and commit a neutral frame, then add it
  back and commit another. Verify the negative route and the recovered
  six-center route outside those timings. With five sectors the ordinary grant
  exhausted its search budget on the missing exit; an eightfold validator grant
  established `NoPath`. A budget failure alone cannot prove absence of a route.
- In separate fresh processes, warm the two-sector lifecycle, force full
  collections and measure the live managed-heap delta. Record the parked actor
  and the coexisting worlds before retiring the predecessor. After teardown,
  check both world weak references clear. This measures retained managed objects
  at specified barriers; native allocations, process RSS and instantaneous peaks
  during construction are outside the measurement.

The dominant allocation preceded grid registration. Four empty-constructor
samples per family attributed 9,240 bytes to GridForge, 310,120 bytes to
Gravitas attachment and 81,019,896 bytes to Trailblazer attachment at its
defaults. Trailblazer reserves A* and Flow workspaces up front. For this serial
host, copy `TrailblazerWorldContextSettings.Default` and its
`NavigationQueryLimits`, changing only `MaxConcurrentNavigationQueries` from 8
to 1 when attaching the context. Empty navigation attachment then allocated
26,643,840 bytes. This is a host setting. Recheck capacity before allowing
overlapping searches, batching requests or enabling scheduled work.

Times below are median / p95. The incoming and outgoing logical pairs match in
the two-sector re-anchor. The separate slide table measures a change of
membership. The source windows contained 99, 137 and 215 sparse cells at two,
three and five sectors respectively.

| Sectors | Concurrent queries | Build   |   Setup (ms) | Map publication (µs) | Complete handoff (ms) |
| ------: | -----------------: | ------- | -----------: | -------------------: | --------------------: |
|       2 |                  1 | Release |  2.44 / 4.93 |              60 / 77 |          5.76 / 10.42 |
|       2 |                  1 | Lean    |  2.79 / 4.13 |             61 / 111 |          6.06 / 13.91 |
|       2 |                  8 | Release | 4.62 / 18.92 |             60 / 487 |         10.82 / 25.67 |
|       2 |                  8 | Lean    | 5.04 / 16.26 |             67 / 200 |          9.48 / 27.05 |
|       3 |                  8 | Release | 4.94 / 17.03 |             79 / 133 |         10.55 / 28.08 |
|       3 |                  8 | Lean    | 4.92 / 19.46 |             77 / 172 |          9.96 / 30.95 |
|       5 |                  8 | Release | 5.00 / 16.93 |            102 / 490 |         10.95 / 28.74 |
|       5 |                  8 | Lean    | 5.77 / 19.88 |            106 / 258 |         12.14 / 27.32 |

| Concurrent queries, two-sector slide | Release (ms) |    Lean (ms) | Allocated per slide |
| ------------------------------------ | -----------: | -----------: | ------------------: |
| 1                                    | 4.23 / 28.57 | 3.90 / 11.85 |        27,123,520 B |
| 8                                    | 9.40 / 23.97 | 9.53 / 25.52 |        81,499,576 B |

For the selected two-sector, one-query host, setup allocated 27,037,984 B,
publication 37,200 B and body/controller creation 10,056 B. The remove/add pair
including its two publication ticks took 96 / 348 µs (Release) or 92 / 230 µs
(Lean) and allocated 11,120 B. A warmed collider query took 1.70 / 4.06 µs or
1.61 / 2.59 µs per call across the batches, with zero thread allocation.
Teardown took 60 / 86 µs or 61 / 245 µs and allocated 1,544 B. With default
concurrency, initial publication allocated 37,200, 48,480 and 69,656 B as
residency grew. Wider windows bought more resident terrain and raised
publication work; the context allocations dominated memory.

| Resident sectors | 1 query, active / both worlds (MiB) | 8 queries, active / both worlds (MiB) |
| ---------------: | ----------------------------------: | ------------------------------------: |
|                2 |                       25.78 / 51.58 |                        77.63 / 155.29 |
|                3 |                       25.80 / 51.62 |                        77.66 / 155.34 |
|                5 |                       25.85 / 51.72 |                        77.70 / 155.43 |

These are medians of the second lifecycle in three memory processes per family,
relative to the warmed baseline (1 MiB = 1,048,576 B). Both families agreed at
the precision shown. The chosen pair held 27,029,688 B at the waypoint and
54,082,632 B with the replacement ready. After disposal the median delta was
zero for two sectors and 64 B for three and five sectors. Neither world remained
rooted in any sample.

The measured serial host therefore uses two sectors and one query slot. The
Release p95 for an actual slide was 28.57 ms even with that smaller setting. A
host with a 16.7 ms frame budget must schedule or prepare the work away from the
critical tick and measure the resulting frame on its target hardware.

### Source and validation

The final Windows develop graph used GridForge `26dfa29bc72c`, Trailblazer
`ac2564bc9b2c`, Gravitas `5e1fcc5cfa99`, FixedMathSharp `8fdf889322f1`,
SwiftCollections `4d22e574c8de` and Chronicler `0281469ecc40`. Source builds
used
`-p:UseLocalLsfStack=true -p:DisableTransitiveProjectReferences=true -p:BuildInParallel=false -m:1`.
The measurement host loaded each family's net10.0 assemblies from the
Trailblazer.Gravitas.Tests build. The functional and cost fixtures were
disposable. The inputs, phase order, outcomes and sampling procedure above are
the durable reproduction record.

GridForge built for netstandard2.1 and net10.0 in Release and ReleaseLean. Each
fresh full test run passed 1,386/1,386 and the coverage gate reported
9,591/9,591 lines, 4,435/4,435 branch outcomes and 1,181/1,181 executable
methods. Both package families also passed the sliding comparison with default
and single-query settings, including refusal before retiring the old world.
DocFX built the published guide with zero warnings. An independent review
recomputed the cost tables from the samples and checked the live controls.

The existing GridForge registrations, finite chart geometry and consumer
lifetimes were sufficient for this host. Phase 2 added no runtime types,
world-wide sector directory or serializer contract. Host direction prediction,
persistent content and frame scheduling remain application decisions. Reopen the
window decision when the host needs a third sector simultaneously or its
measured handoff exceeds its time or memory budget. Reopen provider design when
multiple consumers need the same missing operation. Engine adoption remains a
follow-up for the adapter release.
