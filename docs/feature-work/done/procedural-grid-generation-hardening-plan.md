# Procedural Grid Generation Hardening Plan

**Opened:** 2026-11-29

**Completed:** 2026-11-29 (GridForge). Phases 1–5 verified the rectangular and
hex walkers, sparse registration and body-sized passages. Phase 6 handed the
verified volume fixture to Trailblazer. Its runnable example, regression and
sparse navigation fix are pending in that repository.

The [original generation plan](deterministic-procedural-grid-generation-plan.md)
records the accepted walker, the room comparison and the three-sector climb. Its
hashes, move counts and sparse-world route are the controls for this work.

## 1. Reduce scratch allocation for small rectangular regions

The
[original allocation signal](../benchmark-signal-hardening-backlog.md#gf-benchmark-014--rectangular-walker-scratch-allocation)
identified the visited set and final sort as the main cost of generating a small
floor. The prototype also raised the Lean lifecycle p95 from 211.5 to 217.4 µs,
so adoption requires checking the complete host workload.

**Replay controls.** The
[maintained cutoff tests](../../../tests/GridForge.Tests/Generation/RectangularWalkerTests.cs)
start at the last address of 31×33, 32×32 and 25×41 regions, request both exits
and fill all but one cell. The baseline completed in 20,709, 20,627 and 16,900
moves respectively. Each test checks every cell against the saved ordered floor
hash at the exact limit and requires an empty floor one move below it. The
existing controls cover overlapping corridors, rejected moves, caller ownership
and a two-cell fill in an `int.MaxValue`-wide strip. A warmed 32×32 east-exit
walk stopped on move 82, one short of completion, allocated 4,176 B on the
original DLL. A regression checks that this call now returns an empty floor with
zero managed allocation.

**Implementation.** Select storage once, after domain, exit and corridor
validation. Up to 1,024 addresses use a cleared stack bitmap (128 bytes
maximum). Scanning set bits in `x * length + z` order emits the completed floor
directly. Larger regions keep the original `SwiftHashSet<VoxelIndex>` and final
sort. Both stores use the same connector and walk code. An earlier
implementation selected storage on each visit. One refinement still cost 1.7% at
the median on a nearly full 1,025-cell Lean walk. Specializing the shared
traversal for each store removed that per-visit decision.

**Measured on the shared-exit pair.** Each baseline and production row contains
388 individual pairs (four fresh processes, 96 warmups and 97 measured pairs per
process). Runs alternated build family and implementation order on Windows x64,
i7-9700K, .NET 10.0.10 with tiering disabled. Each sample generated two 32×32
floors of 96 cells, registered both sparse grids, looked up all 192 cells,
traced the seam, removed both grids and disposed the world. A second pass used
prebuilt floors. Times are p50 / nearest-rank p95 in microseconds. Allocations
are per pair.

| Operation      |    Release baseline → adopted | ReleaseLean baseline → adopted | Managed bytes, both families |
| -------------- | ----------------------------: | -----------------------------: | ---------------------------: |
| Generate       |       18.1 / 24.1 → 5.4 / 7.5 |        18.1 / 31.3 → 5.6 / 7.4 |               11,472 → 3,120 |
| Full lifecycle | 162.5 / 318.6 → 146.6 / 318.6 |  162.7 / 365.5 → 149.2 / 341.9 |            112,008 → 103,656 |

All measured generation allocation went into the two caller-owned arrays. The 1
ms generation and 5 ms lifecycle p95 budgets held in both families. Background
CPU load varied during the runs. The highest individual process lifecycle p95
rose from 347.2 to 353.3 µs in Release and from 423.0 to 510.3 µs in Lean. The
pooled generation gain repeated in both families. The full-lifecycle results
establish budget headroom on this host.

**Sparse controls.** A two-cell fill in an `int.MaxValue`×1 strip used 344 B
with either implementation. On a 41×25 region, fixed-core runs alternated both
DLL load order and call order. Eight processes per family each contributed 61
paired batches per target, with a same-binary control. For 1,024 visited cells,
median thread cycles per generation fell 2.1% in Release and 1.9% in Lean. For
96 visited cells, cycles rose 0.8% and 1.6% while paired wall times fell. The
per-launch ratios overlapped the same-binary control in both families, leaving a
small cost at that fill unresolved. Sparse allocation matched the baseline at
both fills.

**Verification.** GridForge `5b260e94e8ad` plus this change used the local
develop sources of FixedMathSharp `8fdf889322f1`, SwiftCollections
`4d22e574c8de` and Chronicler `0281469ecc40`. The baseline GridForge DLL
identified `cb3422bed117` and its PDB matched the unmodified walker source at
`5b260e94e8ad`. Both families used identical sibling binaries on each side of
their comparison. The .NET 10 host replayed all six saved layouts and matched
the baseline for 5,120 inputs on each Release and ReleaseLean net10.0 and
netstandard2.1 payload. SHA-256 over status, steps, length and ordered 32-bit
XYZ coordinates was
`F04301C73568AEFA7EDCD2A6863AE7A208E287F210CB59F04C6635C10B3A224B`. Both full
net10.0 suites passed 1,422 tests and the strict GridForge coverage gate (9,681
lines, 4,505 branches and 1,196 executable methods each). DocFX built with
warnings treated as errors.

## 2. Decide how to report predictable exhaustion

**Decision.** Keep v1's public `steps` contract. An exhausted request makes
exactly `maxSteps` attempts, returns `WorkLimitReached` and supplies an empty
floor. On large domains the walker can prove some failures before allocating the
visited set. It then runs the same connectors and random walk without recording
visits. Callers keep the same entry point, recipe version and publication rule.
[RectangularWalker.Generate](../../../src/GridForge/Generation/RectangularWalker.cs)

Invalid settings and corridors whose unique cells exceed the target still take
precedence and cost zero moves. For a valid sparse request, let `C` be the total
connector moves including revisits, `U` their unique cells including the start,
and `T` the target. The minimum is `C + (T - U)`, computed in 64-bit arithmetic.
Only a **strictly smaller** budget selects unrecorded visits. At equality,
generation can succeed or run out of moves on revisits and boundary rejections.
The small-domain bitmap already uses zero managed scratch on failure and
bypasses this check.

**Regression evidence.** On the original DLL the warmed allocation assertions
failed at 4,194,504 B for the one-short 65,536×1 east corridor, 65,664 B for the
overlapping exits on a 1×1,025 strip, and 288 B for a one-move request whose
minimum was 3,107,250,305. All three now use zero managed bytes. The long
corridor completes at exactly 65,535 attempts. In the overlapping fixture, 1,369
moves carve 770 unique cells. Raising the target to 772 requires at least two
more moves. A budget of 1,370 selects unrecorded visits, while 1,371 admits the
walk and still exhausts for seed 42. The 1×32 control continues to require 35
moves for 23 cells. The world fixture checks that an exhausted generation leaves
the resident neighbor alone.
[Walker tests](../../../tests/GridForge.Tests/Generation/RectangularWalkerTests.cs)
and
[publication fixture](../../../tests/GridForge.Tests/Generation/RectangularWalkerWorldTests.cs).

**Measured costs.** Windows x64, i7-9700K, .NET 10.0.10, tiering disabled. Four
processes per implementation and family ran nine warmups and 31 measurements
each, alternating implementations and families. The three large cases below used
individual calls. The 96-cell control used batches of 128. Times are
nearest-rank p95 per generation in microseconds.

| Seed 42, sector 0                                                  | Release baseline → adopted | ReleaseLean baseline → adopted | Managed bytes per call |
| ------------------------------------------------------------------ | -------------------------: | -----------------------------: | ---------------------: |
| 65,536×1 east corridor, one move short                             |               3,042 → 73.0 |                   3,075 → 73.5 |          4,194,504 → 0 |
| Same corridor, exact budget                                        |              9,051 → 8,812 |                  9,221 → 8,768 |         5,243,104 both |
| 256×256, start (128,0,128), no exits, full target, 65,534 attempts |                4,141 → 520 |                    4,148 → 571 |          1,048,752 → 0 |
| 41×25, start (20,0,12), east exit, target 96, budget 4,096         |                6.09 → 8.35 |                    5.36 → 5.81 |             5,736 both |

The viable 96-cell sparse control kept a median near 4.95 µs in both families. A
fixed-core comparison alternated call and DLL load order and included a
same-binary control. Across four launches of 41 paired batches, median cycles
rose 0.60% in Release and 0.33% in Lean, with individual launches on both sides
of parity. The higher standalone p95 leaves the size of any success-path cost
unresolved. For the phase 1 shared-exit lifecycle, 388 warmed pairs per row gave
p95 of 180.2 → 173.3 µs in Release and 174.8 → 176.0 µs in Lean, at 103,656 B
per pair throughout.

**Verification.** GridForge `7075cfa0d28d` plus this change used FixedMathSharp
`8fdf889322f1`, SwiftCollections `4d22e574c8de` and Chronicler `0281469ecc40` on
develop. The saved baseline DLLs carried the prior build identity
`5b260e94e8ad`. Their PDBs matched the walker source at `7075cfa0d28d`. Each
candidate loaded the same sibling binaries as its control. All four
Release/ReleaseLean and net10.0/netstandard2.1 payloads matched the six saved
layouts, phase 1's 5,120-case digest and the seven phase 2 controls on the .NET
10 host. Both net10.0 suites passed 1,429 tests and strict GridForge coverage
(9,692 lines, 4,507 branches and 1,199 executable methods per family). DocFX
built with warnings treated as errors.

## 3. Profile sparse registration with canonical input

The walker hands `TryAddGrid` sorted, unique indices. At `1578aafeefa6`
[registration](../../../src/GridForge/Grids/Managers/GridWorld.cs) validated
every sequence into a `SwiftList`, copied it into a new array, sorted it and
compacted duplicates. For 96 cells this allocated 3,704 B during preparation.
For 2,048 cells it allocated 65,656 B.

**Controls.** Generate one 96-cell floor in a 32×32 region and one 2,048-cell
floor in a 64×64 region (seed 42, X sector 100,000,000, central start, east
exit, budget 500,000). Register the pregenerated cells in canonical order, with
every cell duplicated, reversed, shuffled and through a single-pass enumerable.
Time preparation, public registration and the phase 1 shared pair lifecycle
separately. Check every materialized coordinate on all four local LSF payloads.

**Compatibility controls.** Strictly increasing X/Y/Z order proves both ordering
and uniqueness. Equal coordinates can carry different `VoxelIndex.IsAllocated`
values. The existing sort is unstable, so even already sorted duplicates take
the same sort and compaction path to retain the original representative on each
runtime. A maintained test exercises this distinction with 32 entries. Further
checks cover empty arrays, array mutation after registration, one-pass
enumeration, early termination on an invalid index, and an exception after a
valid prefix. Failure leaves the resident grid, world version, change sequence
and notifications intact. All 29 focused sparse tests passed against the
baseline and candidate.
[Sparse registration tests](../../../tests/GridForge.Tests/Grids/SparseVoxelGrid.Tests.cs)

**Implementation.** The array path reads each caller element into a local value,
validates it, and writes that value into an exact-size private array. It stops
reading at the first invalid index. Registration checks the private array for
strict order before deciding whether to sort and compact it. Other enumerables
retain the existing validation, collection and sort. Bulk-copying before
validation was rejected: a bad first index in a 65,536-element array took about
165–175 µs to reject in that prototype, up from about 4–5 µs. Applying the order
check to general enumerables also added preparation cost on shuffled single-pass
input.

**Canonical floors.** On Windows x64 (.NET 10.0.10, i7-9700K, tiering disabled),
separate processes timed preparation, public registration and the complete
generated pair. Four fresh processes per family and build contributed 124
preparation samples, 252 standalone registrations and 388 pair lifecycles per
row. Preparation used a delegate bound once to the production method.
Registration timing began with an existing world and a pregenerated floor and
ended when `TryAddGrid` returned. Removal happened outside that timer. Times are
p50 / nearest-rank p95 in microseconds.

| Operation                                                       |      Release baseline → adopted |  ReleaseLean baseline → adopted |     Managed bytes |
| --------------------------------------------------------------- | ------------------------------: | ------------------------------: | ----------------: |
| Prepare 96 cells                                                |       2.18 / 3.95 → 0.96 / 1.22 |       2.21 / 3.72 → 1.01 / 1.34 |     3,704 → 1,560 |
| Register 96 cells                                               |     45.35 / 53.3 → 42.70 / 48.0 |     45.20 / 52.4 → 42.45 / 50.6 |   27,496 → 25,352 |
| Prepare 2,048 cells                                             |    63.11 / 77.30 → 9.78 / 10.18 |   63.38 / 84.20 → 10.19 / 12.25 |   65,656 → 32,792 |
| Register 2,048 cells                                            |   1,343 / 2,363 → 1,293 / 2,341 |   1,336 / 2,302 → 1,271 / 2,309 | 856,104 → 823,240 |
| Generate, register, query and unload the two shared-exit floors | 141.05 / 171.7 → 137.30 / 177.9 | 141.50 / 174.7 → 136.60 / 179.5 |  103,656 → 99,368 |

**Adoption decision.** The first shared-pair series showed a higher p95 in both
families. Reversing process order for another 388 pairs gave p95s of 173.1 →
171.1 µs in Release and 172.3 → 172.1 µs in Lean. A third series ran the
generated pair alone, removing the pregenerated control that had followed each
sample. In four fresh processes per row, each with 96 warmups and 389 measured
pairs, p50 / p95 was 140.0 / 175.1 → 136.2 / 169.8 µs in Release and 140.9 /
176.5 → 134.8 / 167.5 µs in Lean. Fixed-core paired comparisons also reduced
median cycles for the complete host by 3.0% and 3.2% respectively. Adopt the
array shortcut for the repeatable allocation and registration gains. The
end-to-end p95 varied by series.

**General inputs.** Reversed and shuffled arrays saved the same snapshot
allocation as the canonical array while still sorting. For 96 shuffled cells the
registration median improved slightly, while p95 rose from 41.8 to 47.1 µs in
Release and from 40.6 to 48.6 µs in Lean. Running that shape alone for 1,556
registrations per row gave p95s of 50.4 → 50.5 µs and 51.2 → 48.9 µs
respectively. For 2,048 unique cells supplied twice in sorted order, public
registration used 954,432 → 888,800 B. Median registration took 1,440 → 1,429 µs
in Release and 1,430 → 1,414 µs in Lean. A shuffled single-pass enumerable
retained its 5,720 B / 98,488 B preparation allocation at 96 / 2,048 cells. Its
standalone preparation medians rose about 2–3%. In fixed-core comparisons,
paired cycle ratios for both preparation and public registration overlapped the
variation between identical baseline binaries. On a 65,536-entry array,
rejecting a bad first element took about 4 µs at the median in all runs.
Rejecting a bad final element fell from 399–419 µs to 125–130 µs.

**Verification.** GridForge `1578aafeefa6` plus this change used develop
revisions FixedMathSharp `8fdf889322f1`, SwiftCollections `4d22e574c8de` and
Chronicler `0281469ecc40`. The baseline DLLs carried build identity
`7075cfa0d28d` and their PDBs matched `GridWorld.cs` at `1578aafeefa6`. All four
Release/ReleaseLean and net10.0/netstandard2.1 payloads reproduced the six saved
layouts, the 5,120-case walker digest and the ten registration fixtures on a
.NET 10 host. Both net10.0 suites passed 1,437 tests and strict GridForge
coverage (9,709 lines, 4,517 branches and 1,201 executable methods per family).
DocFX built with warnings treated as errors.

## 4. Prove a planar HexWalker and independently generated exits

**Decision.** Adopt
[HexWalker v1](../../../src/GridForge/Generation/HexWalker.cs) for bounded axial
Q×R regions on layer zero. A generated address is `VoxelIndex(q, 0, r)`.
Pointy-top and flat-top grids project the same floor through their existing hex
topology. The host selects the required edges and registers completed floors on
a common normalized lattice.

**Replay protocol.** Treat each signed 64-bit sector coordinate as its unchecked
unsigned bit pattern. The first word from
`DeterministicRandom.FromWorldFeature(worldSeed, sectorQBits, sectorRBits)` is
the address seed. Use `FromWorldFeature(addressSeed, feature)` with feature 3
for the interior, 4 for a Q boundary and 5 for an R boundary. Both sides derive
the edge seed at the lower incident sector. Its first feature word modulo the
tangent extent gives the opening's local R for a Q edge or local Q for an R
edge. Both hosts need the same tangent origin and extent. The depths
perpendicular to the seam can differ.

Carve connectors in Q−, Q+, R−, R+ order. Each starts at the interior start,
moves along R, then along Q. The union counts toward the fill and every
traversed edge costs one move, including retraced segments. Resume at the start
for the random walk. One 64-bit word spends one attempt. A word below four
leaves the walker in place. For other words, remainders 0–5 select (ΔQ, ΔR) in
order (1,0), (1,−1), (0,−1), (−1,0), (−1,1), (0,1). Revisits and out-of-bounds
proposals also spend an attempt. Completion returns exactly the requested number
of distinct cells in Q, then R order. Invalid input (including an
unrepresentable outward neighbor) and oversized corridors return empty at zero
work. Exhaustion returns empty at the exact budget. The
[recipe tests](../../../tests/GridForge.Tests/Generation/HexWalkerTests.cs) pin
the rejected-word boundary, coincident corner exits, signed limits, caller-owned
arrays and the scratch-free predictable failure on a huge strip.

**Shared-edge fixture.** Seed 42, 24 cells per region, unit radius and layer
height. The lower sector at (−17,−9) uses a 7×9 domain and starts at (2,4). Its
neighbor starts at (3,3) on a 5×9 Q neighbor or a 7×5 R neighbor. The hashes
encode each ordered cell as three little-endian signed 32-bit integers (Q, 0,
R), with no count prefix.

| Edge | Sector (Q,R) | Local opening (Q,R) | Moves | Floor SHA-256                                                      |
| ---- | ------------ | ------------------- | ----: | ------------------------------------------------------------------ |
| Q+   | (−17,−9)     | (6,2)               |    58 | `CE5F0481423216B243652D944B443171CA941A8922A98EA2F873E0E4C26CB0DF` |
| Q−   | (−16,−9)     | (0,2)               |    84 | `3AEBA31BF75EF014E63ABDDFF1F2B25E4F9DD761F04016A2BF057EDF96FD4E2C` |
| R+   | (−17,−9)     | (1,8)               |    70 | `527DCB8583586FA3C6843BA3016DDB349E0F2A3AB1223664F4B6C370AF39EDAF` |
| R−   | (−17,−8)     | (1,0)               |    90 | `E03CF856A8894E12A866062D474EA43E0B02CFCBBD98A35B367BF3906808780E` |

The
[world tests](../../../tests/GridForge.Tests/Generation/HexWalkerWorldTests.cs)
check both orientations and registration orders. Each opening resolves its
neighbor reciprocally and all 48 cells are reachable from the lower interior.
After unloading the neighbor, regeneration one move short leaves only the lower
grid resident. An exact-budget reload restores the ordered floor and the route,
and the old voxel handle fails lookup. A separate 8×8-pair replay used interior
starts (3,4) and (4,3), seeds 0–31 plus 42, both seam axes, both orientations
and both load orders. All 264 worlds per payload completed the interior route
before and after reloading the second region.

**Cross-payload replay.** A .NET 10 host loaded each of the Release and
ReleaseLean net10.0 and netstandard2.1 payloads. Each agreed with an independent
generator that materialized corridor cells in a set and sorted the output.
Reproduce the 7,168 cases with these nested loops, outermost first, in the
stated order.

1. Use seeds 0–3. Even seeds use sector (−1,3), odd seeds (1,−3).
2. Visit domains 1×1, 1×19, 23×1, 7×9, 31×33, 32×32 and 41×25. Start at
   (width/2, length/2) with integer division.
3. For each exit mask 0–15 (Q−=1, Q+=2, R−=4, R+=8), visit targets 1, 6, 24
   and 96. For each target, visit budgets 0, 3, 35 and 1,024.
4. Append status (invalid=0, complete=1, exit does not fit=2, exhausted=3),
   attempted moves, output length and each ordered (Q,0,R), all as signed
   little-endian 32-bit integers. SHA-256 of the concatenation was
   `BA634EC8927FFB823A50B61806FA89CF6F01394F6A669813A35E8FA516E2A8AC`.

The six historical rectangular layouts and the 5,120-case Phase 1 digest also
matched the pre-hex baseline on all four payloads. To run the maintained hex
recipe and world fixtures from the repository root with develop siblings, use
either `Release` or `ReleaseLean`.

```powershell
dotnet test tests/GridForge.Tests/GridForge.Tests.csproj -c Release -p:UseLocalLsfStack=true -p:DisableTransitiveProjectReferences=true -p:BuildInParallel=false -m:1 --filter "FullyQualifiedName~HexWalker"
```

**Cost of the shared-edge fixture.** On Windows x64 (.NET 10, tiering disabled),
four fresh processes per family each warmed up 64 pairs and timed 97 more per
orientation, seam and shape. Each of the 388 samples generates both floors,
creates a world, registers both grids, looks up every cell, follows the seam in
both directions and walks the interior route, then removes both grids and
disposes the world. Timing uses a budget of 4,096. The table gives nearest-rank
p95 in microseconds and managed bytes per complete pair. Reload is covered
separately by the replay.

| Orientation | Seam | Full p95 Release | Full p95 Lean | Managed bytes |
| ----------- | ---- | ---------------: | ------------: | ------------: |
| Pointy      | Q    |             52.3 |          56.8 |        38,232 |
| Pointy      | R    |             49.6 |          40.0 |        37,656 |
| Flat        | Q    |            103.2 |          56.6 |        37,656 |
| Flat        | R    |             44.2 |          60.5 |        38,232 |

Generating both 24-cell floors took 1.0–1.2 µs at the median and allocated 816 B
for the two arrays. World creation and registration dominated at 19.1–20.5 µs
and 34,560–35,072 B. Lookup and traversal allocated zero managed bytes. At 96
cells per floor, a pair of 32×32 regions used 3,120 B and took 6.0–6.5 µs at
generation p95. A 41×25 pair used the sparse set, allocated 11,472 B and took
20.9–31.2 µs at generation p95. These are warmed local-host measurements.

**Rectangular compatibility and tradeoff.** An early shared traversal seeded the
random stream before checking the corridor. The adopted traversal defers that
stream until the first interior attempt. Both recipes check oversized corridors
and empty budgets before preparing visit storage. Fixed-core paired controls put
an oversized rectangular east corridor at about 23 ns versus 24 ns on the
baseline, and a viable east request with zero budget at 23–24 ns versus 45 ns.
Singleton success cost about 2.5 ns more. On the existing 32×32 shared-exit
pair, generation p95 moved from 6.9 to 7.0 µs in Release and 7.2 to 7.1 µs in
Lean. Full lifecycle p95 rose from 284.4 to 291.0 µs and from 275.0 to 286.5 µs
respectively. Both medians were within 1 µs of baseline and allocation stayed at
99,368 B per pair.

**Verification.** GridForge `9f70444b3557` plus this change used local develop
revisions FixedMathSharp `8fdf889322f1`, SwiftCollections `4d22e574c8de` and
Chronicler `0281469ecc40`. The four baseline DLLs identified `1578aafeefa6` and
their PDB source checksums matched GridForge at `9f70444b3557`. The net10.0
Release and ReleaseLean suites each passed 1,481 tests with full GridForge
coverage of 9,783 lines, 4,567 branches and 1,215 executable methods. DocFX
built with warnings treated as errors, and the hex guide example compiled and
ran against the local Release DLLs.

## 5. Guarantee body-sized openings and approaches

**Decision.** Keep the passage recipe and allowed postures in the host.
GridForge already exposes the two operations the host needs: register the sorted
physical addresses and certify each body sweep across the resulting world. The
host chooses whether a route must work standing, may require a crouch, or needs
space to change shape in motion. See the
[generation rule](../../site/guides/Sparse-Grid-Storage.md#size-a-generated-passage-for-its-occupants)
and
[posture checks](../../site/guides/Navigation-Body-Coverage.md#crouching-rolling-and-changing-size).

**Reproduce the rectangular fixture.** Use the seed, sectors, face order,
24-cell floor repeated over three layers, and 54 cardinal moves from the
[three-sector climb](deterministic-procedural-grid-generation-plan.md#reproduce-the-physical-fixture).
The three sparse 16×7×16 regions use unit prisms. At each waypoint, take X and Z
bounds of ±radius and Y bounds from the specified foot offset to that offset
plus height. For bounds `(lo, hi)` relative to the waypoint center and cell
pitch `p`, visit each integer offset `d` satisfying `2lo − p < 2dp < 2hi + p`.
Both inequalities are strict. Use exact signed arithmetic on the fixed-point raw
values. This derives a conservative box on the tested center-aligned rectangular
lattice. The physical prisms reserved at consecutive waypoints cover the
intervening unit cardinal step.

Visit offsets in ascending Z, Y, X order. Charge the walker attempts, each
base-floor extrusion and each candidate inspection, including duplicates and
out-of-region visits. Only a new in-bounds address consumes fill. Emit the
sorted union on success. All 12 sector/profile combinations succeeded at the
exact work and fill limits. Reducing either limit by one returned empty output
before registration.

| Profile                    | Radius | Height | Foot Y relative to waypoint | Cells by sector, in route order | Total work |
| -------------------------- | -----: | -----: | --------------------------: | ------------------------------- | ---------: |
| One-cell corridor control  |      ¼ |      ½ |                          −¼ | 77 / 97 / 88                    |        417 |
| Standing                   |      ¾ |     1½ |                          −¾ | 123 / 303 / 231                 |      1,873 |
| Crouched                   |      ¾ |      ¾ |                          −¾ | 106 / 234 / 186                 |      1,369 |
| Rolled, enclosing cylinder |      ⅜ |      ¾ |                          −¾ | 82 / 119 / 101                  |        473 |

All three standing layouts reproduced the archived hashes. For a checksum over
all twelve layouts, hash each sorted array as XYZ byte triples, then hash the
concatenated binary SHA-256 digests in sector order, visiting the profiles in
table order within each sector. The result is
`efdb0f16721c80b4727438b3406f8e47bc7f8513e1bba2db3d25ecc19992f7eb`. Every
profile passed the climb in both directions and load orders, before and after
middle-sector regeneration. The old handle failed lookup.

| Change to the generated world                                 | Observed physical result                                                                                      |
| ------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------- |
| Remove middle-sector local (9,3,8) beside the shaft           | Standing sweep (24,2,8) → (24,3,8) fails with both endpoints present. Restoring the cell restores the sweep.  |
| Remove the three side cells at middle local X=14, Z=14, Y=4–6 | Standing fails on the approach (29,5,13) → (29,5,14). The rolled envelope fits.                               |
| Use crouched headroom across the northern seam                | At foot Y=4¼, height 1¼ just fits under Y=5½. One raw unit taller requires the absent middle local (13,6,15). |
| Remove all nine middle-sector cells on the northern face      | A six-neighbor search disconnects the two interiors while both remain present.                                |

**Body-size ranges.** In the
[maintained low-passage regression](../../../tests/GridForge.Tests/Utility/GridNavigationBodyTraceTests.cs),
a cylinder can stand in either end room and travel crouched in both directions.
At the same foot position the tunnel admits radius 5/16 and height ¾
simultaneously. Increasing either by one fixed-point raw unit names a different
missing cell. In the entry bay both a standing cylinder (radius ¼, height 1½)
and a half-height ball's envelope (radius ⅜, height ¾) fit. At 5/8 of a
simultaneous linear resize, radius 21/64 and height 33/32 reach a missing upper
flank. Lowering at the narrow radius before widening at the low height fits
throughout. A host can certify an interval of nested shapes with its largest
envelope on a common foot path. For other changes, the swept shape depends on
the sequence, pivot and path.

![Cylinder radius versus height at the entry bay. Lowering before widening stays in the clear region. A simultaneous linear resize enters the missing upper flank.](../figures/fixed-foot-posture-clearance.png)

**Hex control.** Two aligned 8×5×8 sparse regions used unit hex radius and layer
height. An eight-step route crossed a Q or R seam, turned and changed elevation.
At each waypoint the host reserved its column and six neighbors on three layers,
yielding 85 distinct cells. Both centered heights (1½ and ¾) at radius ¾ passed
both directions, orientations, load orders and reloads. Removing one side prism
reached only during movement broke the seam sweep in both directions even though
both stationary poses still fit. Removing an upper cell blocked standing and
allowed the shorter approach. This establishes clearance on the authored route.
A hex walker floor still needs a host rule for its body, lattice and route.

**Cost of the three resident sectors.** Four processes per Release family on
Windows x64 (i7-9700K, .NET 10.0.10, tiering disabled) warmed up each profile 64
times and collected 97 interleaved samples per profile per process. Times are
p95 in microseconds over 388 samples. Registration includes world creation and
all three grids. Retention is incremental live managed memory per world, from
batches of 16, 32 and 48 resident worlds after full GC, with caller-owned arrays
shared across worlds.

| Layout            | Cells | Generation µs, Release / Lean | Registration µs, Release / Lean | Retained KiB per world |
| ----------------- | ----: | ----------------------------: | ------------------------------: | ---------------------: |
| One-cell corridor |   262 |                     8.2 / 9.1 |                   256.3 / 269.7 |                  158.6 |
| Standing          |   657 |                   19.2 / 19.8 |                   582.3 / 701.9 |                  344.0 |
| Crouched          |   526 |                   15.7 / 15.5 |                   453.8 / 485.9 |                  265.4 |
| Rolled            |   302 |                     9.3 / 9.7 |                   259.9 / 278.2 |                  167.3 |

These are separately generated layouts. Changing an agent's posture in the
standing world leaves all 657 cells resident.

**Verification.** Local develop sources were GridForge `8a5a1fbd0fbe`,
FixedMathSharp `8fdf889322f1`, SwiftCollections `4d22e574c8de` and Chronicler
`0281469ecc40`. All four Release/ReleaseLean, net10.0 and netstandard2.1
payloads replayed the same 12 layouts, 1,728 rectangular and 512 hex directed
sweeps per payload, and the negative controls on a .NET 10 host. The net10.0
suites passed 1,482 tests per family with full GridForge coverage of 9,783
lines, 4,567 branches and 1,215 executable methods. DocFX built with warnings
treated as errors. To run the maintained posture case, use the Phase 4
local-stack test command with `--filter FullyQualifiedName~LowPassage`.

## 6. Handoff to Trailblazer

The
[Trailblazer generated-grid navigation-map plan](https://github.com/mrdav30/Trailblazer/blob/develop/docs/feature-work/generated-grid-navigation-map-plan.md)
owns the runnable example and regression. Use one host recipe for both. A clean
checkout can reconstruct the fixture from the
[sector keys and physical recipe](deterministic-procedural-grid-generation-plan.md#reproduce-the-physical-fixture)
and the
[body and budget rules](#5-guarantee-body-sized-openings-and-approaches).

**Starting fixture.** Place the three unit-cell grids at local XZ origins (0,0),
(16,0) and (16,16), with centers at Y=0 through Y=6. The standing layout has
123, 303 and 231 physical cells respectively. The reference route crosses the X
seam from (15,1,10) to (16,1,10), climbs to Y=5, crosses the Z seam from
(29,5,15) to (29,5,16), and descends. Both endpoint centers are at Y=1. For the
radius-¾, height-1½ body, the start and goal feet are (8,¼,8) and (24,¼,24).
GridForge verified 54 cardinal moves each way. Trailblazer should verify
accepted motion, both seam crossings and the climb for each algorithm, allowing
each guide to select a legal route.

**First downstream check.** Regress
[TRB-Issue-162](https://github.com/mrdav30/Trailblazer/blob/develop/docs/feature-work/issue-tracker.md#trb-issue-162---an-absent-sparse-coverage-cell-makes-volume-search-report-stale)
through public guide acquisition. On the settled 27-cell smoke fixture A*
succeeded and Flow returned `Stale`. On the separate nine-cell minimal
reproducer both searches returned `Stale`. The consumer needs to distinguish a
current missing cell from a stale grid generation and retain the dependency when
the missing cell later appears.

**Consumer acceptance.** Publish one materialized spatial map per registered
sector and drive the Navigator on the all-Gas/Fly and all-Liquid/Swim variants.
Cover A* and Flow in both directions, reversed registration order, and fresh
acquisition after middle-sector unload and regeneration. For a low passage,
check the body at its accepted foot during profile replacement between frames.
Then check the newly centered volume anchors and the sweeps between them. The
passing fixed-foot crouch trace in Phase 5 and the shorter profile's navigation
anchors use different foot elevations.

**Source handoff.** On local `develop`, GridForge `5fb33a124e31` and Trailblazer
`85c123a32212` resolved the sibling projects in Release and ReleaseLean with
`UseLocalLsfStack=true`, global `DisableTransitiveProjectReferences=true`,
`BuildInParallel=false` and `-m:1`. The shared sources were FixedMathSharp
`8fdf889322f1`, SwiftCollections `4d22e574c8de` and Chronicler `0281469ecc40`.
Record the revisions used by the runnable example and update the Trailblazer
develop CI GridForge pin after the required provider commit is available
upstream.
