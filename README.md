# GridForge

![GridForge Icon](https://raw.githubusercontent.com/mrdav30/GridForge/main/icon.png)

[![Build](https://github.com/mrdav30/GridForge/actions/workflows/build-and-test.yml/badge.svg?branch=main)](https://github.com/mrdav30/GridForge/actions/workflows/build-and-test.yml)
[![Coverage](https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fmrdav30.github.io%2FGridForge%2Fcoverage%2FSummary.json&query=%24.summary.branchcoverage&suffix=%25&label=coverage&color=brightgreen)](https://mrdav30.github.io/GridForge/coverage/)
[![NuGet](https://img.shields.io/nuget/v/GridForge.svg)](https://www.nuget.org/packages/GridForge)
[![License](https://img.shields.io/github/license/mrdav30/GridForge.svg)](https://github.com/mrdav30/GridForge/blob/main/LICENSE)
[![Docs](https://img.shields.io/badge/docs-guides%20%26%20API-00a9d6)](https://mrdav30.github.io/GridForge/)
[![Discord](https://img.shields.io/badge/discord-join%20community-5865F2?logo=discord&logoColor=white)](https://discord.gg/mhwK2QFNBA)

GridForge gives .NET game, simulation, and tooling developers deterministic
voxel worlds. Use fixed-point coordinates to snap positions and query
rectangular or hex-prism cells. Store full volumes or sparse regions and stream
neighboring grids into an explicit `GridWorld`.

- Register layers with priorities for terrain and overlays.
- Trace lines and shapes, track nearby occupants, and apply blockers.
- Attach typed state to voxels and inspect grid geometry and changes with
  engine-neutral diagnostics.

## Get started

```bash
dotnet add package GridForge
```

GridForge targets .NET Standard 2.1 and .NET 10. Choose one profile per
application. [GridForge](https://www.nuget.org/packages/GridForge) supports
MemoryPack, and [GridForge.Lean](https://www.nuget.org/packages/GridForge.Lean)
keeps the grid and JSON APIs without the MemoryPack runtime.

- [Create your first world and find a voxel](https://mrdav30.github.io/GridForge/guides/Getting-Started.html)
- [Browse the guides and examples](https://mrdav30.github.io/GridForge/guides/Home.html)
- [Read API contracts](https://mrdav30.github.io/GridForge/api/GridForge.html)
- [Upgrade an existing application](https://github.com/mrdav30/GridForge/blob/main/docs/MIGRATION.md)

Unity authoring and visualization are available in
[GridForge-Unity](https://github.com/mrdav30/GridForge-Unity).
