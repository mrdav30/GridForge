# World Changes and Composition

Use immutable committed changes and bounded value cursors when integrating an
addressed navigation map, streamed content, or another stateful consumer.
Runtime slots remain recyclable; configuration keys, generations, and revision
fences define what each capture describes.

## Named grids and overlap

Use `TryRegisterGrid` when an authored layer needs a name or a priority. Two
layers with the same normalized geometry may coexist. Names are ordinal,
case-sensitive and unique within the world.

```csharp
GridConfiguration geometry = new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 0));
using GridWorld world = new GridWorld();
world.TryRegisterGrid(new GridRegistrationDefinition(geometry, "terrain"), out _);
world.TryRegisterGrid(new GridRegistrationDefinition(geometry, "bridge", priority: 10), out ushort bridge);
world.TryGetGrid(Vector3d.Zero, out VoxelGrid? selected);       // bridge
world.TryGetNamedGrid("terrain", out VoxelGrid? resident);      // terrain
world.TryRemoveGrid(bridge);
world.TryGetGrid(Vector3d.Zero, out selected);                  // terrain
```

Point queries choose the highest priority containing grid, then the lowest live
slot. Presence, obstacles and vacancy are checked on the selected layer. An
upper sparse hole yields no voxel. A successful name lookup returns a borrowed
grid. Capture the world, slot and grid spawn token to distinguish a replacement
from the original registration. Geometry-only baseline capture requires a unique
matching grid. With coincident grids use
`TryCaptureNamedNavigationBaseline(name, expectedGeometryKey, ...)`.

| Desired result                                                        | API                                                                                                                       |
| --------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------- |
| Sample a position using the topology's normal bounds and projection   | `TryGetGrid`, `TryGetGridAndVoxel`                                                                                        |
| Sample a line or collect conservative bounds once per visible cell    | `GridTracer.TraceLine`, `TraceLineInto`, `GetCoveredVoxels`, `GetCoveredVoxelsInto`                                       |
| Scan occupants by radius on visible registered cell addresses         | `GridScanManager.ScanRadius`, `ScanRadiusInto`                                                                            |
| Enumerate physical contacts between visible cells                     | `BeginEffectiveBoundaryContacts` and `AdvanceBoundaryContacts`                                                            |
| Collect independent resident layers for a blocker, body or diagnostic | `GridTracer.Resident` for sampled line and voxel bounds coverage, `GridScanManager.Resident.ScanRadiusInto` for occupants |

Sampled effective traces and scans support coincident rectangular cells on a
shared lattice. For incompatible cells it accepts provably disjoint physical
envelopes and face-only contact. When the conservative query envelope can
include unsupported overlap it throws `NotSupportedException` before delivering
results. Different hex grids can have intersecting envelopes even when their
polygons miss. Use resident or explicitly pinned queries when that is the
intended scope. Consume results before mutation and give each concurrent or
nested query its own scratch storage. A scan tests the occupant position for
distance and its registered cell for visibility. Distinct visible registrations
remain distinct.

These sampled lines and voxel bounds retain their existing projection rules. On
a unit row, a zero-length sampled line at X=0.75 selects address 0; the exact
physical prism contains that point at address 1. For physical clearance use the
interval/body APIs with their declared generation scope.

A bare `TryAddGrid` uses priority zero and derives a `gf1/` name from the
normalized geometry key and priority. Storage, scan size and sparse content are
excluded. A duplicate name returns false and the existing slot if the world can
admit another grid. Invalid definitions return false and the sentinel
`ushort.MaxValue`. An add under a new name and a later removal are separate
committed changes. Lifecycle snapshots carry the resolved name and priority,
including after the slot has been recycled.

## Ordered committed changes

`GridWorld.OnChangeCommitted` is the storage-neutral feed for systems that must
reconcile grid state without rereading mutable live objects. The world assigns
an increasing `GridChangeStamp` to each published grid lifecycle,
sparse-presence and obstacle change. The matching exact obstacle event and
generic committed event carry the same cause ID and immutable post-mutation
counts. Handlers run after the mutation locks are released, and reentrant
mutations are queued and delivered in ascending sequence order. If a subscriber
throws, the publisher reports the exception and continues with the remaining
subscribers and queued changes. If reporting itself throws, the publisher
finishes delivery, releases ownership, then rethrows the first reporting error.
The mutation has already committed.

Consumers that install addressed metadata subscribe once to
`GridWorld.OnChangeCommitted`, then capture requested addresses with
`TryCaptureNavigationBaseline(...)` inside their deterministic maintenance
protocol. The request supplies the exact normalized `GridConfigurationKey` and a
strictly ascending, unique span of topology-local `VoxelIndex` values. The
baseline returns only those addresses, the exact active grid generation, sparse
presence, obstacle count, the grid-local `GridLastChangeSequence`, and the world
`CapturedChangeSequence` used by the feed. The grid's last-change sequence
changes only with that grid and lets a chunked consumer detect target-grid
mutation without restarting for unrelated world churn. Apply baseline state
first, then only matching committed events whose sequence is greater than that
captured change sequence. Neither baseline capture nor the committed feed
enumerates unrelated grids or unrequested physical voxels.

`GridIndex` is included for diagnostics; the world token, grid generation, and
normalized configuration key are the identity boundary.

Consumers that already own one committed-change subscription and reconcile at a
deterministic maintenance boundary can use
`ExecuteNavigationMaintenanceSnapshot(...)` to detach their fixed event prefix
and capture all required address baselines against one frozen world state. Keep
the callback short and non-mutating; it runs while GridForge excludes grid and
voxel mutations. `TryCaptureNavigationBaseline(...)` is safe inside that
callback and does not recurse through the world locks. A maintenance request
waits until the committed changes it needs have been delivered. Calling it from
the thread that owns publication for this world throws
`InvalidOperationException` immediately. This includes committed-change handlers
and partition cleanup callbacks reached after a removal is queued.

### When the change sequence is exhausted

The last representable sequence is `ulong.MaxValue`. Grid registration, removal,
sparse presence changes and individual obstacle mutations throw
`OverflowException` before changing live state if they cannot publish their
required stamps. Duplicate additions and missing removals keep their usual no-op
results. A previously captured snapshot remains usable after a rejected mutation
if its other lifetime checks still pass.

The sequence counts committed changes across the world's lifetime, including
ordinary resets. An in-flight removal or reset can reserve the last available
stamps, so a callback can receive this exception while `ChangeSequence` is still
below `ulong.MaxValue`. If the operation releases unused reservations, a later
mutation can use those stamps. The 32-bit `GridWorld.Version` wraps through zero
and an active `VoxelGrid.Version` wraps to one. Pair retained observations with
the owning world and grid identities and the change stamp required by the query.

Removing a grid requires one removal stamp and one clear stamp for each blocked
voxel. Several tokens stacked on one voxel need a single clear. Once the grid is
detached, direct token additions and removals through a borrowed grid reference
return false, as do sparse voxel additions and removals. Its teardown owns the
remaining clears. Ordinary reset requires the same clear budget across the world
plus a reset marker. If the stamps are already unavailable, ordinary reset
rejects the request before notifying observers. If an `OnReset` observer spends
the remaining clear capacity, the reserved `WorldReset` marker still invalidates
the entire world. Consumers should discard their per-grid state on that marker.

An admitted reset runs `OnReset` while registrations are still live. It then
detaches all registrations and clears tracked occupancy before invoking any
partition removal callback. Teardown visits grids in ascending slot order. If a
callback throws, GridForge reports the error and continues. If the diagnostic
sink itself throws, the caller receives the first reporting exception after
cleanup and any committed changes it owns have drained. An ordinary reset leaves
the active world empty and ready for new grids. Deactivation and disposal
complete their terminal cleanup before the exception reaches the caller.

Explicit deactivation and disposal still release grids, registrations and
subscriptions when ordered teardown cannot fit. `OnReset` is the pre-teardown
lifetime notification. A terminal world can deactivate without publishing a
final committed event. To continue at `ChangeSequence == ulong.MaxValue`,
capture the host's authoritative simulation state at a tick boundary. Create a
new `GridWorld` (its sequence starts at zero), rebuild its grids, blockers and
occupants, and rebind observers using fresh runtime identities and observation
baselines. The host can keep its simulation clock across this handoff. Dispose
the old world after the state transfer.

## Bounded boundary contacts

Exact cross-grid composition uses the same gate through
`GridWorld.BeginBoundaryContacts(...)` and
`GridWorld.AdvanceBoundaryContacts(...)`. Grid registration maintains an exact
cell-prism-envelope BVH plus reciprocal sorted incident pair rows. A two-level
source bitset gives the cursor canonical pair discovery without scanning
recyclable grid slots, and target-envelope-derived address ranges avoid whole-
grid source scans. Upper/lower directory visits, pair selection, source
addresses, and exact target probes are all charged to the caller's candidate
budget. The cursor retains only scalar/value state between chunks and rejects
mixed committed generations as `Stale`.

The key-filtered begin path reads only the selected grid's reciprocal incident
rows, merging incoming then outgoing pairs in canonical order; row and pair
fetches remain separately probe-debited, independent of unrelated pair count.
Its value-only `GridBoundaryContact` output captures both canonical
configuration keys, and `GridBoundaryContactRunStamp` identifies the committed
world revision shared by a multi-cursor batch.

For a world seam between **visible physical cells**, begin with
`BeginEffectiveBoundaryContacts(new GridEffectiveBoundaryContactCursor())`.
Retain the cursor and pass it to the same advance overloads. A bank on each side
of a sparse gap can produce two face contacts with a materialized bridge. If a
higher-priority sparse hole covers the bridge, both contacts disappear. An
incident query with `TryBeginEffectiveBoundaryContacts(key, cursor)` still tests
other resident grids for masks. A missing or ambiguous key fails to bind.

Each additional visibility check consumes candidate work. Congruent rectangular
cells use descending priority then ascending live slot. For different lattices,
an exact face, edge or point between cells with disjoint interiors remains
eligible. Positive interior overlap that would require clipping a cell returns
`UnsupportedGeometry`. A grid whose prism cannot be constructed uses a
conservative envelope check. A possible contact there also fails closed. A full
effective run checks each exceptional grid's conservative envelope against the
exact-envelope tree and the other exceptional grids. Each tree step or
exceptional peer comparison consumes a probe, so a budget of one can pause and
resume the search. Once those envelopes are proved disjoint, endpoint masking
uses only the two grids' incident rows. A filtered run checks possible pairs
involving its selected grid and still checks both endpoints for an exceptional
third grid. Both paths skip vacant slots during exceptional-pair discovery and
endpoint masking.

Keep a run's output provisional until it completes. Discard the entire run on
`UnsupportedGeometry` or `Stale`, including contacts emitted in earlier chunks.
Independent physics bodies continue to use resident partitions.

## Physical picks and retained selections

Use `world.PickPhysicalCell(position, out grid, out voxel)` for a single
world-space physical pick. The outer half of a cell participates. At a shared
face, the higher priority wins, then the lower grid slot, then the lowest local
X/Y/Z address. `Present` returns a borrowed voxel. `Missing` returns the winning
sparse grid and a null voxel. `Outside` and `UnsupportedGeometry` return
neither. Raw diagnostic descriptors still resolve their exact resident
world/grid generation through `GridDiagnostics.TryResolvePhysicalCell`.

For an existing address, `GetCellVisibility(address, probeLimit, out used)`
checks the whole prism, including masks with no physical voxel or navigation
map. A `Visible` address can itself be an unconfigured sparse cell. The overload
with `out ulong gridLastChangeSequence` also captures the source registration's
stamp during that visibility check. Compare it to the stamp used to publish that
grid's navigation state. Retry `ProbeLimitReached` from the beginning with a
larger allowance. If the source grid has an unrepresentable outer prism, a
representable interior cell can still have an ordinary mask. That direct
visibility query checks world slots within its probe budget because the source
has no incident rows. The effective contact cursor also accepts a
`GridCoveredAddressGeneration` and its world token to restrict a run to one
named registration sharing geometry with others.

Use `CompositionChangeSequence` with the world token for proofs of whole-cell
masking. It advances on reset and on registration changes that may create or
remove a positive-volume overlap. Worlds with exceptional envelopes advance it
conservatively. Consumers still validate their obstacle, sparse presence and
semantic dependencies separately. `MayHaveOverlapInBounds` is a conservative
preflight. A positive result requires the query's exact geometry rules.

A closed point pick has a different lifetime. Adding a higher-priority neighbor
at a shared face can change the winner while both cell interiors remain visible
and the composition stamp stays the same. Re-pick after a world change.

## Bounded address-space traversal

Bounded address-space coverage uses `GridWorld.TryBeginCoveredAddresses(...)`
and `GridWorld.AdvanceCoveredAddresses(...)`. The caller supplies a canonical
list of exact grid generations and independent lookup, address, and output
ceilings. The cursor validates and copies that list before producing results,
then enumerates topology-configured addresses in deterministic X/Y/Z order. This
deliberately includes physically absent sparse addresses so higher layers can
apply their own semantic or materialization rules. Any world or grid generation
mismatch makes the entire run `Stale`; the cursor retains only value state and
supports allocation-free reuse after its fixed capacity is constructed.

If your run declares just one generation, keep that identity once and pass
a `Span<VoxelIndex>` to `GridWorld.AdvanceCoveredVoxelIndices(...)`. It follows
the same order, budgets and stale-run rules as full addresses. You can switch
destinations between calls, even after a probe with no output space. For two
or more declared generations, use full addresses so each index identifies
its grid, even when a filter may leave only one match.

## Related guides

- [Architecture Overview](Architecture-Overview.md) for owners and mutation
  flow.
- [Cell Geometry and Navigation](Cell-Geometry-and-Navigation.md) for exact seam
  geometry.
- [Navigation Body Coverage](Navigation-Body-Coverage.md) for revision-stamped
  swept evidence.
