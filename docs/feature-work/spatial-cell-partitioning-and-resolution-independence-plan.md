# Spatial Cell Partitioning and Resolution Independence

**Opened:** 2026-12-28

**Status:** [Phase 1 measured](#phase-1-results) on 2026-12-28.
[Occupant scan order](#occupant-scan-order) fixed before Phase 2.
Independent sizing and shared coverage are next.

Can 1,024 agents cross a town built from unit blocks without updating their
physics memberships at every block boundary? Can a host shorten the vertical
extent of a partition to keep upstairs and downstairs crowds apart, while
leaving the building, paths and exact contacts unchanged?

**Design direction · 2026-12-28.** Separate sparse block sizing from scan
cell dimensions. Share one scan-cell overlay between occupant queries and
physics partitions. Consider a second layout only if a measured conflict
between Trailblazer and Gravitas warrants its cost.

GridForge owns storage, addressing, traversal and typed attachment.
Trailblazer owns steering and navigation. Gravitas owns collision eligibility,
response and replay. Its game-scale Phase 8 is on hold for this decision.
Record dated results and the decision to continue or stop under each phase.

## What the measurements tell us

The [Gravitas formation comparison][movement] changed **physical voxel size**.
During ticks 27–48 of a 1,024-body passage, the measured build did this work.

| Voxel edges in world units | Membership additions | Removals | Pair visits | Bounds rejections |
| --- | ---: | ---: | ---: | ---: |
| 8 × 4 × 8 | 15,360 | 15,360 | 1.37 million | 1.30 million |
| 16 × 4 × 16 | 7,680 | 7,680 | 2.47 million | 2.40 million |

Visits include repeats. Larger voxels saved updates but put more unrelated
bodies together. In a separate [rotation workload][rotation], 1,024 bodies
replaced 9,216 memberships on a crossing tick. Neither experiment measured
coarse partitions over a fixed unit world. The first comparison here must.

## Proposed host contract

Choose three properties at grid setup. Names for new inputs are provisional.
The example describes one building and sets no new defaults.

| Host choice | Example | Responsibility |
| --- | --- | --- |
| Physical geometry (`GridTopologyMetrics`) | Unit rectangular voxels | World-space scale, individual edits, blockers, occupancy and navigation. A voxel does not automatically create a collider. |
| Sparse storage (`SparseBlockSize`) | 16 addresses per axis | Group configured voxels for storage, lookup and mutation. Dense grids need no sparse block setting. |
| Shared spatial overlay (`ScanCellDimensions`) | 8 × 3 × 8 addresses | Group occupant scans and opt-in physics partitions on the same `ScanCell` instances. Both consumers can run alone. |

- Use a positive scalar for sparse blocks and three positive counts for
  scan cells, in X/Y/Z or Q/layer/R for hex prisms. Group both from local
  zero and clip each independently at the grid edge. Allow dimensions
  that do not divide evenly. Three half-height layers span 1.5 world units.
  An axial group has the footprint of its constituent hexes.
- Keep both choices immutable for the grid lifetime. Existing scalar
  `ScanCellSize` callers retain their coupled sizes, including the default
  of 8. Let a host override either choice independently. Opting into
  different storage or scan dimensions alone must leave physics on its
  current voxel path.
- A moving body belongs to every eligible group its padded bounds cover.
  Motion inside one group can leave membership unchanged while still changing
  exact contact, query bounds and which physical voxels are eligible.
  Crossing a boundary updates only the differences.
- A larger group nominates candidates. Keep the existing physical coverage
  rules that admit a pair or query target, then run the same exact shape
  tests. Keep collider IDs, mobility, sleep, continuous collision detection
  (CCD), solver policy and the simulation clock in Gravitas.
- No live repartitioning, arbitrary stacks of independent layouts, automatic
  tuning, new terrain collider model or Unity tooling in this work.

## Reuse before extending

| Existing owner | What to keep and what to verify |
| --- | --- |
| [VoxelGrid](../../src/GridForge/Grids/VoxelGrid.cs) and [ScanCell](../../src/GridForge/Grids/Nodes/ScanCell.cs) | Reuse local projection, keying and storage where lifetimes agree. An empty occupant index can still have a live physics partition. Keep occupant tickets and the active scan set independent. |
| [GridTracer](../../src/GridForge/Utility/GridTracer.GridCoverage.cs) | Start from direct scan range traversal and caller scratch. Check the resident coverage rules below before using it for physics. |
| [`PartitionProvider<T>`](../../src/GridForge/Spatial/PartitionProvider.cs) | Reuse exact-type lookup, two inline entries, overflow, ordered enumeration and compaction. Measure the cost of unused cells before choosing eager storage. |
| [Voxel](../../src/GridForge/Grids/Nodes/Voxel.cs) and [VoxelPartition](../../src/GridForge/Spatial/VoxelPartition.cs) | Share reservation, publication, withdrawal and callback rules where both owners exercise them. Keep the physical parent and hooks truthful. A region cannot pose as one of its voxels. |
| [Gravitas partitions][partitions] and [retained lifecycle][retained] | Keep role sets, live awake checks, delta refresh, pooling, empty eligibility and expiry. Identify which operations actually require a voxel parent before extracting shared logic. |

Today [sparse storage](../../src/GridForge/Grids/Storage/SparseVoxelGridStorage.cs)
already has separate block and scan-cell maps, but each
[block](../../src/GridForge/Grids/Storage/SparseVoxelBlock.cs) rents one
scan cell, passes its key to every voxel and releases the cell on teardown.
Reuse those maps with independent keys and lifetimes. Keep physical lookup
on the block map and scan traversal on the shared overlay. Preserve
`Voxel.ScanCellKey` as a scan address. Avoid a second provider implementation,
a duplicate collision pipeline or two complete physics membership lists.
For each shared operation, identify its callers, the rule they share
and the parent-specific behavior that stays separate.

## Phase 1 — Establish the unit-world reference

1. Freeze GridForge `11caa680` and Gravitas `2654f197` as starting references.
   Include Trailblazer `d4c4ecbd`. Recheck committed heads at execution.
   Gravitas pins GridForge `0f9b614d`. Trailblazer pins GridForge `11caa680`
   and Gravitas `0915f871`. Check the pinned paths separately, then establish
   one matched local source graph for the combined trial. Hold
   FixedMathSharp, SwiftCollections and Chronicler fixed across each pair.
   Follow the [source benchmark workflow](../site/guides/Testing-and-Benchmarking.md#benchmarking-unreleased-sibling-libraries).
   Record dependency revisions, loaded assemblies, SDK, runtime and hardware.
2. Reproduce [056 and 033][movement] with their existing drivers. Their
   spatial grids use height 4. Add a distinct versioned unit-world fixture
   against the unmodified libraries before changing runtime code. Keep
   world-space actors, floor geometry, commands, origin, coverage at the
   map edges, speed, gravity and query schedule matched. Check snapped
   bounds. Keep the same driver for both sides of each comparison.
3. Begin with a supported group crossing one boundary, then 512 and 1,024
   movers at 32 Hz and four distributed regions with 1,024 registered and
   128 peak awake at 60 Hz. Separate grid construction, floor registration,
   first wake, sustained passage and recovery. Measure dense memory before
   scaling up. If a world exceeds the host limit, report it and use a
   smaller matched pair. Keep sparse cases separate.
4. Capture ordered physical memberships, eligible pairs, contacts, queries,
   events and per-tick state as the reference. Include two floors, a sparse
   gap and a body moving within one group. Compare the floors with the
   group boundary aligned to a floor and offset by one layer. Count
   departures, duplicate visits, unique pairs, rejects and solver work
   separately.
5. Retain today's coupled sparse implementation as the cost control.
   Measure initialization, lookup, edits, bounded work and teardown with
   equal block and scan sizes. Capture occupant-only and physics-only
   frames and a small [shared-world step](#phase-4--verify-both-consumers)
   on the original voxel path. Set separate time budgets for steering,
   physics and the complete host tick, plus memory and recovery limits,
   before comparing layouts.

**Exit.** Record the reproducible inputs, unit-world cost and limiting stage.
If the reference fails correctness or cannot run, resolve that first.
Record the smallest test that distinguishes traversal, membership churn,
candidate rejection and actual floor response.

<a id="phase-1-results"></a>

### Phase 1 results — 2026-12-28

**Decision.** Keep the unit grid as the physical reference. Test fewer
membership changes and smaller ordered partition lists first. Phase 1
exposed [GF-Issue-028](issue-tracker.md#gf-issue-028) and left the
layout and runtime unchanged.

#### Reproduce the comparison

Windows x64, i7-9700K, 32 GiB, SDK 10.0.405, .NET 10.0.16 Release.
Isolated Git archives of GridForge `244d913`, Gravitas `554f1879` (both
docs-only since the starting references), Trailblazer `d4c4ecbd`,
FixedMathSharp `f038d79`, SwiftCollections `ca432c1` and Chronicler
`93a526a`. Built serially with `UseLocalLsfStack=true` and
`DisableTransitiveProjectReferences=true`. Checked host resolution
and identical core DLL hashes across the uninstrumented benchmark,
sparse probe and adapter host. Diagnostic builds were separate.

Run the original 056 and 033 commands first, then the
[unit-world v1 driver](https://github.com/mrdav30/Gravitas/blob/develop/tests/Gravitas.Benchmarks/SCENARIOS.md#unit-world-3d-reference).
Use `GRAVITAS_STRATEGY_FRAME_CSV=1`, tiering off and one fresh process
per case. Run each control then its unit case in ascending population
order, distributed last. Reverse the entire sequence for the second
launch of each. Report nearest ranks over both launches. Keep preliminary
and runtime-default launches separate. The 8 × 4 × 8 control shares
snapped bounds with unit voxels. Size 16 expands the formation's Z bounds.

Gravitas's pinned stack (GridForge `0f9b614d`, SwiftCollections `1ea7caf5`,
Chronicler `66e67060`, same math) reproduced both 1,024 size-8 traces.
Trailblazer's pins (GridForge `11caa680`, Gravitas `0915f871`, math
`b2cf4205`, Chronicler `9cf9296f`, same collections) reproduced the
eight-actor trace below. Keep pinned timings separate.

Provisional limits for the next comparison at 32 / 60 Hz are 2 / 1 ms
steering, 10 / 5 ms physics and 31.25 / 16.67 ms for the full host tick.
Flag p99 over budget, allow eight ticks to recover, screen at 4 GiB peak
process working set and require stable retention with no added warm bytes.
Only the small adapter trial includes steering. Scenario debt for the
larger runs is a lower bound on host debt.

#### Complete physics ticks

056 uses 22 passage ticks per launch (27–48), 033 uses 32 crowded ticks
(65–96) with 128 peak awake. Each pair of medians shows the two launches
separately. Peak memory covers the process, including verification.

| Case | Voxel | Median ms by launch | Pooled p95 / p99 ms | Over cap | Peak MiB |
| --- | --- | ---: | ---: | ---: | ---: |
| 056 · 512 | 8 × 4 × 8 | 2.88 / 2.86 | 3.22 / 3.31 | 0/44 | 62 |
| 056 · 512 | Unit | 5.77 / 7.18 | 7.89 / 8.64 | 0/44 | 261 |
| 056 · 1,024 | 8 × 4 × 8 | 6.87 / 6.10 | 8.02 / 8.16 | 0/44 | 77 |
| 056 · 1,024 | Unit | 14.13 / 14.48 | 15.15 / 15.80 | 44/44 | 352 |
| 033 · 1,024 | 8 × 4 × 8 | 3.00 / 2.99 | 3.42 / 4.06 | 0/64 | 72 |
| 033 · 1,024 | Unit | 22.47 / 22.26 | 23.91 / 25.00 | 64/64 | 1,460 |

- The 32-mover unit smoke run took 0.29 ms median in passage. At 512,
  first wake took 13.41 / 14.82 ms. Respawn passage missed once. At
  1,024, first wake took 15.12 / 13.13 ms, march 15.09 ms median and
  recovered rest 0.78 ms. First passage allocated 4,687,680 physics
  bytes per launch. Reset and respawn passages allocated zero and still
  missed every tick at 14.81 and 15.22 ms median. Scenario debt peaked
  at 2.85 / 0.53 ms on respawn entry (tick 137) and cleared next tick.
- Distributed unit physics rose from 2.77 ms at rest to 3.63 ms median
  during sparse activity (12/64 misses). The crowded stage ended with
  173.67 / 171.97 ms scenario debt. Recovery remains unobserved.
- One separate default-runtime run gave 12.36 ms for unit 056 at 1,024
  and 20.47 ms for unit 033. The latter's size-8 control also missed
  27/32 ticks at 5.23 ms median. These are screening results.

#### What changed the cost

Separate diagnostic builds timed phases or counted work. Both repeated
the uninstrumented traces. On the first construction pass, grid creation
and floor registration took 229 and 228 ms for 353 × 13 × 113 centers
(056 at 1,024), 969 and 506 ms for 385 × 17 × 385 (033, four floors).
These single cold samples include compilation. The corresponding third
passes took 207 / 133 and 838 / 496 ms. Exclude setup from tick time.

| Work across one 1,024-actor window | 056 size 8 | 056 unit | 033 size 8 | 033 unit |
| --- | ---: | ---: | ---: | ---: |
| Dynamic adds / removals | 15,360 / 15,360 | 184,320 / 184,320 | 936 / 792 | 17,240 / 18,760 |
| Pair visits after voxel pruning | 1,374,346 | 189,892 | 101,452 | 101,920 |
| Unique pairs summed per tick | 1,027,536 | 106,170 | 54,340 | 9,984 |
| Repeat visits | 346,810 | 83,722 | 47,112 | 91,936 |
| Bounds rejects | 1,297,990 | 104,072 | 68,880 | 17,376 |
| Admitted updates / contacts | 22,528 / 22,528 | 22,528 / 22,528 | 9,736 / 9,720 | 7,048 / 7,032 |
| Normal solver rows | 22,528 | 22,528 | 35,344 | 35,344 |

- **056.** Twelve times as many membership changes outweighed fewer
  candidates. Median partition preparation rose from 0.97 to 4.73 ms.
  Ordering the eligible list took another 0.46 ms to collect and 1.55 ms
  to sort on the unit grid. Distribution took 2.55 ms and response 2.07 ms.
- **033.** The unit run rebuilt the order on 31/32 ticks. Median list size
  rose from 3,696 to 71,920. Collection took 3.13 ms and sorting 12.69 ms
  median on rebuilds. Response remained near 1.45 ms. Compare unchanged
  versus crossing memberships at fixed floor coverage and awake population.
  Track eligible list size, rebuilds and live wake propagation separately.

#### Replay and boundary checks

All three passes matched the ordered work counters and fingerprints of
dynamic membership, changes, visits, admissions, contact points, event
notifications and solver order within each configuration. Compare every
state and scheduled query on the two untimed passes. The measured pass
checks queries and terminal state. Unit v1 traces follow.

| Case | Trace |
| --- | --- |
| Formation 32 | `1bc5919ab188181e3d5484642227913f` |
| Formation 512 | `05f69c0748c75c7e8422053f0e90825d` |
| Formation 1,024 | `db76c416185ad867be11b880635a39be` |
| Distributed 1,024 | `7d5989865c6955f27327b885ee026509` |

Across matched 1,024 resolutions, slot-ordered IDs, poses, velocities,
sleep and query hashes matched each tick. Formation state hashes matched.
Distributed state hashes differed from tick 33. On tick 67 the coarse
grid admitted 88 additional contacts, all sleeping spheres against floors.
An awake member enables work for other bodies sharing its voxel. Preserve
the **unit** contact and event reference when changing only scan layout.
Do not use equal motion alone to approve a different wake policy.

Two half-radius spheres at X 1.25 and 1.75, Y = Z = 2, shared a scan
cell with configured X addresses 0 and 3. A Y ray at X 1.5 from 1 to 3
and contact processing both missed. Adding X 1 produced two hits and
one enter. On stacked floors with tops at Y 4 and 8, moving the grid
origin from Y 0 to −1 preserved poses and enter order. Two spheres moving
from X 3 through 9 held 54 dynamic memberships across 2/2/2/4/4/2
distinct scan cells. Include these checks before attaching coarse payloads.

#### Coupled storage and shared host

- **Sparse control.** In 32 × 24 × 32 addresses, configure both full X/Z
  sheets at Y 4 and 8 with scan and block edge 8. After five warmups,
  medians across 30 worlds were 1.25 ms creation, 161 µs for 2,048 hits
  plus 2,048 Y 6 misses, 314 µs for 64 add/remove cycles emptying the
  same block at Y 18 and 91 µs disposal after deregistration. Those edits
  allocated 737,568 bytes per batch. Bounds (0,4,0)…(7,8,7) took 10.55 µs
  with 128 outputs and 2,689 work. One less gave incomplete status at 127.
  For 64 occupants at pitch four starting X/Z 1 on Y 4, 64 resident
  radius-four scans took 56.55 µs. Lookup, bounds and scans allocated zero.
  Registration sets matched across worlds. Bucket order varied.
- **Shared host.** Eight kinematic half-radius spheres at X 4, Y 0,
  Z 0…14 step two on a supported lane. Scan nearest at range three,
  command +X at four units/s, prepare all, resolve once and commit in
  order for 96 ticks at 32 Hz. Each run verified 768 pose, neighbor,
  support and ticket samples, 96 voxel transfers and 16 scan transfers.
  Trace `6A2E65C3B3AF1305`. Across four launches, ticks 17–96 had
  median nearest search 7.1 µs, physics 35.0 µs and complete step
  83.6 µs (p99 127.1 µs). A separate allocation probe attributed
  3,808 bytes every eighth tick in this window to physics late simulation.
  Retain that crossing cost as a control. This small host does not
  establish crowd capacity.

Local evidence under `artifacts/gfunit-v1/` includes paired frame logs,
source revisions, binary hashes, temporary probe sources, phase clocks
and per-tick fingerprints. Recreate the matched baselines before Phase 2.

### Occupant scan order

**GF-Issue-028 · 2026-12-28.** Reproduced on Windows x64 .NET 10 Release
at `a18ecf6` after the initial finding on `244d913`. In each fresh world,
create a default dense grid (0,0,0)…(7,0,7). Register 1/2/3 at (1,0,1),
(1,0,5) and (5,0,1). Two resident radius-four scans at (1,0,1) gave
1/2/3 twice in world one and 2/3/1 twice in world two. Separately,
emptying one voxel in ascending slot order and refilling it returned
3/2/1. Dense, sparse and reuse [regressions](../../tests/GridForge.Tests/Grids/ScanCell.Tests.cs)
all failed before the runtime change.

[ScanCell](../../src/GridForge/Grids/Nodes/ScanCell.cs) stores both
generation tokens once per cell. It checks both tokens and the grid
slot before local lookup, rebuilding addresses for visibility and
teardown. [Traversal](../site/guides/Scan-Cells-and-Query-Flow.md#occupant-traversal-order)
uses a pooled list of occupied buckets. The last removal returns a
populated slot map so clearing resets the free list. No per-scan sort,
public API or payload change. All 12 fresh worlds returned 1/2/3 twice.
Keep mutation order fixed for layout comparisons. Compare selected
neighbors separately when changing which voxels share a scan cell.

**Comparison with `a18ecf6`.** Used the Phase 1 host and dependencies
with Gravitas `e009af32`. Four Release process pairs alternated which
build ran first, with tiering disabled and matching dependency hashes.
The first prototype repeated the world address in the lookup and list,
adding about 740 KB on the first four-wave run of 8,192 occupants.
Sharing tokens removed that cost. Reconstructing an address on ticket
lookup still cost 5–10% in paired thread cycles, so the final version
checks the lifetime fields directly.

| Median per workload | HEAD | Fixed |
| --- | ---: | ---: |
| Sparse control, 64 resident scans | 60.8 µs | 50.2 µs |
| Shared host, nearest search | 7.5 µs | 6.8 µs |
| Shared host, complete step | 87.8 µs | 87.2 µs |
| 100 guided actors, complete frame | 6.24 ms | 6.25 ms |
| 500 guided actors, complete frame | 28.48 ms | 29.22 ms |

The same 30 sparse worlds per launch retained every neighbor. Scans
allocated 0 B. Shared ticks 17–96 kept trace `6A2E65C3B3AF1305` and
the 3,808 B crossing pattern. For Trailblazer `group-capture 1 Ungrouped`,
a temporary copy corrected the stale zero-center preflight to
`Fixed64.MaxValue / 3` in both arms (TRB-Benchmark-035). All 192
measured frames per size and build matched hashes and allocated 0 B.
Timing was noisy. Sparse p99 was 115 versus 789 µs and 500-actor p99
was 36.7 versus 170 ms. Earlier runs had spikes on either build.

To check the 500-actor difference, load both assemblies in isolated
contexts in one process. Alternate eight pairs of 16-frame blocks after
two warmup pairs and repeat in reverse load order. Median paired thread
cycles for `Simulate16Frames` including validation fell 2.8% and 2.1%.
This did not reproduce a sustained slowdown. The slow frames remain
unexplained. Repeat on an otherwise idle host before setting a budget.

[Occupant waves](../../tests/GridForge.Benchmarks/Memory/OccupantWaveBenchmarks.cs)
used four waves per invocation. Median first-call allocation fell from
16,973,392 to 16,758,352 B. Warm calls kept 14,309,120 B and took
27.49 versus 27.97 ms. Exact ticket lookup kept 0 B. Alternating both
assemblies in one process for 60 pairs after 20 warmups, the lookup
cycle difference changed sign with load order (−10% to +7% across
four launches). No consistent lookup gain or loss.

The CI-pinned source stack passed 1,724 tests per Windows and Linux x64
Release and ReleaseLean run, full reported line, branch and executable
method coverage, and all 12 NativeAOT operations. Each operation replayed
twice with the same frozen inputs.

## Phase 2 — Prove independent sizing and shared coverage

Use the same unit world, configured addresses and commands throughout.
First compare the coupled and separated implementations with voxel
physics and both sizes set to 8 on every axis. Hold scan dimensions
at 8 × 8 × 8 and vary only sparse block size (4, 8, 16).
Measure the cost of separate lifetimes, block lookups and occupancy scans.
Then hold storage fixed and vary the shared scan dimensions below. At each
size compare voxel physics with scan-cell physics on the same overlay.
Include a dense control. Treat these as experiment points.

| Shared scan dimensions | Question |
| --- | --- |
| Current voxel path and grouped 1 × 1 × 1 | What does the mechanism itself cost? |
| 2 × 2 × 2, 4 × 4 × 4, 8 × 8 × 8 | Where do fewer updates stop paying for extra pairs? |
| 8 × 4 × 8 and 8 × 3 × 8 | Does limiting Y help stacked floors at fixed horizontal density? |
| 16 × 4 × 16 | Does the previous high-rejection case recur with unit voxels? |

- Compare direct enumeration with grouping the existing ordered resident
  voxel results in a test oracle. Include [Gravitas padding][refresh] and
  the physical maximum-edge filter. Never substitute the size or center of
  the coarse group for the physical cell. Count addresses visited, including
  empty sparse spans. Avoid a full fine-voxel walk on the normal direct path.
- Prove every eligible candidate survives. Two bodies can share a group
  while touching only in a sparse hole. Verify a common eligible physical
  voxel before admitting that pair. Test a query through the same gap.
  A local refinement is acceptable where needed. Charge it to the trial.
- Test removal of a covered and an unrelated sparse voxel in one group
  before selecting storage. Reject a design that loses edit protection
  or blocks every edit in the group.
- Exercise a complete public-host 3D step with moving neighbors, a
  stationary scan and a sparse edit. Compare real work per frame with
  and without physics on the shared cells. Keep exploratory code
  disposable until the winning path has a caller.

**Exit.** Review the first working boundary independently. Record storage
overhead separately from scan and physics costs. Require repeatable useful
savings at equal physical results before expanding. Investigate ambiguous
results. If shared cells fall short, apply the [decision rule](#layout-decision)
before pursuing any additional index.

## Phase 3 — Implement the GridForge contract

Implement in order. Verify each step before adding the next.

1. **Separate sparse storage.** Count configured physical voxels per scan
   cell independently of occupant activity and block lifetime. Materialize
   on the first physical voxel. Retire safely on the last eligible removal.
   Keep empty space absent. Check initial loading, live adds, removals,
   rejected mutations, rollback and bulk teardown.
2. **Expose per-axis scan dimensions.** Use the same projection for dense
   and sparse storage, position snapping, key lookup and direct traversal.
   Validate both sets of counts, clipped ranges, products and key overflow
   before publication. Expose the resolved dimensions without presenting
   one scalar as an unequal triple. Document omitted and conflicting inputs.
3. **Attach partitions to shared cells.** Resolve by live world, grid
   generation and local scan address. Reject stale attachments and cached
   handles after a cell disappears and returns under the same grid,
   grid slot reuse, reset and world reuse. Keep pooled references local
   to the operation. Preserve a live cell when only its storage changes.

**Boundary test.** With 16-address blocks and 8 × 3 × 8 scan cells, put
one voxel each at local Y 14, 15 and 16 on the same column. Remove 16
to empty a block while 15 keeps their scan cell alive. In a fresh run
remove 14 to retire a scan cell while 15 keeps their block alive. Check
keys, surviving tickets and attachments, then re-add and verify stale
handles stay invalid. Repeat with a blocked removal and clipped edges.

- Preserve [configuration](../../src/GridForge/Configuration/GridConfiguration.cs)
  normalization, geometry equality, named registration and priority.
  Prefer a separate setup input over widening the unmanaged MemoryPack
  layout. Verify existing JSON and Standard MemoryPack fixtures plus
  explicit save and restore of both new host inputs in supported profiles.
- Check [sparse traversal and work limits](../site/guides/GridTracer-and-Coverage.md#bounded-exact-queries).
  Rectangular voxel bounds follow block order. Bounded lookup reserves
  comparisons from the live block count. Changing scan dimensions alone
  must preserve both. When storage varies, check the configured order,
  sufficient and one-short budgets and equal complete physical results.
  Preserve exact legacy order and charges for unchanged configurations.
- Exercise attach, exact lookup, duplicate type and parent rejection,
  overflow, failed add, self-removal, replacement, overlapping hooks,
  ordinary withdrawal and bulk teardown. Preserve [callback visibility
  and order](../site/guides/Occupants-and-Partitions.md), lock ordering
  and failure reporting. Reuse only after the last active hook finishes.
  Test zero occupants, static-only and retained-empty payloads separately.
- Today a partitioned sparse voxel resists removal. Try deleting that
  voxel and an unrelated voxel in the same group. Preserve accurate
  protection without freezing the neighborhood. Test removal of the last
  eligible voxel, re-addition and changes beneath sleeping bodies. Settle
  invalidation and refresh timing before enabling sparse consumers.
- Verify dense and sparse rectangular grids and both hex orientations.
  Cover negative origins, unequal metrics, clipped edge groups, exact
  faces, corners, one raw unit either side, seams, stacked grids and
  overlapping priorities. Preserve [resident versus effective coverage](../site/guides/GridTracer-and-Coverage.md),
  occupant tickets, ordered radius scans and blockers. Check hidden
  resident physics even when a higher-priority sparse hole masks a cell.

**Exit.** A public caller can configure, trace, attach, retrieve, detach
and rebuild without private access. Existing voxel-only and occupant-only
callers pass unchanged. Review the shared code and its production users
before extending the consumer.

## Phase 4 — Verify both consumers

Run a 32 Hz crowd through one shared `GridWorld`. Use Trailblazer's
[100- and 500-actor movement groups][groups] as navigation controls.
Add a distinct crossing route with actual occupancy transfers and resident
neighbor scans. Run ungrouped and grouped agents through the same commands
with voxel physics and shared-cell physics. Follow the [adapter frame][frame]
to prepare all targets in stable order, resolve physics once, commit the
accepted poses and finish navigation. Keep standalone controls runnable
without introducing a dependency between the core libraries.

At fixed scan dimensions, varying storage must preserve scan order.
Changing dimensions can regroup [radius scan results](../../src/GridForge/Grids/Managers/GridScanManager.cs).
Verify deterministic traversal per layout and matching registrations
including multiplicity across layouts. Check stale-ticket rejection,
selected neighbors, steering, accepted poses, arrival and replay.
Exercise spatial scans and layer-locked top-down scans across stacked floors.
Keep registration API work under [GF-Benchmark-018](benchmark-signal-hardening-backlog.md#gf-benchmark-018--registration-aware-spatial-queries).

For Gravitas, verify the following against the voxel reference.

1. Drive the selected path through registration, movement, sleep, wake,
   mobility changes, removal, recovery and teardown. Keep projected query
   and CCD bounds current even when the membership list stays identical.
   Check bodyless statics, a floor spanning many groups and a fast mover
   crossing several groups in one tick.
   Straddle a voxel-only grid and a grouped grid, then two grouped grids
   with different extents. With one overlapping pair and a single-target
   query, require one ordered contact and one hit across the seam. Check
   wake-up and unload either side without stale entries or losing the
   surviving membership.
2. Compare first shared candidate order, duplicate suppression, live wake
   propagation, contact and callback order, impulses and per-tick replay
   against the voxel reference. Repeatability within one layout alone
   cannot detect a changed solver order. Rebuild derived membership on
   checkpoint restore and test continuation after an edit.
3. Verify ray and sweep endpoints, overlaps, physical support, batches,
   bounded queries and CCD against the same eligibility rules. Preserve
   [work limits][queries], stale detection, scratch ownership and explicit
   incomplete results. Include exact capacity and one-short cases. A
   missed candidate must never be reported as a complete negative.
4. Check pure 3D, planar X/Z, Both and Mixed separately. Preserve planar
   storage identity, finite mixed slabs and dimension-specific ordering.
   Keep unsupported routes on their existing path, document any deliberate
   difference and prove it works alongside opt-in callers.
5. Public 3D and 2D physics partitions inherit `VoxelPartition`. Preserve
   existing inspection for existing callers. Explain how an opt-in host
   discovers the layout and distinguishes exact voxel membership from
   regional candidate counts. Keep the [selected-cell inspector](partition-diagnostics-plan.md)
   deferred. Stop for an explicit design decision before changing public
   inheritance, edit eligibility, replay or query semantics.

**Exit.** An external host runs matching steps and restores using only
public APIs. Record the comparison for each supported route, including
an unchanged voxel-only host. Resolve divergences before timing acceptance.

## Layout decision

Prefer one shared overlay. Reopen a separate physics layout only when
the **same representative workload** repeatedly shows a conflict at fixed
storage. Show that steering scans and physics each meet their declared
budgets at different dimensions, that no tested shared compromise works,
and that cell dimensions explain the combined miss. Rule out storage,
registration checks, solver work and scheduling first.

Only then compare a separate physics layout against the best shared one.
Charge the extra index, memory, edits, invalidation and teardown to the
complete host step. Require a repeatable improvement that meets the
combined budget and all correctness checks before proposing adoption.
If neither approach qualifies, keep voxel physics and record the constraint
and reopening condition. Return that decision to Gravitas.

## Phase 5 — Measure, harden and hand back

- Repeat Phase 1 on the final source graph. Keep 055 rotation with and
  without departures, 056 formation and 033 distributed wake separate.
  Check 058 melee for crowded groups and 059 volleys at 512 and 1,024
  shots for fast traversal. Keep stacked floors, long static geometry,
  sparse churn and standalone scans as controls. Repeat the shared-world
  crowd and report steering, navigation, physics and full host time
  separately. Keep steering within the navigation total.
- Use matched Release builds, quiet paired launches in both orders,
  identical inputs and verified binaries. Keep runtime defaults separate
  from tiering controls and counters separate from acceptance timings.
  Report setup, retained and peak memory, warm bytes, work counts and
  complete `Simulate` plus `LateSimulate` time alongside scenario time.
  Show p50/p95/p99, maximum, misses, longest run and ticks to recover by
  stage. Screen 056 at 10 ms and 033 at 5 ms under the [budget contract][budget].
- Require equivalent physical outcomes and deterministic replay, no new
  warm allocations, bounded retention across reuse and a repeatable step
  improvement. Check unused-feature cost and all protected controls.
  Investigate adverse or ambiguous results. A measured regression needs
  explicit acceptance. Record budget misses even when the candidate wins.
- Run affected suites and replay gates across GridForge, Gravitas and
  Trailblazer, including the adapter. For GridForge
  build both targets, verify full line, branch and executable-method
  coverage in Release and ReleaseLean and run [NativeAOT replay](../site/guides/Testing-and-Benchmarking.md#nativeaot-replay)
  in both profiles. Check the public setup example, updated guides,
  migration notes where needed and DocFX links and warnings.
- Review the full diff independently. Remove rejected trials, report net
  runtime growth, shared code, remaining duplication and production
  callers. Keep GridForge independent of both consumers. After upstream
  changes land, update adopting consumers' build/test pins in dependency
  order and recheck the pinned graph. Record the verified configuration
  or no-change reason and reopening condition. Return 056 and 033 to
  Gravitas Phase 8 with the next measured constraint. Keep signal status
  with its original owner.

[groups]: https://github.com/mrdav30/Trailblazer/blob/d4c4ecbdca151be0c7419eb08d088ab283e53a2e/tests/Trailblazer.Benchmarks/Pathing/NavigationMovementGroupFrameBenchmarks.cs
[frame]: https://github.com/mrdav30/Trailblazer/blob/d4c4ecbdca151be0c7419eb08d088ab283e53a2e/docs/site/guides/Gravitas.md#one-fixed-frame
[movement]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#supported-movement
[rotation]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#sustained-crossing-cost
[budget]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#budget-contract
[partitions]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/src/Gravitas/Partitions/3D/PhysicsPartition.cs
[retained]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/src/Gravitas/Partitions/RetainedPartitionLifecycle.cs
[refresh]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/src/Gravitas/Core/3D/Services/GravitasCollisionService.cs#L200-L259
[queries]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/src/Gravitas/Queries/PhysicsQueryScratch.cs
