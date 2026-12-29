# Spatial Cell Partitioning and Resolution Independence

**Opened:** 2026-12-28

**Status:** Planned. Start with Phase 1. No runtime or API changes yet.

Can 1,024 agents cross a town built from unit blocks without updating their
physics memberships at every block boundary? Can a host shorten the vertical
extent of a partition to keep upstairs and downstairs crowds apart, while
leaving the building, paths and exact contacts unchanged?

GridForge owns the answer for cell addressing, traversal and typed attachment.
Gravitas is the first consumer and owns collision eligibility, response and
replay. Its game-scale Phase 8 is on hold for this decision. Record dated
results and the decision to continue or stop under each phase here.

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

- Keep physical voxels at the authored resolution. Individual edits, blockers,
  occupants, navigation and exact voxel inspection keep their existing units.
  A block does not automatically create a collider.
- Let a host opt into one immutable partition layout per grid at setup.
  Specify three positive counts of **local voxel addresses**, X/Y/Z or
  Q/layer/R for hex prisms. Group from local zero and clip the last group on
  each axis. An 8 × 3 × 8 group spans three unit-height layers. On a grid
  with half-height layers those same three layers span 1.5 world units.
  An axial group has the footprint of its constituent hexes.
- A moving body belongs to every eligible group its padded bounds cover.
  Motion inside one group can leave membership unchanged while still changing
  exact contact, query bounds and which physical voxels are eligible.
  Crossing a boundary updates only the differences. Preserve the current
  voxel path when the host omits the option.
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

Start with the existing scan overlay where dimensions match.
[ScanCellSize](../../src/GridForge/Configuration/GridConfiguration.cs) is a
single count, normally 8. It also controls [sparse blocks](../../src/GridForge/Grids/Storage/SparseVoxelGridStorage.cs).
Compare extending that overlay with a single independently sized partition
layout if sharing changes occupant scan costs, sparse storage, edit semantics
or the host's choice of dimensions. Hold occupant scan size fixed in the
independent comparison. Account for any extra index and retained memory.
Choose the smallest design that passes. Avoid a second provider, a duplicate
collision pipeline or maintaining two full membership lists to hide a gap.
For each shared operation, identify its callers, the rule they share
and the parent-specific behavior that stays separate.

## Phase 1 — Establish the unit-world reference

1. Freeze GridForge `11caa680` and Gravitas `2654f197` as starting references.
   Recheck committed heads at execution. Gravitas currently pins GridForge
   `0f9b614d`. Run that combination separately, then establish the matched
   local source baseline before attributing a change to partitions. Hold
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

**Exit.** Publish the reproducible inputs, unit-world cost and limiting stage.
If the reference fails correctness or cannot run, resolve that first.
Record the smallest test that distinguishes traversal, membership churn,
candidate rejection and actual floor response.

## Phase 2 — Prove direct coverage and choose the layout

Use the same unit world for every row. Vary only the indicated grouping.
These are experiment points, not recommended defaults.

| Partition extent | Question |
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
- Exercise a small public-host slice through a complete 3D step. Compare
  the shared and independent choices where they differ, including a
  stationary occupant scan and a sparse edit during the same scenario.
  Keep exploratory code disposable until the winning path has a caller.

**Exit.** Review the first working boundary independently. Record selected
layout, rejected alternative, API and lifetime implications, measured gain
and costs. Require repeatable useful savings in a representative step at
equal physical results before expanding. If neither choice qualifies, keep
voxel partitions and return the evidence to Gravitas. If inconclusive,
name and run the comparison that would settle it.

## Phase 3 — Implement the GridForge contract

- Expose the selected opt-in dimensions through the owning grid setup.
  Validate counts, clipped ranges, products and key overflow before
  publication. Preserve scalar callers, existing configuration defaults,
  normalization, geometry equality, named registration and priority.
  Prefer a separate setup input over widening the unmanaged MemoryPack
  layout. Verify existing JSON and Standard MemoryPack fixtures plus
  explicit save and restore of the new host inputs in supported profiles.
- Resolve a group by live world, grid generation and local address. A
  [sparse block](../site/guides/Sparse-Grid-Storage.md) can disappear and
  return under the same grid generation. Reject stale attachments and
  cached handles after that cycle, grid slot reuse, reset and world reuse.
  Keep pooled references scoped to the operation.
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

## Phase 4 — Verify the Gravitas consumer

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

## Phase 5 — Measure, harden and hand back

- Repeat Phase 1 on the final source graph. Keep 055 rotation with and
  without departures, 056 formation and 033 distributed wake separate.
  Check 058 melee for crowded groups and 059 volleys at 512 and 1,024
  shots for fast traversal. Keep stacked floors, long static geometry,
  sparse churn and a Trailblazer occupant scan as controls.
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
- Run both repositories' affected suites and replay gates. For GridForge
  build both targets, verify full line, branch and executable-method
  coverage in Release and ReleaseLean and run [NativeAOT replay](../site/guides/Testing-and-Benchmarking.md#nativeaot-replay)
  in both profiles. Check the public setup example, updated guides,
  migration notes where needed and DocFX links and warnings.
- Review the full diff independently. Remove rejected trials, report net
  runtime growth, shared code, remaining duplication and production
  callers. Keep GridForge independent of Gravitas. After upstream changes
  land, update the Gravitas build/test pin if adopting them and recheck
  the pinned graph. Record the verified configuration or no-change reason
  and reopening condition. Return 056 and 033 to Gravitas Phase 8 with
  the next measured constraint. Keep signal status with its original owner.

[movement]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#supported-movement
[rotation]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#sustained-crossing-cost
[budget]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/docs/feature-work/2026-12-21-game-scale-capacity-and-simulation-budgeting-plan.md#budget-contract
[partitions]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/src/Gravitas/Partitions/3D/PhysicsPartition.cs
[retained]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/src/Gravitas/Partitions/RetainedPartitionLifecycle.cs
[refresh]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/src/Gravitas/Core/3D/Services/GravitasCollisionService.cs#L200-L259
[queries]: https://github.com/mrdav30/Gravitas/blob/2654f197033c84036749d33e3f9c5710beadbb0c/src/Gravitas/Queries/PhysicsQueryScratch.cs
