# GridForge Agent Guide

## Purpose

GridForge is a framework-agnostic deterministic voxel-grid library for games,
simulations, tools, and server runtimes. It sits in the LSF stack after:

1. `FixedMathSharp` - deterministic fixed-point math.
2. `SwiftCollections` - low-allocation collections, pools, and query-friendly
   containers.
3. `GridForge` - explicit voxel worlds, conjoined grids, spatial queries,
   blockers, occupants, and typed partitions on voxels and scan cells.

The core design goal is to make grid-backed spatial systems scalable without
forcing every consumer to reinvent ownership, snapping, neighbor resolution,
coverage queries, or occupant indexing.

Priorities:

1. Preserve deterministic behavior across supported target frameworks.
2. Keep runtime APIs anchored to explicit `GridWorld` ownership.
3. Prefer optimized, low time-complexity code. No band-aid solutions.
4. Keep hot paths allocation-conscious and pooling-safe.
5. Keep the core library engine-agnostic. Unity integration belongs in the
   separate `GridForge-Unity` repository.
6. Prefer proven lower-stack primitives from `FixedMathSharp` and
   `SwiftCollections` before adding local math, collection, pool, or helper
   implementations.
7. Keep README, DocFX guides, tests, benchmarks, package metadata, and workflow
   behavior aligned when architecture or public API changes.

## Start Here

Read these in order before making non-trivial changes:

1. [`README.md`](README.md) for package orientation and the public-facing mental
   model.
2. [`docs/site/guides/Home.md`](docs/site/guides/Home.md), then the matching
   guide for the area being changed.
3. [`src/GridForge/GridForge.csproj`](src/GridForge/GridForge.csproj) for target
   frameworks, package variants, dependencies, and build behavior.
4. [`src/GridForge/Grids/Managers/GridWorld.cs`](src/GridForge/Grids/Managers/GridWorld.cs),
   [`src/GridForge/Grids/VoxelGrid.cs`](src/GridForge/Grids/VoxelGrid.cs),
   [`src/GridForge/Grids/Nodes/Voxel.cs`](src/GridForge/Grids/Nodes/Voxel.cs),
   and
   [`src/GridForge/Utility/GridTracer.cs`](src/GridForge/Utility/GridTracer.cs).
5. The relevant source folder under [`src/GridForge`](src/GridForge).
6. The matching test folder under
   [`tests/GridForge.Tests`](tests/GridForge.Tests).
7. [`tests/GridForge.Benchmarks`](tests/GridForge.Benchmarks) when changing
   pooling, tracing, scanning, registration, or other performance-sensitive
   behavior.

For coordinated stack changes, also check the guidance in the affected
repositories:

- [FixedMathSharp](https://github.com/mrdav30/FixedMathSharp)
- [SwiftCollections](https://github.com/mrdav30/SwiftCollections)
- [Gravitas](https://github.com/mrdav30/Gravitas) for resident coverage and physics partitions
- [Trailblazer](https://github.com/mrdav30/Trailblazer) for navigation, occupant scans and its optional Gravitas adapter
- [GridForge-Unity](https://github.com/mrdav30/GridForge-Unity)

## Source Of Truth

When code, README, and guide content disagree, prefer the code, project files,
and tests. Then update the docs that drifted.

Keep these aligned whenever behavior, public API, package shape, or developer
workflow changes:

- [`README.md`](README.md)
- [`docs/site/guides`](docs/site/guides), especially pages covering world
  ownership, tracing, scan cells, blockers, occupants, partitions, determinism,
  testing, and build workflow.
- [`docs/site`](docs/site) for the DocFX landing page, guides, navigation, and
  API build configuration.
- [`AGENTS.md`](AGENTS.md)
- [`src/GridForge/GridForge.csproj`](src/GridForge/GridForge.csproj)
- [`tests/GridForge.Tests`](tests/GridForge.Tests)
- [`tests/Consumers/NativeAot`](tests/Consumers/NativeAot)
- [`tests/GridForge.Benchmarks`](tests/GridForge.Benchmarks) when performance
  claims or hot paths change.
- Workflow files under [`.github/workflows`](.github/workflows), especially
  `build-and-test.yml`, `coverage.yml`, and `publish-nuget.yml`.

Conceptual documentation lives in `docs/site/guides` and publishes alongside the
API reference. The repository is the source of truth. There is no wiki
synchronization workflow; keep Markdown links relative and include `.md`.

## Repository Map

| Path                                                           | Purpose                                                                           | Notes                                                   |
| -------------------------------------------------------------- | --------------------------------------------------------------------------------- | ------------------------------------------------------- |
| [`src/GridForge`](src/GridForge)                               | Main library project                                                              | Multi-targets `netstandard2.1` and `net10.0`.           |
| [`src/GridForge/Configuration`](src/GridForge/Configuration)   | Grid creation input and bounds identity                                           | `GridConfiguration` is normalized by the owning world.  |
| [`src/GridForge/Generation`](src/GridForge/Generation)         | Versioned, bounded rectangular walker and shared X exits                          | Generates local floor indices for explicit publication. |
| [`src/GridForge/Grids`](src/GridForge/Grids)                   | Core world, grid, voxel, scan-cell, manager, storage, topology, and pool logic    | Highest-risk runtime area.                              |
| [`src/GridForge/Grids/Storage`](src/GridForge/Grids/Storage)   | Dense and sparse physical voxel storage                                           | Keep storage-specific layout behind `VoxelGrid`.        |
| [`src/GridForge/Grids/Topology`](src/GridForge/Grids/Topology) | Topology metrics, snapping, dimensions, and world/index projection                | Keep coordinate math deterministic and storage-neutral. |
| [`src/GridForge/Spatial`](src/GridForge/Spatial)               | Shared coordinates, directions, occupants, partitions, and awareness abstractions | Keep engine-neutral and deterministic.                  |
| [`src/GridForge/Blockers`](src/GridForge/Blockers)             | Bounds-based obstacle application over tracer coverage                            | Test stacked, edge, removal, and multi-grid cases.      |
| [`src/GridForge/Support`](src/GridForge/Support)               | Shared support types such as `BoundsKey` and `GridVoxelSet`                       | Watch pooled result lifetimes.                          |
| [`src/GridForge/Utility`](src/GridForge/Utility)               | `GridTracer` and `GridForgeLogger`                                                | Tracing changes can affect many systems.                |
| [`tests/GridForge.Tests`](tests/GridForge.Tests)               | xUnit v3 test project                                                             | Mirrors subsystem boundaries.                           |
| [`tests/GridForge.Benchmarks`](tests/GridForge.Benchmarks)     | BenchmarkDotNet project                                                           | Covers allocation and throughput-sensitive scenarios.   |
| [`docs/site/guides`](docs/site/guides)                         | Developer-facing usage and architecture documentation                             | Keep aligned with public API and workflow changes.      |
| [`docs/site`](docs/site)                                       | DocFX landing page, navigation, and API build configuration                       | Generated output stays under `docs/site/obj`.           |
| [`.assets/scripts`](.assets/scripts)                           | PowerShell release packaging helpers                                              | Requires `GitVersion.Tool` for versioned archives.      |
| [`.github/workflows`](.github/workflows)                       | CI, coverage, release, and publish automation                                     | Keep workflow names in sync across triggers.            |

Ignore generated output when reviewing or editing unless the task is explicitly
about build artifacts:

- `.vs/`
- `bin/`
- `obj/`
- `TestResults/`
- `artifacts/`
- `BenchmarkDotNet.Artifacts/`

## Technology And Build Facts

- Language: C# 14 by default; C# 11 for `netstandard2.1`
- Library target frameworks: `netstandard2.1`, `net10.0`
- Validation target framework: `net10.0`
- Test framework: xUnit v3
- Benchmark framework: BenchmarkDotNet
- Main dependencies: `FixedMathSharp`, `SwiftCollections`, and optional
  `MemoryPack`
- Library nullable context: enabled
- Test and benchmark nullable context: disabled
- Implicit usings: disabled
- XML documentation: generated for the library project
- Package generation: `GeneratePackageOnBuild` is enabled
- Configurations: `Debug`, `Release`, `ReleaseLean`
- Local prerequisites: the SDK selected by [`global.json`](global.json) and the
  runtimes targeted by tests and benchmarks
- Use `UseLocalLsfStack=true` for coordinated sibling-repository validation;
  library, tests, and benchmarks explicitly reference local Chronicler, plus
  `Chronicler.MemoryPackShim` in Lean builds.

Package variants:

- `Release` builds the standard `GridForge` package with `MemoryPack`,
  `FixedMathSharp`, and `SwiftCollections`.
- `ReleaseLean` builds `GridForge.Lean` with `GRIDFORGE_DISABLE_MEMORYPACK`,
  `FixedMathSharp.Lean`, `SwiftCollections.Lean`, and the annotation-only
  `Chronicler.MemoryPackShim` dependency.

Versioning:

- CI and release workflows use GitVersion.
- Package-mode builds without GitVersion fall back to version `0.0.0`.
- `Directory.Build.props` centralizes runtime version selection and per-library
  source identities. Local GridForge uses `0.0.0-gf-local-lsf` with
  assembly/file version `0.0.0.0`, independently of GitVersion or release
  versions.

Build CI selects pinned sibling sources on develop pushes and PRs targeting
develop; main and other branches validate released packages. A develop -> main
PR uses package mode. Preserve explicit `UseLocalLsfStack` selection through
restore/build/test, serial source builds, source/package cache separation and
GitVersion's owning checkout path. Pass
`-p:DisableTransitiveProjectReferences=true` globally on every source-mode
restore/build/test command so inferred sibling references cannot lose explicit
assembly identities; CI sets it to false in package mode. See
[branch-specific CI dependencies](CONTRIBUTING.md#branch-specific-ci-dependencies).

## Runtime Architecture Snapshot

The runtime is built around explicit world ownership:

- `GridWorld` owns one world's ordinary-tier lookup tuning, active grid bucket,
  bounds tracker, adaptive two-tier spatial index, maximum topology cell edge,
  occupant registration registry, versioning, lifecycle, and world-level events.
  Oversized grids are routed to the secondary fixed BVH automatically.
- `GridConfiguration` carries per-grid storage and topology intent through
  `GridLayout`, `GridTopologyKind`, and `GridTopologyMetrics`.
- `GridRegistrationDefinition` adds an immutable ordinal name and signed
  priority to the existing configuration wire type. Keep the unique-name index
  and the unique-geometry view coherent at lifecycle publication. Retain the
  world token, slot and generation for exact bindings across slot reuse.
- Position queries rank containing grids by descending priority and ascending
  live slot before checking presence. Ordinary sampled traces, voxel bounds and
  radius scans mask whole congruent rectangular cells, including sparse holes.
  Use explicit resident queries for blockers and independent physics bodies.
  PickPhysicalCell includes the closed outer half-cells. GetCellVisibility
  checks a generation-scoped address against masks within a hard probe limit.
- Bounded resident contacts include topology addresses throughout sparse grids.
  Effective contacts require two visible physical cells. Keep visibility probes
  resumable and charge them against the candidate budget. Trailblazer accounts
  for the resident cursor allocation separately from effective query state.
- Keep MemoryPack field numbers stable on configuration, layout and registration.
  Append new fields and keep the numbered save fixtures stable. A managed layout
  reference keeps MemoryPack from serializing the configuration as raw memory.
- `VoxelGrid` owns one grid's snapped bounds, dimensions, topology instance,
  dense or sparse physical voxel storage, scan-cell overlay, active scan-cell
  set, neighbor relationships, obstacle count, occupancy summary, and grid
  version.
- Dense storage materializes every in-bounds topology-local voxel. Sparse
  storage uses bounds as an address space and materializes only configured
  voxels. `GridConfiguration.Layout` owns storage kind, sparse block
  edge and independent scan dimensions. `VoxelGrid.ScanCellDimensions`
  counts local addresses per axis in one region. `ScanCellCounts` counts
  regions across the grid. Use the shared projection and
  `TryGetScanCellRange` for clipped address bounds on both topologies.
  Validate scan and block map counts separately. A sparse scan cell lives from
  its first configured voxel through its last, regardless of occupancy or
  block turnover. Preserve both maps through voxel teardown callbacks.
- `Voxel` owns local and world-scoped identity, obstacle state, occupant count,
  partitions, boundary awareness, world position, and neighbor query
  entrypoints.
- `ScanCell` stores occupant buckets grouped by `WorldVoxelIndex` and ticketed
  occupant entries for efficient removal and exact lookup. Its optional
  `ScanCellPartition` provider is independent of active occupancy. Preserve
  `WorldScanCellIndex` materialization through sparse block changes. The
  grid shares one `ScanCellOwner` for synchronization and lifetime data.
  Preserve that owner through detached callbacks, even during nested grid reuse.
- `GridTracer` converts lines and bounds into covered voxels or scan cells
  across the active grids in one `GridWorld`.
- Native planar navigation-body traces either use explicit ordered
  generation/layer selections or discover resident grids at an embedding Y for
  priority-selected rectangular coverage. Both preserve closed endpoint versus
  strict swept coverage and treat existing scratch/output capacities as hard
  ceilings. They hold world read -> committed-change locks for the bounded
  proof; do not introduce grid obstacle/occupant locks or host callbacks inside
  that scope.
- `GridObstacleManager` mutates obstacle state and emits obstacle events.
- `GridOccupantManager` manages each world's lazily created occupant registry,
  add/remove flows, ticket lookup, and occupant events. Ordinary reset clears
  records for reuse; deactivation atomically detaches the registry before
  clearing it. Occupant mutation takes the world change lock, then the grid
  occupant lock, then the captured registry lock. On add/remove admission, read
  host identity getters before locking and publish callbacks after unlocking.
- `GridDiagnosticSession` observes its world. Publish exact occupant and
  obstacle dirt after global manager callbacks and before eligible voxel-local
  handlers.
- `GridScanManager` performs radius and typed scans through the scan-cell
  overlay.
- `Blocker`, `BoundsBlocker`, and `AreaBlocker` translate world-space boxes or
  layer-locked X/Z areas into obstacle application and removal.
- Use `IVoxelOccupant` for registrations and `VoxelPartition` or
  `ScanCellPartition` for typed attachments. Keep consumer role lists
  and collision policy outside GridForge.

The library supports a single grid, many conjoined grids, and dynamic
load/unload patterns. Higher-level hierarchy should live above GridForge unless
there is a concrete reason to add it to the core API.

## Determinism Rules

Any change that affects snapping, lookup, iteration order, identity, tracing,
storage layout, topology projection, sparse mutation, neighbor resolution,
blocker coverage, occupant registration, scan ordering, or pooled lifetime is
high risk.

Always prefer:

- `Fixed64`, `Vector2d`, and `Vector3d` over `float`, `double`, or
  `System.Numerics` in deterministic runtime paths.
- Existing `FixedMathSharp` helpers for deterministic math and conversions
  before adding local equivalents.
- Stable ordering when traversing grids, voxels, scan cells, occupants,
  blockers, partitions, or pooled collections.
- Explicit `GridWorld` ownership over hidden process-global state.
- `WorldVoxelIndex` for voxel identity and `WorldScanCellIndex` for one
  materialization of a region. Resolve captured identities after edits.
  A reused local key can refer to a different region.
- Exact assertions in tests for snapped coordinates, identity, and event data.

Avoid introducing:

- wall-clock time, background scheduling, or nondeterministic random behavior in
  runtime logic.
- platform-specific hash-order dependencies.
- floating-point conversions in core spatial math unless the boundary is
  explicit and tested.
- engine-specific assumptions in the core library.

## Performance And Pooling Guidance

Always prefer optimized, low time-complexity code. No band-aid solutions.

Likely hotspots include:

- `GridWorld.TryAddGrid`, `TryRemoveGrid`, lookup, adaptive spatial-index
  registration, and neighbor updates.
- `VoxelGrid` generation, reset, same-topology neighbor linking, and scan-cell
  generation.
- Dense and sparse voxel storage construction, lookup, enumeration, and runtime
  sparse add/remove.
- Topology normalization, world/index conversion, and coverage math.
- `GridTracer` line, bounds, and scan-cell coverage.
- `GridScanManager` radius scans and caller-owned result paths.
- `GridOccupantManager` registration tracking, active scan-cell bookkeeping, and
  remove flows.
- `Blocker` apply/remove paths and covered voxel caching.

Rules:

- Choose data structures by access pattern and time complexity.
- Prefer `SwiftCollections` concrete collections over `System.Collections`
  concrete collections in runtime code and tests that mirror runtime hot paths.
  Arrays are still appropriate for fixed-size or contiguous indexed storage.
- Use existing pools where the surrounding code already does.
- Check `FixedMathSharp` and `SwiftCollections` for existing primitives before
  writing custom math, collection, pooling, sorting, hashing, or capacity
  helpers.
- Use bit flags or bit masking for compact combinable state when it improves
  performance or clarity; avoid binary enums that cannot grow or compose.
- Apply `[MethodImpl(MethodImplOptions.AggressiveInlining)]` to tiny hot-path
  helpers, properties, and forwarding methods when it matches surrounding code.
- Release rented collections in `finally` blocks when enumeration or user code
  can exit early.
- Do not retain pooled arrays, lists, sets, scan cells, voxels, or
  `GridVoxelSet` results beyond their documented lifetime.
- Benchmark changes that touch pooling, tracing, scan flow, registration, or
  other allocation-sensitive paths. When testing
  [partition prewarming](docs/site/guides/Occupants-and-Partitions.md#attach-a-scan-cell-partition),
  measure setup, sparse materialization and first overflow separately from
  warmed movement. Keep lazy allocation available to other hosts.
- Avoid LINQ in hot paths unless the surrounding code already accepts the cost
  and benchmarks support it.

## Code Style And API Guidance

Match the surrounding file style instead of imposing a new one.

For parity across planar and spatial queries, topologies, or storage kinds,
first reuse existing types and logic whose contracts match. Share enums,
policies, validation, and traversal logic at their common owner when semantics
match. Keep specialized code where geometry, storage, or lifecycle requires it.
Dimensional naming or matching file structure alone does not justify
duplication. Verify shared changes through the affected query, topology, and
storage callers.

- Add explicit `using` directives. `ImplicitUsings` is disabled.
- The library project enables nullable analysis; tests and benchmarks disable
  it. Follow the project being edited.
- `.editorconfig` disables implicit `new(...)`; prefer explicit construction.
- Document the public API with XML comments. Give every public and internal
  type a `<summary>` on its primary declaration. For partial types, use
  `<content>` on each companion declaration to explain the responsibility
  of that file. Keep the type summary on the primary declaration only.
- Preserve existing `#region` organization in files that already use it.
- Route diagnostics through `GridForgeLogger`, not ad hoc console output.
- Keep interfaces small, deterministic, and engine-agnostic.
- Do not add compatibility adapters or wrapper APIs just to avoid fixing a weak
  design.
- Give each namespace-level type/delegate its own file. Public/internal nested
  types use companion files while retaining nested CLR identities and generic
  constraints; private nested helpers may remain with their owner.
- Authored C# files under `src` carry the MIT header with the current filename.
  Test and benchmark files under `tests` do not carry license headers.
- Use the explicit cleanup/check commands in [CONTRIBUTING.md](CONTRIBUTING.md);
  exclude generated output and validate both target frameworks after formatting.

## Testing Expectations

Run tests whenever behavior changes:

```bash
dotnet restore GridForge.slnx
dotnet build GridForge.slnx --configuration Debug
dotnet test GridForge.slnx --configuration Debug --no-build
```

CI validates both `Release` and `ReleaseLean` on Ubuntu and Windows:

```bash
dotnet test GridForge.slnx --configuration Release
dotnet test GridForge.slnx --configuration ReleaseLean
```

Require 100% reported line, branch and executable-method coverage of the
`GridForge` assembly in both configurations. Collect coverage from
`tests/GridForge.Tests/GridForge.Tests.csproj` using its `coverlet.runsettings`,
then run `.assets/scripts/assert-full-coverage.ps1` against fresh results for
each configuration. The gate runs in every Windows/Linux build/test lane and
before Pages publication; sibling assemblies remain outside this coverage scope.
The complexity exception register justifies complexity only and cannot waive
reported coverage gaps. Add behavioral tests for reachable paths, or prove and
remove unreachable runtime branches; do not retain uncovered guards or add
exclusions. See [coverage validation](CONTRIBUTING.md#coverage-validation).

For changes to registration, serialization, fixed-point lookup, scans or
tracing, run the
[NativeAOT replay](docs/site/guides/Testing-and-Benchmarking.md#nativeaot-replay)
in both profiles. Keep loads independent of saves and persist host inputs only.

Run benchmarks when changing pooling, tracing, scan cells, occupant
registration, blocker application, grid registration, neighbor caching, or other
performance-sensitive paths:

```bash
dotnet run --project tests/GridForge.Benchmarks/GridForge.Benchmarks.csproj -c Release -- list
dotnet run --project tests/GridForge.Benchmarks/GridForge.Benchmarks.csproj -c Release -- all --filter '*'
dotnet run --project tests/GridForge.Benchmarks/GridForge.Benchmarks.csproj -c Release -- sparse-voxel-grid --filter '*SparseVoxelGridBenchmarks*'
```

Test guidance:

- Prefer explicit `GridWorld` creation in new tests.
- Use `GridWorldTestFactory` when it keeps setup clear and consistent.
- Many tests use `[Collection("GridForgeCollection")]` to isolate shared logger
  or compatibility state.
- Prefer deterministic coordinates and exact assertions over fuzzy tolerances.
- If you change tracing, blockers, occupancy, scan cells, grid registration,
  neighbor handling, snapping, storage, topology, sparse mutation, or identity
  behavior, update or add tests in the closest matching folder.

## Documentation Expectations

Update docs in the same change when user-facing behavior, public API, package
shape, or workflow behavior changes.

High-value pages:

- [`docs/site/guides/Home.md`](docs/site/guides/Home.md)
- [`docs/site/guides/Getting-Started.md`](docs/site/guides/Getting-Started.md)
- [`docs/site/guides/Core-Concepts.md`](docs/site/guides/Core-Concepts.md)
- [`docs/site/guides/Architecture-Overview.md`](docs/site/guides/Architecture-Overview.md)
- [`docs/site/guides/Sparse-Grid-Storage.md`](docs/site/guides/Sparse-Grid-Storage.md)
- [`docs/site/guides/GridTracer-and-Coverage.md`](docs/site/guides/GridTracer-and-Coverage.md)
- [`docs/site/guides/Scan-Cells-and-Query-Flow.md`](docs/site/guides/Scan-Cells-and-Query-Flow.md)
- [`docs/site/guides/Blockers-and-Obstacles.md`](docs/site/guides/Blockers-and-Obstacles.md)
- [`docs/site/guides/Occupants-and-Partitions.md`](docs/site/guides/Occupants-and-Partitions.md)
- [`docs/site/guides/Repository-Layout-and-Build.md`](docs/site/guides/Repository-Layout-and-Build.md)
- [`docs/site/guides/Testing-and-Benchmarking.md`](docs/site/guides/Testing-and-Benchmarking.md)

Keep README engaging and concise; put deep subsystem detail in the DocFX guides.
Use diagrams and short sections where they clarify ownership or query flow. Keep
completed feature-work records historical and current guides evergreen.

New feature-work plans use descriptive filenames without a date prefix and
record `**Opened:** YYYY-MM-DD` directly below the title. Preserve historical
completed-plan filenames and update links when renaming planned records.

The DocFX site under [`docs/site`](docs/site) is the branded API and discovery
surface. Keep its GridForge icon, blue/cyan custom template, GitHub header link,
namespace overviews, Unity adapter links, and landing-page routes intact. Build
it from the Release `net10.0` assembly with warnings treated as errors;
generated content under `docs/site/obj` is disposable.

For XML documentation passes, follow
[public XML contracts](CONTRIBUTING.md#public-xml-contracts). The site consumes
only the Standard Release `net10.0` assembly and adjacent XML; separately audit
both target frameworks in Release and ReleaseLean. Reconcile authored public and
protected declarations with emitted XML and generated members, accounting for
partial declarations, synthesis, and target-specific serializer APIs. Verify
`inheritdoc` in rendered output; private-field event comments do not resolve in
the current assembly-based DocFX input. Keep runtime fixes and regression tests
outside a documentation-only pass.

[`docs/feature-work/issue-tracker.md`](docs/feature-work/issue-tracker.md) and
[`docs/feature-work/benchmark-signal-hardening-backlog.md`](docs/feature-work/benchmark-signal-hardening-backlog.md)
are evergreen operational trackers, not completed plans. Preserve stable issue
and signal IDs, verify each next-ID counter against Git history, and never reuse
an ID after resolution, closure, promotion, or removal.

## Common Change Patterns

### Adding Core Grid Behavior

- Start in `src/GridForge/Grids`.
- Decide whether the behavior belongs at world, grid, voxel, scan-cell, query,
  storage, topology, or manager level.
- Check interactions with snapping, spatial indexing, pooling, versioning,
  events, neighbor resolution, storage kind, topology metrics, and identity
  tokens.
- Add or update tests under `tests/GridForge.Tests/Grids` or
  `tests/GridForge.Tests/Utility`.

### Adding Blocking Or Coverage Behavior

- Start in `src/GridForge/Blockers` or `src/GridForge/Utility/GridTracer.cs`.
- Reuse existing tracer and blocker patterns where possible.
- Test single-grid, multi-grid, edge, stacked, cached, uncached, apply, remove,
  sparse configured-only coverage, runtime sparse add reconciliation, and
  reapply cases.

### Adding Occupant Or Partition Behavior

- Start in `src/GridForge/Spatial`, `src/GridForge/Grids/Managers`, or
  `src/GridForge/Grids/Nodes/Voxel.cs`, depending on the responsibility.
- Keep single-parent attachment, parent assignment and callback ordering in
  GridForge. `VoxelPartition` and `ScanCellPartition` share the attachment
  lifecycle and exact-type provider. Subclasses own their payload and hook side
  effects. A pooled partition becomes available after withdrawal and completion
  of its active add and removal hooks.
- Verify registration, removal, scan-cell ticketing, active scan-cell tracking,
  callback failure behavior, and blocked voxel behavior. Keep physical
  geometry fixed when varying block or scan dimensions. At fixed scan
  dimensions, storage changes must preserve scan order. When regrouping
  changes raw order, check registration multiplicity and caller decisions.
  Keep scan dimensions identical across lockstep peers.
- Add tests around attach/remove behavior and grid mutation side effects.

## Release And Packaging Notes

- `src/GridForge/GridForge.csproj` packages the library on build.
- Build outputs include `.nupkg` and `.snupkg` under the configured output path.
- `.assets/scripts/set-version-and-build.ps1` builds both `Release` and
  `ReleaseLean` and writes release archives under `artifacts/releases`.
- `.github/workflows/publish-nuget.yml` validates release tag version, builds
  both package variants, checks for exactly four package artifacts, uploads the
  package artifact, and publishes `.nupkg` files to NuGet.
- `.github/workflows/coverage.yml` builds the DocFX site and publishes coverage
  beneath `/coverage` in the same GitHub Pages artifact.
- Coverage deployment depends on the `build-and-test` workflow name; update its
  trigger and README badges if that name changes.

## Pitfalls To Avoid

- Reintroducing hidden process-wide grid state.
- Treating `GridIndex` alone as durable cross-system identity.
- Assuming pooled collections or query results can be retained indefinitely.
- Bypassing snapping or fixed-point conversions in core spatial logic.
- Reintroducing world-level cell geometry instead of per-grid topology metrics.
- Assuming `VoxelGrid` storage is always dense or that `VoxelGrid.Voxels` is a
  public storage-neutral surface.
- Treating missing sparse voxels as empty dense voxels.
- Breaking `ReleaseLean` by referencing `MemoryPack` without a guarded path.
- Adding Unity or engine-specific code to the core library.
- Changing synchronization around shared mutable state without tests and a clear
  reason.
- Editing generated output under `bin`, `obj`, `TestResults`, `artifacts`, or
  `BenchmarkDotNet.Artifacts`.
- Updating README examples without checking source and tests.

## Recommended Workflow

1. Read the README, the relevant guide, the project file, and nearby source and
   tests.
2. Decide whether the change affects determinism, global state, identity,
   pooling, storage, topology, package variants, or docs.
3. Make the smallest coherent change that fits existing architecture.
4. Check lower-stack libraries for existing primitives before adding local
   helpers.
5. Add or update focused tests for behavior changes.
6. Run build and test commands appropriate to the risk.
7. Run benchmarks for performance-sensitive changes.
8. Mention any warnings, global-state considerations, package-variant risk, or
   untested edge cases in the handoff.

Keep this document current when solution layout, build flow, package variants,
documentation publishing, storage/topology boundaries, or core architecture
changes.

## Shared Diagnostics Ownership

Use the independent `Chronicler.Diagnostics` package for diagnostic channels,
lazy logging handlers, and `ChronicleGuard` guards. It does not depend on
`Chronicler.Core`. Keep library-specific channels, formatters, and logger
facades in their owning library. `UseLocalLsfStack=true` selects the sibling
diagnostics project; standard and Lean builds use the same diagnostics package.

Do not stage, commit, tag, push, publish packages, change repository settings,
or create releases unless explicitly requested. Preserve unrelated dirty files
and leave cleanup changes unstaged for review.
