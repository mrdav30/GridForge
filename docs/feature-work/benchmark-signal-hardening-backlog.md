# Benchmark Signal Hardening Backlog

Track measured performance, allocation, scaling, and benchmark reliability
concerns outside active feature work.

## Intake

- Assign the next stable ID, `GF-Benchmark-021`. Check Git history before
  advancing the counter and retain IDs after closure or promotion.
- Cite a benchmark, allocation guard, profile, or repeatable run. Record the
  revision, configuration, workload and command, expected and measured values,
  impact, priority, and next isolation step. Use comparable completed runs.
- Keep a focused signal here. Link a feature plan when the work spans
  subsystems. Send confirmed correctness defects to the
  [issue tracker](issue-tracker.md).
- Close with verified evidence or a documented decision to withdraw the change.
  Reopen the same ID when a matched run reproduces the signal or meets the
  reopening condition in its record. Store unique evidence in tracked files.

## Active Signals

Highest priority first.

### GF-Benchmark-018 — Registration-Aware Spatial Queries

**Medium priority.** Start after [Trailblazer G6](https://github.com/mrdav30/Trailblazer/blob/a15675ef5da6d0467a4d202c079e7912f8851854/docs/feature-work/2026-12-22-movement-groups-and-local-steering-plan.md#g6--verify-crowds-recovery-and-cost)
provides both crowd workloads. In the [TRB-Benchmark-044 replay](https://github.com/mrdav30/Trailblazer/blob/a15675ef5da6d0467a4d202c079e7912f8851854/docs/feature-work/2026-12-22-movement-groups-and-local-steering-plan.md#g3-follow-up-on-a-quiet-machine)
with GridForge `4173835` and Trailblazer `98c111c4` on Windows x64 Release,
64 ungrouped spatial actors made about 1,600 ticket checks in 896 scans.
Omitting validation on known-live registrations saved 3.09% of frame
cycles. A replacement at the same address must still fail validation.

Compare [resident radius scans](../../src/GridForge/Grids/Managers/GridScanManager.Resident.cs)
plus ticket lookup with an opt-in result carrying the occupant,
`WorldVoxelIndex` and `OccupantTicket`. Measure returning squared distance
separately. Include buffer size and copying costs. Preserve result order,
multiple registrations and ticket invalidation on removal, replacement
and reset. Require faster complete spatial and top-down frames with
matching replay and no extra warm allocations.

Use the existing 2D occupant-only scan as a control for time and allocations.
Run the linked crowd replay separately to measure registration checks.

```sh
dotnet run --project tests/GridForge.Benchmarks -c Release -- all --filter '*ScanRadiusMemoryBenchmarks*'
```

## Resolved Signals

| Signal                                                                                                          | Priority | Outcome                                                                                                                                     | Evidence                                                                                                                                     |
| --------------------------------------------------------------------------------------------------------------- | -------- | ------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------- |
| <a id="gf-benchmark-020"></a>GF-Benchmark-020 | Medium | Closed locally. Direct projection and ordered row reads cut hex bounds time by 78–96% across 36 cases. | [Controls and validation](done/hexagonal-voxel-tracing-plan.md#phase-5--measurements) |
| <a id="gf-benchmark-019--resident-bounds-coverage"></a>GF-Benchmark-019                                         | Medium   | Closed locally. Direct projection and dense row copies cut 1,024 orbit bounds traces from 986 to 269 µs with zero warm bytes.               | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-019--resident-bounds-coverage)                                         |
| <a id="gf-benchmark-017--planar-body-sweep-cost"></a>GF-Benchmark-017                                           | Medium   | Closed locally. Exact bounds reduced a rectangular single-cell step from 65.55 to 2.31 µs.                                                  | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-017--planar-body-sweep-cost)                                           |
| <a id="gf-benchmark-016--cost-of-certified-mixed-topology-contact-witnesses"></a>GF-Benchmark-016               | Medium   | Closed locally. An 18-portal streamed refresh saved 46–66 µs on this host.                                                                  | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-016--cost-of-certified-mixed-topology-contact-witnesses)               |
| <a id="gf-benchmark-015--one-unrepresentable-grid-expands-bounded-contact-discovery"></a>GF-Benchmark-015       | High     | Closed locally. The full bridge query fell from 800 to 20 probes using the existing spatial index.                                          | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-015--one-unrepresentable-grid-expands-bounded-contact-discovery)       |
| <a id="gf-benchmark-014--rectangular-walker-scratch-allocation"></a>GF-Benchmark-014                            | Medium   | Closed locally. Bounded small-region scratch and allocation-free attempts on provably impossible sparse walks.                              | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-014--rectangular-walker-scratch-allocation)                            |
| <a id="gf-benchmark-013--repeated-typed-voxel-partition-lookup"></a>GF-Benchmark-013                            | Medium   | Closed locally; committed `3f34f8b`. Matched lookup benefit; containing-frame controls stable, no frame speedup claimed.                    | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-013--repeated-typed-voxel-partition-lookup)                            |
| <a id="gf-benchmark-012---repeated-scan-and-cell-geometry-work"></a>GF-Benchmark-012                            | Medium   | Closed locally; runtime candidates withdrawn. Matched full-frame improvement gates fail; exact behavior tests retained.                     | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-012---repeated-scan-and-cell-geometry-work)                            |
| <a id="gf-benchmark-011---radius-scans-compute-already-rejected-distance-components"></a>GF-Benchmark-011       | Medium   | Closed locally; runtime candidate withdrawn. Full-frame tail gate failed; retained exact arithmetic tests.                                  | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-011---radius-scans-compute-already-rejected-distance-components)       |
| <a id="gf-benchmark-010---interior-body-sweeps-still-test-every-wall"></a>GF-Benchmark-010                      | Medium   | Closed locally; runtime candidate withdrawn. Mixed containing-frame results; Trailblazer `TRB-Benchmark-005` remains active.                | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-010---interior-body-sweeps-still-test-every-wall)                      |
| <a id="gf-benchmark-009---rectangular-contacts-use-general-polygon-containment"></a>GF-Benchmark-009            | Medium   | Closed locally. Reuse existing rectangle predicate; Trailblazer `TRB-Benchmark-005` remains active for full-frame budgets.                  | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-009---rectangular-contacts-use-general-polygon-containment)            |
| <a id="gf-benchmark-008---rectangular-candidate-probes-calculate-unused-coordinates"></a>GF-Benchmark-008       | Medium   | Closed locally. Axis-only arithmetic; Trailblazer `TRB-Benchmark-005` remains active for full-frame budgets.                                | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-008---rectangular-candidate-probes-calculate-unused-coordinates)       |
| <a id="gf-benchmark-007---ordered-trace-sorting-repeatedly-copies-full-interval-payloads"></a>GF-Benchmark-007  | Medium   | Closed locally. Smaller heap-sort data movement; Trailblazer `TRB-Benchmark-005` remains active, with short/long protocol results retained. | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-007---ordered-trace-sorting-repeatedly-copies-full-interval-payloads)  |
| <a id="gf-benchmark-006---rectangular-traces-enumerate-and-solve-unnecessary-geometry"></a>GF-Benchmark-006     | High     | Closed locally. Exact candidate pruning/slab intervals; Trailblazer `TRB-Benchmark-005` remains active for full-frame budgets.              | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-006---rectangular-traces-enumerate-and-solve-unnecessary-geometry)     |
| <a id="gf-benchmark-005---strictly-separated-edges-still-enter-exact-interval-solving"></a>GF-Benchmark-005     | High     | Closed locally; runtime candidate withdrawn. Mixed measured benefit; Trailblazer `TRB-Benchmark-005` remains active.                        | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-005---strictly-separated-edges-still-enter-exact-interval-solving)     |
| <a id="gf-benchmark-004---disjoint-segment-candidates-reach-expensive-planar-intersection"></a>GF-Benchmark-004 | High     | Closed locally. Trailblazer `TRB-Benchmark-005` remains active for remaining guided-frame costs.                                            | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-004---disjoint-segment-candidates-reach-expensive-planar-intersection) |
| <a id="gf-benchmark-003--debug-cursorcontact-allocation-guards-fail"></a>GF-Benchmark-003                       | Medium   | Closed locally. SwiftDictionary value-key boxing fixed and verified downstream.                                                             | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-003--debug-cursorcontact-allocation-guards-fail)                       |
| <a id="gf-benchmark-002--disjoint-swept-body-prisms-reach-expensive-exact-overlap"></a>GF-Benchmark-002         | High     | Closed locally. Trailblazer `TRB-Benchmark-003`.                                                                                            | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-002--disjoint-swept-body-prisms-reach-expensive-exact-overlap)         |
| <a id="gf-benchmark-001--top-level-grid-indexing-scales-with-covered-hash-cell-volume"></a>GF-Benchmark-001     | High     | Closed. [`Two-Tier Grid Spatial Index`](done/2026-08-03-two-tier-grid-spatial-index-plan.md).                                               | [Workload and verification](benchmark-signal-evidence.md#gf-benchmark-001--top-level-grid-indexing-scales-with-covered-hash-cell-volume)     |
