# Benchmark Signal Hardening Backlog

Track measured performance, allocation, scaling, and benchmark reliability
concerns outside active feature work.

## Intake

- Assign the next stable ID, `GF-Benchmark-017`. Check Git history before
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

Highest priority first. No active signals.

## Resolved Signals

| Signal                                                                                                          | Priority | Outcome                                                                                                                                     | Evidence                                                                                                                                     |
| --------------------------------------------------------------------------------------------------------------- | -------- | ------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------- |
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
