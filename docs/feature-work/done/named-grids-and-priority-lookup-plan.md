# Named Grids And Priority-Based Position Lookup Plan

**Opened:** 2026-11-26

## Purpose And Status

**Completed on local develop, 2026-12-01.** The
[phase 0 evidence](#phase-0--settle-and-prove-the-contract) records the original
slot-first, geometry-unique baseline. The
[first production slice](#phase-1--one-named-configuration-and-composed-core-slice)
adds named registrations, priority-first point queries and explicit effective
line, bounds and radius queries. Phase 2 makes those ordinary world queries
priority-aware and proves the distinction between composed navigation and
resident physics. The [phase 3 closeout](#phase-3--validate-and-close) records
the measured lifecycle, native sector crossing and downstream validation. The
[live exit fixture](grid-coordinate-ranges-and-sectors-plan.md#overlap-at-the-live-exit)
is the streamed integration case.

## Agreed Contract

1. An authored Name is optional. Omitted/null means derive a Name once from the
   normalized definition; an explicitly provided Name must be nonempty and
   non-whitespace. Every active grid has a unique resolved Name within its
   GridWorld, using ordinal case-sensitive comparison without silent trimming.
2. Requested Name and integer Priority belong to an immutable authored
   configuration; the resolved Name is immutable for the registration. There are
   no live setters. Changing those values creates a new configuration and
   registration; the host removes the old registration explicitly.
3. Automatic selection chooses the highest-priority containing grid, then the
   lowest live GridIndex. Priority defaults to zero; compare without subtraction
   so extreme signed priorities remain ordered correctly.
4. Selection happens before checking voxel presence. A sparse hole in the
   winning grid means absence, with **no fallback** to lower grids. Blocking,
   full occupancy or missing navigation data likewise must not trigger fallback.
5. Explicit named-grid access selects that registration directly, without
   retargeting to a higher-priority grid. Exact runtime identities continue to
   validate world and grid generations; reusing a Name cannot revive a handle.
6. Different resolved active Names may share the same normalized geometry. This
   refines the earlier geometry-only duplicate restriction; it does not allow
   the same active Name twice. A changed priority alone does not permit a
   duplicate Name.
7. Automatic multi-cell/world operations must respect overlap precedence rather
   than independently emitting every coincident lower-grid representation.
   Internal candidate inspection is allowed and must be budgeted; it is not the
   same as publishing or processing duplicate effective cells.

Equal-priority results remain deterministic for the same ordered lifecycle. They
are not guaranteed invariant under a different registration/loading order, since
GridIndex slots are reusable. No persistent ordering counter is selected.

## Running Example And Meaning Of Precedence

Three differently named grids A, B and C contain the same three cell locations.
Their priorities are 0, 10 and 20. An unqualified point query at a shared
location selects C. It returns C's voxel if present, or no voxel if C has a
sparse hole. A named lookup of A still reaches A's resident data. Removing C
reveals B according to the same rule; no lower data needs to be deleted to hide
it. Equal priorities use the lower live grid slot.

A world trace covering those three shared locations must not report nine
independently active cells. It observes the effective winners under its stated
coverage contract. A longer query can legitimately cross several differently
owned regions and return many cells: precedence is per location, not a promise
of one voxel for an entire line, radius, box or body.

Keep two concepts explicit:

- **Resident state:** the actual registered grids, physical cells, occupants,
  partitions and obstacles. Hidden state remains addressable for inspection,
  mutation and teardown through explicit ownership.
- **Effective world view:** what an automatic query sees after priority and
  sparse-hole masking. Hidden lower state must not be counted as another active
  representation solely because it remains stored.

This corrects the earlier point-only scope proposal. It does not authorize
silently deleting lower state, moving occupants, or treating every independent
physics body as voxel geometry.

### Streamed seam acceptance case

Use the
[sector handoff fixture](grid-coordinate-ranges-and-sectors-plan.md#phase-2--prove-a-streamed-large-world)
once aligned overlap works. The base regions meet at a shared exit. Add a named
overlay with higher Priority covering the two facing exit cells. Sector address
ownership identifies where to load content. Automatic queries in resident
overlap use the same grid precedence on either side of the seam.

With distinct priorities, reverse registration order and reconstruct in the
neighboring aligned frame. Expect the same logical winner on both exit cells. A
hole in the winning overlay masks the underlying floor there. Removing the
overlay reveals it again. Check automatic point and body queries under the
declared effective-world scope and verify the actor's accepted move or refusal.
For an explicitly bound actor, verify the binding or its explicit handoff.

Repeat with equal priorities as a separate control. The lowest live GridIndex
wins at each overlapping location, so a different load or slot-reuse history can
change the winner. When the same layer must win across streamed reloads, give
the overlapping layers distinct priorities. Revisit the tie-break here if
equal-priority content must also preserve its winner across load orders.

## Existing Owners And Required Changes

This inventory records the phase 0 baseline. See the phase 1 results below for
the implemented contracts.

| Owner                                                                                                                                                                                                                                                                       | Current behavior                                                                           | Planning consequence                                                                                                                             |
| --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------ |
| [GridWorld](../../../src/GridForge/Grids/Managers/GridWorld.cs) and [GridSpatialIndex](../../../src/GridForge/Grids/Managers/GridSpatialIndex.cs)                                                                                                                           | Point candidates sort by slot; registration binds one normalized geometry key to one grid. | Add an auxiliary name-to-slot index and numeric priority selection; resolve geometry-binding multiplicity without converting hot paths to names. |
| [GridConfiguration](../../../src/GridForge/Configuration/GridConfiguration.cs), [GridConfigurationKey](../../../src/GridForge/Configuration/GridConfigurationKey.cs) and [NormalizedGridConfiguration](../../../src/GridForge/Configuration/NormalizedGridConfiguration.cs) | Value-only configuration and geometry key; normalization reconstructs configuration.       | Preserve all authored fields and separate geometry/congruence from named registration identity.                                                  |
| [GridTracer](../../../src/GridForge/Utility/GridTracer.cs), [GridScanManager](../../../src/GridForge/Grids/Managers/GridScanManager.cs), [Blocker](../../../src/GridForge/Blockers/Blocker.cs)                                                                              | Traverse independent grids/voxel buckets and expose existing multiplicity.                 | Define effective coverage and mutation scope; do not infer that sorting grid candidates composes shapes.                                         |
| [Navigation body coverage](../../site/guides/Navigation-Body-Coverage.md)                                                                                                                                                                                                   | Exact pinned generations, congruent-prism alternatives, bounded work and reusable proofs.  | A higher sparse hole cannot be filled by a hidden lower OR alternative in an automatic composed proof.                                           |
| Trailblazer Navigator occupancy and map/graph binding                                                                                                                                                                                                                       | Position resolution is separately composed; graph keys bind one geometry to one map.       | Preserve caller-specific prism checks, actual registered identities and explicit map scope; migrate binding identity deliberately.               |
| Gravitas partitions and ray/overlap/sweep/contact/CCD paths                                                                                                                                                                                                                 | Broad-phase membership covers grids; narrow phase tests complete collider geometry.        | Prove actual consumer behavior; voxel/partition filtering alone is not proof of masked collider geometry.                                        |
| GridForge-Unity diagnostics/picking                                                                                                                                                                                                                                         | Raw diagnostic traversal and picking have independent ordering.                            | Keep hidden-state inspection and add clearly specified effective selection rather than accidentally changing one picker.                         |

## Immutable Configuration, Names And Replacement

Use a separate immutable registration definition containing the existing
`GridConfiguration`, an optional requested Name and a signed 32-bit Priority
(default zero). Existing grid-add signatures adapt bare configurations to null
Name and zero Priority. Give the definition entry point a distinct signature
that preserves inference for existing calls such as
`TryAddGrid(default, out slot)`. Normalization validates geometry first. An
all-zero struct is invalid in memory. An explicit empty or whitespace-only name
is invalid at admission. Preserve all characters of other names, including
leading/trailing spaces, with ordinal case-sensitive comparison.

### Optional Name Index And Derivation

Derive a missing name once at admission. Version 1 is the literal prefix `gf1/`
followed by these slash-separated invariant decimal integers, in order:

1. Snapped min X, Y, Z and max X, Y, Z, each signed Fixed64 raw value.
2. Numeric topology kind, then the four stored metric raw values in the order
   radius, width, layer height, length, then numeric hex orientation.
3. Signed priority.

Use the exact normalized key fields, including otherwise unused stored metric
fields that participate in equality. Exclude scan size, storage kind and sparse
contents, preserving today's geometry-only duplicate behavior for unnamed
priority-zero registrations. Hosts can explicitly name two such definitions.
Unit rectangular centers from (0,0,0) to (2,0,0) at priority zero produce
`gf1/0/0/0/8589934592/0/0/0/0/4294967296/4294967296/4294967296/1/0`. Keep v1
readable when introducing a future format. Persist an explicit authored name for
bindings that must survive geometry, priority or chart changes.

Resolve names through one world-owned ordinal name-to-slot index. Candidate
ranking, resident tickets and trace payloads remain numeric. Publish the
registration's immutable resolved name and priority with lifecycle snapshots so
a removal observer never needs to read a rerented grid. Install/remove the name
index with the slot, geometry membership and committed stamp under the world's
existing mutation locks. Clear it on reset/deactivation and clear grid metadata
on pool return.

| Registration operation                                                                                                         | Required observable result                                                                                                                                                                                                                                                  |
| ------------------------------------------------------------------------------------------------------------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Active world has capacity and a valid definition collides with an active resolved name, including explicit/generated collision | Return false and the incumbent slot, following today's geometry-duplicate convention. Preserve the incumbent, version and change sequence. A false return never establishes a new binding.                                                                                  |
| Invalid name, geometry or sparse input                                                                                         | Return false and `ushort.MaxValue`; perform validation before duplicate lookup. After input validation an inactive or full world returns the sentinel before duplicate resolution. Stamp exhaustion retains its existing throwing behavior for an otherwise admissible add. |
| Different name, same geometry                                                                                                  | Admit as a distinct resident generation. Add-first replacement publishes the add, then the explicit remove. Between events priority and live slot decide visibility. Failed add leaves the old registration in place.                                                       |
| Reuse the same name                                                                                                            | Remove first. Failed re-add leaves a visible gap. A successful re-add gets a fresh generation even if it reuses the slot. Occupants, partitions and tokens stay with their original registrations.                                                                          |

The failure rows describe precommit rejection. A diagnostic sink can throw after
the mutation has committed and the queue has drained. Reconcile the actual
generation/event before retrying an exceptional add or removal.

`GridConfigurationKey` continues to describe geometry. A durable named map binds
by resolved name **and expected geometry**. Resolve once to the owning world
token, grid slot and spawn token; validate those for the lifetime of a cursor or
ticket. Keep legacy geometry-only binding successful only when exactly one
active registration matches. Zero or multiple matches fail without picking a
layer. Reflect that rule in the public `BoundsTracker` unique-key view; phase 1
must maintain membership across 1→2→3→2→1→0 and document the count's meaning.
Resolve a supplied exact generation directly by slot and validate its world
context, spawn token, geometry and applicable revision. Extend the current
geometry-only ordering of eligible generations with the numeric slot for equal
keys, and reject repeated/stale generations. Apply the same tie-break to
`GridWorld.BoundedGridOrder`: its sorted list currently treats equal geometry as
equal entries during add/remove. Keep a world token with a retained generation.
The current covered-address generation alone carries no world token.
Trailblazer's map tables, baseline capture, cursor validation and
committed-event routing must follow the same distinction before consumers can
bind coincident grids independently.

### Configuration wire contract

Keep bare `GridConfiguration` and its unmanaged MemoryPack layout intact. Read
legacy records through their original typed reader, then wrap as unnamed
priority zero. JSON (both variants) invokes the existing normalizing
constructor. Standard MemoryPack restores raw fields. A serialized default
therefore restores as a valid origin grid via JSON and an invalid zero
configuration via MemoryPack. A new versioned definition carries schema version
1, geometry, requested name and priority; missing name/priority in v1 mean
null/zero. Use typed JSON or Standard MemoryPack with an explicit
caller-selected schema. Reject unknown versions or invalid definitions before
registration. Lean uses JSON. Never guess the binary format from its first byte.
Serialize authored data only. Rebuild the derived name and live identities on
registration.

## Selection Ownership And Cost

Current position lookup does not iterate every resident grid. GridSpatialIndex
collects nearby ordinary-grid candidates through its fixed spatial hash and
oversized-grid candidates through its fixed BVH. It sorts the combined local
candidate list by grid slot; GridWorld then loops until a candidate contains the
point. Large bounds queries can deliberately use an active-grid scan when
traversing the covered hash-cell volume would cost more; retain that existing
bounded-cost choice unless measured evidence supports a replacement.

Put priority selection at the existing GridWorld/GridSpatialIndex owner. Compare
immutable numeric Priority, then GridIndex, over the k local candidates. A
one-pass winner reduction is O(k) and needs no extra priority sort; the whole
existing collection path is not claimed O(k), since it currently sorts by slot
and the broad-phase cost varies. Check only the selected grid for voxel
presence; a higher sparse hole still masks lower grids.

Keep ActiveGrids as live/resident membership. A lower grid may be visible on one
side and hidden under a smaller overlay on the other; globally deactivating it
would discard its exposed contribution and break explicit access. Selection is
regional, not a single active/inactive flag per grid. Immutable bounds and
priorities let derived owner metadata be maintained at grid add/remove rather
than rebuilt every frame. Sparse presence changes affect query results and
proofs, but do not by themselves change the winning bounds/priority owner under
the no-fallback rule.

Do not add a second active-grid manager, per-priority backend or per-cell winner
cache as a prerequisite. Measure local overlap counts, complete queries,
registration/removal and reveal costs first. If needed, evaluate priority-aware
bucket/node summaries or a regional effective-view index at the current owner;
put a proven reusable capability in SwiftCollections rather than copying an
index. Such pruning or precomputation must account for memory, mask updates,
partial coverage, invalidation and hard work limits. Inspecting several local
candidates is not duplicate effective-world output or proof of a performance
problem, and worst-case overlap can still include every registered grid.

## Effective Query Scope And Geometry Gates

Use the same numeric comparison within each query's documented spatial domain.
Keep the domain stable as grids load and unload.

| Caller                                                        | Selection and ownership                                                                                                                                                                                                                                                                                                                                                                                                                            |
| ------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Existing 2D/3D position aliases                               | Rank grids admitted by the existing topology point test. Rectangular grids use inclusive center bounds and floor from their minimum. Project once in the winner. A hole returns false, the selected grid and a null voxel. Closest remains a resident distance query.                                                                                                                                                                              |
| Existing sampled world lines and conservative voxel bounds    | Preserve their native address-discovery and boundary rules. For each discovered address, resolve the owner of its physical cell independently of which resident supplied the candidate. Emit each effective identity once in documented order. Handle sparse masking even when the upper grid contributed no physical candidate.                                                                                                                   |
| Exact physical intervals, contacts, body and physical picking | Use exact cell prisms, including their outer half-cell. Discover mask owners before looking for configured voxels, maps or semantic eligibility. For coincident prisms rank once per cell. Preserve distinct adjacent cells touched under closed endpoint/contact rules and strict interior sweeps. For a requested single physical pick at a shared face use priority, lower slot, then ascending local address to break the remaining tie.       |
| Effective radius scan                                         | Apply the existing radius predicate and keep only registrations on winning cell addresses. Occupants registered at several visible addresses retain the documented multiplicity. Check individual addresses within a scan cell.                                                                                                                                                                                                                    |
| Named lookup, raw diagnostics, persistent blockers            | A name selects a resident registration. Tools can inspect every resident layer; an effective physical pick uses the physical contract above. Maintain blocker tokens on all covered resident voxels, including hidden ones. Reveal requires no synthetic removal, replay or transfer.                                                                                                                                                              |
| Navigation and occupancy                                      | A map-bound movement pins the selected generation for semantics, physical clearance and occupancy. Remove through the actual old ticket/identity. Automatic movement uses effective physical owners across the whole footprint; an unmapped owner or a hole denies clearance. Revalidate on overlay add/remove even for a stationary unit. Keep leases/cursors world-fenced across visibility changes.                                             |
| Physics                                                       | Independent bodies keep resident partition membership and their full shapes. A gameplay-only overlay preserves physical terrain. When the host opts into terrain replacement, its collision geometry must follow the visible whole cells. At a seam, split/rebuild terrain at a host phase barrier or reject a spanning terrain shape. A pinned route through hidden terrain needs matching physics isolation/filtering; otherwise deny that move. |

For example, on a unit floor with centers X=0..2 and a higher singleton at X=1,
a legacy point sample at X=0.75 resolves the lower address 0. The physical prism
at the same position belongs to overlay cell 1. X=−0.25 misses the center bounds
and lies inside the first prism. Movement and physical picks use the physical
domain throughout. Adding an overlay must never change the floor projection rule
itself. In the ordinary unit row, a zero-length native line at X=0.75 yields
cell 0, and a zero-size native box yields cells 0 and 1. Only prism 1 contains
the point. Filtering those candidate lists cannot turn them into an exact
physical intersection. A new single-result physical pick needs a caller.

An explicitly authorized navigation seam may span its source and destination
generations. Prove the swept footprint against those selected layers; move the
occupancy ticket when the accepted center crosses. Reject a gap or an unrelated
overlapping map offered as an alternative.

**Initial physical support.** Compose coincident whole rectangular prisms on the
same lattice, with equal metrics on all three axes. Allow nonoverlapping
interiors and the existing boundary conventions for touching cells. Preserve
unmasked native geometry, including hex grids. In an affected composed query,
positive-volume overlap requiring a partial cell, differing metrics or
overlapping hex geometry is unsupported in the first slice. Discover this even
for an empty sparse mask. Admit resident grids and preserve pinned/raw access. A
status-bearing physical query must report unsupported composition; capacity
exhaustion must report incomplete. For existing automatic APIs with no failure
channel, preflight and throw `NotSupportedException` before the first yield or
visitor callback. Leave clear-and-fill outputs empty and append destinations at
their original count on unsupported input. Never convert an incomplete proof
into clearance or a partial output into a successful trace. Reopen clipped
composition when a real terrain consumer needs fragments and can bound their
discovery, exact intersection, ordering, output and invalidation.

## State, Publication And Consumer Safety

Preserve world read → committed-change lock order and existing publication
outside mutation locks. Hold the declared view or report stale/incomplete. A new
upper mask can invalidate a retained proof while the lower grid's last change
sequence stays fixed. Use the current world generation/change fences. Bound
discovery of all potential mask owners, including ineligible maps and empty
layers, before charging/outputting effective cells. Continue to expose ordered
resident mutations for host reconciliation. No second revision counter or
per-cell winner cache is selected.

## Implementation Phases

### Phase 0 — Settle And Prove The Contract

**Completed 2026-11-30.** Disposable probes exercised the current entry points,
a host priority policy and an isolated same-geometry registration prototype.
Native support begins in phase 1.

- [x] Froze the definition, v1 naming and wire examples, failure outputs and
      binding rules above.
- [x] Separated address sampling, physical coverage, resident mutation and
      pinned navigation.
- [x] Exercised three aligned layers, ties, opaque holes, blocked/full winners,
      explicit access, replacement and reveal.
- [x] Exercised partial-cell, differing-metric, hex and whole-collider
      counterexamples.
- [x] Measured candidate discovery, complete queries and consumer frames; set
      comparison gates below.

#### Reproduction and source baseline

GridForge `b59d4fb2f3aa`, FixedMathSharp `8fdf889322f1`, SwiftCollections
`4d22e574c8de`, Chronicler `0281469ecc40`, Trailblazer `b13c35dec257` and
Gravitas `41221ca1b9c5` were on develop. Gravitas ran the `b100bc9cd221`
payload; only its issue tracker changed to HEAD. The Unity adapter source audit
used main `9d26685bac29` (configuration saver and diagnostic visitor); no Unity
build was part of this baseline. GridForge tests passed in Release and
ReleaseLean (1,486 each), with 100% reported line, branch and executable-method
coverage (1,220 methods per variant). Build the solution per variant and run the
net10.0 test project with `-p:UseLocalLsfStack=true`,
`-p:DisableTransitiveProjectReferences=true`, `-p:BuildInParallel=false` and
`-m:1`. Windows x64, SDK 10.0.302. The measured GridForge SHA-256 prefixes in
Release/Lean were `109D4E1E967D/A51ED259DD77` for core and physics,
`53DD8C69/AF137B62` for the separate navigation build. Trailblazer loaded
`E178E179/A09EFFB2` and Gravitas `FDBF7567/EA4EE698`.

1. **Aligned scene.** In one world create unit rectangular rows with inclusive X
   ranges A=[−2,4], B=[−1,3], C=[0,2], all at Y=Z=0. Different outer bounds let
   the current runtime admit three identical interior cell prisms. Assign
   priorities in ascending order, repeat in reverse registration order, then
   repeat with all priorities equal. Also exercise signed min/max. At centers 0,
   1 and 2 the host policy selected C/C/C, or C/absence/C with C sparse and its
   middle cell missing. A stayed directly accessible. Blocking C0 or filling C2
   with 255 occupants left C selected. Removing C revealed B/B/B. Equal
   priorities followed the lowest live slot. The full line, bounds and radius
   queries each returned nine resident entries. Checking their actual identities
   against the host policy produced three effective entries, or two with the
   hole. This whole-cell oracle applies only to congruent cells.
2. **Same geometry and wire.** On the unmodified world a matching geometry key
   returned false and the incumbent slot even with different storage and scan
   settings. Invalid configuration returned the sentinel. A separate ordinal
   host registry used identical configurations in isolated real worlds to
   exercise `"A"`, `"a"`, `" A "`, generated-name collisions, failed add-first
   and failed remove-first replacement. A second, disposable source build
   admitted A/B/C with the **same normalized key in one world**. It indexed
   names at admission, maintained unique geometry membership on add/remove and
   ordered the bounded grid list by geometry then slot. Counts 1→2→3→2→1→0
   exposed a geometry-only binding only at 1. A duplicate and a failed
   remove-first re-add left the sequence unchanged. Reusing A's slot rejected
   its old voxel handle. The committed callbacks saw the expected index
   membership at every stamp from 1 through 7, and reset cleared both indexes.
   Both release variants passed. This cold reference used a resident scan to
   recompute uniqueness. Phase 1 must implement and measure the real
   registration path. The v1 canonical example above survived outward snapping,
   storage/scan changes and an Arabic culture setting. The typed prototype
   round-tripped the envelope via JSON in both builds and MemoryPack in
   Standard. The bare Standard unit-row fixture was 104 bytes, SHA-256
   `1072C92650B4431646656C313D7663061FCBA133509CD71A6C3541357D6BA88C`.
3. **Independent geometry witnesses.** A width-two cell centered at zero and a
   unit overlay centered at one both contain X=0.75 although the lower center is
   outside the overlay. With both widths centered at zero, only the wide cell
   contains X=0.75 although its center is masked. For a pointy unit hex inside a
   width-two square, both contain XZ=(0,0.75), only the square contains
   (0.75,0.75). These are exact prism containment checks.
4. **Navigation.** Register an unmapped sparse X=1..2 overlay first with a hole
   at 1 above the mapped dense X=0..2 floor. World point lookup at 1 found the
   overlay and no voxel. A floor-bound radius-¼ Navigator2D reached 2 with
   immediate A* and returned to 0 with scheduled A* in four frames, keeping the
   lower occupant ticket at the crossing. Adding an overlay invalidated an
   acquired guide while the floor's last-change sequence stayed at 1; removing
   it did not revive the lease. Audit `NavigationPlanarWork` layer discovery,
   graph key/event routing and the 3D occupancy tracker's stationary fast path
   before integrating automatic selection.
5. **Physics.** Give the lower grid centers X=−4..4 but materialize only X≤0.
   Leave the upper X=1..3 entirely sparse. A ray from X=3 to −2 found an
   origin-centered radius-1.5 circle and sphere through lower partitions and hit
   X=1.5 inside the upper domain. Filtering partitions or body centers cannot
   clip the surface. Preserve this test for terrain participation before
   extending the claim to overlaps, sweeps, contacts, mixed paths or CCD.

#### Cost baseline and phase 1 gates

Windows .NET 10, tiering disabled. The table gives ranges of process medians in
ns/op over four launches (Release, Lean, Lean, Release), 3,000 warm calls, 41
batches of 256 calls per operation. The line and box span X=0..2. The radius-one
scan is centered at X=1, with one registration per grid/shared cell. All twelve
cases allocated **0 B/op** warmed.

| Current GridForge operation | One grid | Three overlapping grids |
| --------------------------- | -------: | ----------------------: |
| Point candidates            |    27–33 |                   42–48 |
| Bounds candidates           |    84–90 |                 102–112 |
| Complete address point      |    86–94 |                 102–109 |
| Three-cell line             |  652–693 |             1,884–1,960 |
| Three-cell bounds           |  265–281 |                 713–783 |
| Radius scan                 |  419–432 |             1,187–1,228 |

The broad phase returned one versus three candidates. Three-layer line, box and
scan currently emit nine entries. Future measurements must count inspected
candidates and emitted winners separately.

| Real containing frame | Ordinary / overlap median µs per frame | Warm bytes per frame |
| --------------------- | -------------------------------------- | -------------------: |
| Trailblazer Release   | 2.17–2.63 / 2.20–2.22                  |              32 / 32 |
| Trailblazer Lean      | 2.26–2.53 / 2.31–2.57                  |              32 / 32 |
| Gravitas Release      | 12.78 / 15.06                          |                0 / 0 |
| Gravitas Lean         | 13.42 / 16.01                          |                0 / 0 |

Navigation measured manual motion X=2↔1 at 4 Hz through simulate, prepare,
accept, commit/occupancy and late simulate. Acquisition was checked separately.
Two reversed-order launches per variant used 256 warm frames and 33 batches
of 64. Physics measured an awake circle moving X=0↔0.25 over dense rows
(Z=−2..2) at 4 Hz through impulse, simulate, late simulate and a verified
raycast. It had 25/35 resident partition references. Each variant used 256 warm
frames and 41 alternating batches of 128 per layout. These medians describe
batch means.

Keep the ordinary warm allocation baselines above. Require correct owner,
absence, reveal, event identities, bounded work and at most one effective
representation per coincident cell before comparing time. Repeat paired runs on
the same inputs; investigate a reproducible ordinary-path median increase over
10% outside control dispersion, or any additional warm allocation. This
threshold triggers investigation and does not authorize a regression. Repeat the
full frame when changing a consumer. The core nine-result baseline alone cannot
establish a speedup for a three-result composed query.

### Phase 1 — One Named Configuration And Composed Core Slice

- [x] Implement immutable definitions, unique Name admission/routing and
      unambiguous registration/binding identity. Verify add/remove/reset/pool
      reuse and failed replacement without publishing stale Names or priorities.
- [x] Route persistent blockers and Gravitas partition registration **and
      candidate discovery** (including mixed queries) through explicit
      all-resident coverage before switching their shared tracer defaults. Keep
      composed paths separate until those callers are verified.
- [x] Prove one shared winner authority through point aliases and the selected
      aligned line/bounds/scan paths. Preserve explicit resident access and
      distinct closest-query semantics unless deliberately revised.
- [x] Add focused production regressions, then obtain independent first-slice
      review of geometry, ordering, callbacks, memory, runtime growth and
      superseded paths. Point-only success does not complete this feature.

#### Production behavior

- `GridRegistrationDefinition` wraps the existing serialized configuration in a
  versioned envelope. Bare configurations retain their original readers and
  register at priority zero. Omitted names derive once from normalized geometry
  and priority. Ordinal lookup, duplicate rejection and geometry-only uniqueness
  are indexed under the world lock. Geometry-only navigation capture fails for
  an ambiguous key. Named capture requires both the name and expected key.
  Bounded address generations order equal keys by live slot and validate the
  retained generation and owning world on continuation.
- A containing point selects the highest priority, then the lowest live slot.
  Presence is checked on that grid. Removing the winner reveals resident data.
  Closest queries keep their distance and tie contracts.
- Caller-owned effective line, box and radius paths support planar and 3D
  queries. At a shared cell they emit only the selected layer. Scans use each
  occupant's registered address for visibility, then its current position for
  the radius. Incompatible overlapping cell geometry can raise
  `NotSupportedException` before output. Native sampling and endpoint rules
  still apply. See the
  [query guide](../../site/guides/World-Changes-and-Composition.md).
- The existing unqualified multi-cell families retain resident behavior during
  migration. Persistent blockers and Gravitas partition membership and candidate
  discovery explicitly request resident coverage. Trailblazer's bounded change
  ingress stores the geometry and identity fields it consumes and releases
  lifecycle names. Future name-aware binding needs its own retained-memory
  contract.
- Review regressions exercise out-of-radius registrations whose occupants moved
  into range, padded and reversed sampled lines and incompatible overlap far
  from the query in a world containing a large grid. Interrupted reset cleanup
  also preserves the new registration indexes. An existing spatial-index failure
  when a diagnostic sink threw during teardown was recorded as
  [GF-Issue-022](../issue-tracker.md#gf-issue-022--a-partition-diagnostic-failure-can-interrupt-world-reset-after-spatial-teardown).

#### Cost and verification

Registration was measured over 64 distinct empty sparse singleton positions, 41
warmed batches of 128 add/remove cycles, two launches per variant with tiering
disabled. The original median was 1.47–1.52 µs and 336 B/cycle. A derived name
cost 1.87–1.96 µs and averaged 518 B/cycle. Reusing an authored name cost
1.61–1.69 µs and 336 B/cycle. A cycle adding and removing three explicitly named
coincident grids measured 6.01–6.32 µs and 640 B. At 256 live empty grids,
retained bytes were 273,408 originally, 283,512 with authored names and 330,528
with derived names. The eager name index keeps lookup independent of the
resident grid count.

The phase 0 core fixture was repeated in interleaved baseline/candidate
processes (Release, Lean, Lean, Release). The ranges below are process medians
in ns/query. Every warmed route allocated 0 B. One grid emitted three line,
bounds and scan results. On three coincident grids, resident operations emitted
nine and effective operations emitted three. For point queries the current
winner is the highest priority. The previous implementation could stop on the
first containing slot.

| Query                 | One grid, original | One grid, phase 1 | Three grids, original | Three grids, phase 1 |
| --------------------- | -----------------: | ----------------: | --------------------: | -------------------: |
| Point                 |              89–93 |             88–91 |               104–111 |              118–122 |
| Resident line         |            668–680 |           688–695 |           1,871–1,941 |          1,921–1,956 |
| Effective line        |                  — |           687–696 |                     — |          2,721–2,776 |
| Resident bounds       |            272–279 |           274–278 |               701–718 |              704–736 |
| Effective bounds      |                  — |           284–287 |                     — |          1,480–1,507 |
| Resident radius scan  |            430–443 |           430–454 |           1,201–1,217 |          1,175–1,197 |
| Effective radius scan |                  — |           472–504 |                     — |          2,419–2,523 |

Keeping the specialized untyped radius loop recovered the original ordinary scan
timing. A box over 512 disjoint singletons (three units apart) measured
86.23–86.82 µs resident and 96.79–98.30 µs effective. The contact index had no
incident pairs to compare across those 512 grids. Genuinely dense overlap can
still require pairwise checks. Core GridForge SHA-256 prefixes were
`109D4E1E967D/A51ED259DD77` originally and `0EE6000B2163/A2473D5A3683` for the
measured change (Release/Lean).

On the same containing-frame fixtures as phase 0, two paired launches per
variant produced these ranges of median frame times. Units are microseconds.

| Consumer            | Layout                 |                  Original |                   Phase 1 | Warm bytes/frame |
| ------------------- | ---------------------- | ------------------------: | ------------------------: | ---------------: |
| Gravitas Release    | Ordinary / overlapping | 13.08–13.24 / 15.43–15.49 | 13.02–13.13 / 15.37–15.56 |                0 |
| Gravitas Lean       | Ordinary / overlapping | 13.10–13.40 / 15.42–15.67 | 12.97–13.15 / 15.28–15.65 |                0 |
| Trailblazer Release | Ordinary / overlapping | 2.184–2.197 / 2.192–2.203 | 2.192–2.253 / 2.219–2.269 |               32 |
| Trailblazer Lean    | Ordinary / overlapping | 2.092–2.239 / 2.164–2.212 | 2.127–2.312 / 2.161–2.403 |               32 |

Physics retained 25/35 resident references and both surface hits at X=1.5. The
pinned navigator retained its lower-grid ticket through the seam and invalidated
a stale guide. These tests exercise resident physics and pinned navigation. Tail
timings varied, including a 6.831 µs Lean navigation p95 in one launch and 2.350
µs in reverse order.

All six working copies were on develop, with GridForge changes over
`03487c004b6e` and the same sibling revisions as the phase 0 source record. The
compatibility edits are in Trailblazer and Gravitas. Use local sources and the
serial build flags above. Coordinate consumer CI source pins after the provider
changes land. Windows source validation produced these results.

- Both GridForge targets built in Release and ReleaseLean with zero warnings.
  Both net10.0 suites passed 1,524 tests, with 100% reported line and branch
  coverage and all 1,262 executable methods covered in each. Debug passed 1,521
  tests. The Release DocFX build passed with warnings treated as errors.
- Gravitas passed 8,577 Release and 8,500 Lean tests and strict coverage in
  both. Its resident alias also built using the current package references and
  the mixed-dimension regression passed there.
- Trailblazer passed 3,783/3,788 Release and 3,669/3,674 Lean. The same five
  limit fixtures fail during grid admission against the phase 0 binaries. See
  Trailblazer's `TRB-Issue-163`. All 15 focused ingress tests passed in each
  variant. A 65,536-character name stayed alive across queued add/remove events
  with the old ingress. The revised ingress released the name while preserving
  both geometry-bound events and their stamps. Both Trailblazer package builds
  also compiled against published GridForge 10.1.0 dependencies.

### Phase 2 — Integrate Effective Coverage And Real Consumers

**Partition and terrain ownership.** Priority selects the visible voxel for a
world query. The covered lower voxel retains its partitions while resident.
Gravitas indexes independent colliders across resident voxels and tests their
full shapes. A collider's presence in a partition conveys no terrain ownership.
For an overlay supplying only gameplay metadata, keep the host's existing
physical terrain. For replacement terrain, the host explicitly withdraws the
superseded collision geometry and publishes the new surface at a fixed-step
boundary. A collider spanning that boundary needs authored pieces or a rebuild.
Dropping a partition reference cannot clip the collider. Commit the matching
navigation map and refresh physics before advancing movement on the new surface.

- [x] Add a bounded upright 3D proof for priority-selected rectangular cells.
      Charge hidden addresses, select exact prism owners before checking
      presence, and reject an endpoint naming a hidden generation. Exercise both
      bridge registration orders, sparse flank coverage, exhausted work, removal
      and incompatible geometry.
- [x] Exercise live physics publication around an existing independent body. In
      the Gravitas mixed-mode regression the winning sparse grid masks the
      original voxel. Across fixed steps, an upward ray through the body's
      original position still finds it in the lower 3D and mixed partitions. A
      separate ray at the new surface misses, hits the explicitly registered
      terrain collider, then misses after the host deactivates it and removes
      the grid. The fixture uses a bodyless sphere as its terrain witness and
      the lower-slot tie rule for compatibility with package builds.

The bridge proof uses unit rectangular banks at X=0 and X=2, a priority-five
singleton at X=1, and a radius-1/4, height-1/2 upright body. Both registration
orders admitted steps onto and off the bridge and rejected a hidden endpoint.
Removing the bridge staled its identity and exposed the lower sparse gap. A
stationary radius-5/8 body also detected an opaque missing flank while its
center was over a valid cell. One fewer unit of candidate work rejected the
proof and cleared its output. The API is documented in
[Navigation Body Coverage](../../site/guides/Navigation-Body-Coverage.md#priority-selected-upright-sweeps).

A warmed two-cell step measured 0 B/call for both selection modes. On Windows
net10.0 with tiering disabled, four launches (Release, Lean, Lean, Release), 512
warmups and 33 batches of 128 calls per case gave the following ranges of
process medians. Each call checked both the completed status and target
evidence. These are body-query timings. One single-grid priority run had a 101.3
microsecond p95.

| Layout                     | Existing upright sweep | Priority-selected upright sweep |
| -------------------------- | ---------------------: | ------------------------------: |
| One grid                   |           45.4–47.1 us |                    45.2–48.1 us |
| Two grids, bridge endpoint |           52.8–55.6 us |                    52.5–55.0 us |

Validation used the Windows local source stack on develop, with GridForge
changes over `9ca7481f3c7c`, Gravitas over `d017ab96f1f1`, Trailblazer
`9aa968156cf7` and the lower-library revisions and serial source flags recorded
in phase 0. The timed GridForge DLL SHA-256 prefixes were `9F047677E9DA`
(Release) and `E862999DFC00` (Lean). The full GridForge suites passed 1,533
tests per variant with full reported line and branch coverage and all 1,265
executable methods covered. The focused Gravitas mixed broad-phase suites passed
54 cases and the existing Trailblazer volume suites passed 92 cases per variant.
The Release DocFX build completed with warnings treated as errors.

- [x] Prove a native planar circle or capsule can enter and leave the bridge.
      Discover the world candidates at the embedding plane before consulting
      navigation metadata. Preserve preallocated grid/address/output limits,
      exact endpoint identities and required missing evidence for higher holes.
      Both modes use the same prism winner comparison and evidence publication.
- [x] Reject an incompatible cell that masks a declared endpoint on closed
      contact, even when swept interior overlap is empty. Verify upright and
      planar sweeps and permit cells whose own interiors only meet at a
      boundary.

The native planar bridge proof uses a common embedding Y and explicit endpoint
identities. It accepts unequal layer heights when the plane crosses their
interiors and the X/Z cells align. At a contributing horizontal face, an
explicit layer choice is required. An unmapped sparse overlay at the flank of a
capsule can deny physical coverage even when its center remains on the floor.
Existing pinned queries still accept an ordered generation/layer selection.

In the tangent-endpoint counterexample a wider grid covers the source bank but
the body only touches that bank at the end of its radius. Strict swept overlap
alone admitted the hidden endpoint in the original upright proof. Both
dimensional paths now check closed contact against the endpoint and positive
interior intersection of the two cells. The narrow rectangular/hex case uses
exact orientation signs. The independent contact-manifold defect found while
verifying that case was recorded as
[GF-Issue-023](../issue-tracker.md#gf-issue-023--hex-and-rectangular-prisms-with-positive-overlap-can-report-an-edge).

Planar validation used GridForge changes over `bc5fa26aff1a`, Trailblazer
`9aa968156cf7` and the same lower-library source flags and revisions as the
upright run. Both target frameworks built. Release and Lean each passed 1,562
tests with full reported line and branch coverage and all 1,274 executable
methods covered. Debug passed 1,559 tests and DocFX built with warnings treated
as errors. Trailblazer's focused planar, Navigator2D support and volume suites
passed 295 Release and 289 Lean tests using the same GridForge DLLs. Automatic
navigation-map binding and guide invalidation are still pending.

The warmed X=0 to X=1 planar step used an axis and radius of 1/4, embedding Y=0
and grid/address/output/work limits 2/8/8/10. Each call verified both required
endpoint cells. Four paired launches (Release, Lean, Lean, Release) reversed
query and layout order with tiering disabled, 512 warmups and 33 batches of 128
calls per case. All 24 measured cases allocated 0 B/query. The table gives
ranges of process medians in microseconds.

| Layout                 | Previous pinned layers | Current pinned layers | World-discovered priority |
| ---------------------- | ---------------------: | --------------------: | ------------------------: |
| One grid               |            119.5–122.1 |           115.0–119.3 |               115.5–129.4 |
| Sparse bank and bridge |            119.3–121.8 |           119.0–125.2 |               110.0–132.9 |

Batch tails varied substantially. The effective bridge p95 reached 288.3 us and
the previous pinned single-grid p95 reached 323.2 us. The measured GridForge DLL
SHA-256 prefixes were `9F047677E9DA/E862999DFC00` before the change and
`EA58F4F8634B/A4340BD47BA7` after it (Release/Lean).

#### GF-Issue-023 and bounded contacts

On local develop at `12b9fa6`, put a flat-top hex of radius 2 at the origin.
Give the rectangle X and Z widths of two raw Q32.32 units and center it at raw
X=8,589,934,590 and Z=6. Give both cells a unit layer height. All six hex edge
orientation tests put the rectangle's lower-left vertex strictly inside the hex.
The resident cursor completed with one contact in five probes in either
registration order. At Y=0 it reported an edge instead of volume overlap. At Y=1
it reported a point instead of a horizontal face.

The manifold and the movement proofs now share an exact strict footprint
intersection test. A collapsed fixed-point hull can still have a positive
mathematical area. Contact kind records its dimension, while the witness and
area fields tell a caller whether it can use the area. A second regression
places a unit rectangle exactly one third of the way down a sloping radius-12
hex edge. Interpolating the shared corner along that edge previously inflated a
true tangent into a face in one argument order. The boundary-only path now uses
the original contained vertices. See the
[geometry tests](../../../tests/GridForge.Tests/Grids/GridCellGeometryTests.cs)
and
[bounded integration tests](../../../tests/GridForge.Tests/Grids/GridBoundaryContactIntegrationTests.cs).

The radius-600,000,000 stacked hex fixture exposed a second witness error.
Interpolating a rounded intersection parameter on its long edge put a vertex
outside the rectangle. The original hex-first call accepted an automatic portal
across a footprint whose true area was below one raw area quantum. The manifold
now certifies horizontal area using a hull inside both prisms. It computes
crossings in physical coordinates and checks neighboring lattice points against
both footprints. A 9-by-1/8 rectangular strip, two offset hex strips and a
diamond formed by sloping hex edges retain navigable horizontal faces in both
argument orders. Perpendicular 900-million-unit rectangular strips use their
exact coordinate bounds and retain their 2-by-2 square. A vertical face two raw
units wide retains that width. With a unit height its area is two raw units.
With a two-raw-unit height its area underflows and the portal check rejects it.

The effective cursor tests physical cells on both sides of the bank/bridge seam
and includes third-party masks even for a key-filtered run. A hidden cell and an
opaque sparse hole both suppress the contact. Incompatible cells with positive
interior overlap require clipping and return `UnsupportedGeometry`; a caller
discards tentative chunks. A key filter requires uniquely registered geometry.
Trailblazer still binds its resident seam cache by geometry key. Automatic
named-map binding and retained route invalidation remain phase 2 work.

- [x] Extend bounded contact discovery to priority-selected physical cells.
      Exercise both bridge registration orders, third-grid sparse masks, removal
      and one-probe incident traversal. Keep resident topology contacts
      available to consumers that maintain authored seams.

**Measured cost.** A dense unit row at X=0..2 and a priority-five singleton at
X=1 produce three resident contacts (two faces and one coincident volume). The
effective run emits just the two faces. Each advance allowed 16 candidate probes
and four outputs. The hole case uses an empty sparse singleton. The distance
control adds 128 disjoint unit grids at X=100+4i. The final row adds one more
grid at X=900 with an odd three-raw-unit cell width. It cannot supply an exact
contact envelope, so its conservative checks visit slots individually. The
[maintained benchmark](../../../tests/GridForge.Benchmarks/Memory/BoundedBoundaryContactBenchmarks.cs)
covers the two 128-grid layouts under the `bounded-boundary-contact` alias.

| Layout                                    | Previous resident median | Current resident median | Effective median | Effective probes |
| ----------------------------------------- | -----------------------: | ----------------------: | ---------------: | ---------------: |
| Bridge                                    |             5.05–5.52 µs |            2.38–2.41 µs |     2.73–2.86 µs |               17 |
| Empty sparse overlay                      |             4.98–5.23 µs |            2.39–2.44 µs |     2.41–2.45 µs |                9 |
| Bridge and 128 distant grids              |             5.10–5.37 µs |            2.37–2.48 µs |     2.75–2.84 µs |               17 |
| Same scene and one distant odd-width grid |             5.01–6.58 µs |            2.39–2.48 µs |   34.52–35.53 µs |              800 |

Each resident run consumed nine probes. All timed queries allocated 0 B after
warmup. Four paired Windows net10.0 launches (Release, Lean, Lean, Release) used
tiering disabled, 512 warmups and 33 batches of 64 completed queries per case.
The table shows ranges of process medians. The highest effective p95 was 6.31 µs
on the bridge and 44.89 µs with the exceptional grid.

Certifying mixed crossings has a cost. An isolated radius-two flat hex at the
origin and a unit rectangle at (1,0,1) went from 3.83–4.08 to 4.73–5.04 µs per
manifold. The original GF-Issue-023 sliver went from 2.26–2.33 µs for the
incorrect edge to 3.56–3.66 µs for the correct volume. On the rectangular
fixture, direct clipping against opposing coordinate bounds removed the edge
intersection loop.

**Verification.** GridForge `12b9fa6360d9` plus this patch used local develop
Chronicler `0281469ecc40`, FixedMathSharp `8fdf889322f1`, SwiftCollections
`4d22e574c8de` and Trailblazer `9aa968156cf7`. The serial solution builds used
`UseLocalLsfStack=true` and global `DisableTransitiveProjectReferences=true`.
Both target frameworks built. Release and ReleaseLean each passed 1,607 tests
and the full coverage gate (10,225 lines, 4,909 branches, 1,289 executable
methods). Debug passed 1,604 tests. The focused Trailblazer automatic-seam
suites each passed 59 tests, including resident cursor allocation accounting.
The benchmark and consumer loaded the verified GridForge binaries. SHA-256
prefixes were `EA58F4F8634B/A4340BD47BA7` before and `192669904A4E/C720BA254025`
after (Release/Lean). The Release DocFX build completed with warnings treated as
errors.

#### Consumer integration

- [x] Audit remaining unqualified tracer and scan callers before adopting
      effective defaults. Automatic composed proofs must honor opaque sparse
      holes and masking grids that lack semantic metadata. Preserve budgets and
      exact endpoint rules.
- [x] Prove a bridge over a sparse gap. Keep both banks walkable on the lower
      grid, leave the middle address absent, then publish a higher-priority
      walkable bridge cell at that address. World tracing should find the
      bridge. Verify automatic navigation can enter and leave it with the
      required map, connectivity and body clearance, and that removal
      invalidates the route. A navigator explicitly pinned to the lower grid
      still sees its gap.
- [x] Coordinate Trailblazer binding, occupancy/committed-cell/profile checks,
      immediate/scheduled acquisition and retained-proof continuation. No silent
      grid switch; use actual old identities for cleanup.
- [x] Coordinate Gravitas coverage/membership and its selected geometry policy;
      prove seam-spanning bodies and query/contact/CCD consistency rather than
      changing only partition collection. Match host phase barriers.
- [x] Prove diagnostics/picking, world blockers and occupancy reveal behavior.
      Follow add-new/remove-old through both observable states, failure,
      callback reentry and reset/deactivation without losing resident data.

#### Consumer evidence on develop

- **World queries and picking.** Ordinary sampled line, conservative voxel
  bounds and radius overloads select the winning grid. Explicit resident queries
  preserve independent blocker and avoidance coverage. Scan-cell enumeration
  remains a resident broad phase. In `GridPhysicalCompositionTests`, both
  blocker cache modes survive add-new/remove-old and callback reentry. An
  occupied lower cell retains its identity across masking, failed duplicate
  admission and reveal. Raw diagnostics still resolve it until reset or
  deactivation. Exception recovery when a partition diagnostic throws during
  world teardown was subsequently fixed in
  [GF-Issue-022](../issue-tracker.md#gf-issue-022--a-partition-diagnostic-failure-can-interrupt-world-reset-after-spatial-teardown).
  A closed physical pick and a whole-cell visibility query now share the
  precedence contract with the bounded contact and body proofs. The visibility
  check can return the selected address's grid change stamp under the same lock,
  allowing a consumer to compare its published map.
- **Automatic navigation.** Trailblazer's `NavigationAutomaticSeamTests` builds
  two sparse banks and two identically shaped, differently named layers at the
  middle address. Only the walkable winning deck connects the banks. Immediate
  and scheduled A* agree on cost and visit the named deck in both registration
  orders. A spatial navigator commits each emitted guide position, moves from
  bank to deck to bank and retains exactly one live ticket at every commit. An
  unmapped sparse mask closes the crossing and stales the retained guide.
  Removing the mask reveals the bridge and removing the bridge restores the gap.
  A registration name binds against expected geometry and the live generation.
  Deferred baseline recovery targets its own named map, so two planar maps and a
  spatial map sharing geometry can all finish publication. A spatial endpoint
  map ID filters endpoint candidates. Native planar movement explicitly pins its
  map and layer for clearance and occupancy.
- **Rays and portal clearance.** A fully buried grid leaves a straight
  three-cell ray traversable. The upright body provider accepts one cell or a
  pair of neighbors, so Trailblazer certifies the ray's actual legs and the
  final suffix. Both acquisition and guide sampling succeed at the measured work
  allowance and fail one probe below it. Start-prefix and destination- suffix
  recovery still permit their designated outer edge when the host rejoins from
  outside its spatial map. The host owns physical movement in that exterior
  portion. A winning unmapped hole in the required portion blocks the same
  route. At the shared boundary a point agent can touch the surviving side,
  while a radius-1/4 body that enters the masked neighbor fails. The radius-5/8
  flank fixture passes again when its missing flank is restored. A doorway
  between rectangular cells of heights 3 and 1 with aligned floors stays
  traversable in either direction after adding a buried registration. Once the
  actual portal and body geometry prove clearance within those cells, stamped
  whole-cell visibility checks establish their ownership. A winning unmapped
  landing closes both direct headings and graph traversal. This unequal-height
  control covers two adjacent cells. Extending the shorter side by another cell
  already blocked the direct ray before inserting an underlay. The three-cell
  positive control uses equal metrics.
- **Stationary units.** A 3D navigator rechecks its physical cell at motion
  commit. Adding a hole clears its previous ticket, materializing that address
  registers the actor upstairs, and removing the layer restores the bank ticket.
  A separately registered cell survives all three transitions. A grounded root
  exactly at the feet samples the body side of the floor. Profile replacement
  checks the winning map, the actual foot and the replacement footprint.
- **Independent physics.** Gravitas' `MixedQueryCcdTests.ResidentCoverage.cs`
  adds and removes an overlay around a live, stationary wall spanning both
  lanes. Native and mixed membership refresh at the host's fixed-step barrier.
  Rays hit at distance 2.5, mixed circle sweeps at distance 2, and a moving
  continuous circle stops at X=-1 after one time-of-impact iteration. Discrete
  contact fires once. Both the open and masked lane retain the full wall shape.
- **Adapter handoff.** During the next GridForge-Unity DLL migration, update
  both blocker component previews in `Build/Base` to
  `GridTracer.Resident.GetCoveredVoxels`. Use `PickPhysicalCell` for an
  effective world-point selection and keep explicit resident descriptor
  inspection for hidden data. Sync and test both adapter packages at that time.

#### Phase 2 verification environment

The consumer work used GridForge `ceaac06d8f37`, Trailblazer `9aa968156cf7` and
Gravitas `d74d8915f21b` plus the working changes in each checkout. Chronicler
`0281469ecc40`, FixedMathSharp `8fdf889322f1` and SwiftCollections
`4d22e574c8de` supplied the local dependencies. All six checkouts used
`develop`. Windows source builds selected `UseLocalLsfStack=true`, global
`DisableTransitiveProjectReferences=true` and serial MSBuild.

GridForge built for netstandard2.1 and net10.0 in both configurations. Release
and ReleaseLean each passed 1,625 tests with 10,229/10,229 lines, 4,983/4,983
branches and 1,303/1,303 executable methods covered. Its Release DocFX build
passed with warnings treated as errors. A separate reference comparison checked
54,630 physical picks and 446 budgeted whole-cell visibility queries in each
variant. The warmed point picker allocated 0 B. Debug passed 1,622 tests.

Trailblazer core passed 3,848 Release and 3,734 ReleaseLean tests. Both strict
gates covered all 36,117 lines, 16,095 branches and 3,637 executable methods.
Both source configurations built core and adapter for netstandard2.1 and
net10.0. The Release Trailblazer and Gravitas DocFX builds also completed with
warnings treated as errors. The final consumer test directories loaded local
GridForge DLLs with SHA-256 prefixes `82C5CDBD1AEA` (Release) and `DB49957BD752`
(Lean). At this checkpoint, the temporary Trailblazer compatibility path passed
3,794 Release and 3,680 ReleaseLean tests against released packages. The
pre-commit review below retired that path.

Gravitas passed 8,580 Release and 8,503 ReleaseLean tests. Its strict coverage
gate passed for both variants, covering 5,779 and 5,778 executable methods.
Trailblazer.Gravitas passed 150 Release and 139 ReleaseLean tests and covered
all 388 lines, 100 branches and 42 executable methods in both variants. The
released-package adapter build on untouched Trailblazer `9aa968156cf7` already
fails because Gravitas 2.0.1 lacks `PhysicsQueryScratch`, `PhysicsQueryBudget`
and related types. The local stack supplies these APIs. Update develop CI's
source pins when the provider changes land. Update both package references when
compatible provider releases are available.

For three overlapping registrations, ordinary line, bounds and radius queries
returned three visible results in median 2.74–2.79, 1.50–1.51 and 2.48–2.50
microseconds respectively. Their resident equivalents returned nine results in
1.93–1.97, 0.71–0.74 and 1.37–1.40 microseconds. These warmed measurements used
41 batches of 256 calls after 3,000 warmups, with tiering disabled and 0 B
allocated per call. The benchmark loaded GridForge DLLs with SHA-256 prefixes
`109B940C16B3` (Release) and `474878DD6051` (Lean). The exceptional-contact and
mixed-witness signals remain in the
[benchmark backlog](../benchmark-signal-hardening-backlog.md) for separate
evaluation.

#### Phase 2 pre-commit review

The Release net10.0 API audit counted public methods declared on exported types,
excluding constructors, operators and property/event accessors.

| API                                        | GridForge 10.2.0 | Before review | After review |
| ------------------------------------------ | ---------------: | ------------: | -----------: |
| Assembly-wide methods                      |              310 |           342 |          337 |
| Top-level `GridTracer` methods             |               30 |            36 |           32 |
| Top-level `GridScanManager` methods        |               28 |            32 |           28 |
| Top-level radius overloads                 |               12 |            16 |           12 |
| Explicit resident trace / radius overloads |            0 / 0 |         6 / 0 |        6 / 2 |

The two ordinary radius names are `ScanRadius` and `ScanRadiusInto`. Vector
type, result type and scratch select the overload. `Resident` on either query
owner means every loaded registration matching the query, including hidden
voxels. Sparse holes contribute no physical voxel. Both target frameworks retain
every published scan and trace signature. The two additional top-level tracer
methods prove upright and planar body coverage.
[Choosing a radius scan](../../site/guides/Scan-Cells-and-Query-Flow.md#choose-a-radius-scan)

A closed point at the common corner of 32 congruent rectangular grids touched
eight addresses per grid. The picker compared these prisms pairwise. Each
indexed rectangular envelope already proves that the point lies in its grid.
When the candidates share a lattice, the picker now ranks the registrations and
resolves the lowest closed address once in the winning grid. Mixed lattices
still use exact prism intersection. With 32 named unit-lattice registrations
spanning (0,0,0) to (1,1,1), the Release median at (0.5,0.5,0.5) fell from
629–667 µs to 0.91 µs. At two registrations the same pick fell from 3.54–5.73 µs
to 0.10 µs. The single-grid control was 0.07 µs throughout. Each range covers
two process medians in before/after/ after/before order, 11 warmed batches per
process with tiering disabled. All measured queries allocated 0 B. The
exact-prism oracle passed 54,630 picks and 446 visibility comparisons per
package variant.

Trailblazer develop now calls GridForge directly. The source build selects the
local LSF stack. Its pinned 10.1.0 GridForge packages predate this API. An
explicit spatial map ID restricts candidate discovery, and a strict zero-length
route must still prove the body's footprint on the winning cells. Regressions
cover a hidden center and a visible center with a masked flank. Planar
controllers retain their explicit map and layer.

GridForge returns the ticket allocated by an occupant add before publishing
callbacks. A navigator can therefore retire the registration it actually
acquired, even when a host replaces it at the same address. A restore that
clears the old registration also clears the navigator's cached ownership.

Both local source configurations built netstandard2.1 and net10.0. GridForge
passed 1,628 tests in each. Trailblazer core passed 3,857 in Release and 3,743
in ReleaseLean, and Trailblazer.Gravitas passed 150 and 139. All three
assemblies passed their strict line, branch and executable-method coverage gates
in both variants. Both consumer test projects loaded the provider's GridForge
DLL (SHA-256 prefixes `2B33208BF62E` and `1F7550FA6715`). GridForge and
Trailblazer both built DocFX with warnings treated as errors.

#### Phase 2 follow-up review, 2026-12-01

A stationary planar navigator could lose occupancy if the host retired its
ticket between frames. The accepted cell address stayed the same, so the
controller skipped registration. It now uses the shared ticket handoff on each
resolved commit. A missing ticket is reacquired, a host-issued replacement
survives departure, and staying in the cell emits no extra entry event. A warmed
stationary frame allocated 0 B before and after the fix.

With two or eight compatible planar maps, a warmed Trailblazer
`ResolveTopDownEndpoint` call allocated 64 B sorting the selected layers.
Sorting the reusable list's populated prefix with SwiftCollections reduced this
to 0 B per call. A single map stayed at 0 B. The configured map ceiling and the
generation ordering remain part of the query contract. The list rounds its
backing array to a power of two. The default capacity of 16 keeps 16 slots. A
capacity of 17 reserves 32 slots, adding 1,920 B of array storage per
initialized planar workspace. The timing ranges overlapped across process runs.

The initial CI graph used GridForge `8779c0c`, Gravitas `44510f84`, and
SwiftCollections `7c2fa69`. Four cases of Gravitas'
`Query2D_FirstUseAndClearReuse_ShouldNotAllocateWhenResultsFit` measured 672 B
on the first BVH query. Swapping only the SwiftCollections DLL restored 0 B in
all four cases. Restoring the pinned DLL reproduced all four failures. The three
develop workflows now select SwiftCollections v9.0.1 (`4d22e57`), which includes
the traversal-storage fix from `107c886`. Gravitas selects `GridTracer.Resident`
directly for local LSF builds. Its 10.2.0 package path still uses ordinary
`GridTracer` for all-layer coverage. When raising both GridForge package
references to a priority-aware version, select `GridTracer.Resident` on the
package path as well.

On Windows, serial local-LSF builds of the reviewed sources used the corrected
SwiftCollections pin with Chronicler `7b90d59` and FixedMathSharp `8fdf889`. All
three solutions built both target frameworks without warnings. Release /
ReleaseLean test totals were GridForge 1,628 / 1,628, Gravitas 8,580 / 8,503,
Trailblazer 3,859 / 3,745 and Trailblazer.Gravitas 150 / 139. All strict line,
branch and executable-method coverage gates passed. Both Gravitas package
variants also built against the released dependency graph.

Independent local-develop oracles checked 144,000 sampled lines and bounds
queries (seed 744221) and 40,000 rectangle/hex manifold cases (seed 9129) per
variant. In Gravitas, 288 checks per variant exercised native and mixed queries
immediately after sparse materialization, removal and slot reuse beneath an
opaque overlay, before another physics step. All matched the expected geometry
and resident membership.

### Phase 3 — Validate And Close

**Completed 2026-12-01 on local develop.** Priority remains immutable. Exact
bindings retain their world and generation. Registering an overlay and retiring
it later preserves the lower registration and reveals its original cells.

#### Sampled bounds hardening

The ordinary bounds query previously enumerated every physical voxel in an
overlap before resolving its owner. It now limits the mask check to the part of
each source covered by the query. A higher-ranked congruent rectangle that
contains both clipped corners also contains every outward-snapped center between
them. Its sparse holes mask those addresses too. A singleton in the overlap path
needs one owner check. Sources without a single mask covering the sampled range
still use per-voxel resolution. Unsupported overlap still fails during
preflight.

Two regressions distinguish the limits of the shortcut. Separate sparse masks at
opposite ends of a row leave the middle visible. A fractional query wholly
outside a grid can still sample its last column by outward snapping. A mask at
one end of that column must preserve the other visible voxels.

Three interleaved processes per binary and configuration each warmed 256 calls
and recorded 21 batches of 32 large or 256 small queries. The table reports
medians of process medians in µs per warmed caller-owned bounds query. All seven
cases allocated 0 B. Filtering resident results by physical picks at each center
reproduced the exact ordered result identities.

The three numbers give the committed baseline, the whole-registration prototype
and the final clipped-range implementation, in that order.

| Scene                                                 | Visible / resident |               Release µs |           ReleaseLean µs |
| ----------------------------------------------------- | -----------------: | -----------------------: | -----------------------: |
| Single ordinary three-cell grid                       |                3/3 |    0.296 / 0.287 / 0.286 |    0.280 / 0.286 / 0.298 |
| Three overlaid three-cell grids                       |                3/9 |    1.496 / 0.913 / 0.923 |    1.511 / 0.938 / 0.943 |
| Coincident 16², one point                             |                1/2 |    1.141 / 0.832 / 0.954 |    1.147 / 0.858 / 0.845 |
| Coincident 16², entire footprint                      |            128/512 |   31.816 / 7.175 / 7.959 |   31.475 / 7.791 / 7.394 |
| Decks offset +8/+14, entire sweep                     |            304/512 | 31.988 / 30.353 / 32.500 | 31.100 / 34.516 / 32.503 |
| Same partial layout, X14–15/Z0–1                      |                2/8 |    1.559 / 1.648 / 0.926 |    1.516 / 1.632 / 0.918 |
| 256 disjoint singletons spaced by 3, plus one overlay |            256/257 | 57.697 / 54.475 / 55.731 | 55.944 / 53.453 / 53.844 |

The first whole-grid shortcut slowed the mostly disjoint singleton sweep by
about 5%. Resolving singleton ownership once recovered that cost. Skipping only
entire registrations still charged the small partial query for three
unsuccessful owner checks. Clipping the proof to the queried part of the
registration reduced that query to about 0.92 µs in both variants. The full
sweep across partially overlapping grids took 32.5 µs in both, up from 32.0 µs
in Release and 31.1 µs in Lean. The baseline and final process medians ranged
from 31.42–33.42 and 32.03–33.71 µs respectively in Release, and 30.82–31.90 and
31.73–34.69 µs in Lean. These ranges overlap.

Untimed counters explained where the shortcut helped. Full overlap went from 512
per-voxel owner checks to 128 plus three corner checks. On the small partial
query the per-voxel count fell from eight to two, plus three corner checks. The
large partial sweep kept all 512 per-voxel checks and added three corner checks.
The wide sweep replaced 257 per-voxel checks with 257 corner checks. A single
ordinary grid required neither. The timing runs used uninstrumented binaries.

#### Registration, reveal and retained storage

The fixture uses a named 16×1×16 dense ground grid and two sparse decks of the
same size with complementary 128-address checkerboards. Scan cells have size 4.
Ground, outgoing and incoming registrations have priorities 0, 1 and 2. The
coincident case keeps all three at the origin. The disjoint control shifts the
two decks +32 and +64 along X.

Attach resident partition markers over the 4×4 corner. Register the incoming
deck while the outgoing deck still lives. Query its footprint and inspect the
ground origin with a ceiling of eight probes. Materialize and remove the missing
voxel at the incoming origin, refresh the markers, then retire the decks in
order and dispose the world. The coincident case had 24 markers after initial
attachment, 32 after refresh, 16 after reveal and zero after disposal. The
disjoint case kept 16 until disposal. Physical picks checked the incoming hole
before and after mutation and the original ground generation after reveal.

In two processes per variant, with tiered compilation disabled, each layout
warmed 24 complete lifecycles and recorded 33 batches of four. Sampling and
visibility each ran 32 times per batch. The table gives the range of four
process medians and median managed bytes per operation.

| Operation                              |   Disjoint µs | Coincident µs | Disjoint / coincident B |
| -------------------------------------- | ------------: | ------------: | ----------------------: |
| Create world + dense ground            | 15.450–17.850 | 15.650–16.925 |         48,760 / 48,760 |
| Register outgoing sparse deck          | 55.800–59.375 | 56.700–58.325 |         53,416 / 62,800 |
| Attach initial resident markers        |   1.625–1.975 |   2.475–2.575 |                   0 / 0 |
| Register incoming while outgoing lives | 55.725–61.500 | 56.050–62.150 |         53,512 / 53,416 |
| Sample incoming bounds                 |   2.884–2.950 |   8.353–8.475 |                   0 / 0 |
| Bounded ground visibility              |   0.100–0.116 |   0.166–0.191 |                   0 / 0 |
| Materialize first extra sparse voxel   |   8.250–9.625 |   8.325–9.100 |         46,368 / 46,368 |
| Remove that voxel                      |   0.850–1.275 |   0.975–1.125 |                 32 / 32 |
| Refresh resident markers               |   1.525–1.775 |   4.400–4.550 |                   0 / 0 |
| Retire outgoing                        | 15.450–17.500 | 16.550–17.700 |           4,288 / 4,352 |
| Remove incoming / reveal ground        | 18.550–18.975 | 19.500–19.875 |           1,120 / 1,184 |
| Dispose world                          | 30.950–32.675 | 30.825–31.850 |               720 / 720 |

Coincident replacement registration reached 117.6–159.6 µs at p95. The first
sparse add crossed a capacity boundary at 128→129 and allocated 46,368 B in
either layout. After growth, 4,096 add/remove pairs averaged 32 B per pair in
both variants. The bounded visibility query charged four probes in the
coincident layout and two in the disjoint control.

The table reports managed heap growth above 24 prebuilt host fixtures, divided
by 24. Each fresh process warmed one lifecycle and forced a full GC at each
phase boundary. The delta includes pool growth and caller scratch growth. The
harness retained its cleared buffers after disposing the worlds.

| Boundary                                         | Disjoint B/world | Coincident B/world |
| ------------------------------------------------ | ---------------: | -----------------: |
| Dense ground                                     |           70,597 |             70,597 |
| + outgoing                                       |  128,675–128,843 |            138,200 |
| + incoming and resident verification sweep       |          196,515 |            233,752 |
| + sampled query                                  |          196,595 |            234,920 |
| Highest sampled retained, during sparse mutation |  223,854–223,990 |            262,179 |
| Original ground revealed                         |           93,823 |            135,756 |
| Disposed and caller scratch cleared              |           22,727 |             51,892 |

Adding all managed allocations in each phase, including verification, to the
previous retained heap gave a conservative upper estimate. It peaked at the
first 128→129 add at 246,935 B per disjoint fixture and 285,260–285,428 B per
coincident fixture. The estimate covers the single-threaded managed cohort.

#### Consumer behavior at the seam

On the seed-42 sector corridor, a grounded Trailblazer Navigator using automatic
spatial A* crossed both facing exit cells and held occupancy on the priority-10
deck. Removing its eastern physical cell produced `NoPath` and eight stationary
commits. Removing the registration exposed the underlying maps and restored
travel. Both directions, both registration orders, both aligned working frames
and positive/negative sector IDs gave 48 cases per variant. The relative poses,
committed map and local X through first entry matched across frame translations
and insertion orders. The six canonical commit sequences had SHA-256
`A1E62E9AC774F59AD7840ED5359E86AC9AE2B47F5E6B308874BE7F2D54929A7E`.

To reproduce, use west sector IDs 100000000 and -100000001 (exit rows 1 and 24),
32×1×32 sparse base maps named map-west/map-east at priority 0, and map-overlay
at priority 10 on both facing cells. Translate working X by 0 or −32. Give the
upright navigator radius ¼, height ½ and foot Y=−½. Publish for 32 ticks, then
use Moderate trek at 16 Hz between logical X=30 and 33. In the maintained
provider test, the same deck spans registered west/east centers 31/32 and −1/0.
A physical pick on the face and an upright sweep validate the winner, the
missing east cell and the two original generations after reveal.
[Provider seam regression](../../../tests/GridForge.Tests/Utility/GridNavigationBodyTraceTests.cs)

Trailblazer repeated the single-region Gas/Fly and Liquid/Swim controls. Its
bent sparse volume still returns `Stale` for A* and Flow (TRB-Issue-162). The
planned three-sector flying/swimming actor and generated-map example remain with
[Trailblazer](https://github.com/mrdav30/Trailblazer/blob/develop/docs/feature-work/generated-grid-navigation-map-plan.md).

Gravitas ran 16 stationary 3D spheres and 16 static planar circles. The first
`Simulate` plus `LateSimulate` after each topology batch retained the exact
native and mixed query hits. Partition payloads were 64 with the base, 64 with
the empty opaque overlay, 128 after materializing 32 overlay cells and 64 after
retirement. Across two processes per variant, with 24 warmups and 65 samples per
phase, median step times were 22.6–22.7, 80.4–83.5, 96.8–99.0 and 68.8–70.8 µs
respectively. All warmed steps allocated 0 B. The p95 ranges were 30.3–44.4,
106.3–340.2, 117.7–229.6 and 79.9–143.2 µs. The highest three post-edit tails
came from the same Release process. The earlier baseline materialization p95
reached 154.8 µs. Physics uses resident coverage, so these timings quantify the
cost of a refresh. The timer excludes the GridForge mutation and subsequent hit
verification.
[Physics fixture and package handoff](https://github.com/mrdav30/Gravitas/blob/develop/docs/feature-work/feature-work-overview.md)

#### Source graph and validation

Windows x64, .NET SDK 10.0.302. All repositories were on develop. GridForge
`7bbb14210b26` carried the sampled-bounds change and six added test cases. The
consumers used Trailblazer `97a2d1945a54` and Gravitas `f219c076cdbc`, with
documentation edits only. The local providers were FixedMathSharp
`8fdf889322f1`, SwiftCollections `4d22e574c8de` and Chronicler `0281469ecc40`.
For each solution in dependency order, build Release and ReleaseLean serially
with
`-p:UseLocalLsfStack=true -p:DisableTransitiveProjectReferences=true -p:BuildInParallel=false -m:1`.
Run the net10.0 tests with the same properties, `--no-build --no-restore`, each
test project's coverlet settings and fresh results directories, then run the
repository's `assert-full-coverage.ps1`.

| Measured .NET 10 DLL, SHA-256 prefix | Release        | ReleaseLean    |
| ------------------------------------ | -------------- | -------------- |
| GridForge before                     | `845AD5E73250` | `9EB24126E0E7` |
| GridForge final                      | `2EB4D6EAA484` | `BCE960F29E59` |
| FixedMathSharp                       | `4B9BC0659064` | `4168D885472F` |
| SwiftCollections                     | `49DDB36CB492` | `221544FD397E` |
| Chronicler.Diagnostics               | `E044BB907B79` | `6AC2E77DC4B1` |
| Trailblazer                          | `4A9C9353E08C` | `221694A792BD` |
| Gravitas                             | `6B758B6371A1` | `6D527D163DAE` |

The three solutions built netstandard2.1 and net10.0 in both configurations. All
tests passed without skips. Fresh coverage gates reported 100% of lines,
branches and executable methods in each assembly. Every consumer test output
contained the corresponding final GridForge binary above. All three DocFX sites
built with warnings treated as errors.

| Suite                | Release tests | ReleaseLean tests | Executable methods, Release / Lean |
| -------------------- | ------------: | ----------------: | ---------------------------------: |
| GridForge            |         1,634 |             1,634 |                      1,293 / 1,293 |
| Gravitas             |         8,580 |             8,503 |                      5,779 / 5,778 |
| Trailblazer          |         3,859 |             3,745 |                      3,636 / 3,636 |
| Trailblazer.Gravitas |           150 |               139 |                            42 / 42 |

The 99 focused trace and swept-body cases passed in each variant. Independent
review confirmed the containment proof and the native sparse-range checks. The
randomized resident oracle matched 144,000 sampled lines/bounds per variant
(seed 744221). A second oracle independently ranked physical candidates by
bounds, priority and slot. Its 3,072 queries per variant examined 89,914
resident candidates (seed 901258), matching the exact ordered output. A further
49,152 exact ordered bounds queries per variant (seed 197335) covered fractional
and reversed boxes, exterior endpoints, odd raw cell metrics, ties and sparse
holes. A reduced signed-integer model also checked saturated outward snapping
and inverted clipped corners, finding no sampled center outside a mask that
satisfied the containment proof.

The maintained large-domain sampled bounds benchmark completed its three
ShortRun measurements per variant with zero reported allocation. Its short
iterations triggered BenchmarkDotNet's minimum-iteration-time warning. Use the
interleaved comparisons above for timing. The local Windows x64 Gravitas
comparator matched all eight replay fixtures against the reviewed expectations
and across Release/ReleaseLean.

After the GridForge commit lands, update the Gravitas and Trailblazer develop
GridForge pins. Their current workflows use the pre-change GridForge revision
and Chronicler `7b90d5923d4b`. The measurements above use local Chronicler
develop. On the next DLL upgrade, switch both Unity blocker previews in
`Build/Base` to resident coverage, then sync and verify both adapter packages.
The current [migration guide](../../MIGRATION.md#named-registrations-on-develop)
identifies the two call sites. Package publication and Unity binaries follow
their own release cycle.

## Completion And Reopening

The supported overlays compose whole congruent rectangular cells. Distinct
priorities preserve the winner across load orders. Equal priorities retain the
lowest live slot, so replay that needs the same equal-priority winner must also
reproduce registration order and slot reuse. A host that replaces terrain
collision owns the collider change at its physics-step boundary. Independent
bodies continue to use resident partitions.

Reopen partial-cell composition when a real consumer can represent and verify
clipped geometry. Mutable priority, renaming, atomic replacement and a general
layer-mask API remain deferred. The bounded exceptional-grid contact cost
(GF-Benchmark-015) and certified mixed-topology witness cost (GF-Benchmark-016)
remain in the [benchmark tracker](../benchmark-signal-hardening-backlog.md).
