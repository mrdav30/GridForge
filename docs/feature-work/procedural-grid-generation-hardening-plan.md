# Procedural Grid Generation Hardening Plan

**Opened:** 2026-11-29

**Status:** Planned on develop. Start with the rectangular walker's temporary
storage. Preserve v1 replay while evaluating the failure and registration
paths. Add a separately versioned planar hex recipe and prove that a generated
passage fits a specified body from one interior to the other. Trailblazer owns
the runnable volume navigation example.

The [original generation plan](done/deterministic-procedural-grid-generation-plan.md)
records the accepted walker, the room comparison and the three-sector climb.
Its hashes, move counts and sparse-world route are the controls for this work.

## 1. Reduce scratch allocation for small rectangular regions

The [scratch allocation signal](benchmark-signal-hardening-backlog.md#gf-benchmark-014--rectangular-walker-scratch-allocation)
compares v1 with a candidate that uses one bit per local address and emits set
bits in canonical X/Z order. On the seed-42 pair of 32×32 regions with 96
floor cells per side, the candidate used at most 128 stack bytes per region.

| Measured per pair | v1 | Bitmap candidate |
| --- | ---: | ---: |
| Generation allocation | 11,472 B | 3,120 B (the two output arrays) |
| Generation p95, Release / ReleaseLean | 23.4 / 23.2 µs | 6.9 / 8.0 µs |
| Full lifecycle p95, Release / ReleaseLean | 239.3 / 211.5 µs | 185.2 / 217.4 µs |

Keep a single implementation of the v1 stream, connector order, walk and
budget rules. Select the visit storage from the validated area and retain
sparse storage for large domains. Compare areas of 1,023, 1,024 and 1,025,
a tiny fill in a huge strip, near-full fills, repeated corridor visits and
exhaustion. Match statuses, steps, sorted caller-owned cells and saved hashes.

Repeat the matched pair runs through generation, registration, query and
teardown. Compare allocations and warmed p50/p95 in both families, including
the higher Lean lifecycle p95. Adopt the bitmap when the allocation and
generation gains repeat and the containing workload meets its agreed budget.
Record any repeatable tail tradeoff for a decision before adoption.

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
