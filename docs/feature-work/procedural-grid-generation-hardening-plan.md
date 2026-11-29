# Procedural Grid Generation Hardening Plan

**Opened:** 2026-11-29

**Status:** Phase 1 verified on develop. Phase 2 starts with the work-count
contract for predictable exhaustion. Sparse registration, the planar hex
recipe, body clearance and the Trailblazer volume example remain open.

The [original generation plan](done/deterministic-procedural-grid-generation-plan.md)
records the accepted walker, the room comparison and the three-sector climb.
Its hashes, move counts and sparse-world route are the controls for this work.

## 1. Reduce scratch allocation for small rectangular regions

The [original allocation signal](benchmark-signal-hardening-backlog.md#gf-benchmark-014--rectangular-walker-scratch-allocation)
identified the visited set and final sort as the main cost of generating a
small floor. The prototype also raised the Lean lifecycle p95 from 211.5 to
217.4 µs, so adoption requires checking the complete host workload.

**Replay controls.** The [maintained cutoff tests](../../tests/GridForge.Tests/Generation/RectangularWalkerTests.cs)
start at the last address of 31×33, 32×32 and 25×41 regions, request both
exits and fill all but one cell. The baseline completed in 20,709, 20,627
and 16,900 moves respectively. Each test checks every cell against the saved
ordered floor hash at the exact limit and requires an empty floor one move
below it. The existing controls cover overlapping corridors, rejected moves,
caller ownership and a two-cell fill in an `int.MaxValue`-wide strip.
A warmed 32×32 east-exit walk stopped on move 82, one short of completion,
allocated 4,176 B on the original DLL. A regression checks that this call
now returns an empty floor with zero managed allocation.

**Implementation.** Select storage once, after domain, exit and corridor
validation. Up to 1,024 addresses use a cleared stack bitmap (128 bytes
maximum). Scanning set bits in `x * length + z` order emits the completed
floor directly. Larger regions keep the original `SwiftHashSet<VoxelIndex>`
and final sort. Both stores use the same connector and walk code. An earlier
implementation selected storage on each visit. One refinement still cost
1.7% at the median on a nearly full 1,025-cell Lean walk. Specializing the
shared traversal for each store removed that per-visit decision.

**Measured on the shared-exit pair.** Each baseline and production row
contains 388 individual pairs (four fresh processes, 96 warmups and 97
measured pairs per process). Runs alternated build family and implementation
order on Windows x64, i7-9700K, .NET 10.0.10 with tiering disabled. Each
sample generated two 32×32 floors of 96 cells, registered both sparse grids,
looked up all 192 cells, traced the seam, removed both grids and disposed
the world. A second pass used prebuilt floors. Times are p50 / nearest-rank
p95 in microseconds. Allocations are per pair.

| Operation | Release baseline → adopted | ReleaseLean baseline → adopted | Managed bytes, both families |
| --- | ---: | ---: | ---: |
| Generate | 18.1 / 24.1 → 5.4 / 7.5 | 18.1 / 31.3 → 5.6 / 7.4 | 11,472 → 3,120 |
| Full lifecycle | 162.5 / 318.6 → 146.6 / 318.6 | 162.7 / 365.5 → 149.2 / 341.9 | 112,008 → 103,656 |

All measured generation allocation went into the two caller-owned arrays.
The 1 ms generation and 5 ms lifecycle p95 budgets held in both families.
Background CPU load varied during the runs. The highest individual process
lifecycle p95 rose from 347.2 to 353.3 µs in Release and from 423.0 to
510.3 µs in Lean. The pooled generation gain repeated in both families.
The full-lifecycle results establish budget headroom on this host.

**Sparse controls.** A two-cell fill in an `int.MaxValue`×1 strip used
344 B with either implementation. On a 41×25 region, fixed-core runs
alternated both DLL load order and call order. Eight processes per family
each contributed 61 paired batches per target, with a same-binary control.
For 1,024 visited cells, median thread cycles per generation fell 2.1% in
Release and 1.9% in Lean. For 96 visited cells, cycles rose 0.8% and 1.6%
while paired wall times fell. The per-launch ratios overlapped the
same-binary control in both families, leaving a small cost at that fill
unresolved. Sparse allocation matched the baseline at both fills.

**Verification.** GridForge `5b260e94e8ad` plus this change used the local
develop sources of FixedMathSharp `8fdf889322f1`, SwiftCollections
`4d22e574c8de` and Chronicler `0281469ecc40`. The baseline GridForge DLL
identified `cb3422bed117` and its PDB matched the unmodified walker source
at `5b260e94e8ad`. Both families used identical sibling binaries on each
side of their comparison. The .NET 10 host replayed all six saved layouts
and matched the baseline for 5,120 inputs on each Release and ReleaseLean
net10.0 and netstandard2.1 payload. SHA-256 over status, steps, length and
ordered 32-bit XYZ coordinates was
`F04301C73568AEFA7EDCD2A6863AE7A208E287F210CB59F04C6635C10B3A224B`.
Both full net10.0 suites passed 1,422 tests and the strict GridForge coverage
gate (9,681 lines, 4,505 branches and 1,196 executable methods each).
DocFX built with warnings treated as errors.

## 2. Decide how to report predictable exhaustion

A 65,536×1 strip with an east exit, westernmost start and a full-strip target
requires 65,535 connector moves. At a limit of 65,534, v1 allocated
4,194,504 B before returning an empty floor. Its public `steps` result
counts attempted moves. [RectangularWalker.Generate](../../src/GridForge/Generation/RectangularWalker.cs)

After validation and the existing `ExitDoesNotFit` check, let `C` be the
total mandatory connector moves (count revisits), `U` their unique cells
including the start, and `T` the target. Compute `C + (T - U)` in 64-bit
arithmetic. A budget below this bound cannot finish. A sufficient budget
for the bound can still be exhausted by random proposals.

Keep v1's attempted-move contract as the default decision. If preflight
skips execution, specify a distinguishable outcome and truthful work count
before exposing it, or retain the current execution. Pin status precedence,
empty output and no publication. Test the long strip and the existing 1×32
overlap case where 23 unique cells require 35 connector moves. Compare exact
limits and one below, including the successful path's cost.

## 3. Profile sparse registration with canonical input

The walker hands `TryAddGrid` sorted, unique indices. The current
[registration path](../../src/GridForge/Grids/Managers/GridWorld.cs) validates
into a list, copies to an array, sorts and compacts. Measure preparation,
registration and full lifecycle separately with pregenerated input to isolate
this cost. Include small and large sorted arrays, sorted duplicates, reversed
arrays and arbitrary single-pass enumerables.

If the profile warrants a change, detect canonical order on the private data
being validated for publication. Preserve bounds checks, duplicate handling,
caller ownership, deterministic ordering and one-pass enumeration of the
caller input. Exercise empty arrays, a late invalid index, an enumeration
failure and caller mutation after registration. Verify world state and
notifications on failure. Keep the current path if the end-to-end benefit is
inconclusive or the general-input path regresses.

## 4. Prove a planar HexWalker and independently generated exits

Start with an axial Q×R domain on one layer. It has four boundary edges and
six possible planar move directions. Use the existing [hex direction offsets](../../src/GridForge/Spatial/HexDirectionUtility.cs)
and topology projection. Give the recipe its own identity and version. Pin
the signed sector keys, direction order, exact fill, canonical output and
work units. For uniform six-way selection, charge each 64-bit interior draw
to the budget, including a word below four that must be discarded before
taking modulo six. Test a rejected word at the budget boundary explicitly.

The feasibility probe used 33 seeds, adjacent 8×8 axial domains and 24 cells
per side. Both orientations reached all 48 cells through typed neighbors.
The two starts were placed at the same authored Q seam. The acceptance case
generates the two sides independently, each from its own interior. Key the
shared edge by its axis and the lower incident signed sector (Q,R). Use the
same tangent extent and compatible normalized hex lattice on each side.
Require matching openings, reciprocal neighbors and an interior-to-interior
route in pointy-top and flat-top grids, both load orders, negative addresses
and reload. Reject outward keys at signed limits and insufficient budgets
without publishing partial layouts. Record hashes, work and complete costs.

## 5. Guarantee body-sized openings and approaches

Start with the rectangular host fixture. In the room comparison the median
number of centers with a full 3×3 footprint rose from 8 to 24, yet none of
32 pairs connected their starts for that footprint. Treat the opening, both
approaches, bends and headroom as one requirement. Specify the fixed-point
radius, height, anchor and cell metrics as recipe inputs. Produce a
repeatable rule that derives the required physical addresses from those
inputs. Start with a host caller and decide which part merits a GridForge
API after exercising a second body size on the same geometry.
Count unique physical cells against the fill limit and charge all inspected
addresses, including overlaps and clipped visits, against the work limit.
Return empty output on an infeasible fill or exhausted budget. Test both
limits exactly and one below before registering the layout.

Use the [three-sector climb](done/deterministic-procedural-grid-generation-plan.md#generated-volume-handoff)
as the first acceptance fixture. Its radius-¾, height-1½ body crosses east,
ascends from Y=1 to Y=5, turns north and descends in 54 cardinal moves.
Prove the whole route in both directions with
[`TraceNavigationBodyInto`](../api/guides/Navigation-Body-Coverage.md).
Repeat after reordering registration and regenerating the middle sector.
Remove an off-center shaft cell with both endpoints present, narrow an
approach and exceed the headroom. Check which specific sweep fails in each
case. In a separate control, sever the sole passage and verify that the two
interiors are disconnected. Compare admitted cell count,
generation, registration and retained memory against the one-cell corridor.
Use the same physical criteria on hex prisms before advertising a hex
body-clearance guarantee.

## 6. Maintain the runnable volume example in Trailblazer

The archived climb has settings, counts and hashes. Its executable host
recipe currently lives in ignored artifacts. Deliver one tracked,
engine-neutral example and regression in the
[Trailblazer generated-grid navigation-map plan](https://github.com/mrdav30/Trailblazer/blob/develop/docs/feature-work/generated-grid-navigation-map-plan.md).
From a clean checkout, one documented command should generate the three
regions, verify the recorded cells, register them, publish a spatial map per
region, wait for materialization and guide a unit through the climb. Exercise
Gas/Fly and Liquid/Swim, A* and Flow, and stale-guide reacquisition after
unload and regeneration. Keep the recipe in one place so the example and
the regression exercise the same host code.

TRB-Issue-162 is the known blocker for sparse Flow in that consumer. GridForge
can verify physical clearance independently. Gravitas partition membership and
the separate parallel-ray defect GRV-Issue-160 are documented in the archived
handoff. Neither requires a generator-specific physics adapter.

## Verification and closeout

Use develop with `UseLocalLsfStack=true`, global
`DisableTransitiveProjectReferences=true` and serial sibling builds
(`BuildInParallel=false`, `-m:1`) for restore, build and test. The planning
baseline is GridForge `cb3422bed117`, FixedMathSharp `8fdf889322f1`,
SwiftCollections `4d22e574c8de`, Chronicler `0281469ecc40` and Trailblazer
`85c123a32212`. Record the actual revisions and loaded assemblies on each
implementation run.

For adopted runtime work, build netstandard2.1 and net10.0 in Release and
ReleaseLean, replay the fixtures on all four payloads and run the full net10.0
suites and strict line, branch and executable-method coverage gates. Use the
same hosts and inputs for performance comparisons, retain adverse samples,
and record adopt/defer decisions with each phase. Update the guides and
GF-Benchmark-014 at closeout. Coordinate the downstream CI pin after an
accepted provider change lands.
