# Spatial Cell Partitioning and Resolution Independence

**Opened:** 2026-12-28

**Status:** Planned. Start with Phase 1. No runtime or API changes yet.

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
