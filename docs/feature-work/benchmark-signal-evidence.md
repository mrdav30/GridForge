# Resolved Benchmark Evidence

Detailed workloads, commands and results for the
[benchmark backlog](benchmark-signal-hardening-backlog.md).

### GF-Benchmark-018 — Registration-Aware Spatial Queries

[Trailblazer's original control](https://github.com/mrdav30/Trailblazer/blob/a15675ef5da6d0467a4d202c079e7912f8851854/docs/feature-work/2026-12-22-movement-groups-and-local-steering-plan.md#g3-follow-up-on-a-quiet-machine)
at GridForge `4173835` and Trailblazer `98c111c4` made about 1,600
ticket checks in 896 scans of 64 ungrouped actors. Omitting those
checks on known-live registrations saved 3.09% of frame cycles.
The check still matters if a host replaces a ticket at the same address.

Repeat the [64 and 128 walker trips](https://github.com/mrdav30/Trailblazer/blob/develop/docs/feature-work/done/benchmark-signal-evidence.md#trb-benchmark-079---registration-aware-neighbor-discovery)
on GridForge `f5d025eb`, Trailblazer `7163efb1` and their coordinated
changes. Compare Windows x64 .NET 10 Release builds. A reference,
world address, ticket and squared distance occupy 72 B per hit. The
full prototype visited occupied slots by index to recover the ticket.
It saved 8–13% spatial and 3–4% top-down cycles in screening.

For identification, a caller with a ticket only needs to match
the process-unique generation. The 24 B result keeps the existing
slot enumerator. At 128 entries, its array payload is 3 KiB versus
1 KiB for references alone or 9 KiB with addresses and tickets.
Growing each pool from empty through the two crowd sizes allocated
3,968 B more than references, down from 15,872 B extra for full
identities. Warm allocations matched.

A shared result writer added 2–4% in the existing occupant-only 2D
scan. Keep that loop intact and share cell selection. One separate
resident hit loop handles either distance metric. Replay
`ScanRadiusMemoryBenchmarks.ScanRadiusInto2D_WarmScratch` in a
disposable Release host with 8,192 occupants per layer. Take 512
calls per sample, discard two of 12 and reverse launch order.
The paired medians with tiering off were 871.0 → 871.7 million
cycles (+0.09%, within noise), with matching counts and 0 B allocated.
Tiered timings varied more. The two paired runs favored the candidate.

The compact result saved 11–14% spatial and 3–4% top-down across
grouped A* and Flow trips with tiering off. Reopen for a consumer
that needs addresses without owning tickets, or if repeating an
occupant-only control shows a sustained increase.

### GF-Benchmark-019 — Resident bounds coverage

**Closed locally 2026-12-26.** In Gravitas `GRV-Benchmark-059`, the
1,024-shot spatial volley refreshed 1,568 colliders per physics step.
Bounds coverage spent time deduplicating physical voxels even though
each candidate grid contributes one range. Dense and sparse ranges
enumerate each cell once. Distinct resident layers keep their own voxel
identities. Retain duplicate checks for paths that can overlap, including
sampled lines. A one-slot world also uses the existing direct intersection
test with the same candidate limit.

**Isolation.** Windows x64 Release, .NET 10.0.16, tiering off, CPU 4.
Against GridForge `5666c1e`, a disposable driver captured all 1,024
projectile bounds after each of ticks 27–30 in Gravitas `b1ed9367`
(`volley-3d 1024 sync continuous`). Replay those 4,096 bounds eight times
per sample through `GridTracer.Resident.GetCoveredVoxelsInto` with
`Fixed64.Half` padding, one reusable list and scratch. Four rotated
processes per variant, two warmups and seven measured samples per process.
Medians of process medians follow. Each sample returned 522,240 voxels
and allocated zero bytes after warmup.

| Variant | Time (ms) | Million thread cycles |
| --- | ---: | ---: |
| HEAD | 21.32 | 75.36 |
| Direct single-slot test only | 19.46 | 69.60 |
| Skip redundant range hashing only | 13.16 | 47.06 |
| Both | 11.99 | 42.57 |

Four alternating pairs on the final code confirmed 21.68 → 12.31 ms
and 76.81 → 43.13 million cycles. Reopen on a repeated regression in
small single-grid or tiled bounds, changed identity/order or warm allocation.

**Regression benchmark.** Use the same benchmark source on both builds.
The small row alternates 12- and 18-voxel results on one dense grid,
checking 15,360 results per batch before timing. Include the existing
tiled and large-domain rows as controls. The small row alone averaged
684.2 → 379.9 µs with no measured allocation. In the three-row run it
averaged 731.3 → 396.6 µs and reported 4,320 B on both builds. The tiled
and large-domain rows also improved in that short run. Use the isolated
replay above for warm allocation and timing claims.

Both build profiles passed 1,701 tests and full reported coverage on
Windows and Linux x64. GridForge NativeAOT consumers passed load and save
on both, including the standard binary cases. The coordinated builds
used Gravitas workflow pins for the other three providers. Both profiles
also passed the Windows x64 suite and coverage gate with GridForge’s
own workflow pins.

```sh
dotnet run --project tests/GridForge.Benchmarks -c Release -- all --filter '*GridTracerBenchmarks.GetCoveredVoxelsInto*' '*GridTracerBenchmarks.GetCoveredVoxels_WarmPools*'
```

**2026-12-27 · Rectangular projection and dense rows.** In Gravitas
`GRV-Benchmark-055` each of 1,024 orbiting spheres traced 48 cells
before the consumer retained 27. Preserve the complete resident result.
A rectangular axis can count whole intervals from the first center for the
low endpoint and from the last center for the high endpoint. Keep one
out-of-range index at either end until both snapped indices are ordered
and clipped. A query can cross the entire signed fixed-point domain,
so measure nonnegative distances in unsigned raw units.

Keep the dense array in X, Y, Z order with Z contiguous. Each clipped
row now needs one starting offset. Copy the row only for an ordinary
`SwiftList<Voxel>` without duplicate checking. Preserve per-item calls
for subclasses, duplicate checks for overlapping ranges and the separate
reset and pool release passes. Sparse blocks retain their own order.

**Paired measurements.** On Windows x64, .NET 10 Release, CPU 4,
tiering off, compare `83f0a24` with the local edits. Use Gravitas
`aa9d8c4c` workflow pins for the other providers. Swap only
`GridForge.dll` (SHA-256 prefixes `9A5245C1D146` → `859AD5D0CEDC`).
Alternate six fresh process pairs. Report the median of each process’s
upper median after 16 warmups. A disposable driver calls the existing
`GridTracerBenchmarks` methods directly for 48 samples. The orbit batch
uses 160 samples and reuses one list and scratch.

| Operation | Voxels | Time (µs) | Million cycles | Warm bytes per call |
| --- | ---: | ---: | ---: | ---: |
| Orbit batch | 49,152 | 985.7 → 268.7 | 3.55 → 0.97 | 0 → 0 |
| `GetCoveredVoxelsInto_SmallBounds` | 15,360 | 359.2 → 178.0 | 1.30 → 0.64 | 0 → 0 |
| `GetCoveredVoxels_WarmPools` | 6,561 | 130.0 → 71.6 | 0.47 → 0.26 | 272 → 272 |
| `GetCoveredVoxelsInto_LargeDomain` | 16,384 | 184.9 → 11.3 | 0.67 → 0.04 | 0 → 0 |

For the orbit batch use one unit grid from (−8, −4, −8) to (168, 4, 168).
Place a 32 × 32 array of half-unit-radius spheres at pitch 5, starting
at (½, 0, ½). Call `GridTracer.Resident.GetCoveredVoxelsInto` on each
box with half-unit padding. The first baseline process took 1,917.7 µs,
the other five 939.6–1,054.6 µs. All six candidates took 263.2–281.8 µs.
Replaying actual centers from both layouts for 65 steps preserved all
6,389,760 ordered identities and filter decisions. Full spatial steps
at 32 Hz improved from 9.51 to 8.70 ms for offset mass and 9.30 to
8.52 ms for a shifted origin.

The regression tests compare index ranges with world-space snapping at
negative centers, single raw increments, reversed endpoints and both
fixed-point limits. A 4 × 3 × 5 grid checks clipped partial rows through
the last cell. If a visitor or overridden `Add` removes or replaces the
grid, the dense walk stops before another callback. A suspended enumerator
checks the same array identity before continuing. This does not make
already returned voxels valid past removal.

Both Windows and Linux x64 passed 1,705 tests per profile and covered
10,511 lines, 5,193 branches and 1,343 executable methods. NativeAOT replay
passed all four standard operations and both Lean operations on both
systems. The standard publish warnings came from MemoryPack. Windows
also passed both profiles and exact coverage using GridForge’s own CI
pins. DocFX and the 244-page check passed. Local comparison logs are under
`artifacts/rect-83f0a24/`.

### GF-Benchmark-017 — Planar body sweep cost

**Closed locally 2026-12-23.** Trailblazer `TRB-Benchmark-038` traced most of a
warm top-down guided step to strict capsule tests, especially those against
missing neighbors during union closure. Reuse the outward sweep bounds for real
and virtual prisms. Reject separation or tangency. On a rectangle, strict
overlap on the remaining axis suffices when the center stays inside one slab.
Closed contact includes a contained center. Keep the exact predicates for
ambiguous cases, including corners.

#### Repeat the trace

For the single-cell step, nine-cell circle and three-cell capsule run

```powershell
$env:UseLocalLsfStack = 'true'
dotnet run -c Release --project tests/GridForge.Benchmarks -- all --filter '*GridPlanarNavigationBodyTraceBenchmarks*'
```

The following medians are ns per trace from a separate paired probe. Build
Trailblazer `01cde272`'s pinned graph (GridForge `6ac3d326`, FixedMathSharp
`d261756f`, SwiftCollections `bf4613b9`, Chronicler `0f0b7e44`) with and without
the geometry edits. Use Windows x64, i7-9700K, .NET 10.0.16 Release, tiering
off. Reverse process order for the second pair. Warm 256 calls and time four
batches of 256 per case. Call `TracePlanarNavigationBodyInto` with one explicit
layer, a 64-address buffer and the middle cell at both ends. Use X,Z bounds −10
to 10, Y = 0, unit rectangles or unit-radius hexes. Start at the cell center.

| Sweep                                |       Rectangular |        Pointy hex |         Flat hex |
| ------------------------------------ | ----------------: | ----------------: | ---------------: |
| Radius ¼, move right ⅛               |    65,554 → 2,312 |    76,746 → 3,537 |   71,958 → 3,544 |
| Stationary circle, radius 1          |  276,764 → 32,487 |  266,712 → 52,882 | 272,882 → 52,220 |
| Stationary capsule, axis 1, radius ¼ |   164,529 → 6,226 | 173,081 → 100,207 |   98,741 → 3,724 |
| Stationary circle, radius ⅗          | 230,646 → 139,006 | 155,983 → 101,030 | 168,621 → 97,568 |
| Radius ¼, move (⅜, ⅜)                |  173,404 → 11,233 |  112,797 → 52,948 | 109,487 → 54,391 |

Separation checks alone brought the rectangular step to 3,634 ns. All 15 cases
preserved work counts and ordered evidence checksums with 0 B warm. At 64
actors, Trailblazer's straight guided frame went from 6.11 to 0.52 ms. Reopen if
the representative step loses that benefit, or if exact corner tests dominate a
measured consumer workload.

As a separate check, compare `36e9500` and the patch with that revision's
sibling pins. Use the same three grids and .NET 10 `Random(138)` per grid. For
1,200 cases per grid, offset each endpoint coordinate independently by −5 to 5
eighths plus −1 to 1 raw units. Hold still every eleventh case. For the axis,
cycle through 0, one raw unit, ½, ½ plus one raw unit, 1 minus one raw unit
and 1. Every six cases change radius among one raw unit, ¼ and its two raw
neighbors, ½ and 1. Alternate explicit and effective layers and run both
directions. All 7,200 traces matched on status, work, address and cell counts,
ordered indices, roles and presence. Of these, 4,648 completed and 2,552
rejected invalid or unrepresentable geometry.

### GF-Benchmark-016 — Cost of certified mixed-topology contact witnesses

**Opened 2026-11-30. Closed locally 2026-12-01.** Certifying mixed crossings
fixed a false navigation portal on a sub-quantum sliver and raised the ordinary
hex/rectangle manifold from 3.83–4.08 to 4.73–5.04 µs. The
[original correctness baseline](done/named-grids-and-priority-lookup-plan.md#gf-issue-023-and-bounded-contacts)
was `1c2631c`. The same geometry implementation at `ca2f42c` supplied the
baseline binaries for this comparison. The paired probes used local develop
sources, Trailblazer `5856c1982e88`, FixedMathSharp `8fdf889322f1`,
SwiftCollections `4d22e574c8de` and Chronicler `0281469ecc40`, on Windows with
.NET 10.0.10 and tiered compilation disabled.

**Consumer workload.** Publish a flat-top radius-two hex map at (0,2,0) between
rectangular decks centered at Y = 0 and 4. All prisms are two units high. Test a
centered 2×2 rectangular cell, a unit cell at X = Z = 1, and a 3×3 deck of unit
cells spanning X,Z = −1..1. Start with the two rectangular maps live and
traversable Solid cells on all three maps. Admit the middle map, then run
Trailblazer's ordinary `Simulate`/`LateSimulate` through its applied receipt.
Remove the middle map between measurements. One refresh produced 2, 2 and 18
portals respectively, all in one frame. Per-refresh allocations stayed at
43,592, 41,768 and 111,112 B. Initial three-map publication also exercised six
mixed manifolds for two portals. Placing a rectangle and hex at the same height
produced volume overlap and zero portals.

Instrumented baseline refreshes spent 11–12%, 22–23% and 21% of elapsed time in
`GetContact` for those three layouts. The 18-portal deck built 36 mixed
manifolds. Of its 864 edge-pair tests, 32 went on to crossing certification.
Timing inside those methods separately attributed 63–70 µs to segment tests and
22–26 µs to certification. The runtime now skips crossings for a fully contained
convex footprint, rejects pairs with disjoint closed segment bounds, and takes
an exact constant coordinate from either intersecting edge. The existing
fixed-point certificate still chooses each crossing witness. The 832 edge tests
that never reached certification made early rejection a larger target than
sharing determinants between the two steps.

**Complete refresh.** Separate-process comparisons varied enough to obscure the
effect. The table uses uninstrumented baseline and candidate assemblies in
independent load contexts in the same process. Each context had its own live
worlds and matching dependency binaries. Warm 80 publications per layout and
build, then take 49 paired batches of 16. Alternate which build runs first in
randomized, balanced pairs and repeat with load order reversed. Times are µs.
Savings are medians of paired differences, which can differ from the difference
between column medians.

| Streamed layout      | Baseline p50 | Optimized p50 | Paired savings across Release and Lean |
| -------------------- | -----------: | ------------: | -------------------------------------: |
| Two centered portals |   94.7–105.6 |     88.1–94.6 |                               7.3–10.0 |
| Two offset portals   |  107.1–125.7 |   106.9–114.1 |                                1.2–7.5 |
| 18 deck portals      |  850.8–865.8 |   796.1–809.1 |                              45.6–66.0 |

The deck's p95 improved in all four comparisons, from 919–1,038 to 866–925 µs.
One Release offset run's paired 95% bootstrap interval included zero. Against
edge bounds alone, the full optimization saved a further 41–84 µs on the Release
deck. Both Lean deck intervals overlapped zero. Revisit shared determinant
arithmetic if profiling a crossing-heavy consumer shows certification dominates
its refresh.

**Manifold controls.** A unit rectangle at (1,0,1) clips the radius-two hex. In
two fresh processes per build and variant, 512 warmups and 33 batches of 64
calls gave p50 of 4.90–5.20 → 4.27–4.86 µs in Release and 4.78–4.95 → 3.70–3.80
µs in Lean. The centered unit rectangle fell from 3.08–3.18 to 1.69–1.76 µs. The
rectangular control stayed around 0.50 µs. All warmed manifold queries allocated
0 B. Isolated p95 varied between processes.

An independent integer separating-axis oracle checked 40,000 seeded prism pairs
(seed 9129), then the same pairs stacked face-to-face. Baseline and candidate
matched in both argument orders in Release and Lean, including ordered polygon
vertices, contained witnesses, area and portal output. The stacked set included
3,051 usable portals. Targeted controls covered true tangency, the GF-Issue-023
sliver, narrow navigable strips and a 600-million-radius hex. The
[geometry regressions](../../tests/GridForge.Tests/Grids/GridCellGeometryTests.cs)
also check the canonical six vertices of a contained pointy hex at opposite
coordinate limits in both orders.

Release and ReleaseLean each passed all 1,652 GridForge tests with full reported
line, branch and executable-method coverage and all 104 selected Trailblazer
automatic-seam and flow-field tests against the local provider. The maintained
benchmark completed all four rows with three measured samples each per build.
For the clipped hex-to-rectangle row its means were 3.742 µs in Release and
3.330 µs in Lean.

Repeat the
[mixed manifold benchmark](../../tests/GridForge.Benchmarks/Memory/MixedFootprintContactBenchmarks.cs)
for both argument orders and offsets with the following commands.

```powershell
foreach ($c in 'Release', 'ReleaseLean') {
    dotnet build tests/GridForge.Benchmarks/GridForge.Benchmarks.csproj -c $c -f net10.0 -p:UseLocalLsfStack=true -p:DisableTransitiveProjectReferences=true -p:BuildInParallel=false -m:1
    dotnet "tests/GridForge.Benchmarks/bin/$c/net10.0/GridForge.Benchmarks.dll" mixed-footprint-contact --filter '*' --inProcess --job short
}
```

### GF-Benchmark-015 — One unrepresentable grid expands bounded contact discovery

**Opened 2026-11-30. Closed locally 2026-12-01.** The original
[`1c2631c` measurement](done/named-grids-and-priority-lookup-plan.md#gf-issue-023-and-bounded-contacts)
showed that registering one distant grid with unrepresentable prisms raised a
complete effective bridge query from 17 to 800 probes. The current baseline at
`a8ee118` reproduced both counts. The same two physical faces cost 800 probes
even after all 128 intervening grid slots were vacated.

Of the 800 probes, 263 checked potential pairs involving exceptional grids, 528
checked masks at four endpoints and nine traversed the resident contacts. Using
existing incident rows plus the compact exceptional-slot list for masks alone
reduced the cost to 284 probes. That isolated pair discovery as the remaining
cost. The final cursor walks the existing exact-envelope BVH by parent and child
links and compares each pair of exceptional grids once. A full query that proves
all exceptional envelopes disjoint needs just three preflight, eight mask and
nine resident probes for the distant fixture. Keyed queries still check for
third-grid masks at the other end of a seam. There is no additional registration
index.

**Windows local develop comparison.** The dense bank spans X = 0..2 and the
higher-priority bridge occupies X = 1. Add ordinary unit grids at X = 100 + 4i
for i = 0..127. The exceptional singleton uses a rectangular metric three raw
units wide. Test it at X = 900 (outside the tree root), X = 102 (between leaves
inside the root) and X = 1 (potential contact). For the vacancy control, remove
the 128 ordinary grids after adding the exception. The eight-exception control
starts at X = 900 with spacing 16.

The table gives ranges of process p50 and p95 in µs per complete query. Each
assembly ran in two processes per Release variant on an i7-9700K, .NET 10.0.10,
SDK 10.0.302, with tiered compilation disabled and run order reversed. Each
query used a 16-probe budget and four output slots, warmed 256 times and
measured 33 batches of 64. One-probe, one-output runs checked ordered contact
fingerprints, charged work and terminal status separately. All 28 combinations
matched baseline outputs and allocated 0 B after warmup.

| Layout and query                                | Probes before → after |   p50 before → after (µs) |   p95 before → after (µs) |
| ----------------------------------------------- | --------------------: | ------------------------: | ------------------------: |
| Ordinary control, full                          |               17 → 17 |     2.75–2.90 → 2.73–2.82 |     3.42–4.39 → 2.85–2.94 |
| Distant exception, full                         |              800 → 20 |   33.54–36.89 → 2.83–2.96 |   37.71–48.13 → 2.95–4.11 |
| Distant exception, bridge key                   |              669 → 23 |   18.73–19.22 → 3.05–3.15 |   21.31–25.27 → 3.12–4.19 |
| Distant exception, exceptional key              |               265 → 5 |   16.57–19.51 → 0.20–0.21 |   19.25–29.64 → 0.21–0.42 |
| Vacated slots, full                             |              800 → 20 |   12.42–12.52 → 2.77–2.90 |   13.33–18.43 → 2.91–5.07 |
| Inside the root, full                           |              800 → 74 |   33.65–36.60 → 4.10–4.43 |   41.16–43.88 → 4.80–6.85 |
| Nearby exception, full (unsupported)            |               132 → 9 |     1.69–1.79 → 0.29–0.30 |     2.62–3.80 → 0.29–0.31 |
| Sparse hole over the bridge, full (no contacts) |              816 → 34 |   37.79–42.28 → 6.64–6.91 |  44.50–55.04 → 8.71–10.67 |
| Eight exceptional grids, full                   |             1808 → 62 | 148.47–170.39 → 3.94–4.04 | 152.31–179.89 → 4.27–5.99 |

**Lifecycle and retained memory.** With 128 intervening grids, adding the
distant exception took 1.01–1.09 µs at p50 before and 0.97–1.04 µs after.
Removal took 0.86–0.90 µs before and 0.86–0.89 µs after. Both builds used 224 B
per registration and 128 B per removal. Each process measured 33 batches of
eight register/remove cycles after 32 warmups. A fresh world allocated 9,576 B.
Resident and effective cursors allocated 1,016 B and 1,296 B respectively in
both builds, preserving Trailblazer's 280 B difference. Across 48 live worlds,
retained-heap checks after add and remove showed no increase. One
distant-exception sample was lower after forced GC.

The remaining work depends on tree shape and the number of exceptional grids. A
gap inside the root visits more nodes than a distant root miss. Many exceptional
grids can require a quadratic number of conservative peer comparisons for a full
query. Revisit registration-time indexing if a real workload spends material
time on those pairs. Direct visibility for a representable interior cell of an
unindexed grid still checks slots within the caller's budget. The
[regressions](../../tests/GridForge.Tests/Grids/GridEffectiveBoundaryContactCursorTests.cs)
cover that case, closed tangency, sparse masks, slot reuse and stale runs.

Release and ReleaseLean each passed all 1,650 GridForge tests with full reported
line, branch and executable-method coverage. Trailblazer's 93 automatic-seam
tests passed against each rebuilt GridForge assembly. The maintained benchmark
completed all four rows with three samples each per variant. With the
exceptional grid present, the effective-query mean was 2.415 µs in Release and
2.396 µs in Lean. These in-process ShortRun means are separate from the paired
baseline comparison above.

To repeat the
[maintained bridge benchmark](../../tests/GridForge.Benchmarks/Memory/BoundedBoundaryContactBenchmarks.cs)
in both local-stack configurations:

```powershell
foreach ($c in 'Release', 'ReleaseLean') {
    dotnet build tests/GridForge.Benchmarks/GridForge.Benchmarks.csproj -c $c -f net10.0 -p:UseLocalLsfStack=true -p:DisableTransitiveProjectReferences=true -p:BuildInParallel=false -m:1
    dotnet "tests/GridForge.Benchmarks/bin/$c/net10.0/GridForge.Benchmarks.dll" bounded-boundary-contact --filter '*' --inProcess --job short
}
```

### GF-Benchmark-014 — Rectangular walker scratch allocation

On 2026-11-29 the
[version 1 walker](../../src/GridForge/Generation/RectangularWalker.cs) at
`f9d380e` allocated 11,472 B to generate the two 96-cell floors in the
[shared-exit fixture](done/deterministic-procedural-grid-generation-plan.md#cost-on-the-shared-exit-fixture).
Only 3,120 B remained in the two caller-owned arrays. That implementation grew a
hash set, copied the unique cells and sorted the result.

The candidate used one stack bit per local address for domains up to 1,024 cells
(128 B maximum), then emitted set bits in X/Z order. Larger domains kept the
sparse hash path. Windows local LSF net10.0 runs used seed 42, adjacent sectors
100,000,000 and 100,000,001, 32×32 domains, start (16,0,16), and 4,096 moves per
side. The disposable runner used `Bench.dll time Baseline` and
`Bench.dll time Bitmap` in each family, three processes per row, five warmups
and eleven measured pairs per process. The lifecycle included sparse
registration, lookup of all 192 cells, seam verification, removal and disposal.

| Per pair                     | Release baseline → bitmap | ReleaseLean baseline → bitmap |
| ---------------------------- | ------------------------: | ----------------------------: |
| Generation p95 (µs)          |                23.4 → 6.9 |                    23.2 → 8.0 |
| Full lifecycle p50 (µs)      |             165.0 → 145.9 |                 164.2 → 152.8 |
| Full lifecycle p95 (µs)      |             239.3 → 185.2 |                 211.5 → 217.4 |
| Full lifecycle allocated (B) |         112,008 → 103,656 |             112,008 → 103,656 |

Generation allocated only the 3,120 B output in both bitmap runs. Each family
also compared the bitmap with v1 on 4,096 inputs covering budgets, exit flags,
fill targets, strips, and both sides of the size cutoff.

One large-domain failure exposed a different source of scratch growth.
`Generate(42, 0, 65536, 1, new VoxelIndex(0,0,0), 65536, 65534, WalkerExits.East, ...)`
allocated 4,194,504 B before returning an empty floor. The mandatory corridor
alone requires 65,535 moves. The public `steps` result counts attempted moves.

**Small-region result.** The production bitmap uses 3,120 B of managed
allocation per shared-exit pair, all in the two output arrays. The
[implementation measurements and replay controls](done/procedural-grid-generation-hardening-plan.md#1-reduce-scratch-allocation-for-small-rectangular-regions)
cover both sides of the cutoff and the complete sparse-world lifecycle.

**Large-region result.** The same one-short strip now uses zero managed bytes
and still makes 65,534 attempts. With one additional move it returns all 65,536
cells. A 256×256 region with no exits also uses zero managed bytes when its fill
and budget prove that its random walk must exhaust.
[Phase 2 measurements](done/procedural-grid-generation-hardening-plan.md#2-decide-how-to-report-predictable-exhaustion)
cover the successful and exhausted paths in both package families.

**Registration follow-up.** The 3,120 B above measures generation alone.
[Phase 3](done/procedural-grid-generation-hardening-plan.md#3-profile-sparse-registration-with-canonical-input)
measures what happens when the world registers those arrays, including the
private copies required to keep caller-owned input independent of the world.

**Hex follow-up.** The
[Phase 4 measurements](done/procedural-grid-generation-hardening-plan.md#4-prove-a-planar-hexwalker-and-independently-generated-exits)
exercise the same storage cutoff with six-direction traversal. Two 96-cell hex
floors used 3,120 B on 32×32 domains and 11,472 B on 41×25 domains. The
rectangular pair retained its 99,368 B full-lifecycle allocation.

### GF-Benchmark-013 — Repeated typed voxel partition lookup

- **Discovered:** 2026-10-04 during Gravitas `GRV-Benchmark-023` refinement.
- **Status:** Closed locally; committed as `3f34f8b` on 2026-10-04. The runtime
  change is retained after matched repetition confirms lookup benefit without a
  measured containing-workload regression. Fresh full builds, raw/rendered full
  coverage and benchmark smoke checks pass. No containing-frame gain or
  simulation-budget acceptance is claimed. Released-package validation remains a
  future release gate.
- **Signal:** An actual-workload-only Gravitas profile attributes **15.666% of
  exclusive samples** to `Voxel.TryGetPartition<T>`. This is a sampled share,
  not isolated lookup cost or a predicted frame speedup.
- **Cause and bounded candidate:** Native assembly shows the monitored voxel
  lookup calling the generic provider lookup through a generic-context hop.
  Resolve `typeof(T)` through the existing type-key provider inside the same
  monitor, retaining the typed-value guard and default miss result.
  `HasPartition<T>` and `GetPartitionOrDefault<T>` share that lookup owner.
  Exact type keys, boxed value copies, callback ordering, reset and pooling
  semantics remain the contract; no unlocked read or new cache is introduced.
- **Initial measurement:** `VoxelPartitionLookupBenchmarks` uses the same
  populated payload references in voxels and raw providers. Each invocation
  performs 256 checked lookups; setup verifies all 15 row checksums. First-slot
  rows use either one voxel or 256 voxels. A local Windows x64/.NET 8.0.29 run
  uses two launches, five warmups, 15 actual iterations of 500 ms and requested
  affinity `3` (BDN displays `11`), with `DOTNET_PROCESSOR_COUNT=2` and
  BelowNormal process priority.

  | First-slot path           | Voxel count | Before mean ± error | After mean ± error |
  | ------------------------- | ----------: | ------------------: | -----------------: |
  | Voxel generic             |           1 |   19.550 ± 0.268 ns |  18.682 ± 0.251 ns |
  | Voxel generic             |         256 |   19.555 ± 0.211 ns |  18.516 ± 0.205 ns |
  | Provider generic control  |           1 |    6.599 ± 0.088 ns |   6.358 ± 0.061 ns |
  | Provider generic control  |         256 |    6.509 ± 0.071 ns |   6.346 ± 0.068 ns |
  | Provider type-key control |           1 |    2.014 ± 0.025 ns |   2.011 ± 0.026 ns |
  | Provider type-key control |         256 |    2.009 ± 0.023 ns |   2.005 ± 0.023 ns |

  Errors are the half-width of BDN's 99.9% confidence intervals. All six rows
  report **0 B allocated**. Generic controls also shift roughly 3%, while
  type-key controls remain around 2 ns, so this initial capture alone does not
  establish attribution. After assembly removes the nested generic call but
  grows the native voxel body **191 → 416 B** and BDN's reachable code total
  **733–736 → 1,003 B** through inlining. This is not a code-size improvement.

- **Matched repetition and retention:** With only `Voxel.cs` runtime changes
  toggled and the same 2-launch/5-warmup/15-iteration/500-ms protocol, the
  256-voxel lookup and both aliases improve with disjoint 99.9% intervals; the
  type-key control remains stable. All rows report **0 B allocated**, with zero
  Gen0/Gen1/Gen2 collections in both launches.

  | Repeated path                                                 | Before mean ± error | After mean ± error |
  | ------------------------------------------------------------- | ------------------: | -----------------: |
  | Voxel first slot                                              |  19.627 ± 0.2135 ns | 18.680 ± 0.1832 ns |
  | Voxel Has first slot                                          |  20.051 ± 0.2773 ns | 18.510 ± 0.2138 ns |
  | Voxel default first slot                                      |  19.480 ± 0.2300 ns | 18.922 ± 0.2364 ns |
  | Provider type-key control                                     |   2.008 ± 0.0230 ns |  2.015 ± 0.0224 ns |
  | Gravitas reset + full simulation, 1,024 diagonal circle pairs |    34.02 ± 0.439 ms |   34.00 ± 0.485 ms |
  | Gravitas automatic ground probes after response, 1,024 pairs  |   9.730 ± 0.1491 ms |  9.716 ± 0.1252 ms |

  The containing-workload intervals overlap: the result supports retaining the
  bounded lookup improvement without a measured regression, not a frame speedup.
  Both consumer rows report **0 B allocated** and zero collection counts in each
  launch. All four micro rows and both consumer rows completed both launches
  with successful child exits before and after. Local Windows results do not
  replace cross-platform or released-package validation.

- **Runner hardening:** Two generated-child failures exposed shared-output
  parallel writes and unversioned transitive sibling rediscovery. The benchmark
  runner now passes `/p:UseLocalLsfStack=true`,
  `/p:DisableTransitiveProjectReferences=true` and `/p:BuildInParallel=false`
  explicitly in source-stack builds. Its build-only job mutator preserves the
  parent Release/ReleaseLean configuration and CLI jobs, including Dry. No
  environment overrides beyond `UseLocalLsfStack=true` are needed for these
  child build properties. Failed captures remain separate from valid results.
- **Focused verification:** Nine new cases characterize first/second/overflow
  identity, exact-key misses, mismatched provider payloads, boxed mutable
  structs and removal/reset callback ordering. The 46 voxel tests pass in
  Release and ReleaseLean. The runner builds without warnings/errors; a fresh
  Dry smoke run executes exactly six rows successfully and logs all three
  explicit properties on child restore and build. These checks do not replace
  the full validation matrix below.
- **Fresh full validation:** With `UseLocalLsfStack=true`, both Release and
  ReleaseLean solution builds cover `netstandard2.1` and `net8.0` with zero
  warnings/errors. Each configuration passes **1,171 tests**, with none failed
  or skipped. Each raw OpenCover report has exact **9,333/9,333 sequence
  points**, **4,171/4,171 branches** and **1,145/1,145 methods**, with no method
  coverage gaps. Rendered reports independently confirm 100% lines, branches and
  fully covered methods with the same counts. All 30 lookup fixture smoke cases
  and one Lean Dry runner case pass with successful child exits and exact zero
  raw allocated bytes/GC collections. The Lean child retains configuration and
  all three explicit source-stack build properties. These are local source-stack
  results; released-package and cross-platform validation remain separate. DocFX
  passes with warnings as errors; API resources, branding, repository actions
  and local links are verified in `refinement4-GridForge-docfx.log`.
- **Reproduction:** Build with `-p:UseLocalLsfStack=true`, then run the compiled
  benchmark DLL with
  `all --filter '*VoxelPartitionLookupBenchmarks*FirstSlot*' --launchCount 2 --warmupCount 5 --iterationCount 15 --iterationTime 500 --affinity 3 --disasm --disasmDepth 3 --exporters json`.
  See [Testing and Benchmarking](../site/guides/Testing-and-Benchmarking.md) for
  source-stack setup and other lookup filters.
- **Evidence and next step:** Gravitas retains the profile and captures under
  `artifacts/grv-benchmark-023`: `refinement4-full-profile-actual-only.json`,
  `refinement4-grid-lookup-before`, `refinement4-grid-lookup-after-serialized`
  and `refinement4-grid-lookup-runner-dry`, with failed build/binding logs
  preserved separately. The matched repeat is retained as
  `refinement4-grid-repeat-{before,after}` and
  `refinement4-grid-consumer-{before,after}`, with the restoration script
  `refinement4-grid-repeat.ps1`. Final smoke captures are
  `refinement4-grid-lookup-smoke` and `refinement4-grid-runner-lean-dry`;
  `refinement4-coverage-summary.json` and
  `refinement4-benchmark-validation.json` retain report and raw child audit
  results. The bounded release follow-up is validation against released upstream
  packages; no additional lookup microbenchmark experiment is required for this
  retained change.

**2026-12-26 follow-up.** Keep the monitor. In the Gravitas 1,024-shot
volley, reading a slot without locking could race with compaction after
another payload was removed. A synchronized first-slot cache required an
extra reference even on empty voxels and another invalidation path for
removal, rollback and reset. Neither experiment shipped. Reconsider only
with safe publication, bounded storage and a measured full-step benefit.

### GF-Benchmark-012 - Repeated scan and cell-geometry work

**Subsequent rectangular-slab experiment (2026-09-19):** a qualified per-ray
preparation of repeated rectangular interval arithmetic was implemented and
tested against the existing eager tracer. Its one-process downstream Flow/500
pilot changed median 64-frame cost from **289.23 to 286.89 ms (-0.81%)**, too
small to justify carrying the extra path into full acceptance. This is a pilot,
not a portable performance result or a failed full-matrix gate. The entire
runtime experiment was withdrawn; seven behavior rows remain for dense/sparse
anisotropic vertical crossings in both directions, literal interval/slab order,
and exact/below/above closed layer-face contact. A temporary vertical-guard
mutation failed the matching contact test and was restored. No production
GridForge code, API, dependency, or coverage exclusion changes in this slice.
Artifacts are retained with Trailblazer's structural continuation under
`artifacts/trb005-structural` in its isolated worktree; the retained downstream
runtime improvement instead belongs to FixedMathSharp division and Trailblazer
mapping reuse, not GridForge.

Fresh Windows local-stack Release and ReleaseLean solution builds pass for both
library targets with zero warnings or errors. Each configuration passes all
**1,045 tests**, with none failed or skipped, and exact coverage of **9,104
lines / 3,953 branches / 1,132 fully covered methods**. The raw results and
reports are under `verification/GridForge-Release` and
`verification/GridForge-ReleaseLean` in that same artifact root.

- **Discovered/disposition:** 2026-09-19, GridForge `9c712ec`, Trailblazer
  `6e4124a`, and SwiftCollections `4b5715b`. Closed with a no-runtime-change
  decision after implementation and matched downstream measurements. No speedup
  is claimed; Trailblazer `TRB-Benchmark-005` remains active.
- **Candidates:** Remove redundant prism-metric normalization; enumerate scan
  occupant dictionary values directly; skip discarded direct-hit nearest-voxel
  distance arithmetic; use known rectangular opposite corners for prism bounds.
  All preserve serialized lockstep observation order and existing public API,
  except the withdrawn SwiftCollections value-enumerator factory. None remains
  in production source. Scan-cell deduplication removal was source-reviewed, not
  implemented; caller-owned virtual `Add` behavior prevents treating collection
  as universally unobservable.
- **Matched downstream results:** The combined normalization/value-enumerator
  candidate changes Flow/500 median 64-frame cost **322.59 to 323.37 ms
  (+0.24%)**. Distance-only changes **316.53 to 321.56 ms (+1.59%)**.
  Rectangular bounds plus Trailblazer terminal-ray cleanup changes **322.02 to
  322.70 ms (+0.21%)**; this is combined attribution, not an individual
  GridForge result. A separate normalization-only pilot improves 1.81%, below
  the keep threshold. The same predeclared gate requires at least 2% pooled
  Flow/500 improvement, all three corresponding process-pair medians improving,
  and no selected-case frame-P95 regression above 5%. Every matched candidate
  fails both improvement gates; all pass tails and exact semantic/allocation
  checks. Host variability is not assigned a cause, and these observations are
  not portable regression claims.
- **Protocol:** Existing balanced guided A*/100, Flow/100, and Flow/500 cases;
  six fresh processes in control/candidate, candidate/control, control/candidate
  order. Each has 10 warmup, 30 actual, and one diagnostic block per case, with
  32 untimed preparation and 64 measured fixed frames per block. No competing
  build/test/profiler workload. Benchmark/runtime dependencies are frozen; only
  candidate library binaries, symbols, and corresponding XML documentation
  change. All 369 paired stage records match six literal
  replay/ray/allocation/GC arrays and workload metadata, with zero
  current-thread allocation and collection changes inside measured frames.
- **Retained tests:** Four valid noncanonical metric cases, nine
  scan-order/live- registration cases, fifteen nearest-voxel
  identity/distance/tie/fallback cases, and seven exact prism-bound cases. No
  hollow API-existence checks, timing assertions, or new benchmark/CI project
  was added. The prior `GF-Benchmark-011` changes are preserved independently.
- **Evidence:** Trailblazer's isolated `Trailblazer-trb005-spatial` worktree,
  `artifacts/trb005-spatial`: `prism-only-*` pilot; `confirm-*`, `distance-*`,
  and `ray-bounds-*` matched comparisons; frozen runtimes, recursive SHA-256
  manifests, raw logs and analyses. `final-runtime` is a historical name for the
  rejected normalization/enumerator candidate, not a retained final build. See
  the corresponding `TRB-Benchmark-005` follow-up for the separate occupancy
  experiment and the unchanged full-frame goal.
- **Final verification:** restored GridForge production source and retained
  tests pass Windows local-stack Release and ReleaseLean solution builds for
  `netstandard2.1`/`net8.0`, with zero warnings/errors and **1,038 tests** in
  each configuration. Both have exact **9,104/9,104 lines, 3,953/3,953 branches,
  and 1,132/1,132 fully covered methods**. Downstream Trailblazer and its
  Gravitas adapter also pass both configurations and exact coverage. No
  exclusions or coverage tolerance were added. Linux, CI, and released-package
  verification were not rerun for this no-runtime-change slice.
- **Independent review:** correctness/Ponytail review found no remaining test
  issue. A separate raw-evidence audit reproduced all four downstream
  comparisons, including the Trailblazer-only occupancy experiment, and
  confirmed every improvement-gate failure and frozen-runtime inventory.

### GF-Benchmark-011 - Radius scans compute already-rejected distance components

- **Discovered/disposition:** 2026-09-18, GridForge `9c712ec` and Trailblazer
  `3658197`. Closed with a no-runtime-change decision; no speedup is claimed.
- **Signal:** Component timers in a copied Trailblazer Flow/500 runtime located
  about 0.82 ms per instrumented frame in scan-cell occupant enumeration,
  filtering and distance work. Instrumented component costs are diagnostic, not
  uninstrumented timing or a predicted gain. The original synchronization sample
  locations did not establish expensive locks; no synchronization was changed.
- **Candidate:** Read the live position once, compute the existing X square, and
  reject only when it already exceeds the supplied squared radius. Otherwise
  finish the original left-associated Y/Z sum. FixedMathSharp's nonnegative
  saturated squares/addition justify this exact rejection. Strict `>` preserves
  equality at the saturated maximum. Filters, type admission, getter count,
  iteration order, pooling, 2D behavior and public API stayed unchanged.
- **Matched result:** The existing Trailblazer balanced guided fixture ran
  baseline-before / candidate / baseline-after, each with three fresh outer
  processes, three cases, ten warmups and thirty actual 64-frame blocks per
  case. Only the candidate GridForge binary and its matching symbols/XML
  replaced files in the frozen baseline runtime. Flow/500 pooled block medians
  were **346.51 / 336.04 / 343.21 ms**: candidate reductions of **3.02% /
  2.09%**, with overlapping process ranges. A*/100 frame P95 was **1.811 / 1.967
  / 1.860 ms**, increases of **8.63% / 5.74%**, failing the predeclared maximum
  5% increase against both controls.
- **Decision:** Withdraw the predicate change; keep the original runtime. This
  does not prove a portable regression or assign the variation to the host. All
  810 actual blocks and 1,107 stage records remain in the evidence; replay, ray
  schedules, zero frame allocations/GC and frozen-file integrity match.
  Trailblazer `TRB-Benchmark-005` stays open for its full-frame allowance.
- **Retained tests:** Seventeen typed/untyped scan cases protect exact equality,
  one-raw-unit rejection, independent product rounding up/down, the other axes,
  saturated products/sums and opposing-extreme coordinate subtraction. They use
  live positions after registration, without assuming an occupant remains inside
  its registered voxel. Independent review found no retained-diff issues.
- **Reproduction/evidence:** Trailblazer's
  `artifacts/benchmark005-validation-costs` contains the declared protocol,
  candidate patch, frozen binaries, nine capture logs, full per-process and
  frame distributions, and `comparison-audit.json`. The existing
  `.superpowers/sdd/navigationRecoveryPlan/capture-steady.ps1` and
  `analyze-steady.ps1` reproduce the protocol. No benchmark project, CI job,
  package dependency or runtime diagnostic API was added.
- **Restored-state validation:** Both Windows local-stack solution
  configurations build `netstandard2.1` and `net8.0` without warnings/errors and
  pass **1,003 tests** with no failures/skips. Exact coverage remains
  **9,104/9,104 lines, 3,953/3,953 branches, and 1,132/1,132 covered and fully
  covered methods** in Release and ReleaseLean. No coverage exclusions were
  added. The restored Release DLL matches the frozen baseline SHA256
  `0A2F895BA61D923B56C875C5D7AE9228DB12FEF3DFBBD8B32AFC61F37F62363B`.
  Trailblazer and its adapter also pass both configurations with exact coverage.
  Linux, CI and released-package validation were not rerun in this slice.

### GF-Benchmark-010 - Interior body sweeps still test every wall

- **Discovered/disposition:** 2026-09-15, GridForge `52e9d947` and Trailblazer
  `152c8e06`. Closed with a no-runtime-change decision, not a claimed speedup.
- **Candidate:** After existing endpoint and body-top validation, a 20-line
  positive proof accepted unclipped rectangular sweeps when both endpoints were
  inside the closed radius-inset rectangle. Checked arithmetic failures and all
  non-interior, clipped and hex cases retained the original wall/portal path.
  Independent correctness and simplicity reviews found no source defect.
- **Decision:** Eight matched Trailblazer guided captures retained all three
  selected cases, 72 successful child launches and 216 actual 64-frame blocks.
  Flow/500 block reductions were **8.81% / 4.32%** with original cadence and
  **14.43% / 2.04%** with balanced phases. However, balanced Flow/100 block
  costs increased **22.84% / 8.49%**; the first comparison failed the
  predeclared maximum 10% regression. Baselines also varied, so this is not
  proof of a portable runtime regression. It is insufficient evidence to retain
  the optimization. The candidate is removed; no cache, API or runtime change
  remains. Trailblazer's benchmark tracker retains the full comparison.
- **Retained safeguards:** Thirteen behavior cases protect both endpoints at all
  four inset boundaries, equality/one-raw-unit penetration, nonsquare and
  near-scalar-limit translations, a footprint-filling radius and checked-bound
  overflow. All 100 geometry cases pass against the original authority. A
  temporary missing-endpoint mutation fails exactly its four new endpoint cases,
  establishing test sensitivity; no production bug is claimed. The six-case
  `grid-navigation-body-segment` fixture lives in the existing benchmark project
  and checks literal outcomes for interior anchor/sweep, selected portal,
  blocked corner, clipped entry and hex controls.
- **Isolated evidence limit:** One corrected candidate capture completes 18
  launches, 54 warmups, 162 actuals and 18 zero-byte diagnostics. Interior
  measurements change markedly during actual iterations and are not a stable
  warmed estimate. Further isolated comparisons were stopped once the full-frame
  gate failed; **no isolated before/after gain is claimed**. Failed generated
  builds/setup attempts remain excluded. Their configuration cause is resolved
  separately as
  [`GF-Issue-008`](issue-tracker.md#gf-issue-008---generated-local-stack-benchmark-builds-rediscover-unversioned-dependencies).
- **Reproduction/evidence:** Use the local-stack command in
  [Testing and Benchmarking](../site/guides/Testing-and-Benchmarking.md#benchmarking-unreleased-sibling-libraries).
  Trailblazer `artifacts/benchmark005-edge-ray` retains the candidate diff,
  mutation/restored logs, isolated capture, comparison and independent reviews;
  `artifacts/los-phase/edge-ray-*` holds complete guided captures and frozen
  children. Do not revive the candidate based only on its best Flow/500 pair or
  an isolated interior timing. No benchmark project or CI framework is added.
- **Verification:** Both local-stack solution configurations build
  `netstandard2.1` and `net8.0` without warnings/errors and pass **922 tests**
  each without skips. Release and ReleaseLean retain exact **8,968/8,968 lines,
  3,865/3,865 branches and 1,118/1,118 covered and fully covered methods**, with
  no coverage exclusions added. The tested Release runtime matches the initial
  frozen baseline. Trailblazer and its Gravitas adapter also pass both
  configurations with exact coverage; standalone Gravitas tests, Linux CI and
  released-package validation were not rerun. Both DocFX sites build without
  warnings/errors; final independent retained-diff and evidence reviews have no
  outstanding findings.

### GF-Benchmark-009 - Rectangular contacts use general polygon containment

- **Discovered/resolved locally:** 2026-09-14 UTC during Trailblazer
  `TRB-Benchmark-005`, against GridForge `011c422`.
- **Signal/change:** Incoming ordinary-portal construction reaches
  `BuildFootprintIntersection`, whose rectangle vertices still use generic
  widened polygon containment. Reuse the existing planar containment predicate
  only when the tested prism is rectangular with four footprint vertices.
  Factory-created rectangles have exact symmetric bounds, including translated
  scalar extremes. Preserve generic hex/default behavior, offset preparation,
  rounded edge intersections, uniqueness, hull ordering and contact/area
  results. No API, cache, retained state or target-specific implementation is
  added; `netstandard2.1` and `net8.0` share the same code.
- **Containing-workload evidence:** Two serial original/candidate comparisons
  improve Trailblazer LOS medians **7.3% then 6.7% / 3.5% then 4.3% / 4.4% then
  5.5%** for A*/100, Flow/100 and Flow/500. Final medians are **21.2 / 12.5 /
  59.8 ms**. A*/100 and Flow/500 block medians improve in both pairs. A separate
  sampled Flow/500 profile attributes about **78 to 48 ms** to footprint
  intersection, against measured roots of **3,138 and 3,116 ms**; overlapping
  samples include validation and do not establish an isolated-method speedup.
- **Required qualification:** Ordinary gains do not repeat, and short Flow/100
  blocks move **+0.7% then -2.1%**. Its ordinary frames above 2 ms increase **34
  to 74**, then **62 to 72**, of 540 per capture; P99 worsens in both pairs. A*
  ordinary medians worsen **0.5% then 2.3%**, and repeat block P95/maximum also
  worsen. A separate three-launch, ten-warmup/twenty-actual Flow/100 pair
  improves LOS **5.9%** and blocks **2.3%**, with ordinary medians essentially
  unchanged (**0.7900 to 0.7913 ms**). Neither longer capture has an actual
  ordinary frame above 2 ms; warmup excursions remain retained. Keep both
  protocols; no JIT cause or universal frame win is established.
- **Behavior coverage:** Fifteen new cases assert exact nested rectangle
  polygons, area/contact kind and stacked faces in both argument orders near
  zero and both scalar extremes; opposite-extreme separation; and default-prism
  validation after vertical admission. All pass on original source. Disabling
  containment fails all 12 nested cases; removing footprint-count guards fails
  the default test. Both mutations are removed. Final source passes all 102
  focused geometry tests in Release and ReleaseLean, plus all 906 Debug tests.
  Independent correctness/Ponytail review finds no actionable issue.
- **Local verification:** Release and ReleaseLean solution builds pass with zero
  warnings/errors and both library target frameworks. All **909 tests** pass per
  configuration without skips, with exact **8,968/8,968 lines, 3,865/3,865
  branches and 1,118/1,118 fully covered methods**. No exclusions or relaxed
  coverage gates are added.
- **Evidence and disposition:** Full consuming-workload protocol, provenance,
  validation and limitations are consolidated in Trailblazer's
  `docs/feature-work/benchmark-signal-hardening-backlog.md`, under the
  rectangular contact-containment follow-up. Ignored evidence is in its
  `artifacts/benchmark005/` (`guided-contact-*` and `contact-*`). The focused
  source change closes locally; parent `TRB-Benchmark-005` remains open because
  every final Flow/500 LOS frame still exceeds 31.25 ms. Local Windows results
  are not Linux CI or released-package validation.

### GF-Benchmark-008 - Rectangular candidate probes calculate unused coordinates

- **Discovered/resolved locally:** 2026-09-14 UTC during Trailblazer
  `TRB-Benchmark-005`, against GridForge `8a9de6f`.
- **Signal/change:** Rectangular candidate narrowing constructs a full world
  position to inspect only X or Z. Calculate the requested axis from the same
  bounds origin and topology metric instead. Preserve the exact saturating
  multiply-then-add order, binary-search comparisons and duplicate centers.
  Full-prism representability checks, fallback traversal, candidate/work
  charges, sparse presence, interval ordering and failure priority remain
  unchanged. No cache, retained state, public API or target-specific
  implementation is added; the same code supports `netstandard2.1` and `net8.0`.
- **Containing-workload evidence:** Two serial original/candidate comparisons
  improve Trailblazer LOS medians **6.2% then 6.2% / 11.1% then 10.5% / 7.0%
  then 6.7%** for A*/100, Flow/100 and Flow/500. Final medians are **22.6 / 13.1
  / 63.8 ms**. Complete-block medians improve in both pairs, but ordinary frames
  do not establish a uniform gain. Flow/500 candidate collection falls from
  about 250 to 48 ms in separate sampled profiles whose measured roots are 3,120
  and 2,994 ms; A*/100 does not show the same inclusive reduction. Overlapping
  samples include benchmark validation and do not predict savings.
- **Required qualification:** Short-protocol Flow/100 ordinary frames above 2 ms
  increase **9 to 136**, then **43 to 75**, of 540 per capture. P95/P99 worsen
  in both pairs. A separate ten-warmup/twenty-actual pair improves LOS **7.0%**
  and complete blocks **4.1%**, but ordinary medians rise **3.1%** (0.7864 to
  0.8112 ms); block P99/maximum also slightly worsen. Neither longer capture has
  an ordinary frame above 2 ms. Keep both protocols and all tails; this is not a
  confirmed JIT cause or a universal containing-frame win.
- **Behavior coverage:** Extend the existing spatial-diagonal theory with
  translated, fractional, unequal-axis metrics in dense/sparse grids and both
  ray directions. Assert all 29 exact contacts, physical presence, continuous
  coverage and exact/one-below budgets. All eight rows pass on original source;
  deliberately omitting the Z origin fails exactly the four new rows. The final
  implementation passes all 87 focused interval-tracing tests. Independent
  correctness and Ponytail review finds no actionable issue.
- **Local verification:** Release and ReleaseLean solution builds pass with zero
  warnings/errors and both library target frameworks. All **894 tests** pass in
  each configuration, without skips, with exact **8,960/8,960 lines, 3,857/3,857
  branches and 1,118/1,118 fully covered methods**. No coverage exclusions or
  relaxed gates are added. These local source-stack checks do not replace Linux
  CI or released-package validation.
- **Evidence and disposition:** Full consuming-workload results, replay/binary
  provenance, validation and limitations are consolidated in Trailblazer's
  `docs/feature-work/benchmark-signal-hardening-backlog.md`, under the axis-only
  candidate follow-up. Ignored artifacts are in its `artifacts/benchmark005/`
  (`guided-chain-baseline*`, `guided-axis-*`, `axis-*` and
  `chain-baseline-profile-*`). This focused source improvement closes locally;
  parent `TRB-Benchmark-005` remains open because every final Flow/500 LOS frame
  still exceeds 31.25 ms.

### GF-Benchmark-007 - Ordered trace sorting repeatedly copies full interval payloads

- **Discovered/resolved locally:** 2026-09-14 UTC during Trailblazer
  `TRB-Benchmark-005`, against GridForge `847458b`.
- **Signal/change:** A Flow/500 profile attributes about 77 ms of 3,340 ms
  sampled measured-root time to interval sorting. The existing heap sift swaps
  the full interval at every level and passes comparison arguments by value.
  Carry the root once, move each selected child up once, then write the saved
  interval; take comparison arguments by readonly reference. Keep the
  comparator, child selection and exact equal-key permutation. A bounded parent
  loop replaces the open-ended loop. No public API, cache, retained memory,
  dependency, geometry or failure-order change; the implementation supports
  `netstandard2.1` and `net8.0` without target-specific code.
- **Containing-workload evidence:** Two original/candidate comparisons of
  Trailblazer's guided A*/100, Flow/100 and Flow/500 cases improve LOS medians
  **6.9% then 5.5% / 8.6% then 6.2% / 8.3% then 8.2%**, respectively. Final
  medians are **23.7 / 14.5 / 67.5 ms**. A*/100 and Flow/500 block medians
  improve in both pairs, but ordinary-frame gains do not repeat. The final
  Flow/500 profile attributes about 40 ms of 3,149 ms to sorting; these
  overlapping sampled observations include validation and are not isolated-sort
  predictions.
- **Required qualification:** Short-protocol Flow/100 ordinary medians regress
  **51.6% then 18.2%** and complete-block medians **25.7% then 11.7%**. A
  separate longer-warmed pair has ordinary medians **0.7869 to 0.7927 ms
  (+0.7%)**, LOS **15.3143 to 13.6863 ms (-10.6%)** and blocks **107.9576 to
  101.7507 ms (-5.8%)**. Retain the short regressions; do not infer a JIT cause
  or universal frame win.
- **Protocol/provenance:** Serial Windows/i7-9700K/.NET 8.0.29 local-stack
  Release, BDN 0.15.8; unchanged authored harness and default synchronous
  16-frame LOS cadence. Four short captures use three launches/case, one warmup
  and three actual 64-frame blocks/launch. Two separate Flow/100 captures use
  three launches, ten warmup and twenty actual blocks/launch, candidate then
  original. All observations/outliers are retained. Independent raw/PDB audits
  verify exact replay and zero observed allocation/GC in **366 records / 23,424
  frames**, all **378** frozen child-file hashes and only one changed runtime
  source document. This is not a randomized trial or cross-platform performance
  guarantee.
- **Behavior/validation:** New 31/32/33-cell forward/reverse traces assert every
  ordered interval and full payload. They pass the original implementation, fail
  a deliberately reversed heap comparison, and pass the final source; 83 focused
  tracing tests pass. A local ignored original/final sort diagnostic verifies 56
  exact permutations, including equal/duplicate keys and heap boundaries.
  Release and ReleaseLean each pass **890 tests**, with exact **8,957/8,957
  lines, 3,857/3,857 branches and 1,118/1,118 fully covered methods**; both
  solution builds have zero warnings/errors. Independent correctness and
  Ponytail reviews find no actionable issue. No test project or CI framework is
  added.
- **Evidence/disposition:** The coordinating Trailblazer benchmark tracker
  retains the commands and full comparison under the interval-sort follow-up.
  Evidence is in its
  `artifacts/benchmark005/guided-{prepared-prism-baseline, interval-sort-*}*`,
  profiles, mutation logs, permutation check and
  `interval-sort-final-verification`. The baseline label reflects an
  investigation, not an implemented prepared-prism cache. Close this focused
  data-movement change locally; `TRB-Benchmark-005` remains open because every
  measured final Flow/500 LOS frame still exceeds 31.25 ms. This does not close
  historical exceptions, establish Linux CI or authorize release.

### GF-Benchmark-006 - Rectangular traces enumerate and solve unnecessary geometry

- **Discovered/resolved locally:** 2026-09-13 during Trailblazer
  `TRB-Benchmark-005`, against GridForge `b19f373`.
- **Signal:** After earlier rejection/containment improvements, rectangular
  tracing still enumerates the ray's full address box and invokes general
  polygon intersection. Planar intervals occupy about 24-27% of sampled guided
  measured-root time, which also includes benchmark validation/hashing.
- **Implementation:** Keep complete-range logical candidate admission/counts,
  but narrow eligible rectangular columns to conservative closed Z ranges. Use
  actual cell centers, guarded rounding and unchanged Y candidates.
  Horizontal/vertical rays, unrepresentable arithmetic and unsupported topology
  retain the original enumeration. Canonical rectangles use closed-bound
  containment and exact slab intersection before rounding the two final
  parameters. Sparse presence, candidate order, capacity/failure precedence and
  public interval results remain unchanged; no public API/cache is added.
- **Review correction:** Preserve the original horizontal path because a
  collinear extrapolated parameter can round onto a finite endpoint. Literal
  forward/reverse regressions reproduce this old behavior. The intermediate
  `column` capture predates that correction; later captures use the hardened
  fallback. This is not the withdrawn per-edge experiment (`GF-Benchmark-005`).
- **Isolated containing-frame evidence:** Trailblazer's `distance` to `slab`
  captures change exactly one authored runtime document,
  `GridCellGeometry.NavigationBodySegment.cs`. Recheck medians improve from
  **50.049 / 35.076 / 163.764 ms** to **36.293 / 21.479 / 105.392 ms** for
  A*/100, Flow/100 and Flow/500: **27.5% / 38.8% / 35.6%** less time. All nine
  launch-level recheck and block medians improve; ordinary timing is mixed.
  Cumulative reductions also include separate FixedMathSharp changes and must
  not be attributed to GridForge alone.
- **Protocol:** Serial Windows/i7-9700K/.NET 8.0.29 local-stack Release,
  BenchmarkDotNet 0.15.8; three launches per case, one warmup and three actual
  64-frame blocks per launch. Every capture has nine successful children and 45
  records, including diagnostics. Exact signed-Int64 replay and zero frame
  allocation/GC persist. Child manifests and portable-PDB source hashes are
  independently verified. These are descriptive local comparisons, not
  randomized paired trials; no outlier is removed.
- **Validation:** Release and ReleaseLean each pass **887 tests**, with exact
  **8,957/8,957 lines**, **3,857/3,857 branches** and **1,118/1,118 fully
  covered methods**. Both solution builds have zero warnings/errors. New tests
  assert raw interval results, closed tangencies, full-domain/one-raw behavior,
  sparse results and unchanged budgets. An intentionally rounded emptiness
  comparison fails the narrow-miss regressions; the restored implementation
  passes. Independent correctness/Ponytail reviews find no actionable issues.
- **Evidence/remaining boundary:** The coordinating Trailblazer tracker retains
  the command and cumulative results under `TRB-Benchmark-005`; local evidence
  is in its `artifacts/benchmark005/guided-*`,
  `guided-final-endpoints-review-audit.json` and `reduction-verification`.
  Trailblazer full-frame acceptance remains incomplete. This closes the focused
  GridForge source change, not the broader workload signal, Linux CI,
  released-package validation or historical `GF-Issue-006` exception.

### GF-Benchmark-005 - Strictly separated edges still enter exact interval solving

- **Discovered:** 2026-09-11 during Trailblazer `TRB-Benchmark-005`.
- **Status:** Closed locally on 2026-09-11 with a **no-runtime-change
  decision**. The tested edge guard is withdrawn: its narrow touch-case gains do
  not establish enough benefit in the consuming workload to retain added
  per-edge work/state. The earlier whole-footprint rejection remains unchanged.
- **Hypothesis:** A prior guided Flow/100 sampled-thread-time profile attributes
  roughly 49.0% inclusively to tracing and 36.7% to planar interval solving
  (overlapping shares). Avoid exact intersection work for individual edges whose
  endpoints have equal nonzero widened orientation signs relative to the ray.
  Reuse consecutive signs; preserve mixed/zero contacts and the existing exact
  parameter solve. This candidate added no cache or public API.
- **Capture:** Windows/.NET 8.0.29, BenchmarkDotNet 0.15.8, local-stack Release.
  Baseline GridForge `b3e60f3`, FixedMathSharp `e8a2ab5`, plus the new benchmark
  fixture; the candidate changes only the planar-interval implementation in
  production source. Default adaptive iterations and outlier policy, three
  launches per case; all timing runs are serial. With the unreleased siblings,
  set `$env:UseLocalLsfStack = 'true'` before building and running so generated
  children also select the local stack:

  ```powershell
  dotnet build tests/GridForge.Benchmarks/GridForge.Benchmarks.csproj -c Release -f net8.0 -p:UseLocalLsfStack=true
  dotnet tests/GridForge.Benchmarks/bin/Release/net8.0/GridForge.Benchmarks.dll grid-planar-interval --filter '*' --launchCount 3 --exporters json --keepFiles --artifacts artifacts/planar-edge-baseline
  ```

  Use a distinct candidate artifact directory for a comparison; do not overwrite
  the baseline. The actual coordinated captures are under Trailblazer's
  `artifacts/benchmark005/planar-edge-{baseline,candidate}*`.

  | Case                    | BDN mean before / candidate, ns | BDN change | All-raw Actual mean change |
  | ----------------------- | ------------------------------: | ---------: | -------------------------: |
  | Flat hex crossing       |           3,070.308 / 3,094.237 |      +0.8% |                      +0.7% |
  | Flat hex vertex touch   |           3,602.272 / 3,470.694 |      -3.7% |                      -3.7% |
  | Flat hex strict miss    |                 45.441 / 47.124 |      +3.7% |                      +3.9% |
  | Pointy hex crossing     |           3,040.900 / 3,031.906 |      -0.3% |                      -0.1% |
  | Pointy hex vertex touch |           3,654.261 / 3,412.504 |      -6.6% |                      -6.7% |
  | Rectangle crossing      |           3,423.084 / 3,480.132 |      +1.7% |                      +1.7% |
  | Rectangle vertex touch  |           3,928.495 / 3,900.625 |      -0.7% |                      -0.8% |
  | Rectangle strict miss   |                 42.847 / 43.702 |      +2.0% |                      +2.1% |

- **Interpretation:** Negative means less time. BDN means use its retained,
  overhead-corrected results; all-raw means retain every Actual iteration
  without trimming or overhead subtraction. Each complete case has 45 raw
  observations. All three launch-level raw medians improve for hex touches, but
  not for all crossings. Strict misses return before the new guard: their higher
  measured times are not evidence of guard execution. Capture drift and
  code-generation effects are possibilities, not proven causes or a universal
  noise threshold. These are separate process batches, not randomized paired
  trials. Hex crossings pass through opposite vertices; rectangle crossings pass
  through edge interiors.
- **Incomplete baseline:**
  [GF-Issue-006](issue-tracker.md#gf-issue-006---planar-strict-miss-benchmark-launch-reported-a-null-reference-exception)
  excludes pointy-hex strict miss from this table. Baseline has 26 child
  executions, 25 clean exits and one failure; candidate has 27 clean exits. All
  complete cases have explicit zero allocation/GC evidence; the failed baseline
  case has unknown allocation, not zero. Two clean direct frozen-runner replays
  are separate evidence, not replacements for the failed parent-driven launch or
  a fix.
- **Containing frames:** Trailblazer's three-case guided capture has 27 actual
  64-frame blocks per version. Whole-block median changes are _*-2.3% A*/100,
  -0.5% Flow/100 and +2.3% Flow/500_*. Each case still has 36/576 frames above
  31.25 ms. Replay is exact and allocation observations are zero, but there is
  no consistent workload-level gain. The coordinating tracker retains frame and
  launch distributions; do not describe the rejected candidate as shipped
  savings.
- **Retained checks:** Eight literal interval cases cover reversed crossings,
  closing-edge entry, vertex entry/exit and exact one-sixth/five-sixths
  rounding. They pass on unchanged runtime and the candidate; all eight fail an
  intentionally incorrect whole-prism-rejection mutation. All 27 focused
  interval tests pass after restoring correct behavior. A separate frozen-binary
  differential probe compares 33,324 ordered queries across rectangle/both hex
  footprints, extreme origins/endpoints and one-raw offsets with identical
  boolean and raw interval outputs. It is characterization evidence, not an
  independent geometry oracle.
- **Final validation:** After withdrawing the guard, Release and ReleaseLean
  each pass **852 tests** with exact **8,861/8,861 lines**, **3,787/3,787
  branches** and **1,115/1,115 fully covered methods**. Both solution
  configurations build both library targets with zero warnings/errors.
  Downstream Trailblazer core/adapter matrices also pass with exact coverage.
  These are local Windows unreleased-stack checks, not Linux CI or
  released-package validation. Evidence is in the coordinating checkout's
  `artifacts/benchmark005/ray-verification`. A final restored-source
  confirmation also passes both exact Release/Lean gates and **849 Debug
  tests**, with zero build warnings/errors, under `ray-restored-gridforge`.
- **Provenance/review:** Independent code/proof and raw-evidence reviews pass.
  All 64 files in each micro child archive match their manifest. Portable-PDB
  checks identify only the intended GridForge implementation document as a
  changed authored input; all 110 GridForge and 200 FixedMathSharp authored
  documents match their corresponding guided capture. This is a rebuilt
  comparison, not a claim of identical generated native code. Runtime source is
  restored to committed HEAD.
- **Next boundary:** Keep Trailblazer `TRB-Benchmark-005` active. Measure
  repeated transformed-vertex work in FixedMathSharp containment separately;
  preserve wide arithmetic and early-exit behavior. Do not change candidate
  accounting, sparse snapshots, failure order or LOS cadence to manufacture a
  win. Neither this experiment nor clean follow-up runs resolve `GF-Issue-006`
  or `TRB-Issue-119`.

### GF-Benchmark-004 - Disjoint segment candidates reach expensive planar intersection

- **Discovered:** 2026-09-10 while measuring Trailblazer `TRB-Benchmark-005`.
- **Status:** Closed locally on 2026-09-10 for the strict disjoint-candidate
  rejection. The broader guided-frame budget remains unmet and tracked by
  Trailblazer; this is not a claim that tracing is now fast enough.
- **Evidence:** Trailblazer's real guided Flow100 frame fixture spends 1.14–1.19
  seconds on synchronized periodic blocked line-of-sight rechecks. A separate
  measured-block profile places approximately 90% inclusively in
  `GridTracer.TraceIntervalsInto`, 87% in `TryGetPlanarSegmentInterval` and 60%
  in wide point containment. Shares overlap; this is not isolated per-call cost
  or a universal host timing claim.
- **Cause:** The segment-AABB range includes many cells whose convex footprint
  lies strictly on one side of the supporting line. Exact interval math
  currently processes those false positives as well as intersecting cells.
- **Focused change:** Use existing exact widened `Vector2d.OrientationSign` for
  conservative same-side rejection, then retain the existing interval solve for
  every ambiguous/crossing/tangent/point case. Do not alter raw candidate
  enumeration, ceilings, canonical output, prism validation or failure order.
- **Matched result:** Three cases (A*/100, Flow/100, Flow/500), each with three
  launches, one warmup and three actual 64-frame blocks. Observed maximum host
  frames fall **1,250.667 -> 146.656 ms**, **1,220.792 -> 116.166 ms**, and
  **4,117.407 -> 501.471 ms**. Median whole-block times improve **85.8% / 87.0%
  / 82.4%**. Only `GridForge.dll` and its PDB differ between the 47 frozen
  before/after **parent** output files. A later provenance audit found a
  different FixedMathSharp binary in the retained generated child; parent hashes
  alone do not prove exact historical child-binary attribution. The timings
  remain recorded observations. Trailblazer's `TRB-Benchmark-005` records the
  qualification and a subsequent frozen-child control; new captures archive
  actual executed children separately. All captured replay hashes match, and all
  frame allocation/collection-change records remain zero.
- **Limits and tradeoff:** Each case still has 36/576 frames above 31.25 ms, at
  the same synchronized recheck positions. Ordinary A*/100 median increases
  **2.371 -> 2.624 ms** in this capture; retain that follow-up rather than
  claiming every frame improved. A*/500 was excluded from the repeated matrix.
  This rejection does not reduce candidate enumeration's asymptotic size.
  Trailblazer's separate `TRB-Issue-119` A* setup exception is not claimed as
  fixed by this performance change.
- **Verification:** Nineteen new cases use independent literal geometry,
  closed-contact, extreme-coordinate, finite-segment, candidate-budget and
  failure-order assertions. Release/Lean each pass **844 tests** with exact
  **8,861/8,861 lines**, **3,787/3,787 branches** and **1,115/1,115 fully
  covered methods**. Both solution configurations build both library targets
  with zero warnings/errors. An additional Debug solution run passes all **841
  applicable tests**. Downstream Trailblazer core/adapter matrices also pass
  with exact coverage. Independent code/proof and raw-evidence reviews pass.
  These are local Windows, unreleased-stack checks, not Linux/released-package
  CI.
- **Coordination:** Trailblazer's benchmark tracker owns the complete host
  protocol, remaining profile leads and retained `artifacts/benchmark004`
  evidence, including `guided-{baseline,candidate}` and `verification-final`.

### GF-Benchmark-003 — Debug Cursor/Contact Allocation Guards Fail

- **Discovered:** 2026-09-10 during extra Debug validation for
  `GF-Benchmark-002` / Trailblazer `TRB-Benchmark-003`.
- **Status:** Closed locally on 2026-09-10. The SwiftCollections-owned fix and
  focused tests are implemented, independently reviewed and validated through
  the unreleased local stack. No GridForge runtime change is required.
- **Baseline:** GridForge `0ac12155344828047f0c4f69adfa53883227d0da` with
  SwiftCollections `df71a0fad083f42a8dde528f8a0634ab8d5a5a54` reproduces the
  original four Debug failures: 818 pass, four fail, 822 total. The earlier
  pre-body-optimization counterfactual also reproduced exactly these failures;
  they are independent of `GF-Benchmark-002`.

  | Debug guard                         |                     Before | After                                                     |
  | ----------------------------------- | -------------------------: | --------------------------------------------------------- |
  | Covered-address cursor advance      |                      112 B | 0 B                                                       |
  | Filtered boundary-contact advance   |                      160 B | 0 B                                                       |
  | Unfiltered boundary-contact advance |                       48 B | 0 B                                                       |
  | Last-pair remove/readd churn        | 880 B versus 856 B control | Passes the unchanged no-incremental-allocation comparison |

- **Isolation:** Six new SwiftDictionary Debug rows measure lookup hit/miss,
  removal hit/miss/reinsert and indexer hits with `ushort` and a 96-byte
  `IEquatable<T>` key. At 256 warmed iterations, each baseline row allocates
  12,288 / 57,344 bytes respectively: two 24 / 112-byte boxes per iteration.
  Caching whether `TKey` can be null, then short-circuiting the existing
  `FindEntry`/`Remove` null guards, makes lookup/removal allocate exactly zero
  and passes all 822 original GridForge Debug tests before any GridForge test
  change. This controlled change confirms the downstream fix, including the
  churn comparison, without claiming a unique allocation stack for its net
  24-byte difference.
- **Adjacent confirmed cause:** The typed indexer still allocates one box per
  hit (6,144 / 28,672 bytes per 256 iterations) after the null-guard-only fix.
  Calling the existing object-based error helper only on a miss removes that
  successful-read boxing too. All six rows then pass at exact zero, without
  Debug exclusions, retries, forced GC or relaxed tolerances.
- **Contracts and tests:** Reference-null and empty nullable keys preserve
  lookup/removal failure, default output, comparer bypass and exception types.
  Valid nullable keys still work. Probing, comparer behavior for valid keys,
  mutation/versioning, public API and serialization are unchanged. The GridForge
  churn test now also rejects its helper's `-1` failure sentinel on the contact
  side, preventing failed add/remove operations from masquerading as low
  allocation. The allocation comparison itself is unchanged.
- **Coverage follow-up:** Initial Swift ReleaseLean coverage exposed two lines
  and three branches in cached key-view reuse, enumeration completion and
  packed-set populated-state restoration. The same gaps reproduced on unchanged
  production source. Two transport-independent behavior tests close them; no
  additional runtime change or coverage exclusion was needed. The original
  indexer also failed the new allocation regressions in that instrumented Lean
  counterfactual. Swift's complexity register records the fresh review and
  distinguishes source complexity from Coverlet's exported metric.
- **Verification:** All builds succeed and cover both runtime target frameworks.
  The Swift ReleaseLean build records one `MSB3026` file-copy retry warning; it
  succeeds on retry with zero errors. The retained matrix is not described as
  warning-free. A separate serial (`-m:1`) Swift Lean build confirmation
  succeeds with zero warnings/errors; the original warning remains in evidence.
  Tests pass without skips:
  - Swift core: 1,097 Debug / 1,099 Release / 1,071 Lean; companion: 43 each.
    Combined exact coverage is 7,527 lines / 2,530 branches / 1,278 methods in
    Debug, 5,676 / 2,522 / 1,278 in Release, 5,664 / 2,522 / 1,272 in Lean.
  - GridForge: 822 Debug / 825 Release / 825 Lean. Both Release variants retain
    exactly 8,848 lines / 3,777 branches / 1,114 fully covered methods. Debug
    tests are green; its separately recorded instrumented coverage is
    11,066/11,078 lines, 3,790/3,807 branches and 1,109/1,114 fully covered
    methods, not a claim of full Debug coverage.
  - Trailblazer: 2,467 core + 65 adapter in Release; 2,405 + 65 in Lean. Both
    retain exactly 30,842 lines / 12,089 branches / 3,011 fully covered methods.
    Existing staged Trailblazer changes were preserved.
- **Benchmark scope:** Matched serial BenchmarkDotNet ShortRun integer
  lookup/removal cases at 100 / 1K / 10K / 100K entries report zero allocation
  both before and after. These are smoke measurements, not a Release speedup,
  steady-state or tail-latency claim. The decisive evidence is the controlled
  boxing regressions and downstream Debug guards. Measurements are local Windows
  x64/.NET 8.0.29 results, not Linux CI or released-package validation.
  Standalone benchmark builds use the repository's `0.0.0` assembly identity;
  local-stack test copies use the declared `7.0.0` core identity. The two smoke
  runs use matching standalone build settings, but they are not byte-identical
  to the version-stamped downstream test binaries. No cross-binary timing claim
  is made.
- **Reproduction and evidence:** Run
  `dotnet test GridForge.slnx -c Debug -p:UseLocalLsfStack=true`; build and test
  SwiftCollections in Debug/Release/ReleaseLean and Trailblazer in both release
  configurations with the same local-stack property and each project's coverage
  runsettings. The Swift allocation cases are named
  `ValueKeyLookup_ShouldAllocateZeroAfterWarmup`,
  `ValueKeyRemoval_ShouldAllocateZeroAfterWarmup` and
  `ValueKeyIndexerHit_ShouldAllocateZeroAfterWarmup`. Trailblazer's
  `artifacts/gf-benchmark003` retains baseline and null-guard-only logs/TRX, the
  unchanged-production Lean coverage counterfactual, final matrices in
  `final-validated`, and `benchmark-baseline`/`benchmark-candidate` reports.
  Baseline setup mistakes (the benchmark project's declared TFM is `net8`, not
  `net8.0`, and an initially incorrect test constructor argument) remain in
  separate logs; they are not runtime failures or flaky-test retries.

### GF-Benchmark-002 — Disjoint Swept-Body Prisms Reach Expensive Exact Overlap

- **Discovered:** 2026-09-10, during Trailblazer's `TRB-Benchmark-003`
  follow-up.
- **Evidence:** Matched local-stack profiling attributes about 50% of sampled
  obstructed volume A* time and 66% of warm Flow acquire/sample time inclusively
  to positive body/prism overlap. These are overlapping attribution shares, not
  predicted speedups. The query already has checked whole-sweep bounds, but
  candidate and missing-neighbor checks enter expensive exact sweep math even
  when the body's and prism's bounds are disjoint.
- **Focused change:** Use the existing inclusive zero-tolerance AABB overlap
  primitive before exact positive-overlap checks. Keep candidate/prism
  validation, work debits, closure handling, sorting, physical evidence,
  capacities and failure ordering unchanged. Tangent bounds still reach exact
  geometry. No cache, retained state, public API, or FixedMathSharp change is
  needed.
- **Status:** Closed locally on 2026-09-10 for the focused body-trace change.
  Matched downstream combined-stack volume medians improve from 164.125 to
  84.491 ms for obstructed internal A*, and 3.737 to 1.273 ms for public warm
  Flow acquire/sample/dispose. Each case has 300 observations/version with 100
  warmups per launch. Allocations and reported semantic/work counters are
  unchanged. These are combined GridForge/Trailblazer results, not isolated
  per-patch attribution or a universal timing guarantee.
- **Verification:** Six new characterization rows protect both translating
  endpoints, radius and vertical extent. All 825 tests pass in Release and Lean,
  each with exactly 8,848/8,848 lines, 3,777/3,777 branches and 1,114/1,114
  fully covered methods. All 42 body-trace tests pass in Debug; the wider Debug
  failures are independently reproduced on pre-change production source and
  retained as `GF-Benchmark-003`, not fixed by the body patch. The later
  SwiftCollections follow-up above now closes that separate Debug gate.
  Independent source and downstream-evidence review found no blocking body-
  patch finding. Full evidence and provenance limits are consolidated in
  Trailblazer's `docs/feature-work/benchmark-signal-hardening-backlog.md`
  (`TRB-Benchmark-003`), with local artifacts under `artifacts/benchmark003`.
  Local results do not replace CI or released-package validation.

### GF-Benchmark-001 — Top-Level Grid Indexing Scales With Covered Hash-Cell Volume

**Discovered:** 2026-08-03  
**Source:** Gravitas mixed public sweep sparse-span investigation  
**Status:** Closed upstream and confirmed through the downstream Gravitas public
sweep

With the default 50-unit spatial-grid cell size, registering one sparse grid
whose normalized bounds span `[-100,000, +100,000]` on all three axes attempts
to visit `4,001^3`, or `64,048,012,001`, top-level hash cells before the public
Gravitas query begins. Matching the hash cell size to the grid makes the query
complete, which isolates the dominant failure to GridForge grid registration
rather than Gravitas narrow phase.

The retained design keeps ordinary grids on the fixed spatial hash, routes
automatically classified oversized grids into a fixed-point BVH, and scans
active grids when a query's empty cell volume would cost more. The internal
64-cell threshold was selected from measured 64/512/4,096 candidates.

| Workload                                | Baseline median / allocation |                         After |                  Confirmation |
| --------------------------------------- | ---------------------------: | ----------------------------: | ----------------------------: |
| Register 64 adjacent grids              |       2.073 ms / 1,126,352 B |        1.854 ms / 1,124,144 B |        1.755 ms / 1,124,144 B |
| Remove 64 adjacent grids                |          1.704 ms / 25,824 B |           1.174 ms / 17,384 B |           1.186 ms / 17,672 B |
| Register one 24-cell-per-axis grid      |       2.433 ms / 3,703,864 B |                10.1 us / 96 B |             10.0 us / 1,056 B |
| Oversized point lookup, 8/64/256 grids  |                          n/a |  93.0 / 127.7 / 163.5 ns, 0 B |  92.6 / 127.9 / 154.8 ns, 0 B |
| Oversized bounds lookup, 8/64/256 grids |                          n/a | 197.6 / 225.2 / 239.3 ns, 0 B | 200.2 / 229.2 / 248.2 ns, 0 B |

Raw matched artifacts are retained under
`artifacts/benchmarks/2026-08-03-grid-spatial-index-baseline`,
`...-two-tier-after`, and `...-confirmation`. Longer isolated ordinary point,
trace, and neighbor runs found no repeatable regression after empty-tier query
guards; caller-owned hot paths retain zero-allocation regressions. The shared
SwiftCollections key-index map now captures its callbacks once, removing the
measured per-removal delegate allocations for every hash, BVH, and octree user.
