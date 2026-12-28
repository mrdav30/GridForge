# Hexagonal voxel tracing

**Opened:** 2026-12-27

**Status:** Completed locally on 2026-12-27.
[GF-Benchmark-020](../benchmark-signal-hardening-backlog.md#gf-benchmark-020)
and [GF-Issue-026](../issue-tracker.md#gf-issue-026) are closed.

## Scope and acceptance

Improve flat and grouped voxel bounds coverage for both hex orientations.
Keep ordinary world ownership distinct from all-layer resident results.
For each grid preserve the ordered physical identities in Q, layer, R order,
including sparse holes and live edits. Use the actual quantized center and
closed horizontal bounds expanded by the grid radius. Clip Y before snapping
out to layers. Keep scan cells, sampled lines, navigation traces and metered
address selection and charges unchanged. Do not change public APIs.

Use GridForge `1c1f3a6` and Gravitas `ee5ee96b`. Run isolated Release
builds with `UseLocalLsfStack=true` and the Gravitas workflow pins.
Compare the same driver with only GridForge swapped. Separate setup from
warm queries. Record time, thread cycles, allocations, result counts and
order. Require repeatable integrated improvements with no new warm
allocations, replay drift or demonstrated control regression. Retire trials
that fail those checks.

## Implementation plan

1. **Measure HEAD.** Compare pointy and flat grids with a rectangular
   control. Exercise moving bounds and larger areas across 1, 4 and 16
   layers, dense storage and two sparse densities. Time complete Gravitas
   steps for both discrete off-center layouts.
2. **Select rows once.** Isolate horizontal selection from materialization.
   Reuse one contiguous R interval across layers at each Q. Check row order,
   overrides, grid removal and immediate replacement before expanding.
3. **Project bounds.** Compare the padded four-corner envelope with direct
   selection from the forward lattice. Exercise odd raw widths, translated
   origins, exact faces, raw neighbors, reversed bounds and clipped layers.
   Keep the conservative envelope for callers that count inspected addresses.
4. **Skip sparse holes.** Compare address probes with existing ordered
   storage. Check empty grids, block crossings, sparse add/remove and narrow
   queries in large domains. Avoid new indexes.
5. **Validate and hand off.** Repeat matched timings, compare ordered
   outputs and host replay, run both package profiles on Windows and Linux
   x64 with coverage and NativeAOT, review changes and record the decision.

## Phases 1–3 — Finding the work

Measured the unmodified provider first. The initial pilot overlapped
Trailblazer tests, so the decision uses a separate series with interleaved
baseline processes. A one-layer moving box still paid for four inverse
projections, an address apron and a physical center test at every candidate.
More layers repeated the horizontal test.

In exploratory pointy-top runs, trimming candidate rows by probing their
endpoints cost 300 µs for 256 one-layer queries against 212 µs initially.
It helped at 16 layers (2,527 to 415 µs). Direct projection took 47 and
160 µs respectively, so the endpoint search was retired.

The retained path uses the grid's quantized width and row step. Inverting
the rounded local half-column coordinate includes an exact half tie only
for an even result. Counting in 64 bits accommodates more than 2³¹ half
columns. Intersecting with the grid first bounds Q, then yields one R
interval per Q. Before clipping, the expanded span covers at least one
straight step and both half-column parities. A clipped single half column
at the extreme can admit only its matching corner. Dense rows use the
existing contiguous copy. Derived result lists keep live address checks
because an override can edit or replace a grid.

## Phase 4 — Sparse storage

The existing configured list is ordered by Q, layer, R. Seeking each row
in that list can jump over empty columns and layers without allocating.
A whole-column scan looked faster in a short fixture (67 versus 195 µs
for four wide 16-layer pointy queries at stride 8). A narrow query could
still read every unrelated R in a long column. Keep bounded seeks. Probing
each address took 731 µs in the same exploration.

### Sparse removal regression

[GF-Issue-026](../issue-tracker.md#gf-issue-026) was found during review.
Reproduced against `1c1f3a6` in Windows x64 Release on both topologies.
Configure sparse addresses (0,0,0), (1,0,0), (2,0,0). Remove the middle
address and enumerate. The final entry was a reset voxel with world ID
zero in place of the live neighbor. The block returned the removed object
to the pool before the ordered cache searched for its address. Detach
first, remove from the ordered cache and closest-voxel tree while identity
is live, then reset and release. The regression checks both neighbors and
reinsertion. The hex callback case checks the next trace after edits.

```powershell
dotnet test tests/GridForge.Tests -c Release --filter "FullyQualifiedName~SparseGrid_RemovingMiddle|FullyQualifiedName~HexBoundsCoverageTests"
```

## Phase 5 — Measurements

Windows x64, .NET 10 Release, logical CPU 4, tiering disabled. Six paired
processes per variant with alternating launch order and reversed case order
in half the pairs. Only the provider DLL changed. Values are medians of
process p50s (upper middle sample in each sorted process). Times below
cover the entire batch. The maintained benchmark
reports per query with `OperationsPerInvoke`.

```powershell
dotnet run --project tests/GridForge.Benchmarks -c Release -f net10.0 -p:UseLocalLsfStack=true -- hex-bounds --filter '*HexBoundsBenchmarks*'
```

Unit radius and layer height, scan size 4. Query 256 moving 1×1 boxes
or four 32×32 boxes at 1, 4 and 16 layers. Sparse fixtures select addresses
from 40×16×40 using (Q + 3 × layer + 5 × R) modulo stride. Mirror the
horizontal coordinates between orientations. The comparison driver warms
16 batches and measures 32. All 36 hex cases improved in all six pairs on
both time and thread cycles. Median elapsed savings ranged from 77.9% to
95.5%. Counts and ordered address hashes matched across all 42 cases
including six rectangular controls. Every timed candidate batch recorded
zero thread bytes. One baseline batch recorded 2,368 B. All 36 maintained
benchmark cases separately returned their baseline counts.

| Batch | Storage | Layers | Pointy µs before → after | Flat µs before → after |
| --- | --- | ---: | ---: | ---: |
| Moving | Dense | 1 | 212.8 → 47.1 | 222.3 → 46.0 |
| Moving | Dense | 16 | 2,236.9 → 159.8 | 2,174.9 → 157.4 |
| Wide | Dense | 16 | 604.6 → 37.4 | 585.2 → 26.2 |
| Wide | Stride 8 | 16 | 1,213.0 → 171.4 | 1,260.0 → 111.9 |
| Wide | Stride 64 | 16 | 836.8 → 96.7 | 840.0 → 55.8 |

### Gravitas step control

Use 1,024 awake discrete spheres of radius 0.5 on a 32×32 lattice at
spacing 5. Rotate at unit angular speed with no gravity, damping, drag or
contacts. Offset the mass center by one unit or shift the body origin by
one unit with the opposite collider offset. Measure complete `Simulate`
and `LateSimulate` at 32 Hz, 17 warm steps then 48 timed per process.
Within each case all final replay hashes and sampled centers matched.
No timed step allocated on the measured thread.

| Grid and layout | Step ms before → after | Million cycles before → after | Steps over 10 ms of 288 |
| --- | ---: | ---: | ---: |
| Pointy, mass | 10.89 → 8.25 | 38.70 → 29.42 | 282 → 41 |
| Pointy, origin | 10.90 → 8.24 | 38.78 → 29.43 | 273 → 27 |
| Flat, mass | 11.10 → 8.03 | 39.45 → 28.65 | 288 → 22 |
| Flat, origin | 11.02 → 8.00 | 39.29 → 28.67 | 284 → 23 |
| Rectangular, mass | 9.20 → 9.18 | 32.92 → 32.90 | 69 → 93 |
| Rectangular, origin | 9.10 → 9.35 | 32.62 → 33.20 | 66 → 105 |

The four hex rows improved in every pair. Each retained one step above
31.25 ms. These are controlled physics workloads, not a guarantee of
game capacity. The first rectangular origin series was 2.7% slower and
used more cycles in six pairs. Direct rectangular batches ranged from
6.9% faster to 1.1% slower.

### Repeat after the geometry change

Rebuilt both sides on `9f27b60` with the same Gravitas pins. For this
repeat only, mark a whole pair if the process check sees a competing build,
test or benchmark at run end. This check cannot detect every interruption.
Keep these samples separate from the six original pairs.

- Both direct repeats matched all 42 counts and ordered hashes and recorded
  zero warm bytes. One pair was flagged. In the unflagged pair, the 36
  hex batches saved 79.1–96.0% of elapsed time.
- All four pointy pairs improved. Mass and origin went from 11.62 to
  9.43 ms and 11.58 to 9.10 ms. The three unflagged flat pairs gave
  11.29 to 8.10 ms and 11.14 to 8.09 ms. Including a pair interrupted by
  Trailblazer changes flat mass to 11.36 to 11.58 ms with 21 candidate
  steps above 31.25 ms. Flat thread cycles still fell for both layouts
  in all four pairs.
- Seven unflagged rectangular pairs measured 12.26 to 11.98 ms for mass
  and 11.98 to 12.47 ms for origin. Origin cycles fell from 35.94 to
  35.73 million. With the flagged build pair included, origin measured
  12.10 to 12.09 ms. The new code runs only on hex queries or sparse
  removal. Keep the dense rectangular control for the next Gravitas pass.
- Repeating the original rectangular pair on `1c1f3a6`, four unflagged
  pairs gave 10.46 to 9.98 ms for mass and 9.79 to 9.95 ms for origin.
  Including two flagged pairs gave 10.46 to 10.10 and 9.84 to 9.99 ms.
  Origin favored the baseline on elapsed time more often. The cycle
  difference shrank to 33.63 versus 33.66 million across all six.
  The effect on rectangular origin is unresolved.

### Decision and handoff

Keep the hex changes and sparse lifetime fix. No new public dependency,
configuration or serialization state is needed. Reopen GF-Benchmark-020
if the same query batches lose the improvement, add warm allocations or
change order. After the provider lands, update the Gravitas GridForge pin
and resume GRV-Benchmark-055 at membership publication. Repeat rectangular
origin with isolated CPU time and compare partition phase cycles before
attributing a slowdown or claiming neutrality.

### Verification

Both Windows and Ubuntu under WSL ran .NET SDK 10.0.405 on x64. For each
platform and each of Release and ReleaseLean:

- On the original Gravitas dependency pins with the isolated hex change,
  GridForge passed 1,714 tests. Gravitas passed 10,242 in Release and
  10,103 in ReleaseLean. All assemblies in scope had full reported line,
  branch and executable-method coverage.
- The 14 Gravitas replay fixtures matched across the four lanes. GridForge
  NativeAOT save and load passed in both profiles, plus binary save and load
  in Release. Standard publishing emitted MemoryPack analysis warnings.
  Lean emitted none. ARM64 was outside this local matrix.
- On the amended geometry base `9f27b60` with GridForge's own provider
  pins, all 1,717 GridForge tests passed with full reported coverage.
  The combined working tree and the isolated build differ by the geometry
  changes and their tests. The amended geometry commit also passed its
  [own CI run](https://github.com/mrdav30/GridForge/actions/runs/52222428604).

A separate differential run against `9f27b60` matched ordered results for
32,768 boxes across both orientations, both storage kinds and eight radii
from one raw unit through just over one world unit. It included reversed
corners, padding and raw-unit offsets on both sides of cell edges. Focused
tests also use physical centers as an independent oracle, translated
nearest-even ties, grouped output, grid replacement and a sparse domain
with 1.2 billion intervals. Independent reviews checked projection,
ordering, callback lifetimes, the removal fix and the timing arithmetic.
Formatting, DocFX warnings-as-errors and rendered link checks passed.
