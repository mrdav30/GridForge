---
title: GridForge
description: API reference and guides for deterministic rectangular and hex-prism voxel worlds, spatial queries, blockers, occupants, and diagnostics.
---

<div class="gf-hero">
  <p class="gf-kicker">DETERMINISTIC VOXEL WORLDS FOR .NET</p>
  <h1>Build space your simulation can trust.</h1>
  <p>GridForge turns fixed-point world space into explicit, streamable voxel
  worlds with topology-aware lookup, coverage, blockers, occupants, and
  diagnostic geometry.</p>
  <div class="gf-actions">
    <a href="xref:GridForge">Browse the API</a>
    <a href="guides/Getting-Started.md">Get started</a>
  </div>
</div>

## Shape the world you need

<div class="gf-card-grid">
  <div class="gf-card">
    <h3><a href="xref:GridForge.Grids.GridWorld">Explicit worlds</a></h3>
    <p>Own one grid, many conjoined grids, or a changing set of streamed regions
    without process-global runtime state.</p>
  </div>
  <div class="gf-card">
    <h3><a href="xref:GridForge.Grids.Topology">Rectangular or hex</a></h3>
    <p>Choose deterministic rectangular-prism or hex-prism topology and metrics
    independently for each grid.</p>
  </div>
  <div class="gf-card">
    <h3><a href="xref:GridForge.Grids.Storage">Dense or sparse</a></h3>
    <p>Materialize every addressable cell or only the physical voxels your world
    actually contains.</p>
  </div>
</div>

## Query, mutate, and observe

<div class="gf-card-grid">
  <div class="gf-card">
    <h3><a href="xref:GridForge.Utility.GridTracer">Trace and cover</a></h3>
    <p>Resolve lines, boxes, and flat XZ areas into topology-aware voxel or
    scan-cell coverage across active grids. Query bounded exact intervals or
    observe complete rectangular slabs without shortening the original segment.
    Prove native planar circle/capsule coverage over explicit eligible layers.</p>
  </div>
  <div class="gf-card">
    <h3><a href="xref:GridForge.Blockers">Block and occupy</a></h3>
    <p>Stack world-space blockers, register dynamic occupants, scan nearby
    results, and attach typed voxel-local partitions.</p>
  </div>
  <div class="gf-card">
    <h3><a href="xref:GridForge.Diagnostics">Build adapters</a></h3>
    <p>Project physical cells, sparse holes, topology geometry, and dirty changes
    into engine tools without moving rendering into the core.</p>
  </div>
</div>

## Package family

Both packages target .NET Standard 2.1 and .NET 10. Choose one profile per
application.

<div class="gf-package-table">

| Package                                                         | Serialization profile                       |
| --------------------------------------------------------------- | ------------------------------------------- |
| [GridForge](https://www.nuget.org/packages/GridForge)           | Standard with MemoryPack and JSON support   |
| [GridForge.Lean](https://www.nuget.org/packages/GridForge.Lean) | JSON support without the MemoryPack runtime |

</div>

Unity projects can use the maintained
[GridForge-Unity packages](https://github.com/mrdav30/GridForge-Unity) for scene
authoring, inspectors, gizmos, logging, and samples.

## Join the community

Ask questions, share what you’re building, and talk with other LSF developers.

<div class="gf-actions mb-4">
  <a href="https://discord.gg/mhwK2QFNBA"><i class="bi bi-discord me-2" aria-hidden="true"></i>Join us on Discord</a>
</div>

## Guides

- [Get started](guides/Getting-Started.md) with a world and a first voxel.
- [Choose topology and storage](guides/Core-Concepts.md) for your spatial model.
- [Trace coverage](guides/GridTracer-and-Coverage.md), apply
  [blockers](guides/Blockers-and-Obstacles.md), and
  [scan occupants](guides/Scan-Cells-and-Query-Flow.md).
- [Integrate exact geometry and navigation](guides/Cell-Geometry-and-Navigation.md)
  with explicit budgets, identities, and revision checks.
- [Build diagnostic tools](guides/Grid-Diagnostics-and-Geometry.md) without an
  engine dependency.

## Part of the LSF ecosystem

GridForge provides voxel worlds, spatial queries, and cell-level state for the
Lockstep Simulation Framework ecosystem:

- [Chronicler](https://github.com/mrdav30/Chronicler)
- [FixedMathSharp](https://github.com/mrdav30/FixedMathSharp)
- [SwiftCollections](https://github.com/mrdav30/SwiftCollections)
- [Gravitas](https://github.com/mrdav30/Gravitas)
- [Trailblazer](https://github.com/mrdav30/Trailblazer)

## Resources

- [All guides](guides/Home.md)
- [Migration guide](https://github.com/mrdav30/GridForge/blob/main/docs/MIGRATION.md)
- [Source, issues, and releases](https://github.com/mrdav30/GridForge)
- [Unity packages and adapter API](https://mrdav30.github.io/GridForge-Unity/)
- [Core test-suite coverage](https://mrdav30.github.io/GridForge/coverage/)

The API reference is generated from the library XML documentation. The guides
explain ownership, topology, storage, pooling, query lifetimes, and common
workflows in task-oriented prose.
