# Partition Diagnostics Plan

**Opened:** 2026-11-26

**Status:** Deferred to Unity integration. Finish the remaining GridForge
feature work and release the next core version first. Revisit the selection
handoff when updating the GridForge DLLs in GridForge-Unity. The count display
can follow when a Gravitas-aware Unity host is available. A Gravitas Unity
package is planned.

## Review outcome

**Reviewed 2026-11-28 on develop.** The first consumer is a physics readout for
**one selected physical cell** in a Unity Play Mode inspector. The existing
GridForge-Unity inspector shows the selection's position, occupancy, blockage
and boundary state. The physics readout would show how many dynamic, kinematic
and static colliders are registered here and how many dynamic colliders are
awake. The selection UI exists today. The physics-aware display is still to be
implemented in a host or companion editor assembly that references both
libraries.
[Selected-cell inspector](https://github.com/mrdav30/GridForge-Unity/blob/9d26685bac2928a4bc27a49b7b75a78028ebfb04/Build/Base/Editor/Utility/Debugging/Editor/EditorGridDebugger.cs#L148-L167)

The original probe predates the move to scan cells. Keep the physical
selection, then show the containing scan region and its membership counts.
The first implementation can stay in the tools that select and
display the cell. A generic exporter, partition enumeration API, new dirty event
or change to `VoxelPartition` can wait for a consumer that needs it.
[Partition lookup](../../src/GridForge/Grids/Nodes/ScanCell.Partitions.cs) ·
[Completed world observation work](done/world-observation-lifetimes-plan.md)

## What to display

Show a separate row for each native physics partition present, in stable 3D then
2D order. Copy four integer values while the host's physics state is stable.
Label these as **memberships in the scan cell**. They include colliders
covering other addresses in the same region. A collider can span regions,
so summing rows across regions can count it more than once.
[3D membership](https://github.com/mrdav30/Gravitas/blob/68c5b417ccdba8b376e08d3edbbfb13105036643/src/Gravitas/Partitions/3D/PhysicsPartition.cs)
·
[2D membership](https://github.com/mrdav30/Gravitas/blob/68c5b417ccdba8b376e08d3edbbfb13105036643/src/Gravitas/Partitions/2D/PhysicsPartition2D.cs)

| Inspector field | Producer property         | Meaning                                           |
| --------------- | ------------------------- | ------------------------------------------------- |
| Dynamic         | `DynamicObjectCount`      | All dynamic collider IDs, including sleeping ones |
| Awake dynamic   | `AwakeDynamicObjectCount` | Subset of the dynamic memberships currently awake |
| Kinematic       | `KinematicObjectCount`    | Kinematic collider IDs                            |
| Static          | `StaticObjectCount`       | Static collider IDs                               |

Distinguish an unavailable cell, a region with neither native physics
partition, and a present partition with four zero counts. Gravitas can retain an
empty attached partition for reuse. Its `IsAllocated` reports an active
broad-phase slot. Static-only and retained-empty partitions can still be
inspected. GridForge's `Partitioned` flag reports voxel attachments only. The `Empty`
flag describes GridForge occupant and obstacle state. Neither flag selects the
physics rows. Gravitas also has a distinct internal `PhysicsMixedPartition` with
separate 2D/3D memberships. A mixed broad-phase view would need its own consumer
and interpretation.
[Cell state](../../src/GridForge/Diagnostics/GridDiagnostics.cs) ·
[Mixed partition](https://github.com/mrdav30/Gravitas/blob/68c5b417ccdba8b376e08d3edbbfb13105036643/src/Gravitas/Partitions/Mixed/PhysicsMixedPartition.cs)

## Selection, refresh and ownership

1. **Pick once.** Reuse the debugger's physical-only click query. Carry its
   copied `GridDiagnosticCell` and explicit world into later refreshes. Today
   the debugger stores `SelectedVoxel`, a pooled object, and the inspector reads
   it directly. The adapter should preserve the descriptor at click time and use
   it for both the base inspector and its physics-aware companion. The generic
   Unity package can expose a selection without referencing Gravitas.
   [Debugger selection](https://github.com/mrdav30/GridForge-Unity/blob/9d26685bac2928a4bc27a49b7b75a78028ebfb04/Build/Base/Runtime/Utility/Debugging/GridDebugger.cs#L257-L319)
2. **Read the current resident.** On refresh, use the same live context and its
   world. Call `GridDiagnostics.TryResolvePhysicalCell` once, then use
   `grid.TryGetScanCell(voxel.Index, out var cell)` on the resident grid.
   Query `cell.TryGetPartition<T>(cell.WorldIndex, out var partition)`
   for `PhysicsPartition` and `PhysicsPartition2D`. Copy up to two rows. Exact type
   lookup skips unrelated partitions and requires no callbacks or ID
   enumeration. Only the descriptor and copied values may survive a refresh.
   `TryGetPartition` can search the provider's overflow entries. The click
   query's `MaxCells` limits emitted cells, not all cells inspected. Refreshing
   a saved selection avoids repeating that traversal.
   [Physical resolution](../../src/GridForge/Diagnostics/GridDiagnostics.cs) ·
   [Exact-type provider](../../src/GridForge/Spatial/PartitionProvider.cs)
3. **Follow the selected address within its grid generation.** A missing sparse
   voxel yields an unavailable cell. If that address is materialized again in
   the same generation, display the new resident's values. Retire the selection
   on grid-generation loss, reset, world or context replacement, disable or
   destruction. Keep a failed lookup from displaying the previous rows. A reset
   can preserve the world token while retiring the selected grid.
4. **Refresh at a physics-safe boundary.** In a serialized host, read between
   completed physics steps. If editor repaint can overlap simulation, copy at
   the host's post-step boundary and draw those values on repaint. Never run
   physics, force partition reconciliation or hold a borrowed partition across
   steps to answer an inspector query. The provider lock protects lookup; the
   host supplies the interval in which the four counts can be read together.
   [Gravitas adapter boundary](https://github.com/mrdav30/Gravitas/blob/68c5b417ccdba8b376e08d3edbbfb13105036643/docs/site/guides/DIAGNOSTIC_ADAPTERS.md)

The world-owned diagnostic session observes grid lifecycle, sparse presence,
obstacles and occupants. Gravitas can change an attached partition's counts
during sleep, wake or collider removal without publishing any of those events.
The Unity debugger already visits cells on each enabled gizmo draw. Its dirty
count reads pending session records without acknowledging them. The selected
inspector can refresh even when that count is zero, independently of gizmo
visibility. This preserves the session's reset and acknowledgement semantics and
consumes no navigation or world change stamps.
[Session contract](../site/guides/Grid-Diagnostics-and-Geometry.md#dirty-sessions)

## Historical voxel probe before the scan-cell migration

The review used GridForge `fbb298b`, Gravitas `7702d82`, Chronicler `0281469`,
FixedMathSharp `8fdf889` and SwiftCollections `4d22e57`. The Unity package
source was `9d26685` (v10.0.0; local main and develop pointed to the same
commit). Its generic editor/runtime assemblies have no Gravitas reference. The
Unity inspection was source-only. A compatible host assembly with both
dependencies is the remaining integration prerequisite.

In a one-cell dense world, capture a physical descriptor before attaching any
bodies. Open a session after grid registration and record `ChangeSequence`. Use
`PhysicsRuntimeMode.Both`, register one dynamic sphere and one dynamic circle at
the origin, then call `Simulate` and `LateSimulate`. Re-resolve the original
descriptor for every read. These observations reproduced in both Release and
ReleaseLean:

| Mutation                                                    | 3D (dynamic, awake, kinematic, static) | 2D (same order) |
| ----------------------------------------------------------- | -------------------------------------- | --------------- |
| Before attachment                                           | Absent                                 | Absent          |
| After the completed step                                    | (1, 1, 0, 0)                           | (1, 1, 0, 0)    |
| Sleep only the 3D body                                      | (1, 0, 0, 0)                           | (1, 1, 0, 0)    |
| Sleep the 2D body too                                       | (1, 0, 0, 0)                           | (1, 0, 0, 0)    |
| Wake both, add a 3D kinematic sphere and a 2D static circle | (1, 1, 1, 0)                           | (1, 1, 0, 1)    |
| Deactivate all four bodies                                  | (0, 0, 0, 0)                           | (0, 0, 0, 0)    |

The session had zero pending records and the sequence still equaled its starting
value through the last row. Removing the grid then made the saved descriptor
fail to resolve. A separate sparse control rejected a foreign world, returned no
voxel during the hole, and resolved the replacement at the same address in the
original grid.

On Windows x64 with .NET 10, three fresh processes per variant each performed
10,000 warmups and 100,000 reads of the populated two-row selection with tiered
compilation disabled. Resolution, both lookups and copying the counts allocated
**0 bytes on the calling thread** during each measured loop. Means per process
ranged from 60.0–62.8 ns in Release and 59.0–61.6 ns in ReleaseLean. These
measurements cover the warm read at one address. Click traversal, physics
stepping, editor formatting and drawing were outside the timed loop.

Focused net10.0 tests passed in each variant across 45 GridForge session,
physical-query and provider cases and 131 Gravitas partition and 2D broad-phase
cases. Reproduce with `dotnet test` on each test project, selecting `-c Release`
or `-c ReleaseLean` and passing `-p:UseLocalLsfStack=true`,
`-p:DisableTransitiveProjectReferences=true`, `-p:BuildInParallel=false` and
`-m:1`. GridForge's test filter was
`FullyQualifiedName~GridDiagnosticSession|FullyQualifiedName~GridDiagnosticsPhysicalQueryTests|FullyQualifiedName~PartitionProvider`.
Gravitas used
`FullyQualifiedName~Gravitas.Tests.Partitions|FullyQualifiedName~Physics2DPartitionBroadPhaseTests|FullyQualifiedName~Physics2DPartitionCandidateTransitionTests`.

## Implementation after the Unity update

- Implement the selection handoff and readout in a real physics-aware host. Keep
  presentation labels, colors and editor dependencies there. Exercise absent,
  retained-empty, sleeping, custom-only and co-located 2D/3D cases. Verify
  movement within one region, a scan boundary crossing, sparse reuse, reset,
  replacement, enable/disable and destruction in the actual inspector. Measure its disabled cost and full enabled refresh, including
  picking and rendering separately.
- Validate each edited repository using its normal gates. For changes to
  GridForge-Unity, edit `Build/Base`, sync and test both package variants, and
  run the relevant Unity editor tests. If a core change becomes necessary, build
  both target frameworks in Standard and Lean, run both full suites and the
  assembly coverage gates. Align consumer CI source pins after any required
  upstream API lands. Review the working host path before closing.
- Revisit world-owned attach/detach or owner-published content invalidation only
  if a measured multi-cell cache needs incremental updates. Such a cache must
  handle callback failure, reset, pooled reuse and in-place physics changes
  independently of navigation proofs. Revisit generic bounded export only when
  another producer needs discovery or variable output, with explicit work/output
  limits, failure semantics and scratch ownership.
