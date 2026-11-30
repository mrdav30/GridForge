# Issue Tracker

This tracker keeps active out-of-plan issues and a compact index of verified
resolutions or documented investigation closures.

## Tracker Rules

- Issue IDs use `GF-Issue-NNN`. The next available ID is `GF-Issue-024`.
- Assign an ID at intake and preserve it through closure; never delete or reuse
  IDs. Check Git history before advancing or repairing the counter. Unknown
  historical IDs stay reserved rather than acquiring an inferred cause.
- Add unresolved concerns with concrete evidence to `Active Issues`. Keep each
  entry self-contained: discovery date, status, affected owners, reproducer,
  source revision, impact, priority and next action. Distinguish confirmed
  defects from unverified concerns.
- Keep each item scoped tightly enough to fix and verify independently. Resolve
  related issues together when they share an owner, retaining each ID and its
  regression evidence. Link active plans rather than duplicating their work.
- Record the date on the item, not in this filename.
- After verification, replace the active entry with a compact `Resolved Issues`
  row: the same ID, resolution/closure date, brief outcome and an evidence link.
  Keep detailed root causes, decisions and validation in an existing completion
  record, regression or fix commit rather than duplicating them in this index.
- Distinguish verified fixes, mitigations and investigations closed without a
  reproduced defect. A closed investigation does not establish a runtime fix or
  an attributed cause; preserve its evidence, limits and recurrence-capture
  instructions, and reopen the same ID if it recurs.
- Resolved means verified in source or closed by documented decision, not
  released. Add release/version claims only when separately confirmed. Retain
  prior evidence when new findings change an issue's status.
- Preserve existing issue anchors when compacting entries so inbound links
  continue to reach their issue. New rows may use a short `gf-issue-nnn` anchor.
- Use repository-relative links and portable commands. Ignored artifacts are
  supporting evidence; continuing an issue must not require their survival.
- Do not use this tracker as a substitute for tests, benchmarks, or release
  notes.
- Performance issues should stay in
  [`benchmark-signal-hardening-backlog.md`](benchmark-signal-hardening-backlog.md)
  unless they become a confirmed runtime defect. Do not add performance issues
  here until they have been investigated and confirmed as runtime defects.

## Active Issues

### GF-Issue-022 — A partition diagnostic failure can interrupt world reset after spatial teardown

**Confirmed 2026-11-30 on develop.** On the original local-stack GridForge
`b59d4fb2f3aa` payloads in Release and ReleaseLean, register three dense unit
singletons at X=0, 32 and 64. On the middle voxel install a partition that
throws in `OnRemoveFromVoxel`, and configure the diagnostic error sink to
throw while logging it. Catch the sink exception from `GridWorld.Reset()`
and restore the sink. The world remains active. Lookup by the untouched
third slot succeeds, but `TryGetGrid((64,0,0), ...)` misses it. The first
slot still references a pooled object and the world sequence remains 3.

`ReleaseActiveGrids` clears the spatial index, bounded ordering and contact
pairs before it returns individual grids to the pool. An interrupted reset
can therefore expose only part of the original state without publishing a
world reset. The [named registration regression](../../tests/GridForge.Tests/Grids/GridRegistrationTests.cs)
protects surviving names, unique geometry bindings and the released slot
prefix on retry. It does not restore spatial/contact or voxel state.

**Priority high.** Verify reset and deactivation with a released prefix, a
partially cleaned grid and an untouched suffix. Define exception delivery so
authoritative state, pool ownership, registrations, spatial queries and the
published fence agree, including with a throwing sink. Verify synchronous
callbacks, stamp reservations and retry before closing this issue.

### GF-Issue-023 — Hex and rectangular prisms with positive overlap can report an edge

**Confirmed 2026-11-30.** `GridCellGeometry.GetContact(hex, rectangle)` reports
`Edge` for a positive-volume intersection. Reproduced on the archived Phase 1
local Release and ReleaseLean payloads using `GridCellGeometry.TryCreatePrism`
with these Q32.32 inputs:

- Flat-top hex centered at the origin, radius 2 and layer height 1.
- Rectangle centered at raw X=8,589,934,590, Y=0, Z=6. Its X and Z widths
  are both two raw units. Its layer height is 1.

Both prisms were created successfully. The rectangle's lower-left footprint
corner is raw (8,589,934,589, 5). Testing it against all six counterclockwise
hex edges with `Vector2d.OrientationSign` gives +1 six times. The corner lies
strictly inside the hex, and both prisms occupy the same positive Y interval.
The correct contact kind is `VolumeOverlap`. The manifold builder collects
narrowed intersection points for its later hull and dimension classification.

**Verify resolution** across both argument orders and both builds. Preserve
exact classification for a sliver smaller than one raw unit, honest
representability of its returned witness and area, and true edge/point
contact on adjacent controls. Audit bounded contact outputs using this owner.

## Performance Investigation Queue

Performance issues should stay in the benchmark plan unless they become a
confirmed runtime defect. Current queue:

- None currently.

## Resolved Issues

Dates reflect recorded resolution/closure, which can precede the commit date.
Evidence links retain the committed root causes, regressions and validation;
they do not claim a fresh rerun or package release. Closed investigations are
identified explicitly below.

| Issue                                                                                                                                                                                                                                                | Resolved/closed | Outcome                                                                                                                                                                                                                                        | Evidence                                                                                                                                                                                                                    |
| ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| <a id="gf-issue-021"></a><a id="gf-issue-021--a-retiring-change-publisher-can-erase-its-successors-thread-identity"></a>GF-Issue-021 | 2026-11-29 | A publisher retires under the queue lock. Its successor rejects reentrant maintenance, and queued stamps finish delivery even if a diagnostic sink throws. | [Controlled handoff and regressions](done/world-observation-lifetimes-plan.md#gf-issue-021) |
| <a id="gf-issue-020--closest-grid-can-select-the-farther-of-two-distant-grids"></a>GF-Issue-020 | 2026-11-28 | Closest queries order bounds and physical centers across the full coordinate range. Sparse traversal retains genuine ties. | [Reproducer and verification](done/grid-coordinate-ranges-and-sectors-plan.md#horizontal-hex-projection-and-gf-issue-020) |
| <a id="gf-issue-019"></a>GF-Issue-019 | 2026-11-28 | Reentrant replacement of a grid or sparse voxel no longer delivers its predecessor's occupant or obstacle event to a new local subscriber. | [Reproduction and lifetime checks](done/world-observation-lifetimes-plan.md#gf-issue-019) |
| <a id="gf-issue-018"></a>GF-Issue-018 | 2026-11-28 | Occupant mutations verify the receiver, registered grid and physical voxel before changing counts or tickets. Reentrant bulk removal checks the captured ticket. | [Reproduction and ownership checks](done/world-observation-lifetimes-plan.md#gf-issue-018) |
| <a id="gf-issue-017"></a>GF-Issue-017 | 2026-11-28 | Grid registration during blocker application now requests a fresh coverage pass with the same token. Explicit removal cancels the pending pass. Four regressions verify all three physical voxels and cleanup in cached and uncached modes. | [Blocker regressions](../../tests/GridForge.Tests/Blockers/BlockerTests.cs) and [reproduction and verification](done/runtime-counter-lifetimes-plan.md#gf-issue-017) |
| <a id="gf-issue-016"></a>GF-Issue-016 | 2026-11-28 | Explicit removal during the first attachment cancels the application and rolls back its token. Cached and uncached regressions verify the exact voxel events, empty coverage, and successful reapplication with a fresh token. | [Blocker regressions](../../tests/GridForge.Tests/Blockers/BlockerTests.cs) and [v10.2.0 reproduction](done/runtime-counter-lifetimes-plan.md#gf-issue-016) |
| <a id="gf-issue-015"></a>GF-Issue-015 | 2026-11-27 | Verified admission before primitive mutation, terminal reset/disposal and ownership of interrupted blocker attachments. Both Standard and Lean passed 1,284 tests and strict full coverage. | [Reproduction, contracts and validation](done/runtime-counter-lifetimes-plan.md) |
| <a id="gf-issue-014--direct-obstacle-mutation-accepts-a-foreign-voxel"></a><a id="gf-issue-014"></a>GF-Issue-014                                                                                                                                     | 2026-11-24      | Validated world/grid generation and exact physical ownership under the shared mutation locks for add/remove/clear. All 29 focused cases and both 1,248-test source-mode suites pass strict full coverage.                                      | [Resolution, reproduction and contract limits](done/2026-11-24-gf-issue-014-obstacle-ownership.md)                                                                                                                          |
| <a id="gf-issue-013--voxel-occupant-enumeration-includes-neighboring-buckets"></a><a id="gf-issue-013"></a>GF-Issue-013                                                                                                                              | 2026-11-24      | Routed unfiltered, typed and conditional voxel queries to the exact registration bucket; retained whole-cell queries and lowered measured warm allocation. Ten focused cases and both 1,219-test source-mode suites pass strict full coverage. | [Resolution and preserved reproducer](done/2026-11-24-gf-issue-013-voxel-occupant-lookup.md)                                                                                                                                |
| <a id="gf-issue-011"></a>GF-Issue-011                                                                                                                                                                                                                | 2026-10-27      | Corrected a pool-history-dependent test assumption: independent worlds need distinct registration generations, not equal physical bucket slots. Retained world-isolation checks and explicitly reject a foreign generation at the local slot.  | [Regression](../../tests/GridForge.Tests/Grids/GridWorld.Tests.cs) â€” `OccupantTrackingAndScan_ShouldStayInsideExplicitWorld`; controlled fresh/recycled buckets reproduced slots 0/1 before the fix.                      |
| <a id="gf-issue-010---ideal-hex-inverse-can-omit-representable-small-metric-lattice-addresses"></a>GF-Issue-010                                                                                                                                      | 2026-09-21      | Aligned hex inverse/dimensions with the quantized lattice, preserving small-metric addresses within documented arithmetic limits.                                                                                                              | [Closeout](https://github.com/mrdav30/GridForge/blob/e7223aef007a9c74e830b1e820c59fc01e49b7d8/docs/feature-work/issue-tracker.md#gf-issue-010---ideal-hex-inverse-can-omit-representable-small-metric-lattice-addresses)    |
| <a id="gf-issue-009---local-stack-executable-hosts-selected-published-math-binaries"></a>GF-Issue-009                                                                                                                                                | 2026-09-15      | Corrected sibling math selection in direct local-stack test/benchmark hosts; generated benchmark children remain a separate boundary.                                                                                                          | [Closeout](https://github.com/mrdav30/GridForge/blob/e7223aef007a9c74e830b1e820c59fc01e49b7d8/docs/feature-work/issue-tracker.md#gf-issue-009---local-stack-executable-hosts-selected-published-math-binaries)              |
| <a id="gf-issue-008---generated-local-stack-benchmark-builds-rediscover-unversioned-dependencies"></a>GF-Issue-008                                                                                                                                   | 2026-09-15      | Documented inherited local-stack/transitive-reference settings that prevent unversioned generated-child dependencies; no geometry fix.                                                                                                         | [Closeout](https://github.com/mrdav30/GridForge/blob/e7223aef007a9c74e830b1e820c59fc01e49b7d8/docs/feature-work/issue-tracker.md#gf-issue-008---generated-local-stack-benchmark-builds-rediscover-unversioned-dependencies) |
| <a id="gf-issue-007---benchmark-launcher-returns-success-after-a-failed-child"></a>GF-Issue-007                                                                                                                                                      | 2026-09-11      | Propagated benchmark validation, build and child-exit failures to launcher status; zero exit alone does not certify a complete capture.                                                                                                        | [Closeout](https://github.com/mrdav30/GridForge/blob/e7223aef007a9c74e830b1e820c59fc01e49b7d8/docs/feature-work/issue-tracker.md#gf-issue-007---benchmark-launcher-returns-success-after-a-failed-child)                    |
| <a id="gf-issue-006---planar-strict-miss-benchmark-launch-reported-a-null-reference-exception"></a><a id="closed-issues-unreproduced"></a><a id="focused-investigation---2026-09-11"></a><a id="bounded-closure-check---2026-09-22"></a>GF-Issue-006 | 2026-09-22      | Closed as unreproduced, with no cause or runtime fix established; the original failed baseline remains excluded from comparisons.                                                                                                              | [Closeout](https://github.com/mrdav30/GridForge/blob/e7223aef007a9c74e830b1e820c59fc01e49b7d8/docs/feature-work/issue-tracker.md#gf-issue-006---planar-strict-miss-benchmark-launch-reported-a-null-reference-exception)    |
| <a id="gf-issue-005--recycled-occupant-tickets-could-resolve-replacement-occupants"></a>GF-Issue-005                                                                                                                                                 | 2026-07-17      | Made occupant tickets and scan-cell entries generation-aware, rejecting recycled registrations while preserving direct lookup and cleanup.                                                                                                     | [Closeout](https://github.com/mrdav30/GridForge/blob/e7223aef007a9c74e830b1e820c59fc01e49b7d8/docs/feature-work/issue-tracker.md#gf-issue-005--recycled-occupant-tickets-could-resolve-replacement-occupants)               |
| <a id="gf-issue-004--identical-bounds-blockers-shared-one-registration-identity"></a>GF-Issue-004                                                                                                                                                    | 2026-07-17      | Separated blocker registration identity from bounds so identical geometry stacks and removes independently; retained exact rollback and capacity checks.                                                                                       | [Closeout](https://github.com/mrdav30/GridForge/blob/e7223aef007a9c74e830b1e820c59fc01e49b7d8/docs/feature-work/issue-tracker.md#gf-issue-004--identical-bounds-blockers-shared-one-registration-identity)                  |
| <a id="gf-issue-003--gridforge-reused-grid-spawn-tokens-across-pooled-generations"></a>GF-Issue-003                                                                                                                                                  | 2026-07-17      | Replaced hash-derived world/grid tokens with nonrepeating generation identities, preventing stale pooled-grid and voxel keys from resolving replacements.                                                                                      | [Closeout](https://github.com/mrdav30/GridForge/blob/e7223aef007a9c74e830b1e820c59fc01e49b7d8/docs/feature-work/issue-tracker.md#gf-issue-003--gridforge-reused-grid-spawn-tokens-across-pooled-generations)                |
| <a id="gf-issue-002--coverlet-branch-instrumentation-guard-target-misses"></a>GF-Issue-002                                                                                                                                                           | 2026-06-14      | Simplified dead/short-circuit guard paths and covered diagnostics, topology, tracing and storage edge cases; branch coverage reached 100%.                                                                                                     | [Closeout](https://github.com/mrdav30/GridForge/blob/e7223aef007a9c74e830b1e820c59fc01e49b7d8/docs/feature-work/issue-tracker.md#gf-issue-002--coverlet-branch-instrumentation-guard-target-misses)                         |
| <a id="gf-issue-001--direction-utility-arrays-are-public-and-mutable"></a>GF-Issue-001                                                                                                                                                               | 2026-06-14      | Replaced mutable public direction arrays with privately backed ReadOnlySpan properties and added a public-array exposure regression.                                                                                                           | [Closeout](https://github.com/mrdav30/GridForge/blob/e7223aef007a9c74e830b1e820c59fc01e49b7d8/docs/feature-work/issue-tracker.md#gf-issue-001--direction-utility-arrays-are-public-and-mutable)                             |

**GF-Issue-006 recurrence:** Stop proactive replays; reopen the same ID only if
the failure recurs. Capture exception state, exact executable identities and
full logs using the linked validated first-chance procedure before changing
code. Successful replays are not a fix; do not conceal a failure with null
guards, retries or optimization changes. The linked closure also records that
its historical artifact directory was absent at the last check.
