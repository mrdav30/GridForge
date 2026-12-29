# Spatial Cell Partitioning and Resolution Independence

**Opened:** 2026-12-28

**Status:** Standalone work completed 2026-12-29.
[Phase 5](#standalone-handoff) returns physics performance work to
Gravitas. Keep [distributed wake](#distributed-wake) and [supported
formation](#formation-layouts) as regression controls. The owner deferred
the [500-actor comparison](#combined-host-follow-up). Its measured
regression and reopening criteria remain open.

Can 1,024 agents cross a town built from unit blocks without updating their
physics memberships at every block boundary? Can a host shorten the vertical
extent of a partition to keep upstairs and downstairs crowds apart, while
leaving the building, paths and exact contacts unchanged?

**Design decision · 2026-12-29.** GridForge supports typed partitions
on both individual voxels and spatial cells (`ScanCell`). Gravitas uses
spatial cells as its sole partition strategy across 3D, 2D and Mixed.
Occupant queries and physics share one overlay sized independently
of sparse storage. [Phase 2](#phase-2-results) established feasibility.

GridForge owns storage, addressing, traversal and typed attachment.
Trailblazer owns steering and navigation. Gravitas owns collision eligibility,
response and replay. The [standalone handoff](#standalone-handoff) returns dense
melee to Gravitas for prioritization.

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

Choose geometry, storage and scan dimensions at grid setup.
The example describes one building and sets no new defaults.

| Host choice | Example | Responsibility |
| --- | --- | --- |
| Physical geometry (`GridTopologyMetrics`) | Unit rectangular voxels | World-space scale, individual edits, blockers, occupancy and navigation. A voxel does not automatically create a collider. |
| Sparse storage (`GridConfiguration.Layout` → `SparseBlockSize`) | 16 addresses per axis | Group configured voxels for storage, lookup and mutation. Dense grids need no sparse block setting. |
| Shared spatial overlay (`GridConfiguration.Layout` → `ScanCellDimensions`) | 8 × 3 × 8 addresses | Group occupant scans and physics partitions on the same `ScanCell` instances. Either consumer can run alone. |

- Use a positive scalar for sparse blocks and three positive counts for
  scan cells, in X/Y/Z or Q/layer/R for hex prisms. Group both from local
  zero and clip each independently at the grid edge. Allow dimensions
  that do not divide evenly. Three half-height layers span 1.5 world units.
  An axial group has the footprint of its constituent hexes.
- Keep both choices immutable for the grid lifetime. `GridLayout` owns
  the storage kind, block edge and scan counts. Scans default to 8³
  independently of storage. Sparse block edges default to 8. Use
  `GridDimensions` for cubic or per-axis counts.
- For voxel-sized physics partitions, choose 1 × 1 × 1 scan cells.
  This uses the same spatial-cell implementation and also sets the
  granularity of occupant scans. Equal granularity does not guarantee
  the old timing or scan order. Hosts can still attach voxel-local
  data directly to a `Voxel` at any scan size.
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
| [VoxelGrid](../../../src/GridForge/Grids/VoxelGrid.cs) and [ScanCell](../../../src/GridForge/Grids/Nodes/ScanCell.cs) | Reuse local projection, keying and storage where lifetimes agree. An empty occupant index can still have a live physics partition. Keep occupant tickets and the active scan set independent. |
| [GridTracer](../../../src/GridForge/Utility/GridTracer.GridCoverage.cs) | Start from direct scan range traversal and caller scratch. Check the resident coverage rules below before using it for physics. |
| [`PartitionProvider<T>`](../../../src/GridForge/Spatial/PartitionProvider.cs) | Reuse exact-type lookup, two inline entries, overflow, ordered enumeration and compaction. Measure the cost of unused cells before choosing eager storage. |
| [Voxel](../../../src/GridForge/Grids/Nodes/Voxel.cs) and [VoxelPartition](../../../src/GridForge/Spatial/VoxelPartition.cs) | Share reservation, publication, withdrawal and callback rules where both owners exercise them. Keep the physical parent and hooks truthful. A region cannot pose as one of its voxels. |
| [Gravitas partitions][partitions] and [retained lifecycle][retained] | Keep role sets, live awake checks, delta refresh, pooling, empty eligibility and expiry. Identify which operations actually require a voxel parent before extracting shared logic. |

The [sparse storage owner](../../../src/GridForge/Grids/Storage/SparseVoxelGridStorage.cs)
manages independent maps. Each [block](../../../src/GridForge/Grids/Storage/SparseVoxelBlock.cs)
stores its physical voxels. Dense and sparse grids share
[scan lookup, traversal and release](../../../src/GridForge/Grids/Storage/ScanCellStorage.cs).
Preserve `Voxel.ScanCellKey` as a scan address. Avoid a second provider implementation,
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
   Follow the [source benchmark workflow](../../site/guides/Testing-and-Benchmarking.md#benchmarking-unreleased-sibling-libraries).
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
exposed [GF-Issue-028](../issue-tracker.md#gf-issue-028) and left the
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
3/2/1. Dense, sparse and reuse [regressions](../../../tests/GridForge.Tests/Grids/ScanCell.Tests.cs)
all failed before the runtime change.

[ScanCell](../../../src/GridForge/Grids/Nodes/ScanCell.cs) stores both
generation tokens once per cell. It checks both tokens and the grid
slot before local lookup, rebuilding addresses for visibility and
teardown. [Traversal](../../site/guides/Scan-Cells-and-Query-Flow.md#occupant-traversal-order)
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

[Occupant waves](../../../tests/GridForge.Benchmarks/Memory/OccupantWaveBenchmarks.cs)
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

### Phase 2 results

**2026-12-28 · Proceed with independent sparse blocks and one shared
scan overlay.** Grouping paid for itself in the large formations.
The small dense host was faster with voxel physics. The tests found
no conflict requiring a second layout. Keep the current defaults
pending the larger shared-host comparison.

**2026-12-29 · Migration decision.** Use the committed voxel implementation
as an external comparison during the Gravitas migration. The extra
~15 µs per dense eight-actor tick warrants investigation in Phase 5.
Maintaining two physics strategies would duplicate work across collision,
queries, retention and restore. Retire the voxel strategy once verified.

Used the Phase 1 Windows machine, Release settings and unit-world v1
commands. Ran committed GridForge `0da5b48`, Gravitas `e009af32` and
Trailblazer `7334e0e2` first, with the same math, collections and
Chronicler revisions as Phase 1. All five reference traces matched.
Used disposable source copies with tiering off and counters separate
from timings. Reversed launch order for paired comparisons. Verified
matching core DLL hashes across hosts within each build. The trial
used one rectangular grid, unit geometry and the public 3D host loop.

#### Independent storage

Kept the two existing maps. A block owns physical lookup. Each scan
cell counts configured voxels across blocks. At Y 14/15/16 the
[boundary test](#phase-3--implement-the-gridforge-contract) preserved
the cell and ticket at 15 through either removal and re-add. Occupied
removals failed and stale occupant tickets stayed invalid. Attachment
handles and failure rollback still need the Phase 3 tests.

Same sparse sheets and batches as Phase 1, scans fixed at 8³. Each
entry gives medians in µs from two launches of 30 worlds each.

| Block edge | Create | 4,096 lookups | 64 edit cycles | 64 scans | Dispose |
| --- | ---: | ---: | ---: | ---: | ---: |
| Coupled 8 | 1,290 / 1,284 | 167 / 168 | 318 / 321 | 48 / 48 | 97 / 110 |
| Separate 8 | 1,303 / 1,320 | 165 / 181 | 322 / 341 | 48 / 49 | 96 / 116 |
| Separate 4 | 1,295 / 1,381 | 126 / 143 | 322 / 352 | 48 / 49 | 113 / 133 |
| Separate 16 | 1,319 / 1,429 | 200 / 236 | 320 / 426 | 48 / 51 | 95 / 142 |

At equal sizes separation added 176 bytes at setup and 3,072 bytes
per edit batch. Lookup, bounded coverage and scans stayed allocation
free. Block edges 4/8/16 charged 2,049/2,689/3,649 work for 128 results.
One less stopped at 127. Varying **only** scans kept work at 2,689.
Scan order could change across dimensions. Neighbor sets agreed.
At block edge 8 the 64 scans took 441 / 533 µs at 1³, 61 / 62 at 4³
and 62 / 65 at 16 × 4 × 16. A small storage block need not force small
scans.

#### Physical coverage and order

For all 21 block and scan combinations, compared direct traversal with
grouping resident voxel results after half-unit padding and the physical
maximum-edge filter. Per layout and storage kind, checked 1,208 boxes
and 38,656 box pairs, including negative origins, clipped edges and
one raw unit either side of boundaries. The first common eligible XYZ
address matched for all 1,806 dense and 697 sparse intersections.
At 8 × 3 × 8, 77 sparse nominations overlapped only in holes. In 93
boxes the first-seen group order differed from sorted group order.

- **Dense.** Clip the physical range once per axis, then visit groups.
  At 8 × 3 × 8 this visited 4,544 groups for 117,660 eligible addresses.
- **Sparse.** Of 4,544 group positions, 493 were absent and only 1,733
  had configured coverage inside the clipped range. Walking until the
  first hit cost 66,576 voxel probes. Seeking ahead in the existing
  ordered voxel cache took 11,608 binary searches. Across 21 warm
  batches at block edge 8, median time fell from 2.74 to 0.81 ms per
  1,208 boxes, zero bytes. At 1³ it rose from 1.48 to 1.62 ms. Keep
  direct single-address lookup as a control. Charge search comparisons
  explicitly before using this technique for bounded work.
- **Contacts.** Reused Gravitas role sets, retention, delta publication
  and solver. Sort candidate rows by first eligible physical voxel and
  pair order. For sleeping pairs require an awake dynamic covering that
  same voxel. Revisit later addresses after wakes. Queries still traversed
  physical voxels and filtered grouped IDs into reusable scratch.
- **Live checks.** The gap still gave zero hits and enters, the bridge
  two hits and one enter. Removing covered X 1 failed before and after
  removing and restoring unrelated X 0 in the same group (edge ≥ 2).
  The ray still hit. Stacked poses and enter order matched at both
  origins. At the first position with Y origin 0, heights 8/4/3 gave
  3/4/3 dynamic memberships across 2/3/3 groups. Shifting the origin
  to −1 gave 2/2/4 across 2/2/3. Shorter cells alone cannot guarantee
  floor separation.

#### Eight-actor host

At each of the seven dimensions, ran both physics paths on both dense
and sparse grids, twice. Added a stationary radius-five scan each tick
and a sparse removal and replacement on tick 33 to the eight-actor
host. The sparse grid was fully populated and the removed voxel restored
before scanning. This measures invalidation with unchanged geometry.
All 56 launches matched the Phase 1 trace, support, tickets and
expected stationary sets. Ticks 17–96 include the edit.

| 8³ scans, block edge 8 where sparse | Median nearest / stationary / physics (µs) | Full tick medians by launch (µs) | Pooled p99 (µs) |
| --- | ---: | ---: | ---: |
| Dense voxel | 6.1 / 1.1 / 35.6 | 86.1 / 86.8 | 113 |
| Dense grouped | 6.1 / 1.3 / 42.5 | 101.2 / 100.8 | 257 |
| Sparse voxel | 6.7 / 1.4 / 66.0 | 131.1 / 136.3 | 759 |
| Sparse grouped | 6.7 / 1.2 / 55.9 | 132.7 / 125.8 | 187 |

Sparse median results changed direction with launch order. The edit
tick allocated 53,624 bytes with voxel physics and 4,424 grouped.
The other 79 ticks allocated 38,080 and 336 respectively. At 1³ the
dense median grew from 175 / 178 to 192 / 196 µs with grouping. Keep
small hosts and queries in the comparison as the crowd size increases.

#### Formation and distributed physics

At 1,024 movers, the instrumented 22-tick passage reproduced the
unit trace and 22,528 contact updates for every layout. Visits include
repeats. Each row removed as many memberships as it added.

| Scan layout with grouped physics unless noted | Dynamic adds | Pair visits | Bounds rejects |
| --- | ---: | ---: | ---: |
| Voxel physics, 8³ scans | 184,320 | 189,892 | 104,072 |
| 1³ | 184,320 | 189,892 | 104,072 |
| 2³ | 40,960 | 201,634 | 116,464 |
| 4³ | 15,360 | 223,169 | 175,037 |
| 8³ or 8 × 3 × 8 | 3,200 | 363,838 | 330,130 |
| 8 × 4 × 8 | 6,400 | 363,838 | 330,130 |
| 16 × 4 × 16 | 2,880 | 731,894 | 704,152 |

The committed voxel run gave 0.30 / 8.18 / 14.92 ms at 32 / 512 /
1,024 movers and 24.75 ms distributed. The table compares the two
physics paths in the same trial binary, with 8³ scans, counters off
and the Phase 1 passage and crowded windows. All unit traces and
per-tick population, pair and query-frame counts matched HEAD.

| Case | Voxel medians (ms) | Grouped medians (ms) | Pooled p99, voxel → grouped (ms) | Over physics cap, voxel → grouped |
| --- | ---: | ---: | ---: | ---: |
| 056 · 32 | 0.30 / 0.30 | 0.16 / 0.15 | 0.77 → 0.23 | 0 → 0 of 44 |
| 056 · 512 | 7.48 / 7.62 | 2.68 / 2.61 | 14.32 → 3.67 | 2 → 0 of 44 |
| 056 · 1,024 | 15.22 / 14.79 | 5.51 / 5.35 | 27.07 → 7.52 | 44 → 0 of 44 |
| 033 · 1,024 | 26.02 / 25.41 | 2.74 / 2.53 | 33.81 → 4.06 | 64 → 0 of 64 |

**Allocation gate remains open.** At 1,024, 8³ cut first-passage
physics allocations from 4,687,680 to 125,768 bytes. Reset passage
stayed at zero. On respawn, transient membership growth added 48,360
bytes in march and 107,368 in passage. Awake sets and sorted IDs grew
as entries preceded departures. Reserving earlier still left 4,672
bytes in passage and raised first-passage cost to 288,976 bytes.
Keep the respawn case with reused IDs and measure retained capacity
in Phase 4.

At 8 × 3 × 8 the 1,024 passage took 5.58 / 5.64 ms with the same
allocation issue. At 16 × 4 × 16 it took 5.84 / 6.06 ms despite twice
the visits. That layout added no respawn march or passage bytes at
512 or 1,024. Both paths still allocated 196,608 bytes on the 1,024
respawn wake. Distributed medians at 16 × 4 × 16 were 2.57 / 2.89 ms.
Keep both horizontal sizes as controls.

Independent reviews covered the first working boundary and the decision.
The prototype used a single temporary attachment, bypassed multi-grid
selection and changed candidate ordering work. Attribute the timings
to that whole path. Phase 3 owns typed attachment, invalidation and
topology tests.
Phase 4 must compare full event and solver order, bounded queries, replay
after restore and larger steering hosts before adoption. No dependency
or pin changes. Local evidence in `artifacts/gfphase2/` includes revisions,
probe sources, per-tick results and separate work counts.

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
3. **Attach partitions to shared cells.** Keep `VoxelPartition` and its
   public voxel operations intact. Reuse `PartitionProvider<T>` and the
   common attachment lifecycle. Keep parent identity and callbacks
   specific to each owner. Resolve scan cells by live world, grid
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

- Preserve [configuration](../../../src/GridForge/Configuration/GridConfiguration.cs)
  normalization, geometry equality, named registration and priority.
  Carry layout through configuration, including normalization and
  registration definitions. Require the layout in JSON. Use the revised
  numbered binary format as the compatibility baseline. Test additive
  fields in nested saves and recheck NativeAOT with each new setting.
- Check [sparse traversal and work limits](../../site/guides/GridTracer-and-Coverage.md#bounded-exact-queries).
  Rectangular voxel bounds follow block order. Bounded lookup reserves
  comparisons from the live block count. Changing scan dimensions alone
  must preserve both. When storage varies, check the configured order,
  sufficient and one-short budgets and equal complete physical results.
  Preserve exact legacy order and charges for unchanged configurations.
- Exercise voxel and scan-cell attachments independently and together.
  With a partition on each parent, withdraw one and verify that the
  other stays discoverable and receives only its own callbacks.
  Exercise attach, exact lookup, duplicate type and parent rejection,
  overflow, failed add, self-removal, replacement, overlapping hooks,
  ordinary withdrawal and bulk teardown. Preserve [callback visibility
  and order](../../site/guides/Occupants-and-Partitions.md), lock ordering
  and failure reporting. Reuse only after the last active hook finishes.
  Test zero occupants, static-only and retained-empty payloads separately.
- Provide bounded typed lookup on scan cells. Verify work charged on
  success, absence and exhaustion. Test an exact budget, one unit short,
  a busy owner and a stale cell. Only a completed lookup can establish
  that an attachment is absent.
- Today a partitioned sparse voxel resists removal. Try deleting that
  voxel and an unrelated voxel in the same group. Preserve accurate
  protection without freezing the neighborhood. Test removal of the last
  eligible voxel, re-addition and changes beneath sleeping bodies. Settle
  invalidation and refresh timing before enabling sparse consumers.
- Verify dense and sparse rectangular grids and both hex orientations.
  Cover negative origins, unequal metrics, clipped edge groups, exact
  faces, corners, one raw unit either side, seams, stacked grids and
  overlapping priorities. Preserve [resident versus effective coverage](../../site/guides/GridTracer-and-Coverage.md),
  occupant tickets, ordered radius scans and blockers. Check hidden
  resident physics even when a higher-priority sparse hole masks a cell.

**Exit.** A public caller can configure, trace, attach, retrieve, detach
and rebuild without private access. Existing GridForge voxel partition
and occupant callers pass unchanged. Review the shared code and its users
before extending the consumer.

### Independent lifetimes

**2026-12-29 · Phase 3, step 1.** [GridLayout](../../../src/GridForge/Configuration/GridLayout.cs)
supplies the optional sparse block edge through `GridConfiguration.Layout`.
Empty grids, index lists and masks use the same admission checks.
At this step the default followed the scalar scan size. Step 2 separates
both defaults and moves the storage kind into the layout.
See the [tower example](../../site/guides/Sparse-Grid-Storage.md#choose-a-sparse-block-size).

The [column tests](../../../tests/GridForge.Tests/Grids/SparseBlockLifetime.Tests.cs)
use 16-address blocks and scalar scan size 3. Removing Y 16 or Y 14
preserved the ticket at 15. Re-adding the removed voxel rejected the
old ticket. Duplicate adds, occupied and blocked removals, unloading
and reuse passed. [Registration and coverage tests](../../../tests/GridForge.Tests/Grids/GridLayout.Tests.cs)
cover rejected inputs before publication, named grids, both hex
orientations and rectangular block order. Repeat the column with typed
attachments in step 3.

**Measurement.** Ran the Phase 1 sparse sheets on committed `d700e15`
first. For the initial separate-layout prototype, swapped only GridForge
in the same external host on the Windows x64 Phase 1 machine. Used the CI source pins, Release with
tiering off, five warmups and 30 worlds per launch. The first trial
added 48 bytes per removal through two boxed map indexer checks.
Using `TryGetValue` restored the edit allocation baseline.

Median of launch medians in µs. Eight pairs alternated HEAD and the
candidate with the original host. Four launches per explicit block
edge reversed the sweep order. All used size-8 scans.

| Block edge | Create | 4,096 lookups | 64 edit cycles | Bounded query | 64 scans | Dispose |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| HEAD 8 | 1,296 | 180 | 377 | 10.65 | 49.2 | 116 |
| Default 8 | 1,305 | 177 | 363 | 10.57 | 48.9 | 113 |
| Explicit 4 | 1,331 | 142 | 343 | 8.66 | 49.5 | 131 |
| Explicit 8 | 1,303 | 177 | 328 | 10.86 | 48.4 | 109 |
| Explicit 16 | 1,310 | 220 | 344 | 14.57 | 48.9 | 119 |

Paired time differences changed sign. Default setup and edits retained
835,920 and 737,568 bytes per batch. Edge 4 used 896 more setup bytes
and 32 more edit bytes than edge 8. Lookup, bounded coverage and scans
allocated zero. Edges 4/8/16 charged 2,049/2,689/3,649 units for the same
128 outputs. One less stopped at 127. All size-8 scans reproduced
`6425A121E12A3E90`. Keep the legacy default.

**Verification.** Windows and Linux x64 each passed 1,736 tests in
Release and ReleaseLean with full reported line, branch and executable
method coverage. All 12 NativeAOT operations passed twice against the
existing fixtures. Windows Debug passed 1,733 tests. The public tower
example ran separately and DocFX passed with warnings as errors.
Local probes, binary hashes and results are in `artifacts/gfphase3a/`.

### Configuration and save compatibility

**2026-12-29 · Phase 3, step 1 review.** Configuration now owns one
immutable, value-comparable layout. The existing registration methods
carry it through normalization. Storage consumes the validated size.
Geometry keys, derived names and priority remain independent of layout.
The three prototype registration overloads are gone.

The managed layout reference lets MemoryPack use generated numbered fields.
Rebuild consumers. The [migration guide](../../MIGRATION.md#unreleased--grid-configuration-and-binary-saves)
covers the binary break. Step 2 also changes JSON. Hosts recreate settings
when upgrading. GridForge maintains one binary format. The [compatibility tests](../../../tests/GridForge.Tests/Configuration/GridConfigurationMemoryPackTests.cs)
check unknown nested fields and registration admission.
Keep registration schema 1 separate from the host save format.

**Measurement for review.** Repeated committed `d700e15` first. Recompiled
the same external hosts against each build. Four alternating pairs on the
same Windows x64 machine used the Phase 1 pins, Release and tiering off.
Median of launch medians, with five warmups and 30 worlds per sparse
launch. The default configuration kept the same work, partial count,
scan digest and zero warm lookup, bounded query and scan allocations.

| Sparse sheets, µs | Create | 4,096 lookups | 64 edits | Bounded query | 64 scans | Dispose |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| HEAD | 1,260 | 167.3 | 318.6 | 10.62 | 48.1 | 101.4 |
| Embedded layout, omitted | 1,259 | 168.3 | 320.5 | 10.58 | 48.7 | 99.4 |

Setup rose from 835,920 to 835,984 bytes per world. Edits stayed at
737,568 bytes per batch. Small timing shifts do not establish a speedup.

The default named fixture used two warmup batches and seven measured
batches of 10,000 operations per launch. Writes include a new byte array.
Numbers below compare HEAD → candidate. Registration reads include the name.

| Host value | Payload bytes | Read ns | Write ns | Read B | Write B |
| --- | ---: | ---: | ---: | ---: | ---: |
| Standard binary configuration | 104 → 109 | 5 → 59 | 52 → 139 | 0 → 0 | 128 → 136 |
| Standard binary registration | 124 → 133 | 50 → 122 | 56 → 289 | 32 → 32 | 152 → 160 |
| JSON registration | 475 → 475 | 5,594 → 5,636 | 2,253 → 2,252 | 3,648 → 3,688 | 1,448 → 1,464 |

The new format costs more at save and load. The separate sparse fixture
with an explicit block edge of 16 uses 138 binary or 507 JSON bytes.
Review those costs with the API change before committing.

**Verification.** Windows and Linux x64 each passed 1,739 Release and
1,737 ReleaseLean tests with full reported line, branch and executable
method coverage. All 12 NativeAOT operations passed twice. Standard
publish retains upstream MemoryPack warnings. Windows Debug passed
1,736 tests. The tower example, DocFX and Pages checks passed. A .NET
10 host referencing the matching .NET Standard 2.1 assemblies reproduced
the binary fixtures and sparse JSON. Local evidence is in
`artifacts/gfconfig3/`.

### Per-axis scan dimensions

**2026-12-29 · Phase 3, step 2.** [GridLayout](../../../src/GridForge/Configuration/GridLayout.cs)
owns storage kind, sparse block edge and [scan dimensions](../../site/guides/Scan-Cells-and-Query-Flow.md#choose-scan-dimensions).
The configuration keeps bounds and topology. One [GridDimensions](../../../src/GridForge/Configuration/GridDimensions.cs)
value type represents a grid, a scan group or a map of groups.
`new GridDimensions(4)` means 4 × 4 × 4. Use three arguments for
unequal counts. The topology resolves a voxel address, then one
projection groups it for lookup, snapping and traversal. The public
`VoxelGrid.Dimensions` and `VoxelGrid.ScanCellDimensions` expose the same
axes. The scalar fallback and throwing getter are gone.

Each map independently admits up to 2²⁹ possible keys. The [layout tests](../../../tests/GridForge.Tests/Grids/GridLayout.Tests.cs)
admit exactly that many scan keys and reject an oversized block or scan
map before publication. Addresses beyond a clipped edge or below zero
now return −1 from key lookup. The [projection tests](../../../tests/GridForge.Tests/Grids/ScanCellDimensions.Tests.cs)
exercise 8 × 3 × 5 groups, unequal metrics, both hex orientations,
dense and sparse storage, seams, stacked floors and a priority mask.
The Y 14/15/16 column passed with 16-address blocks and 8 × 3 × 8 scans.

**Sparse sheets before review.** The first per-axis candidate still had a
scalar fallback and an optional override. Ran committed `5f3302f` first. Used the same Windows
x64 machine, CI source pins and Release settings with tiering off.
Five rounds rotated the starting layout. Each launch warmed five worlds
then measured 30. Values are medians of launch medians in µs. Storage
stayed at 8. Explicit triples also set the block edge explicitly.

| Scan counts | Create | 4,096 lookups | 64 edits | Bounded query | 64 scans | Dispose |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| HEAD 8³ | 1,250 | 166.4 | 322.5 | 10.64 | 48.3 | 91.1 |
| Default 8³ | 1,254 | 164.6 | 323.8 | 10.58 | 48.6 | 89.7 |
| Explicit 8³ | 1,261 | 162.7 | 320.0 | 10.57 | 48.1 | 88.3 |
| 8 × 3 × 8 | 1,280 | 163.8 | 318.6 | 10.57 | 49.1 | 90.5 |
| 16 × 4 × 16 | 1,257 | 162.5 | 316.7 | 10.58 | 58.4 | 89.3 |

Each layout returned the same neighbor sets. The largest groups changed
visit order to `0B56CCD6F63DEA90` from `6425A121E12A3E90`. Bounded queries
charged 2,689 for 128 results and stopped at 127 one unit short.
Warm lookup, bounded queries and scans allocated zero. Setup rose from
835,984 to 836,112 bytes per world. Edits stayed at 737,568 bytes per
batch. The sparse sheets alone give no reason to change the default.

**Superseded prototype.** Omitted dimensions preserved JSON.
The numbered binary field uses slot 7. The default named fixture grew
from 133 to 150 bytes. HEAD read past the new field and retained the
name and priority, but cannot apply per-axis grouping. Upgrade all peers.
Both public examples and the sparse save fixture passed with .NET 10
and .NET Standard 2.1 assemblies. Windows and Linux x64 each passed
1,753 Release and 1,751 ReleaseLean tests with full reported line, branch
and executable method coverage. All 12 NativeAOT operations passed twice
with the known upstream Standard warnings. Windows Debug passed 1,750
tests. DocFX and Pages checks passed. Evidence is in `artifacts/gfaxis3/`.

### Layout review

**2026-12-29 · Phase 3, step 2 review.** The [migration guide](../../MIGRATION.md#unreleased--grid-configuration-and-binary-saves)
covers the constructor and save breaks. The new layout occupies
configuration slot 8. Retire slots 2, 5, 6 and 7 and layout slot 0.
Dense and sparse named fixtures each use 157 binary bytes. JSON requires
a layout on read. A missing layout cannot silently turn a sparse grid into
a default dense grid. Both profiles validate the counts before registration.

**Sparse sheets after review.** Ran committed `5f3302f` before editing,
then the staged prototype. Repeated five rotating rounds with the final
changes, the same CI pins, Windows x64 Release and tiering off. Each process
warmed five worlds and timed 30. Values are medians of process medians
in µs, with an 8-address block edge and a reusable configuration.

| Scan counts | Create | 4,096 lookups | 64 add/remove pairs | Bounded query | 64 scans | Dispose |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| HEAD 8³ | 1,262 | 173.2 | 326.7 | 10.61 | 48.5 | 105.6 |
| Staged 8³ | 1,284 | 172.5 | 329.3 | 10.61 | 49.2 | 108.4 |
| Revised 8³ | 1,287 | 177.1 | 328.4 | 10.80 | 49.0 | 106.0 |
| Revised 8 × 3 × 8 | 1,286 | 178.9 | 330.5 | 10.98 | 49.9 | 109.7 |
| Revised 16 × 4 × 16 | 1,269 | 176.0 | 327.7 | 10.93 | 59.5 | 108.4 |

The revised default bounded query took 0.18 µs more than HEAD in the
final run and 0.35 µs more in the first comparison. Treat this as an API
change with a small timing cost on these sheets. Recheck bounded queries
when measuring consumer traversal. The largest groups still changed visit
order and cost more per scan. Neighbor sets, exact work (2,689 for 128
results) and one-short completion (127) agreed across all layouts.

World setup allocated 835,920 bytes, down 64 from HEAD and 192 from the
staged version. Edits allocated 737,568 bytes per batch. Warm lookup,
bounded queries and scans allocated zero. Setup excludes construction
of the immutable layout.

**Validation.** Windows and Linux x64 each passed 1,755 Release and
1,753 ReleaseLean tests with full reported line, branch and executable
method coverage. All 12 NativeAOT operations passed twice with the known
upstream Standard warnings. Windows Debug passed 1,752 tests. External
hosts ran both guide examples and checked the sparse save fixture against
.NET 10 and .NET Standard 2.1 assemblies. DocFX built without warnings
and the Pages check verified 250 rendered pages. Local evidence is in
`artifacts/gflayout4/`.

**Consumer follow-up.** See [Phase 4](#consumer-results) for the migration
of Trailblazer's storage lookup and consumer grid construction.
In GridForge-Unity, extend both conversions in `SerializableGridConfiguration`
and test 8 × 3 × 8 scans with block size 16. The six-field adapter loses
layout settings. Unity tooling stays outside this plan.

### Shared cell partitions

**2026-12-29 · Phase 3, step 3.** [Host example](../../site/guides/Occupants-and-Partitions.md#attach-a-scan-cell-partition)
and [bounded lookup](../../site/guides/GridTracer-and-Coverage.md#bounded-exact-queries).
`ScanCellPartition` and `VoxelPartition` share exact-type storage, claims,
rollback, withdrawal and bulk notification. The parent sets the index and
supplies the callbacks. Cell providers are lazy and retain warmed capacity.
Occupant activity has no bearing on attachment or discovery.

A [WorldScanCellIndex](../../../src/GridForge/Spatial/WorldScanCellIndex.cs)
captures both runtime generations, grid slot, local key and initial
materialization. Initial cells use sequence zero. A cell created by a
runtime sparse addition uses that edit’s committed sequence. Later changes
keep the identity until the last voxel goes. Rebuild references and attachments after restore.

**Review findings.** [Lifecycle tests](../../../tests/GridForge.Tests/Grids/ScanCellPartition.Tests.cs)
reproduced a detached grid accepting attachments from a voxel callback.
Seal every retiring grid before callbacks and hide its scan map before
returning individual cells to the pool. Reserve payloads before taking a
target monitor. An outstanding ordinary hook prevents recycling that parent.
On final sparse removal, detach and commit before notifying outside edit
locks. Finish queued publication before surfacing a reporting failure.

Reading tokens directly from the pooled grid failed when a first hook
unloaded it and another world reused it before the last hook. Copying
the ownership data into each cell worked but grew a fresh cell from 80
to 104 bytes on Windows x64. [ScanCellOwner](../../../src/GridForge/Grids/Nodes/ScanCellOwner.cs)
shares the grid's occupant monitor and lifetime data. A grid with
outstanding detached callbacks gets a fresh owner on reuse. Ordinary
reuse keeps the monitor and the cell is back to 80 bytes.

**Sparse edit contract for Phase 4.** Keep one existing voxel partition
as an edit guard only on protected sparse addresses. Share the guard
among members using that address, including sleepers and static members.
Carry the actual role lists on scan cells alone. This avoids calling host
predicates under mutation locks. An unguarded voxel can leave a group
without disturbing another member's ticket or attachment. The [column
tests](../../../tests/GridForge.Tests/Grids/SparseBlockLifetime.Tests.cs)
cover blocked removals, independent block and cell turnover and recreation.
Observe committed edits and refresh affected physical coverage before
the next simulation or query, even without motion. Phase 4 must measure
guard churn and check these rules in Gravitas.

**Traversal.** Ran committed `1c8705d` first against the CI source pins
on Windows x64, .NET 10 Release, tiering off. Both topologies now project
one clipped resident range per grid. Distinct addresses visit distinct
keys within a range, so the second deduplication set was redundant.
[Coverage tests](../../../tests/GridForge.Tests/Utility/ScanCellPartitionCoverageTests.cs)
compare nomination with resident voxels and distinguish effective visibility
under a masking sparse hole.

Six alternating launch pairs measured 350 boxes per batch, five warmups
and 21 samples per launch. Values are medians of launch medians in µs.
Each layout preserved the ordered digest. Warm batches allocated zero.

| 8 × 3 × 5 scans | HEAD | Phase 3 | Reduction |
| --- | ---: | ---: | ---: |
| Rectangular dense | 89.20 | 46.95 | 47.4% |
| Rectangular sparse | 88.90 | 47.65 | 46.4% |
| Flat-top hex dense | 176.15 | 153.65 | 12.8% |
| Flat-top hex sparse | 171.80 | 152.35 | 11.3% |
| Pointy-top hex dense | 174.80 | 155.15 | 11.2% |
| Pointy-top hex sparse | 173.50 | 155.05 | 10.6% |

At 1³ the same batches took 34–58% less time. On the step 2 sparse
sheets, twelve alternating pairs each warmed five worlds and timed 30.
The first four pairs had variable setup times, so the summary includes
eight more. Timings below are medians of process medians.

| Control | HEAD | Phase 3 |
| --- | ---: | ---: |
| Create world | 1,266 µs | 1,287 µs |
| 4,096 physical lookups | 172.4 µs | 175.6 µs |
| 64 add/remove pairs | 322.6 µs | 324.6 µs |
| Bounded physical query | 10.99 µs | 10.82 µs |
| 64 occupant scans | 48.30 µs | 37.87 µs |
| Dispose | 102.5 µs | 97.9 µs |
| Voxel attach, lookup and withdraw | 64.85 ns | 65.21 ns |
| Voxel lookup | 14.24 ns | 14.19 ns |

Setup, edit and disposal allocations held at 835,920, 737,568 and
144 bytes. Warm scans, lookups, bounded queries and voxel attachment
cycles allocated zero. The first shared lifecycle cost about 5 ns more
per cycle. Moving reservation ahead of the target lock and keeping
claim transitions directly on the payload closed most of that gap.
The small timing differences above overlap across runs. Retain the
small-host and edit controls during integration. Exact work stayed
2,689 for 128 results, with 127 returned one unit short.

**Verification.** A public host traced, resolved, inspected, scanned,
withdrew and reattached in 350,000 measured cycles at 387 ns median
per cycle with zero warm bytes. It also changed sparse membership and
rebuilt after retirement. Both target assemblies ran the guide example.
The [maintained benchmark](../../../tests/GridForge.Benchmarks/Memory/ScanCellPartitionBenchmarks.cs)
passed all four dry cases. Windows and Linux x64 each passed 1,772
Release and 1,770 ReleaseLean tests with full reported line, branch
and executable method coverage. All 12 native replay operations passed
twice with the known upstream Standard warnings. Windows Debug passed
1,769 tests. DocFX built without warnings and Pages verified 257
rendered pages and 32 required files. Local evidence is in
`artifacts/gfshared5/`.

## Phase 4 — Verify both consumers

Migrate Gravitas to GridForge's scan-cell attachments. Move registration,
lookup, query and CCD traversal, inspection and [retained cleanup][retained]
together. Replace voxel parent checks with live scan-cell ownership checks,
including for `PhysicsMixedPartition`. Keep physical voxel coverage for
contact eligibility, queries and edit protection. Verify the
[shared-cell edit contract](#shared-cell-partitions) before enabling
sparse physics. Include first and last guard transitions, overlapping
roles and changes beneath sleeping members in cost and replay checks.

Run a 32 Hz crowd through one shared `GridWorld`. Use Trailblazer's
[100- and 500-actor movement groups][groups] as navigation controls.
Add a distinct crossing route with actual occupancy transfers and resident
neighbor scans. Replay the same commands for ungrouped and grouped agents
in separate builds of the committed voxel reference and the spatial-cell
candidate. Follow the [adapter frame][frame]
to prepare all targets in stable order, resolve physics once, commit the
accepted poses and finish navigation. Keep standalone controls runnable
without introducing a dependency between the core libraries.

At fixed scan dimensions, varying storage must preserve scan order.
Changing dimensions can regroup [radius scan results](../../../src/GridForge/Grids/Managers/GridScanManager.cs).
Verify deterministic traversal per layout and matching registrations
including multiplicity across layouts. Check stale-ticket rejection,
selected neighbors, steering, accepted poses, arrival and replay.
Exercise spatial scans and layer-locked top-down scans across stacked floors.
Keep registration API work under [GF-Benchmark-018](../benchmark-signal-hardening-backlog.md#gf-benchmark-018--registration-aware-spatial-queries).

For Gravitas, verify the following against the voxel reference.

1. Drive scan-cell membership through registration, movement, sleep, wake,
   mobility changes, removal, recovery and teardown. Keep projected query
   and CCD bounds current even when the membership list stays identical.
   Check bodyless statics, a floor spanning many groups and a fast mover
   crossing several groups in one tick.
   Test a seam between 1 × 1 × 1 and 8³ scan cells, then between
   8 × 3 × 8 and 16 × 4 × 16. With one overlapping pair and a
   single-target query, require one ordered contact and one hit. Check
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
   incomplete results. Migrate `PhysicsQueryScratch.GetNativePartition`
   to bounded scan-cell lookup. Keep unrelated dimensional caches out
   of the discovery charge. Include exact capacity and one-short cases. A
   missed candidate must never be reported as a complete negative.
4. Verify pure 3D, planar X/Z, Both and Mixed on scan cells. Preserve
   planar storage identity, finite mixed slabs, dimensional ordering
   and the independence of the two services in Both mode.
5. Treat moving public `PhysicsPartition` and `PhysicsPartition2D` off
   `VoxelPartition` as a breaking Gravitas API change. Review the new
   parent and lookup contract before changing inheritance. Provide a
   migration example replacing
   `voxel.TryGetPartition<PhysicsPartition>(out var partition)` with
   lookup on the owning scan cell. Distinguish regional candidate counts
   from exact physical coverage.
   Keep the [selected-cell inspector](../partition-diagnostics-plan.md)
   deferred. Changes to edit eligibility, replay or query semantics
   require a separate decision.

**Exit.** An external host runs matching steps and restores using only
public APIs. Verify each mode against the reference and resolve divergences
before timing acceptance. Keep the reference reproducible from its commit.
The migrated build must run without a voxel physics switch, fallback or
parallel membership list.

### Consumer results

**2026-12-29 · Phase 4.** Used isolated source builds on .NET SDK 10.0.405.
Held FixedMathSharp `f038d792`, SwiftCollections `ca432c1d` and Chronicler
`9cf9296f` constant. Kept Trailblazer's original C1 capture separate.

| Comparison | GridForge | Gravitas | Trailblazer |
| --- | --- | --- | --- |
| Current voxel reference, run first | `0da5b488` | `e009af32` | `65c569b1` |
| Layout change alone | `5431a54` | Same voxel physics, updated grid construction | Migrated layout |
| Shared cells | Phase 4 over `5431a54` | Phase 4 over `e009af32` | Same migrated layout |

**Ownership.** Gravitas now stores 3D, 2D and Mixed roles only on scan
cells. It traces resident physical voxels for exact admission, bounded
queries, CCD and wake propagation. Full boxes reduce to two corners.
Irregular footprints preserve the real addresses. Each protected sparse
address shares a reference-counted removal guard across roles. Sleeping
members keep it, and the last departure releases it even if the region
retains an empty payload. Changes in the grid refresh stationary coverage.
The [migration example](https://github.com/mrdav30/Gravitas/blob/develop/docs/site/guides/COLLISION_BROAD_PHASE.md#inspect-a-region)
replaces public voxel partition lookups. Both inspection types now inherit
`ScanCellPartition`. Rebuild consumers together.

GridForge supplies clipped inclusive voxel bounds for a scan-cell key.
[Prewarming](../../site/guides/Occupants-and-Partitions.md) prepares providers
for existing and future cells. Gravitas requests it when attaching a world.
Across 1,000 cells, first attachment dropped from 56,000 to zero allocated
bytes by moving provider creation into setup or sparse materialization.
Additional types can still grow storage. A moving sphere crossing with
eight occupied regions and reaching twelve for the first time needed
2,000 bytes for new physics capacity. Warming the actual peak removed
that allocation for bodyless and body-backed walls. Count first growth separately.

**Physical ordering.** Sort by actual shared addresses before dispatch.
A contact can wake a later pair. An early planar callback can even move a
body and run a query that publishes its new footprint while retaining
the same region. The first candidate missed this contact at edge eight.
The regression now requires the same two contacts as edge one. Seam tests
exercise both directions of unload, wake and a ray hit across 1³ and 8³
neighbors and across 8 × 3 × 8 and 16 × 4 × 16 neighbors.

Two comparisons require care.

- [GRV-Issue-214](https://github.com/mrdav30/Gravitas/blob/develop/docs/feature-work/issue-tracker.md#grv-issue-214)
  corrects a pre-existing missed contact. Two planar circles can share
  the diagonal of a sparse box with an absent minimum corner. The voxel
  control emitted zero enters. Both cell sizes now emit exactly one.
- Mixed extended replay hashes include derived partition and pool counts.
  Preserve the reviewed cache fixtures at 1³. At 8³ compare authoritative
  frames and ordered observations with those same fixtures and require
  repeatable cache hashes within the layout. No golden files changed.

**Public shared host.** The external 32 Hz runner uses a 100 × 100 unit
floor. Drive 100 and 500 kinematic actors individually or in groups of
eight. Compare the 20-tick movement control and a 36-tick crossing
towards (28, 2) at up to eight units per second, with a dynamic contact
near the destination. Run navigation and physics simulation, prepare
all requests in stable order, resolve physics once, commit accepted poses
and finish navigation. Check resident radius-three scans, registration
multiplicity, stale tickets, nearest neighbors, steering and contacts
after each crossing step.

All 83 crowd runs matched the voxel control frame by frame. Dense and
sparse 8³ preserved scan order. The 8 × 3 × 8/block-16 and 16 × 4 × 16/block-8
layouts preserved selections and outcomes even where raw order changed.
The 500-actor grouped crossing produced 4,778 transfers, 265,854 neighbor
sightings, 109 clipped requests, one arrival and one contact enter and exit.
The dense 100-actor grouped restore at tick eight matched uninterrupted
movement after calling `PrewarmMovementGroup` on each restored controller
once all were loaded. This step was also necessary on the voxel reference.
All 20 stacked-floor runs agreed with and without restore. Spatial scans
saw four actors across Y = 0 and 3. Layer-locked scans saw only their
two actors and selected the correct neighbor.

### Phase 4 measurements

**2026-12-29 · Windows x64 Release.** Rotated the three builds through
each launch position with tiering disabled and no concurrent suites.
Each entry below is the median of three independent per-launch results.
`unit-world-3d` matched the original 200-frame traces at 32, 512 and 1,024
actors and the 96-frame distributed wake trace. All nine 1,024-actor
runs matched `db76c416185ad867be11b880635a39be`.

| 1,024 actors, physics p50 / p95 in ms | Voxel | Layout only | Shared |
| --- | ---: | ---: | ---: |
| First passage | 14.65 / 15.27 | 14.89 / 15.86 | 9.05 / 10.07 |
| Respawn wake | 13.56 / 15.14 | 13.96 / 15.92 | 8.24 / 9.49 |
| Respawn march | 15.43 / 15.66 | 15.65 / 16.69 | 8.85 / 9.90 |
| Respawn passage | 14.85 / 15.83 | 14.84 / 15.63 | 8.71 / 9.51 |

Peak active partitions in passage fell from 13,107 to 99 with the same
1,024 floor contacts and 22 ticks to clear. All 66 shared respawn passage
ticks met 10 ms. Eight first-passage ticks missed it. First march plus
passage allocated 384,488 bytes against 6,093,984 in the voxel reference.
After respawn those windows grew from zero to 287,976 and 107,368
bytes respectively, identical across launches. All three builds still
allocated 196,608 bytes during respawn wake.

**Sparse protection.** Alternated a sphere between X = 0 and 6 in one
8³ region, five warmup batches followed by 21 batches of 2,048 public
pose resets. At the two sparse addresses, the median reset cost moved
from 1,171 to 915 ns with a sole occupant and from 983 to 874 ns with a
sleeping dynamic and a bodyless static retaining the endpoints. The
shared dense controls took 854 and 864 ns. All warmed batches allocated
zero bytes. The sparse test also checked removal after the last departure
and continued rejection until the sleeper left. This measures the whole
pose change, including physical guards and membership publication.

**Combined host regression.** Measured 500 grouped actors crossing on
dense 8³, dropping four initial steps and retaining the next 32. Include
steering, navigation, physics and adapter commits. Exclude the extra
verification scans. These are early windows with growth still visible.

| Build | Host p50 / p95 in ms | Bytes per 32 steps | Steps above 31.25 ms per run |
| --- | ---: | ---: | ---: |
| Voxel | 22.80 / 33.04 | 64,232 | 2 |
| Layout only | 22.57 / 33.43 | 64,232 | 2 |
| Shared | 24.57 / 34.51 | 157,488 | 2 |

Every shared run was slower than both controls. The additional 93,256 bytes
have yet to be attributed to a library. This
mixed workload and the supported formation exercise different kinds of
motion. Their results do not establish a layout conflict.

**Checks and handoff.** Windows Release and ReleaseLean passed 1,774 /
1,772 GridForge and 10,304 / 10,165 Gravitas tests with full reported
line, branch and executable-method coverage. Both target frameworks built
in both profiles. GridForge passed all six Windows x64 NativeAOT replay
operations. The standard publish emitted 21 MemoryPack trim and AOT
analysis warnings. The two DocFX sites passed warnings-as-errors and link checks
on 257 and 564 pages. Linux x64 passed 400 / 388 focused Gravitas checks.
All 14 shared fixtures matched across Windows and Linux x64 in both
profiles. ARM64 remains outside this local comparison. Trailblazer reported
5,483 / 5,238 core and 279 / 256 adapter passes on both platforms. Repeated
the Windows adapter suites with the final planar callback fix.

Local evidence under `%TEMP%/GRV_Scan4` includes the isolated source archive
`accepted-source.tar`, `host/Program.cs`, `host/v1`, `host/timings`,
`quiet.ps1`, `quiet/` and `replays/`. The source IDs in those captures
identify the base commits. The archive includes the edits tested before commit.
GridForge `f44ecbb`, Gravitas `8948e50b` and Trailblazer `1836dbf1` record
the migration. Recheck the actual dependency pins before reusing results.
The voxel and layout-only revisions remain comparison controls.

## Layout decision

Use one shared overlay. Consider different spatial cell dimensions for
steering and physics only if the **same representative workload**
repeatedly shows a conflict at fixed storage. Show that steering scans
and physics each meet their declared
budgets at different dimensions, that no tested shared compromise works,
and that cell dimensions explain the combined miss. Rule out storage,
registration checks, solver work and scheduling first.

Only then compare a separate physics layout against the best shared one.
Charge the extra index, memory, edits, invalidation and teardown to the
complete host step. Require a repeatable improvement that meets the
combined budget and all correctness checks before proposing adoption.
If the migration fails acceptance, pause adoption and record the constraint
and reopening condition. Return that decision to Gravitas.

## Phase 5 — Measure, harden and hand back

### Formation respawn

**2026-12-29 · Standalone 3D formation.** Reproduced the [Phase 4 result](#phase-4-measurements)
on Gravitas `33cc6be6`, GridForge `22422eb3` (same runtime as pin
`3cb984cb`), FixedMathSharp `f038d792`, SwiftCollections `a2e6b27f` and
Chronicler `9cf9296f`. Ran Gravitas's
[unit-world commands](https://github.com/mrdav30/Gravitas/blob/develop/tests/Gravitas.Benchmarks/SCENARIOS.md#unit-world-3d-reference)
with unit voxels, 8³ scan cells, eight warmup ticks and no extra preparation.
The 32 Hz workload keeps the 10 ms physics screen.

**Decision.** Keep the compact coverage change for review. At 1,024 it
saves 239,616 of the original 395,344 movement bytes plus 194,560 bytes
when registering each replacement wave. The formation therefore saves
434,176 bytes per replacement without moving work into setup. The timing
evidence below leaves the 1,024 budget open.

**Where the bytes went.** In a separate build, read per-thread allocated
bytes around the first `PartitionCoverage._seen` construction,
`PhysicsPartition.SetMemberAwake` insertion and dynamic `TryAddUnique`.
Collect deltas and counts in counters and print after the step. These
three sites account for every march and passage byte on the first respawn.

| Frame | 1,024 actors on HEAD | 512 actors on HEAD | Cause |
| --- | ---: | ---: | --- |
| 149 | 128,232 | 63,336 | Coverage sets plus awake growth |
| 151 and 153, each | 79,872 | 39,936 | 192 or 96 first crossings × 416 bytes |
| 155 and 173, each | 48,360 | 23,400 | 31 or 15 awake tables grew on member 28, also on frame 149 |
| 165 | 10,648 | 6,168 | Two awake tables grew by 1,968 bytes total and 31 or 15 sorted ID arrays allocated 280 bytes each |

Gravitas now stores four scan keys alongside the first cell's materialization
sequence and the existing voxel's world and grid identity. This handles a
two-axis crossing without a per-collider set. Overflow, other grids and
different materializations use complete identities in the existing set.
The same owner serves 2D, 3D and Mixed. GridForge storage, exact voxel
tests, replay order and host configuration stay unchanged. A first visit
to a fifth cell or another grid or materialization can still allocate a
set. Check that transition when varying layouts. The zero-byte result
below applies to this formation.

| Allocated bytes, HEAD → candidate | 512 | 1,024 |
| --- | ---: | ---: |
| Fresh march and passage | 191,976 → 72,168 | 384,488 → 144,872 |
| Replacement command and step, frame 137 | 3,108,352 → 3,011,072 | 6,216,216 → 6,021,656 |
| Wake, frames 145–148 | 98,304 unchanged | 196,608 unchanged |
| March, frames 149–154 | 143,208 → 23,400 | 287,976 → 48,360 |
| Passage, frames 155–176 | 52,968 unchanged | 107,368 unchanged |
| March and passage per subsequent replacement | 119,808 → 0 | 239,616 → 0 |

**Repeat check.** In disposable copies extend the same world to eight
64-tick cycles after warmup. Reset on frame 73, then retire and replace
every 64 ticks from 137 through 457. Keep global query cadence. All 520
frames matched at each size, including the extended hashes
`9b7a4bfdfd0f1172657817029f1fef42` and `481d791e66f1eb625b949ecf1bef97c9`.
In these untimed comparisons, sample live managed bytes after collection
at each cycle end. At 1,024, setup allocated 128,341,720 → 128,144,160 bytes.
Live bytes held at 130,043,832 → 129,578,344 for the last five cycles.
At 512, setup was 80,334,384 → 80,233,920 and final live bytes were
81,451,896 → 81,233,496. Process peak working sets were 194 → 194 MiB
and 287 → 242 MiB at 512 and 1,024 respectively. These single process
peaks include the runtime and can vary with collection timing.

**Remaining growth.** The first replacement still needs 76,368 or 155,728
bytes for partition storage as arrivals precede departures. Reversing
retirement order in a diagnostic copy eliminated that growth at 1,024
but changed the replay trace from `db76c416…` to `48150fa8…`.
Keep the original order. Earlier reservation
[also raised first-passage allocation](#phase-2-results). Recheck growth
when varying scan dimensions and population churn. Require a saving across
the whole cycle, including setup, before changing capacity policy. Keep
the separate 192 bytes per waking replacement visible.

**Timing check.** Windows x64 Release on an i7-9700K. Verified local
project outputs and used identical launch directories differing only in
the Gravitas assembly and symbols. Alternated order between fresh process
pairs. Excluded the attribution and memory probes. Pooled nearest-rank
times include `Simulate` and `LateSimulate`. Four pairs per size with
tiering disabled gave these results.

| Actors and physics window | HEAD p50 / p95 / p99 / max, ms | Candidate p50 / p95 / p99 / max, ms | Over 10 ms | Longest miss run |
| --- | --- | --- | --- | --- |
| 512 first passage | 3.92 / 7.07 / 14.21 / 14.21 | 3.76 / 4.91 / 6.13 / 6.13 | 2 → 0 of 88 | 2 → 0 |
| 512 respawn march | 3.84 / 4.62 / 4.69 / 4.69 | 3.66 / 4.30 / 4.36 / 4.36 | 0 → 0 of 24 | 0 → 0 |
| 512 respawn passage | 3.81 / 5.39 / 6.12 / 6.12 | 3.65 / 4.39 / 4.60 / 4.60 | 0 → 0 of 88 | 0 → 0 |
| 1,024 first passage | 9.39 / 10.53 / 12.41 / 12.41 | 9.58 / 11.44 / 12.57 / 12.57 | 16 → 37 of 88 | 5 → 16 |
| 1,024 respawn march | 9.06 / 16.48 / 39.04 / 39.04 | 9.01 / 13.74 / 13.82 / 13.82 | 6 → 6 of 24 | 3 → 6 |
| 1,024 respawn passage | 9.25 / 10.33 / 12.21 / 12.21 | 9.08 / 18.17 / 21.65 / 21.65 | 8 → 26 of 88 | 5 → 22 |

Across ticks 9–200, 512 missed 3 → 0 of 768 physics ticks and 1,024
missed 135 → 204. The 1,024 scenario median was 9.13 → 9.10 ms. HEAD
exceeded 31.25 ms twice in succession and cleared the resulting backlog
on the fourth tick. The candidate stayed within the scenario ceiling.
All 22 passage ticks exceeded the physics screen in the fourth candidate
respawn. In the other three pairs the candidate's total respawn passage
time was lower each time. Keep the full sample.

**Scheduling control.** Repeated four pairs at 1,024 actors with tiering
off and both builds bound to logical CPU 4. The candidate took less total
physics time in every pair.
Physics p50 / p95 / p99 / max were 8.98 / 10.39 / 11.21 / 30.63 →
8.65 / 10.38 / 12.10 / 15.95 ms. Misses fell from 86 to 72 of 768,
including 12 → 8 on first passage and 4 → 3 on respawn passage.
This did not reproduce the unpinned miss increase. It does not establish
its cause or justify a host affinity setting.

**Runtime defaults.** Four pairs per size, normal scheduling, same workload.
At 1,024 actors both builds retained 1,024 floor contacts, 99 peak
active partitions and 22 ticks to clear. The first two candidate
launches finished faster overall and
the next two finished slower. The candidate exceeded the 31.25 ms scenario
ceiling once on frame 35 and recovered on the next tick.

| Physics window | HEAD p50 / p95 / p99 / max, ms | Candidate p50 / p95 / p99 / max, ms | Over 10 ms |
| --- | --- | --- | --- |
| 512 overall | 3.01 / 4.10 / 4.58 / 13.67 | 3.07 / 4.55 / 6.18 / 8.41 | 2 → 0 of 768 |
| 1,024 overall | 7.64 / 9.12 / 10.58 / 12.10 | 7.42 / 10.23 / 15.39 / 36.58 | 14 → 40 of 768 |
| 1,024 first passage | 8.10 / 10.28 / 11.79 / 11.79 | 8.27 / 12.23 / 36.58 / 36.58 | 6 → 13 of 88 |
| 1,024 respawn march | 7.78 / 8.31 / 8.33 / 8.33 | 7.45 / 8.22 / 8.41 / 8.41 | 0 → 0 of 24 |
| 1,024 respawn passage | 7.77 / 8.62 / 9.04 / 9.04 | 7.44 / 8.95 / 12.00 / 12.00 | 0 → 2 of 88 |

**CPU work.** A separate Windows probe read `QueryThreadCycleTime` on
the simulation thread around each complete physics step. With runtime
defaults, total cycles across ticks 9–200 fell in all four 1,024 pairs
by 1.47–3.80% (2.51% combined). At 512, three pairs rose 0.39–2.06%
and one fell 12.49%. Use the uninstrumented timings above for budgets.
The 1,024 tail remains a risk despite lower thread cycles. Recheck on a
paced host with scheduling and GC events before claiming a latency win.

**Additional controls.** With tiering disabled, ran one pair each for
`unit-world-3d 32`, `unit-world-3d distributed`, `melee-3d 256 split sync`
and `volley-3d <count> sync auto` at 512 and 1,024 shots. Replay hashes
and work counts matched. No frame allocated more physics bytes.
Distributed wake allocated **14,553,952 bytes on frame 33** in both
builds. Sparse and crowded medians were 20.85 / 22.08 ms on HEAD and
20.78 / 22.65 ms on the candidate. All 64 active ticks missed 5 ms on
both. These single pairs screen for risk. They cannot establish speedups.

**Verification.** The first four-cell crossing test failed with 416 bytes on
HEAD and passed with zero. Checked overflow, shrink, sparse rematerialization
in both visit orders, grid slot reuse and foreign worlds. Built both Gravitas
targets with SDK 10.0.405. Windows x64 passed 10,306 Release and 10,167
ReleaseLean tests with full reported line, branch and executable method
coverage in each. Linux x64 passed 402 and 390 focused tests. All 14
fixtures matched across those four lanes. ARM64 remains a CI check.
Independent review covered the dimensional callers and fallback. The
change adds 27 net runtime lines to the existing shared coverage owner.

### Distributed wake

**2026-12-29.** [Gravitas 033](https://github.com/mrdav30/Gravitas/blob/develop/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#distributed-wake-closeout)
traced the spike to collecting contacts for sleeping actors. At the first
wake, 1,048 cells without an awake member supplied 72,192 of 73,448
candidate entries. Deferring those entries until needed and sharing
cleared contact buffers within each physics service cut frame 33 from
14,553,952 to 103,120 physics bytes on unit voxels. That matches the
pre-migration reference. Repeated wake and replacement incurred zero
physics bytes across two 10,240-tick runs at the default layout.
Registration still costs host time and memory.

Hold GridForge `f96a58ee`, the dense unit world and the same 1,024 actors
fixed. Change only `GridLayout` in the spatial strategy driver. These are
single-process diagnostics per layout, Release x64 with tiering disabled.
Each active stage has 32 measured frames. All four traces match
`7d5989865c6955f27327b885ee026509`, with the same work counts, contact
chains on frame 67 and 103,120 B at frame 33.

| Scan dimensions | Sparse median ms | Crowded median ms | Physics over 5 ms | Active physics B |
| --- | ---: | ---: | ---: | ---: |
| 1³ | 5.326 | 16.793 | 58/64 | 1,375,408 |
| 8³ | 0.914 | 3.898 | 0/64 | 920,496 |
| 8 × 3 × 8 | 0.965 | 3.666 | 0/64 | 954,928 |
| 16 × 4 × 16 | 0.777 | 3.640 | 0/64 | 1,035,336 |

Keep 8³ as the default. A scan cell for every voxel remains expensive
in this scene. Both flatter layouts used more cold memory and the short
samples cannot establish a timing advantage. Retain distributed wake as
a control for formation work. The [longer runs](https://github.com/mrdav30/Gravitas/blob/develop/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#distributed-wake-closeout)
also vary **physical voxel size** with the scan dimensions held fixed.
Those runs still have occasional slow ticks. No GridForge runtime or
storage change is needed for 033.

### Formation layouts

**2026-12-29.** [Gravitas 056](https://github.com/mrdav30/Gravitas/blob/develop/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#formation-layouts)
held physical voxels at 1³ and storage dense on GridForge `d21f15ae`.
In an isolated copy of `FormationWorkload.Create`, pass each layout as
the third argument to `GridConfiguration`. Use the same benchmark binary
with Gravitas `2011ca82` and the coverage and distribution changes,
before the separate 3D contact pool increase. Run `unit-world-3d 512` and
`unit-world-3d 1024` with tiering off in both orders. Each row pools
two launches per build and all three passages per launch. The initial
baseline sweep was slower than the later controls. Use the four closely
paired comparisons per compilation mode in the linked record to estimate
the default-layout gain.

| Actors | Scan | Peak active cells in passage | Passage physics median ms | Candidate p95 / p99 / max ms | Over 10 ms of 132 | Candidate longest run |
| ---: | --- | ---: | ---: | ---: | ---: | ---: |
| 512 | 1³ | 6,579 | 16.157 → 8.842 | 11.501 / 13.892 / 14.816 | 132 → 23 | 7 |
| 512 | 8³ | 51 | 4.255 → 3.029 | 4.419 / 5.172 / 7.491 | 1 → 0 | 0 |
| 512 | 8 × 3 × 8 | 51 | 4.201 → 2.772 | 3.402 / 4.232 / 4.433 | 0 → 0 | 0 |
| 512 | 16 × 4 × 16 | 36 | 4.843 → 3.192 | 4.051 / 4.465 / 4.491 | 0 → 0 | 0 |
| 1,024 | 1³ | 13,107 | 32.733 → 19.350 | 21.950 / 24.539 / 25.028 | 132 → 132 | 22 |
| 1,024 | 8³ | 99 | 10.762 → 6.361 | 9.257 / 10.575 / 10.646 | 70 → 3 | 1 |
| 1,024 | 8 × 3 × 8 | 99 | 9.982 → 6.129 | 7.947 / 9.188 / 10.734 | 65 → 1 | 1 |
| 1,024 | 16 × 4 × 16 | 68 | 12.260 → 6.604 | 8.358 / 9.165 / 10.992 | 115 → 1 | 1 |

The same movers cleared in 22 ticks, with matching traces and floor
contacts. The 1³ layout still exceeded 10 ms on every 1,024-body passage
step. Across all 384 ticks that layout missed the 31.25 ms scenario
ceiling 169 → 2 times. Both remaining misses came at replacement on
tick 137 and recovered the following tick. Peak accumulated debt fell
from 176.32 to 10.08 ms. The separate 512-body 8³ sweep had one 36.81 ms
scenario tick at 146 with zero physics bytes, also recovered next tick.
Keep that outlier alongside the clean paired default-layout runs.

At 1,024, the first passage on 1³ allocated 4,687,680 physics bytes,
then zero at reset and replacement. On 8³ and 8 × 3 × 8 those figures
were 125,768 / 0 / 107,368 B. The wide layout used 134,288 / 0 / 26,624 B
but visited over four times as many dynamic neighbors as 8³. The change
reduces redundant nominations and repeated voxel work in Gravitas.
It preserves the original GridForge trace and attachment contract.
Retain 8³ by default. Reconsider shorter vertical groups on stacked
floors with multiple occupied levels. Keep one-cell-per-voxel scans
as a stress case.

**Final pool check.** The 3D service now reserves 1,024 reference
slots for compact pair links. Repeat one launch per size and layout
on the final code. The traces and work counts matched and replacement
wake used zero physics bytes throughout. Under varying machine load,
the passage checks gave the following results. They describe sensitivity
to scan dimensions, with insufficient evidence to change the default.

| Scan | 512 median ms | 512 over 10 ms | 1,024 median ms | 1,024 over 10 ms |
| --- | ---: | ---: | ---: | ---: |
| 1³ | 9.68 | 24/66 | 22.20 | 66/66 |
| 8³ | 2.97 | 0/66 | 7.59 | 5/66 |
| 8 × 3 × 8 | 2.95 | 0/66 | 7.13 | 1/66 |
| 16 × 4 × 16 | 3.18 | 0/66 | 9.08 | 15/66 |

### Standalone handoff

**2026-12-29.** Keep one shared overlay with 8³ scans by default.
Voxels still determine physical eligibility. Size sparse blocks and
scan regions independently and match settings on lockstep peers.

#### Retiring a grid

[GF-Issue-029](../issue-tracker.md#gf-issue-029) surfaced during the full
migration review. On `38cd9ec`, attach a scan partition, remove the
grid or reset the world and rent voxels in a second world from
`OnRemoveFromScanCell`. Read the retiring grid inside the hook.
Both dense cases threw after storage released the voxel array.
Both sparse cases still returned a nearest voxel from a retired index.
A separate test edited a later grid from the first grid’s reset hook.
Sparse and obstacle edits tried to acquire a read lock on the thread
holding the world write lock. Checking only the active flag missed both.

[Grid retirement](../../../src/GridForge/Grids/VoxelGrid.cs) now finishes
physical cleanup before invoking scan callbacks. Voxel hooks run first.
Each scan hook can inspect its original parent. The retiring grid exposes
no resident voxels. Direct edits reject recursive lock entry and ordinary
edits retain their ownership checks under the lock. Removing one sparse
address still retires its region only when its last address leaves.
See the [regressions](../../../tests/GridForge.Tests/Grids/ScanCellPartition.Tests.cs)
and [callback contract](../../site/guides/Occupants-and-Partitions.md#attach-a-scan-cell-partition).

#### Reproduce the handoff

Start with clean Windows x64 Release archives of GridForge `38cd9ec` and
Gravitas `68c5b417` on the [Phase 1 machine](#reproduce-the-comparison).
Run the unit reference and sparse controls before edits. Compare the
final teardown fix with the committed voxel pair (GridForge `0da5b488`,
Gravitas `e009af32`). The [layout-only arm](#phase-4-measurements)
isolates caller migration. This comparison includes subsequent Gravitas
work on coverage, distribution and contact reuse.

Build serially with `UseLocalLsfStack=true` and
`DisableTransitiveProjectReferences=true`. Use FixedMathSharp `f038d792`,
SwiftCollections `a2e6b27f` and Chronicler `9cf9296f`. Match lower-stack
DLL hashes across arms. Hold the Gravitas binary constant between
GridForge HEAD and the fix. The Gravitas CI pin separately reproduced
the 32-actor and distributed traces. Keep 500-actor integration deferred.

#### Geometry and storage

- Repeat [the sparse gap and stacked floors](#replay-and-boundary-checks)
  on both implementations. Use 1³, 8³, 8 × 3 × 8 and 16 × 4 × 16 scans
  at block edge 8 on the shared path. A gap yielded zero hits and zero
  contacts even inside a single scan cell. Adding the bridge produced
  two hits and one contact. Shifting the grid origin vertically relative
  to the two 14 × 2 × 6 floors preserved all six steps of raw positions
  and ordered floor events `01`. The eight-actor host adds a 36 × 18 floor.
  The distributed case exercises long static floors across regions.
- Check 350 boxes in each of 12 combinations of rectangular and both
  hex orientations, dense and sparse, with scan edges 1 and 8.
  All per-layout checksums and counts matched HEAD with zero measured
  bytes. In seven batches of 50,000 iterations, tracing one region,
  resolving identity, bounded payload lookup, resident radius scan,
  removal and reattachment used zero bytes. Last-address replacement
  invalidated the old handle. The public setup example ran successfully.

**Unused partitions and standalone scans.** Follow the
[storage comparison](#independent-storage) with sparse block edge 8.
Use 2,048 addresses on layers 4 and 8, 64 occupants, five warmups and
30 new worlds per launch. Repeat twice in reverse order with tiering off.
At 8³ median microseconds for the voxel reference / HEAD / final were
179.5 / 182.5 / 175.5 for 4,096 lookups, 328.6 / 335.9 / 330.3 for
64 insert/remove pairs and 49.1 / 37.4 / 37.1 for 64 resident radius
scans. Treat the small differences against HEAD as inconclusive.
At 1³, 8 × 3 × 8 and 16 × 4 × 16 the scan batches took 262.9, 37.7
and 50.6 µs. The bounded box query returned all 128 residents with
2,689 work units and stopped at 127 with one less. Lookup, bounded
coverage and scans allocated zero. Setup / edits / disposal at 8³
remained 835,920 / 737,568 / 144 B per world on all three builds.
The churn deliberately materializes and releases empty blocks.

#### Eight actors and one sparse edit

Repeat the [eight-actor host](#eight-actor-host) on its original
geometry. Freeze Trailblazer at `65c569b1` and its layout migration
snapshot. Run dense, populated sparse, then the same sparse world with
the remove/add on tick 33. Run each layout twice in opposite orders
with tiering off. Time the second 96-tick world in a fresh process,
summing nine host phases. Compare ticks 17–96. Keep per-tick replay
hashing out of timings. Check the 11 loaded DLLs by hash. All 15 replay
cases and 30 timing runs preserved trace `6A2E65C3B3AF1305`, the
terminal hash, neighbors, tickets and floor support. All 96 physics
hashes agreed across cases. The stationary scan order also happened to
agree here. Only require raw order within each layout.

| 8³, µs | Host p50 | Host p99 | Physics p50 | Stationary scan p50 |
| --- | ---: | ---: | ---: | ---: |
| Dense | 85.6 → 76.7 | 109.8 → 200.8 | 35.7 → 34.1 | 1.2 → 0.8 |
| Sparse, no edit | 128.4 → 118.5 | 260.9 → 162.6 | 64.9 → 58.6 | 1.2 → 1.0 |
| Sparse, one edit | 147.8 → 119.9 | 1,054.8 → 408.2 | 75.9 → 58.3 | 1.3 → 1.0 |

The dense prototype's 15 µs median penalty did not recur. Dense p99
rose, with a maximum of 251.2 µs. Setup on the second dense world fell
from 82.44 to 79.60 MB allocated. At 8³ the edit itself took 25–28 µs
and allocated nothing. Physics reconciliation on that tick took
318–320 µs against 602–914 µs. Its allocation fell from 49,200 to
32,832 B. The other 79 ticks fell from 38,080 to 336 physics bytes.
At 1³ physics used 82,032 B on the edit tick and 38,080 B over the
other 79. This is a fine-grained stress case.

Repeat the edit every eight ticks from 33 through 89. All seven later
edit ticks used zero physics bytes on all four layouts, HEAD and the
voxel control. Each edit still cost 4,376 B inside frozen navigation
on both implementations. Keep that observation with the adapter host.
The first edit cost is bounded here. Recheck sustained streamed edits
if changed footprints repeatedly grow physics storage.


#### Standalone physics controls

In Gravitas, use the Release [workload commands](https://github.com/mrdav30/Gravitas/blob/develop/tests/Gravitas.Benchmarks/SCENARIOS.md#unit-world-3d-reference)
with `GRAVITAS_STRATEGY_FRAME_CSV=1`. Run `unit-world-3d` at 512,
1,024 and distributed, `melee-3d 256 split sync` and its shared variant,
then `volley-3d 512 sync auto` and 1,024. Launch each pair in both orders
in separate processes. Repeat with tiering disabled. Compare traces and
all non-layout work columns. All matched. Preserve the [rotation check](https://github.com/mrdav30/Gravitas/blob/develop/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#regional-rotation)
separately. Each synchronized step replaced 160 memberships against
9,216 in the voxel reference. The shifted scenes replaced none.

Default compilation, voxel → regional, paired launches. Use nearest
rank on pooled samples. Physics includes both simulation phases.
Count steps above 10 ms at 32 Hz and above 5 ms for distributed at
60 Hz. Shared-machine load varied during these checks. Treat the times
as a screen for regressions, with no population guarantee.

| Workload and frames | Physics p50 ms | Physics misses | Scenario max ms |
| --- | ---: | ---: | ---: |
| 512 passage, 27–48 | 8.93 → 3.07 | 14 → 0 of 44 | 12.96 → 5.65 |
| 1,024 passage, 27–48 | 18.23 → 8.91 | 44 → 12 of 44 | 22.97 → 14.46 |
| Distributed, 65–96 | 23.44 → 3.12 | 64 → 5 of 64 | 40.91 → 6.95 |
| 256 split hold, 18–33 | 8.54 → 7.35 | 13 → 14 of 32 | 17.15 → 15.00 |
| 256 shared hold, 18–33 | 6.14 → 6.41 | 5 → 0 of 32 | 29.03 → 15.92 |
| 512 shots, 30 and 94 | 13.62 → 20.63 | 4 → 4 of 4 | 17.16 → 31.84 |
| 1,024 shots, 30 and 94 | 17.29 → 38.57 | 4 → 4 of 4 | 22.52 → 58.99 |

At initial melee impact, both shared encounters and one of the two
split encounters exceeded 10 ms on regions. The old pair missed all four.
No regional melee frame exceeded the scenario ceiling. With tiering off
the split hold missed 14 → 2 times and shared hold missed once on each
build. The split reversal leaves its timing unresolved.

The 256-actor holds allocated zero physics bytes. Cold physics grew
by 13,296 B on split fronts and 23,032 B on the shared front across
the complete encounter. Track the first clash separately from holding
the front in [058](https://github.com/mrdav30/Gravitas/blob/develop/docs/feature-work/benchmark-signal-hardening-backlog.md#grv-benchmark-058).
The [formation](#formation-layouts) and [wake](#distributed-wake)
controls retain their separate long-run and first-use checks.
At 1,024 shots, physics allocation across both volleys fell from 6,327,536
to 3,576,424 B. The repeat volley window allocated zero in both.
The regional live heap went from 13.28 to 13.29 MB after reuse,
against 16.34 MB both times on voxels. Preserve the adverse default
timings. Three regional impact frames exceeded 31.25 ms at 1,024.
Across both sizes the worst backlog was 53.08 ms, clearing within
five further ticks. Two frames in a row missed the scenario deadline.

#### Physical size of a scan cell

The legacy volley uses 8 × 4 × 8 world units **per voxel**. The default
8³ scan therefore covers 64 × 32 × 64 world units. Peak dynamic
membership went from 64 to 288 at 512 shots and from 128 to 576 at
1,024. In a disposable driver set only the scan dimensions in
`FormationWorkload` and `Strategy3DWorkload` with
`new GridLayout(new GridDimensions(edge))`. Hold geometry, commands,
storage and runtime DLLs fixed. Compare the voxel reference with scan
edges 8, 2 and 1 in forward and reverse order with tiering off.

Run `scale-formation-3d 1024 shared mass 8` and
`verify-strategy-3d 1024 8` beside the two automatic volleys.
Use the same windows as above. Cells show median physics ms and
over-budget steps. Read each volley as four individual impacts.

| Coarse geometry | Voxel | 8³ | 2³ | 1³ |
| --- | ---: | ---: | ---: | ---: |
| Passage, 44 steps | 7.00 (1) | 7.29 (1) | 7.61 (0) | 10.78 (41) |
| Distributed, 64 steps | 3.45 (0) | 2.88 (0) | 3.90 (9) | 4.27 (5) |
| 512 shots | 6.72 (0) | 9.56 (1) | 9.60 (0) | 10.96 (4) |
| 1,024 shots | 13.78 (4) | 16.75 (4) | 18.94 (4) | 21.81 (4) |

At 1,024 shots a single-voxel scan restored peak membership to 128
but raised the final live heap from 13.29 to 18.41 MB. Across all
measured ticks the mean total physics cost per run was 223 ms on
voxels and 256 / 289 / 373 ms on scan edges 8 / 2 / 1. Reducing
the scan size alone did not resolve the lost time.

Repeat with normal compilation at lower system load, again in both
orders. At 512 shots, impact p50 was 12.23 / 15.99 / 18.72 ms on
voxels / 8³ / 1³. At 1,024 shots it was 22.09 / 21.90 / 19.66 ms.
The 8³ maximum reached 50.74 ms against 23.38 ms on voxels. Mean total
physics time at 1,024 was 263 / 300 / 320 ms. The 1,024 median ranking
changed between runs. With four impacts per arm, use these samples to
prioritize profiling. They cannot establish a tail percentile.

Keep the default. The coarse-voxel volley regression remains open with
[Gravitas 059](https://github.com/mrdav30/Gravitas/blob/develop/docs/feature-work/benchmark-signal-hardening-backlog.md#grv-benchmark-059).
Compare physical coverage, regional visits and repeated candidate checks
at fixed dimensions. Recheck both CCD policies before attributing
the cost to GridForge or recommending a different host layout.

Raw runs, per-stage physics and scenario percentiles, longest runs,
frame debt and recovery, peak working sets, replay comparisons and
probe sources are local to Gravitas in `artifacts/standalone-68c5b417`.

#### Verification and ownership

The GridForge feature range from `11caa68` through `f44ecbb` added 1,123
and removed 736 runtime lines. The final fix adds three net lines across
five files. Exclude the separate hex navigation fix. The Gravitas range
`e009af32..68c5b417` removed 48 net runtime lines across 34 files.
Trailblazer's adoption in `1836dbf1` added 36 net lines. GridForge has
no dependency on either consumer. Both attachment kinds share the
provider and lifecycle policy. GridForge owns grouping and identities.
Gravitas shares physical coverage, nomination, query scratch and retained
payload handling across dimension-specific services. Trailblazer retains
occupant selection and steering. The experiments remain outside production.

The [layout migration](../../MIGRATION.md) covers rebuilding configurations
from host inputs and upgrading peers together. Rebuild derived attachments
on load. Recheck the removed scalar reads when GridForge-Unity takes updated
DLLs. Use [regional counts](../partition-diagnostics-plan.md) in its future
inspector. No Unity changes or package promotion in this handoff.

Windows x64 Release and ReleaseLean built both GridForge targets.
The full suites passed 1,784 and 1,782 tests. The coverage gates reported
all lines, branches and 1,411 / 1,410 executable methods covered.
All six NativeAOT replay operations passed twice. Standard publish
retained 21 MemoryPack analysis warnings. Lean had none.
Gravitas passed 651 / 622 focused tests. All 14 replay fixtures matched
across profiles and against the earlier Windows captures.
Both DocFX sites built with warnings as errors and passed local link
checks. The [Phase 4 adapter checks](#consumer-results) remain applicable
to the unchanged public API. The eight-actor check uses the frozen
adapter. See the [combined decision](#combined-host-follow-up) before
drawing conclusions about integrated capacity.

Land the provider fix first. Gravitas currently pins GridForge `3cb984cb`.
Trailblazer pins GridForge `7efa433` and Gravitas `8948e50b`. All support
the scan API. After landing, advance consumer CI pins and recheck those
graphs. Keep [registration costs](../benchmark-signal-hardening-backlog.md#gf-benchmark-018--registration-aware-spatial-queries)
in GridForge. Return collision costs to [Gravitas Phase 8](https://github.com/mrdav30/Gravitas/blob/develop/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#remaining-phase-8-work).
At fixed dimensions count duplicate visits, bounds rejects, admitted pairs
and contacts before testing earlier rejection, local sorting or reuse.
Include maintenance and invalidation in the complete tick. Reopen this
layout decision for a reproducible provider regression, a broken physical
invariant or a measured conflict between consumers.



### Combined host follow-up

**Deferred by the owner on 2026-12-29.** Resume only when the owner asks
to revisit the combined Trailblazer and Gravitas workload. Keep the
[500-actor comparison](#phase-4-measurements) open. Trailblazer hardening
may change the result. It has yet to establish the cause or a fix.

On resumption, freeze compatible revisions and repeat the grouped crossing
at 32 Hz. Verify the same transfers, accepted poses, contacts and selected
neighbors. Compare default runtime settings and the original tiering
control separately. Report navigation including steering, physics,
controller preparation, commit and total step time without double counting.
Trace the extra bytes and missed deadlines before choosing an owner or
revisiting the [shared layout](#layout-decision). Record an explicit
decision before claiming combined capacity or closing this follow-up.

[groups]: https://github.com/mrdav30/Trailblazer/blob/d4c4ecbdca151be0c7419eb08d088ab283e53a2e/tests/Trailblazer.Benchmarks/Pathing/NavigationMovementGroupFrameBenchmarks.cs
[frame]: https://github.com/mrdav30/Trailblazer/blob/d4c4ecbdca151be0c7419eb08d088ab283e53a2e/docs/site/guides/Gravitas.md#one-fixed-frame
[movement]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#supported-movement
[rotation]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#sustained-crossing-cost
[budget]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#budget-contract
[partitions]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/src/Gravitas/Partitions/3D/PhysicsPartition.cs
[retained]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/src/Gravitas/Partitions/RetainedPartitionLifecycle.cs
[refresh]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/src/Gravitas/Core/3D/Services/GravitasCollisionService.cs#L200-L259
[queries]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/src/Gravitas/Queries/PhysicsQueryScratch.cs
