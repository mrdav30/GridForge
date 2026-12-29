# Feature Work Overview

## Purpose

This document is an evergreen overview of GridForge feature work. It tracks
active scope, recently completed work, and deferred or evidence-gated designs.
It is a curated view rather than a backlog of every possible feature. Update it
for significant milestones; keep individual issue and benchmark status in their
coordination trackers.

Keep active and deferred plans alongside the coordination trackers in this
directory. Archive completed plans and finished investigation reports under
`done/`, mark their completion status, and update incoming and relative links.
Archived assessments describe the evidence at that time. Use descriptive plan
filenames without dates; place `**Opened:** YYYY-MM-DD` directly below each plan
title. Existing completed records retain their historical filenames.

## Coordination Trackers

Keep these trackers empty when possible, and promote broad work into feature
plans instead of burying it in notes.

1. [Benchmark Signal Hardening Backlog](benchmark-signal-hardening-backlog.md)
   - Reproduce measured allocation or runtime-cost signals, then resolve them or
     close them with an evidence-backed no-change decision.
2. [Issue Tracker](issue-tracker.md)
   - Triage bugs, correctness risks and documentation defects independently from
     feature design. Keep root causes, regressions and resolution evidence with
     the owning issue or completion record.

## Active Coordination

[Spatial Cell Partitioning and Resolution Independence](spatial-cell-partitioning-and-resolution-independence-plan.md)
uses [independent sparse blocks and one shared scan overlay](spatial-cell-partitioning-and-resolution-independence-plan.md#phase-2-results).
[Phase 3](spatial-cell-partitioning-and-resolution-independence-plan.md#phase-3--implement-the-gridforge-contract)
has separated sparse block and scan-cell lifetimes and verified
[per-axis scan dimensions](spatial-cell-partitioning-and-resolution-independence-plan.md#per-axis-scan-dimensions).
The [revised layout](spatial-cell-partitioning-and-resolution-independence-plan.md#layout-review)
groups storage kind, sparse block edge and scan dimensions. Rebuild
consumers and recreate saved grid settings when adopting it.
[Typed scan-cell partitions](spatial-cell-partitioning-and-resolution-independence-plan.md#shared-cell-partitions)
coexist with voxel attachments.

[Phase 4](spatial-cell-partitioning-and-resolution-independence-plan.md#consumer-results)
verified shared-world navigation and physics on the same scan overlay.
Gravitas uses scan-cell roles across 3D, 2D and Mixed. It retains exact
physical coverage and guards occupied sparse addresses. Upgrade GridForge
first, then Gravitas and the Trailblazer adapter with matching source pins.
[Phase 5](spatial-cell-partitioning-and-resolution-independence-plan.md#phase-5--measure-harden-and-hand-back)
starts with the [500-actor shared-host regression](spatial-cell-partitioning-and-resolution-independence-plan.md#phase-4-measurements).
Keep adoption open while isolating the added time and allocations.
Retain the faster 1,024-actor passage as a control.

## Deferred Design

The [selected-cell physics inspector](partition-diagnostics-plan.md) can use the
existing GridForge and Gravitas APIs. Revisit the selection handoff when
GridForge-Unity takes the DLLs from the next GridForge release. A future
Gravitas-aware Unity host can add the collider counts to that selection.

Partial-cell composition remains gated on a consumer that can represent clipped
geometry. The
[named-grid closeout](done/named-grids-and-priority-lookup-plan.md#completion-and-reopening)
records the supported congruent rectangular overlays.

Richer partition geometry/inspection and additional procedural algorithms remain
inside their owning plans' explicit expansion gates. Promote further broad work
into feature plans only for a concrete consumer and acceptance criteria. Keep
completed evaluations archived rather than treating unselected phases as pending
implementation.

## Recently Completed

- [Hexagonal voxel tracing](done/hexagonal-voxel-tracing-plan.md)
  - Both hex orientations use the quantized lattice for bounds coverage.
    Dense rows copy contiguous voxels. Sparse rows seek configured addresses
    in deterministic order. Metered traversal retains its address budget.

- [Named Grids And Priority-Based Position Lookup](done/named-grids-and-priority-lookup-plan.md)
  - Ordinary world queries select the highest-priority registration. Its sparse
    holes mask lower cells. An automatic Trailblazer navigator crossed a
    streamed bridge in either working frame. Blockers and independent Gravitas
    bodies kept their resident coverage through overlay publication and removal.
    The
    [phase 3 measurements](done/named-grids-and-priority-lookup-plan.md#phase-3--validate-and-close)
    cover registration, hidden layers, sparse mutation, reveal and teardown.

- [Procedural Grid Generation Hardening](done/procedural-grid-generation-hardening-plan.md)
  - The rectangular and hex walkers produce repeatable sector exits. Canonical
    sparse arrays skip sorting. The standing, crouched and rolled profiles
    crossed the three-sector climb in both directions. The
    [Phase 6 handoff](done/procedural-grid-generation-hardening-plan.md#6-handoff-to-trailblazer)
    gives Trailblazer the physical fixture and navigation acceptance checks.

- [Deterministic Procedural Grid Generation](done/deterministic-procedural-grid-generation-plan.md)
  - The bounded walker produces replayable sparse floor and shared X exits. A
    host used it to build a three-region volume with body-sized east/north
    passages and a four-cell climb and descent.

- [Grid Coordinate Ranges And Sectors](done/grid-coordinate-ranges-and-sectors-plan.md)
  - Hardened finite-grid admission for rectangular grids and both hex
    orientations. For one guided actor on a known route, two adjacent sparse
    sectors per world were sufficient. Sliding that pair at a stationary
    waypoint matched a three-sector reference on every movement tick. The
    completion record includes publication, handoff and two-world memory costs.

- [World Observation Lifetimes](done/world-observation-lifetimes-plan.md)
  - Moved exact diagnostic cell notifications onto the owning world and closed
    GF-Issue-018 and GF-Issue-019 for foreign occupant mutations and recycled
    voxel subscribers.

- [Runtime Counter Lifetimes And Exhaustion](done/runtime-counter-lifetimes-plan.md)
  - GridForge admits mutations only when their committed change stamps fit.
    Exhausted worlds can release their grids, and interrupted blockers retain
    ownership of surviving attachments. The audit verified the existing 64-bit
    identity guards and documented the limits of wrapping 32-bit revisions.

- [SwiftCollections v9 Adoption Evaluation](done/2026-11-24-swiftcollections-v9-adoption-plan.md)
  - Retained SlotMap occupancy after DenseTicketMap, TicketStore and
    cached-position comparisons, and existing 3D discovery after the
    projected-index comparison. Ordering repair, mutation costs and retained
    memory defeated the tested alternatives. The subsequent DenseTicketMap
    provider investigation also closed without runtime changes after broader
    miss controls exposed tradeoffs. The record preserves scoped results, limits
    and reopening criteria.

- [Two-Tier Grid Spatial Index](done/2026-08-03-two-tier-grid-spatial-index-plan.md)
  - World-owned indexing keeps ordinary grids in the fixed spatial hash and
    routes oversized grids to a secondary fixed BVH. Lookup, overlap, neighbor
    discovery and traversal preserve exact filtering and deterministic results
    without registering extreme bounds across an unbounded hash-cell volume.
    Downstream validation and release-consumption limits remain in the record.

- [Runtime Identity Hardening](done/2026-07-17-runtime-identity-hardening-plan.md)
  - World, grid-generation, blocker and occupant-registration identities reject
    stale references across pooled reuse, same-slot replacement and multiple
    live worlds. Runtime allocation identities remain separate from geometry,
    deterministic ordering and serialized simulation state.

- [Grid Diagnostics Geometry](done/2026-06-14-grid-diagnostics-geometry-plan.md)
  - Engine-neutral descriptors, topology geometry and dirty-change data support
    dense/sparse rectangular and hex grids. Missing sparse address cells remain
    explicit, bounded and non-materializing; adapters own rendering and caches.

- [Hex Prism Grids](done/2026-06-11-hex-prism-grid-plan.md) and
  [Topology Follow-Up](done/2026-06-13-hex-prism-follow-up-plan.md)
  - Per-grid topology supports flat-top and pointy-top hex prisms alongside
    rectangular grids. Unified contact-neighbor queries handle mixed topology;
    directed lookup retains topology-local directions and deterministic
    ordering.

- [Sparse Voxel Storage And Runtime Mutation](done/2026-06-11-sparse-voxel-grid-plan.md)
  - Bounds define an address space while only configured voxels exist. Explicit
    runtime add/remove preserves occupancy, blocker, partition and neighbor
    lifetimes; sparse holes remain absence rather than empty dense voxels.

- [Vector2d Query APIs](done/2026-06-11-vector2d-query-api-plan.md)
  - XZ inputs and an explicit world-Y layer provide planar query and mutation
    entry points over the same world, grid, voxel and identity contracts.

- [Explicit GridWorld Ownership](done/gridWorldRefactorPlan.md)
  - Replaced process-wide ambient world state with explicit world ownership for
    registration, tracing, blockers, occupants and scans. Multiple live worlds
    remain isolated without compatibility shims or engine dependencies.

## Deferred / Evidence-Gated

The completed
[SwiftCollections evaluation](done/2026-11-24-swiftcollections-v9-adoption-plan.md)
owns the following reopening criteria. These are conditional investigations, not
selected migrations or promises to add another backend.

- **Packed Occupancy And Optional Ticket Stores**
  - Reopen only for a concrete consumer profile and a simpler representation
    that preserves public slot order, full generation safety and lifecycle
    behavior while improving the complete operation. Include mutation/ordering
    repair, hit/miss mixes and actual retained storage. Optional stores require
    a real external issuer and payload owner; do not manufacture an issuer or
    narrow GridForge's public long generations to fit a container.
- **Projected Planar Discovery**
  - Require an existing operation where candidate discovery is a measured cost
    and a projected index pays for registration, removal, reset and retained
    storage across flat, stacked and mixed workloads. Preserve exact vertical,
    topology and sparse-presence filtering, candidate budgets and ordering.
- **Fixed-Root Quadtree Backend**
  - Require a concrete bounded planar consumer with explicit root ownership and
    repeated regional-query benefits over the current discovery and native
    hash/BVH alternatives. Dynamic conjoined worlds alone do not justify a third
    selectable backend or a new world-bounds contract.
