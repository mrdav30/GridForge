# GridForge

![GridForge Icon](https://raw.githubusercontent.com/mrdav30/GridForge/main/icon.png)

**Deterministic voxel worlds**

[![Build](https://github.com/mrdav30/GridForge/actions/workflows/build-and-test.yml/badge.svg?branch=main)](https://github.com/mrdav30/GridForge/actions/workflows/build-and-test.yml)
[![Coverage](https://mrdav30.github.io/GridForge/coverage/badge_branchcoverage.svg)](https://mrdav30.github.io/GridForge/coverage/)
[![License](https://img.shields.io/github/license/mrdav30/GridForge.svg)](https://github.com/mrdav30/GridForge/blob/main/LICENSE)
[![Docs](https://img.shields.io/badge/docs-guides%20%26%20API-00a9d6)](https://mrdav30.github.io/GridForge/)
[![Discord](https://img.shields.io/badge/discord-join%20community-5865F2?logo=discord&logoColor=white)](https://discord.gg/mhwK2QFNBA)

GridForge gives .NET game, simulation, and tooling developers deterministic
voxel worlds. Use fixed-point coordinates to snap positions and query
rectangular or hex-prism cells. Store full volumes or sparse regions and stream
neighboring grids into an explicit `GridWorld`.

- Register layers with priorities for terrain and overlays.
- Size [sparse storage blocks](https://mrdav30.github.io/GridForge/guides/Sparse-Grid-Storage.html#choose-a-sparse-block-size) independently of [per-axis scan dimensions](https://mrdav30.github.io/GridForge/guides/Scan-Cells-and-Query-Flow.html#choose-scan-dimensions).
- Trace lines and shapes, track nearby occupants, and apply blockers.
- Attach typed state to voxels or [shared scan cells](https://mrdav30.github.io/GridForge/guides/Occupants-and-Partitions.html#attach-a-scan-cell-partition) and inspect grid changes with
  engine-neutral diagnostics.

## Install

```bash
dotnet add package GridForge
```

GridForge targets .NET Standard 2.1 and .NET 10. Compare the Standard and Lean
profiles in the
[package table](https://mrdav30.github.io/GridForge/#package-family).

Rebuild hosts and recreate saved grid settings when upgrading to the new
`GridLayout` API. For constructor, JSON and Standard binary changes see the [migration guide](https://github.com/mrdav30/GridForge/blob/develop/docs/MIGRATION.md#unreleased--grid-configuration-and-binary-saves).

## Learn more

- [Create your first world and find a voxel](https://mrdav30.github.io/GridForge/guides/Getting-Started.html)
- [Browse the guides and examples](https://mrdav30.github.io/GridForge/guides/Home.html)
- [Read API contracts](https://mrdav30.github.io/GridForge/api/GridForge.html)
- [Upgrade an existing application](https://github.com/mrdav30/GridForge/blob/main/docs/MIGRATION.md)
- [GridForge for Unity](https://github.com/mrdav30/GridForge-Unity)
- [Contributing](CONTRIBUTING.md)
