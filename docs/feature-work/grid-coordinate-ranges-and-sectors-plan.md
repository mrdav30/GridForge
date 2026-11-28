# Grid Coordinate Ranges And Sectors Plan

**Opened:** 2026-11-26

## Purpose And Status

**Status: finite-axis admission implemented for rectangular grids and hex
layers.** Support a logical world whose populated regions can lie beyond
the range of a single Fixed64 coordinate. Nearby resident grids must still
support ordinary point and neighbor queries, including across a sector seam.
Horizontal hex admission, sector addressing, streaming policy and live
simulation handoff remain open.

## Existing Coordinate Contract

Each `VoxelGrid` already has topology-local indices and world-space bounds. Two
grids can contain local `(0,0,0)` at distinct world positions: rectangular
projection adds `BoundsMin` to the metric-scaled index, while hex projection
adds the quantized axial offset. Hosts can author grids around a local origin
and translate their configurations before registration while arithmetic fits.

[RectangularPrismTopology](../../src/GridForge/Grids/Topology/RectangularPrismTopology.cs),
[HexPrismTopology](../../src/GridForge/Grids/Topology/HexPrismTopology.cs) and
[WorldVoxelIndex](../../src/GridForge/Spatial/WorldVoxelIndex.cs) are the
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

[GridConfiguration.TryNormalize](../../src/GridForge/Configuration/GridConfiguration.cs)
checks topology, metrics, dimensions and the `Int32.MaxValue` address-count
ceiling. On uniform axes it also validates exact outward snapping and the full
center-to-center span. The
[determinism guide](../api/guides/Determinism-Snapping-and-Pooling.md) makes
unsaturated intermediates an explicit condition for hex projection. The
rectangular path also uses finite intermediate spans. Accepted centers do not
automatically prove that complete prisms, padded bounds, query offsets or
distances fit.
[GridCellGeometry](../../src/GridForge/Grids/Topology/GridCellGeometry.cs)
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
content/grid key and bounded local coordinates. Keep adjacent resident grids
in one bounded `GridWorld`, so existing queries, physics and navigation agree
on one frame. A host can prototype this mapping with the existing registration
API. It does not require a new parent object for every `VoxelGrid`.

### Review evidence on develop, 2026-11-28

The Windows net10.0 probes used GridForge `9bca97f4a161`, FixedMathSharp
`8fdf889322f1`, SwiftCollections `4d22e574c8de` and Chronicler
`0281469ecc40` with local source references. Results matched in Release and
ReleaseLean. The filtered normalized configuration, cell geometry, sparse grid
and mixed topology neighbor suites passed 153 tests per configuration.

| Probe | Observed result |
| --- | --- |
| Rectangular sparse grid, X centers from −256 to +256, width 128, one Y and Z address | Normalization returned the expected five X addresses and the last center round-tripped. |
| Same setup, X centers from −1,500,000,000 to +1,500,000,000 | Exact width is 23,437,501. Normalization returned 16,777,217. Registering only its reported last address succeeded. Lookup at +1,500,000,000 returned that cell, centered one Fixed64 raw unit below 647,483,648. |
| Unit singleton at X = `Fixed64.MinValue`, then at `MinValue + 1` world unit | Both centers registered and resolved. Exact prism construction failed at the minimum and succeeded one unit inward. A singleton at zero with width one world unit plus one raw unit also registered, but its half-width was unrepresentable. |
| Width-two rectangular singleton with requested X bounds `0..0`, `1..1`, then `2..2` | Normalized X counts were 1, 2 and 1. Translating bounds by one unit changes the lattice under outward snapping. |

The coarse rectangular span exceeds Fixed64 during endpoint subtraction even
though both endpoints and the exact cell count fit. It gives Phase 1 a
regression target for stronger admission. A successful
descriptor should have exact dimensions and round-trippable centers. Reject
inputs before publication when the whole mapping cannot meet that contract.
Keep the existing checked failure for exact prisms unless a consumer requires
stricter geometry and the narrower metric domain is explicitly adopted.

For the streaming probe, two 32×1×32 unit grids had logical X sector addresses
100,000,000 and 100,000,001. Their local origins denote logical X cell centers
3,200,000,000 and 3,200,000,032. For these adjacent keys the host computed
`(sectorX - anchorSectorX) * 32` as an integer. Anchoring at the west sector
placed the origins at X = 0 and 32. Reconstructing in a new world anchored
at the east sector placed them at −32 and 0. Each grid retained local
`(0,0,0)`. Both load orders resolved every
[generated floor cell](deterministic-procedural-grid-generation-plan.md).
Unloading and reloading the west grid reproduced its floor and rejected its
previous voxel handle. In a separate authored fixture, west local `(31,0,16)`
and east local `(0,0,16)` resolved as neighbors in both directions under
both anchors and load orders. Live actors, swept queries and save/continue
across a frame change still need a consumer proof.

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
- [ ] Set production limits for the resident window, largest query reach and
      simultaneous active regions. Specify the host state to persist at handoff.
- [x] Select stronger finite-grid admission as the first production slice.
      Reuse checked lower-stack operations and record any specific missing
      primitive discovered while implementing the contract.

## Phase 1 — Prove Supported Finite Grids

### Uniform axes

Rectangular X/Y/Z and hex layer Y share exact lattice snapping and inclusive
counts. Normalization orders restored corners before snapping. An out-of-range
endpoint, positive span beyond Fixed64, or address count beyond Int32 fails
before storage preparation, slot/generation allocation and change publication.
An admitted grid uses the same descriptor for sparse input validation and live
dimensions. Both hex orientations retain their existing horizontal axial
projection. The [range guide](../api/guides/Determinism-Snapping-and-Pooling.md#finite-coordinate-ranges)
describes the caller contract and migration.

The original coarse-span regressions failed on all three rectangular axes and
both hex layer orientations. At spacing 128, a point one raw unit below or
above a cell boundary also exposed premature rounding in floor/ceiling and
lookup. The runtime now uses exact uniform-axis floor and outward snapping
for these mappings. Center lookup and full prism construction still have
distinct representability requirements.

The spatial index registers center bounds and adds a contact envelope when
representable. Scan dimensions are bounded by the admitted address count.
Padded trace bounds and distance comparisons have query-specific intermediates.
The nearest-grid probe reproduced a separate squared-distance ordering failure,
tracked as [GF-Issue-020](issue-tracker.md#gf-issue-020--closest-grid-can-select-the-farther-of-two-distant-grids).
The next topology proof covers the quantized horizontal hex basis, axial
projection, translated centers and cube rounding at the coordinate limits.

### Verification on local develop, 2026-11-28

The candidate was tested on Windows with .NET SDK 10.0.302 against GridForge
`b220bc3c9325` plus this change and the FixedMathSharp, SwiftCollections and
Chronicler revisions recorded above. Serial local-stack builds passed for
`netstandard2.1` and `net10.0` in Release and ReleaseLean. The full net10.0
suites passed 1,358 tests each. Fresh strict coverage in each variant covered
all 9,588 lines, 4,383 branches and 1,177 executable methods. DocFX built
with warnings treated as errors.

Independent arbitrary-precision comparisons checked exact admission, snapped
endpoints and dimensions in 20,810 rectangular cases. A separate 3,264-case
matrix checked rectangular and hex vertical inputs. Focused Release consumer
tests passed for Trailblazer context/binding (22, `ac2564bc9b2c`) and Gravitas
context/partition/extreme sparse sweeps (43, `7702d822c94c`).

The existing Release BenchmarkDotNet ShortRun workloads ran three measured
iterations each on the same local stack. Registering the 64 adjacent grids
averaged 4.077 ms before and 2.085 ms after, with 1.02 MB allocated per
batch in both runs. The warm `TraceLine` workload averaged 166.7 µs before
and 79.43 µs after, with 424 B allocated in both. These are short local
measurements. Sharing the uniform-axis arithmetic and removing repeated
dimension calculation added one internal source file and five net runtime
source lines, including comments and XML.

- [ ] Define success and failure for normalization and registration, including
      output validity and whether a checked failure returns false or throws.
      Preserve existing defaults and ordinary valid configurations. Make any
      intentional narrowing of supported input explicit and document migration.
- [x] Validate before publication. Rejected input must not consume a grid slot
      or generation, publish events, change versions/counts, retain storage or
      partially attach to the spatial index. Audit actual existing failure
      mutation before strengthening this into a new atomicity guarantee.
- [ ] Reuse lower-stack arithmetic and topology owners. Check full cell extents,
      hex basis/projection and cube coordinates, snapping/padding and supported
      index conversions; checking only bounds endpoints or voxel centers is
      insufficient. Never make saturation an implicit coordinate mapping.
- [x] Add focused uniform-axis regressions with independent expected
      dimensions, positions and geometry. Exercise each axis, negative bounds,
      raw-unit neighbors, zero/invalid metrics, tiny/large metrics, dimension
      limits, extrema and restored configuration paths. Rejection must preserve
      world state; subsequent ordinary registration and queries must still work.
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

- [ ] Specify sector address width/range, extent and axis meaning independently
      of reusable grid slots and transient world tokens. Define a canonical
      bounded local interval, negative-coordinate carry/borrow and
      exact-boundary ownership. Equivalent positions must normalize to one
      representation. With 32 rectangular cells per sector, global integer
      cell X = −1 maps to (sector −1, local 31), −32 to (−1, 0) and −33 to
      (−2, 31). Specify point ownership separately from closed cell contact
      and trace coverage. Hex Q/R addresses require their own projection.
- [ ] Define checked conversion into a chosen working frame, including finite
      relative displacement and distance limits. Large absolute locations must
      remain representable without first summing into global Fixed64. Reuse
      upstream checked/wide operations; do not copy arithmetic or silently wrap
      integer sector differences. Define explicit failure when a relative query
      cannot fit its working chart.
- [ ] Preserve lattice alignment on frame changes. Use whole-cell-aligned
      translations for the first fixture. Before supporting mixed metrics,
      prove preserved normalized dimensions, local addresses, projected
      centers and seams under the proposed origin rule.
- [ ] Move a live actor through the generated shared exit on aligned unit
      grids, first in the unobstructed case. Then place a named overlay across
      the exit and apply the [named-grid overlap rules](named-grids-and-priority-lookup-plan.md#streamed-seam-acceptance-case).
      Compare the selected logical grid and cell, the actor's accepted motion
      and its resident binding before and after a frame handoff. Repeat with a
      sparse hole in the overlay and after removing it. Keep the translation
      aligned so a changed cell count cannot masquerade as a priority change.
- [ ] Specify cross-sector query scope, seam ownership, deterministic ordering,
      deduplication and hard candidate/output capacities. Account for every
      traversed sector; reject or report incomplete work explicitly. A sector
      directory is not proof of voxel presence, topology contact or clearance.
      Distinguish an unloaded sector from a missing cell in a resident sparse
      grid. Reserve chart headroom for the largest supported interaction.
- [ ] Separate durable content/sector addresses from runtime registration
      identity. Define unload/reload, reuse, reset and abandoned-future
      behavior. A matching local index or persisted sector key must not validate
      an old live handle.
      Normalized configuration keys also include frame-relative bounds and can
      change when the host reconstructs the same logical grid in another frame.
- [ ] Decide whether live rebasing is needed. If selected, enumerate all
      translated state: grid/voxel coordinates, indexes, blockers, host-owned
      occupants, partitions, diagnostic snapshots, pending queries and borrowed
      data. Define one publication/invalidation boundary and the effects of
      failure; grouping must not secretly translate existing state.
- [ ] Review Gravitas, Trailblazer and adapters at their actual context
      boundaries. They bind explicit GridWorld instances and consume world-space
      positions. Cover bodies, accepted motion, occupancy transfer, maps/graph
      publication, guide proofs, prepared frames and host/render transforms. Do
      not hide an offset inside GridForge while consumers interpret another
      frame.
- [ ] Prove one seam crossing and nearby query through a complete consumer
      cycle, then unload/reload and save/populate/continue. Include negative
      seams, distant rejection, different load orders and stale identities.
      Preserve exact results/hashes, host phase order and ownership without
      inventing a world snapshot format. Expand only after independent review
      and measured setup/mutation/query/teardown time, allocation and
      retained-memory gates.

## Verification And Closeout

Use existing focused fixtures before broader suites. Baseline/candidate inputs,
source identities and host phase order must match. Compare bounded observable
results and rejection state; passing round trips alone do not prove that a
saturated coordinate map is invertible. Keep disposable probes outside the
maintained suites and preserve portable recipes/results in this plan.

For implementation, validate `netstandard2.1` and `net10.0` in `Release` and
`ReleaseLean`; run both full net10.0 suites and the strict 100% reported line,
branch and executable-method coverage gate using fresh `coverlet.runsettings`
reports and `.assets/scripts/assert-full-coverage.ps1`. Preserve existing CI
policy. Check affected downstream consumer suites, replay/restore and relevant
allocation/performance gates; report local results separately from unchecked
Windows/Linux or released-package lanes.

Use `-p:UseLocalLsfStack=true -p:DisableTransitiveProjectReferences=true -m:1`
for coordinated source restore/build/test and serialize shared outputs. Record
provider revisions and local patches. If a missing reusable operation is proven,
implement/verify FixedMathSharp first, then GridForge and affected consumers.
After upstream changes land, remind maintainers to align affected CI source
pins; pin updates and package releases are not feature-completion gates unless
separately scoped.

Record accepted domains, explicit retain/defer decisions, reopening criteria,
behavior/replay evidence and measured costs here. Update current guides/XML for
adopted behavior and obtain independent final review. Archive the plan only when
selected implementation and verification are complete; leave edits unstaged and
uncommitted for review. No release or distribution work is presumed.
