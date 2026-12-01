# Blockers and Obstacles

This page covers two related but different ideas in GridForge:

- obstacle state on a voxel
- blocker workflows that apply or remove that state from world-space bounds

If you keep that distinction clear, the rest of the subsystem makes much more
sense.

## The Core Difference

### Obstacles

An obstacle is voxel-level state.

At runtime, a `Voxel` is considered blocked when its `ObstacleCount` is greater
than zero. That is the low-level fact other systems react to.

### Blockers

A blocker is a higher-level helper.

It starts with world-space bounds, traces the covered voxels, and then applies
or removes obstacle state across all touched grids. In other words, blockers are
built on top of obstacle mutation, not the other way around.

## The Obstacle Layer

`GridObstacleManager` is the main mutation service for obstacle state. Its job
is to centralize:

- per-grid locking
- obstacle token tracking
- obstacle count updates on voxels
- obstacle summary updates on the owning grid
- event publication
- grid version and active-grid change notifications

Architecturally, this matters because obstacle mutation is not just flipping a
boolean. It is coordinated state that affects:

- `Voxel.IsBlocked`
- `Voxel.HasVacancy`
- `VoxelGrid.ObstacleCount`
- grid versioning
- listeners that care about obstacle changes

## Why Obstacles Use Tokens Instead Of A Simple Bool

Obstacle state is keyed by an opaque `ObstacleToken` rather than stored as a
single "blocked/unblocked" flag. `GridWorld.AllocateObstacleToken()` issues one
nonzero token for each logical direct registration; `Blocker` manages this
lifecycle automatically.

That gives the system the behavior it needs for stacked coverage:

- multiple blockers can cover the same voxel
- a manual obstacle and a blocker can coexist
- removing one token does not automatically clear the others
- duplicate application of the same token should not keep increasing the count

This is why a voxel can be blocked even after one blocker is removed: some other
obstacle token may still be present.

## The Blocker Abstraction

`Blocker` is the reusable base class for "apply obstacle coverage to a region"
behavior.

It owns:

- active vs inactive status
- the cached bounds used for the current blockage
- the transient process-unique `BlockageToken` allocated through the owning
  world
- optional caching of covered voxel identities
- the logic for applying, removing, and reapplying coverage
- static blocker-level events for apply and remove notifications

`BoundsBlocker` wraps a world-space `FixedBoundBox` and supplies the min and max
bounds that the base class needs. Use it when the blocker has real 3D extents.

`AreaBlocker` wraps a `FixedBoundArea` footprint plus a world Y layer. It is the
explicit planar blocker for X/Z simulations or flat gameplay regions.

## Apply Flow

When `ApplyBlockage()` succeeds, the flow is roughly:

1. reject the call if the blocker is inactive or already blocking
2. cache the current min and max bounds
3. allocate a fresh obstacle registration token from the owning world
4. optionally initialize covered-voxel caching
5. register this blocker as a watcher for later grid add or remove events
6. enumerate `GridTracer.Resident.GetCoveredVoxels(...)`
7. apply the blocker token to every covered voxel through grid obstacle APIs
8. record which grids were covered so reapply logic knows what to watch
9. publish the blocker-level apply event if coverage was found and applied

An obstacle notification can call `RemoveBlockage()` on the same blocker
while `ApplyBlockage()` is attaching its token. This cancels the application.
Once the notification returns, the outer call stops attaching the token and
rolls back the attachments it made. For a removal requested on the first
attachment, observers see an `ObstacleAdded` followed by an `ObstacleRemoved`
for that voxel. A completed cancellation leaves `IsBlocking` false, clears
the token and emits no blocker-level apply or remove event. A later
`ApplyBlockage()` obtains a fresh token.

## Remove Flow

`RemoveBlockage()` clears only the obstacle state introduced by that blocker
token.

Each voxel attachment and removal has its own committed change stamp. If the
world runs out of stamps partway through applying, rolling back, or removing a
multi-cell blocker, the operation throws `OverflowException`. Earlier stamped
changes remain visible. The blocker keeps its token and reports `IsBlocking`
while it still owns any attachments. An interrupted operation emits no blocker
apply or remove notification. Retrying removal skips already cleared voxels
and still requires a stamp for each remaining attachment. Disposing or explicitly
deactivating the world releases the remaining attachments and clears the
blocker's token.

There are two removal strategies:

### Retrace removal

If covered-voxel caching is disabled, the blocker re-runs
`GridTracer.Resident.GetCoveredVoxels(...)` over the cached bounds and removes its token
from the currently covered voxels.

### Cached-index removal

If `CacheCoveredVoxels` is enabled, the blocker stores exact `WorldVoxelIndex`
values when it applies. Removal then uses those current-runtime identities
directly instead of retracing; world and grid generations prevent a stale cached
value from resolving a replacement grid.

That is a good trade when:

- the blocker will be toggled often
- the covered region is large
- you want removal to reject pooled replacement objects instead of aliasing them

The tradeoff is memory: you are keeping an extra list of covered voxel
identities alive for the blocker.

## Grid Watcher Behavior

One of the more important design details lives in the world binding for
`Blocker`.

The blocker base subscribes to:

- `GridWorld.OnActiveGridAdded`
- `GridWorld.OnActiveGridRemoved`
- `GridWorld.OnActiveGridChange`
- `GridWorld.OnReset`

That lets active blockers react when the registered grid set or relevant grid
contents change inside their owning world.

### Why this exists

A bounds-based blocker may span multiple grids, and those grids are allowed to
load or unload over time. If blocker coverage only ran once, the world could
drift out of sync as grids change.

### What happens on grid add

If a new grid overlaps the blocker's cached bounds, the blocker reapplies its
existing token across the current coverage. When registration happens inside
an attachment callback, the watcher requests a fresh pass. The outer call
rolls back its earlier attachments, retraces the current grids and applies the
same token to every covered physical voxel, including those on the new grid.
A callback that explicitly removes the blocker cancels the pending pass.
A later explicit application receives a fresh token.

### What happens on grid removal

If a removed grid was one the blocker had previously covered, the blocker
reapplies itself across the remaining world state.

### What happens on grid change

Sparse runtime voxel add/remove operations publish active-grid change events. If
a new configured sparse voxel overlaps an active blocker, the blocker reapplies
coverage so the new voxel receives the correct obstacle token.

### What happens on reset

World reset clears blocker watcher registration and clears active blocking
state. Treat reset as the hard boundary for blocker lifetime.

## Stacking Behavior

The tests make the intended stacking semantics pretty clear:

- multiple blockers can cover the same voxel
- removing one blocker does not clear the others
- edge voxels should still resolve correctly
- one blocker can cover multiple grids
- active blockers can reapply when overlapping grids are re-added later

This is why blockers are safe to use for temporary world-space effects like:

- doors or gates
- placed structures
- streamed-in map hazards
- editor-authored blocked regions

## Sparse Grid Behavior

Blockers apply obstacle state only to covered physical voxels. On dense grids,
that is every covered in-bounds voxel. On sparse grids, that is only covered
configured voxels.

Missing sparse voxels are not treated as unblocked dense cells, and blocker
application does not configure them. If a sparse voxel is added later under an
active blocker, grid-change reconciliation reapplies overlapping blocker state.

## Topology Behavior

Blockers rely on `GridTracer`, so their coverage follows each grid's topology.
Rectangular-prism grids use rectangular voxel coverage. Hex-prism grids use
conservative hex coverage over axial `(q, layer, r)` cells. A single
`BoundsBlocker` and `AreaBlocker` can cover rectangular and hex grids in the
same `GridWorld`, and cached blocker removal still stores `WorldVoxelIndex`
identities rather than runtime voxel references.

That means blocker callers do not need separate rectangular and hex code paths.
The tradeoff is the same one described in the tracer guide: hex bounds coverage
is conservative so obstacle application is stable for world-space regions that
touch hex cell footprints.

## Obstacles And Occupancy Interact

Obstacle state affects vacancy checks.

`Voxel.HasVacancy` requires the voxel to be unblocked and below the occupant
count limit. In practice that means a blocked voxel is not considered available
for occupant placement through the normal occupant manager flow.

That interaction is worth remembering whenever occupancy registration
"mysteriously" starts failing after blocker work.

## Events

There are two event layers in this subsystem.

### Blocker-level events

`Blocker.OnBlockageApplied` and `Blocker.OnBlockageRemoved` describe the
lifecycle of a specific blocker coverage operation.

### Obstacle-level events

Obstacle mutation also produces lower-level notifications through the obstacle
APIs and the affected `Voxel` instances.

The architecture uses both layers for different purposes:

- blocker events describe region-level intent
- obstacle events describe voxel-level mutation

## When To Use A Blocker Vs Direct Obstacle Mutation

Use a blocker when:

- you start with world-space bounds
- coverage may span multiple grids
- you want easy reapply behavior as grids load or unload
- you need to remove exactly the region-level mutation later

Use direct obstacle APIs when:

- you already know the exact target voxel
- the mutation is truly voxel-local
- you do not need blocker lifecycle behavior or bounds tracing

Direct callers allocate one `ObstacleToken` and use that same value for every
add and remove belonging to the registration. Default tokens are rejected.
`BoundsKey` describes geometry only and must not be used as obstacle identity.
Obstacle tokens are transient and process-unique; do not serialize them or use
their allocation values for authoritative ordering.

Direct voxel forms validate the grid/world generation and confirm that the
supplied reference is the physical voxel stored at that address. A foreign,
unallocated, or mismatched voxel makes add/remove return `false` and clear do
nothing, without changing obstacle counts, versions, or publishing events.

Finish using borrowed grid and voxel references before removal, reset, or pooled
reuse. A recycled reference can represent a new voxel even when validation
succeeds. For later mutations, save a `WorldVoxelIndex` and resolve it through
the owning world. That identity protects world/grid generations; within the same
sparse grid, removing and re-adding a coordinate gives the new physical voxel
the same address identity. Exact voxel notifications also check the lifetime
of the physical voxel. If a callback recreates the sparse cell before delivery,
the replacement's subscribers receive only changes from the new lifetime.

The direct obstacle APIs also accept `Vector2d` positions. `Vector2d.X` maps to
world X, `Vector2d.Y` maps to world Z, and `layerY` selects the world Y layer to
mutate.

## Common Pitfalls

- Treating blockers as if they were the stored obstacle state instead of a
  producer of that state
- Forgetting that stacked tokens can keep a voxel blocked after one blocker is
  removed
- Using cached covered voxels everywhere without considering memory cost
- Assuming blocker coverage is limited to a single grid
- Forgetting that world reset or disposal is the authoritative cleanup boundary
  for active blockers

## Read This Next

- [GridTracer and Coverage](GridTracer-and-Coverage.md) for how covered voxels
  are resolved
- [Occupants and Partitions](Occupants-and-Partitions.md) for the other major
  mutation layer that sits on top of voxel state
- [Diagnostics and Logging](Diagnostics-and-Logging.md) for how blocker and
  obstacle failures are surfaced safely
