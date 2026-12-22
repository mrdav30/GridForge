# Navigation Body Coverage

GridForge provides bounded body-coverage queries that publish exact identities,
physical-presence evidence, and revision stamps. Consumers use that evidence
alongside their navigation maps and traversal rules.

| Contract                                      | Geometry and selection                                                            | Capacity behavior                                        |
| --------------------------------------------- | --------------------------------------------------------------------------------- | -------------------------------------------------------- |
| `TraceNavigationBodyInto(...)`                | Upright 3D cylindrical body over candidate grids                                  | Scratch may grow; caller budgets still apply             |
| `TraceEffectiveNavigationBodyInto(...)`       | Upright 3D body on priority-selected rectangular cells                            | Same scratch and work budgets as the 3D body trace       |
| `TraceEffectivePlanarNavigationBodyInto(...)` | Native XZ circle/capsule on priority-selected rectangular footprints at a world Y | Preallocated scratch and output are hard ceilings        |
| `TracePlanarNavigationBodyInto(...)`          | Native planar circle/capsule over explicitly selected layers                      | Existing scratch and output capacities are hard ceilings |

## Swept Navigation Bodies

`TraceNavigationBodyInto(...)` is the non-allocating coverage entry point for a
direct cylindrical body-foot sweep. Callers provide both the result
`SwiftList<GridNavigationBodyTraceCell>` and reusable
`GridNavigationBodyTraceScratch`; there is intentionally no allocating
convenience overload.

The stationary body at `startFoot` must have closed-set contact with the
declared source prism, and the stationary body at `endFoot` must have closed-set
contact with the declared target prism. Exact planar or vertical tangency is
accepted for these endpoint identity checks; a declared endpoint that the body
never contacts fails as `InvalidOrUnrepresentableGeometry` before candidate
work.

The tracer discovers candidate grids from the swept capsule/body bounds, uses
each grid topology's existing covered-address range, creates exact cell prisms,
and retains only positive interior body overlap. FixedMathSharp evaluates the
strict swept-cylinder relation with exact wide intermediates: planar and
vertical interior overlap must coexist at one shared continuous parameter. Mere
tangency or boundary-only coincidence does not claim a neighboring prism. A
direct rectangular diagonal also retains the deterministic four- or eight-cell
corner closure; a hex vertical-planar diagonal retains its source, planar peer,
vertical peer, and target. Results are sorted by durable configuration identity,
grid generation, and topology-local address, so reversing the segment endpoints
does not reverse the published set.

### Priority-selected upright sweeps

Use `TraceEffectiveNavigationBodyInto` to check a step onto a bridge or another
priority overlay. Supply the exact source and target identities. Both must win
their respective physical cells. The sweep charges every candidate grid and
address, including hidden cells, against the caller's budgets. Among identical
rectangular prisms it selects the highest priority, then the lowest live slot. A
sparse hole in that winner produces required missing evidence. A hidden endpoint
or a contributing prism outside the shared rectangular lattice yields
`InvalidOrUnrepresentableGeometry` and empty output.

Check the world run stamp when reusing a proof across overlay add/remove events.
An overlay can change the winner while the lower grid's own sequence stays
current. A complete physical proof still requires walkable map data and
connectivity on the winning cells before a navigator can use the step.

### Union and alternative evidence

The union check starts from the source prism and closes every positive-overlap
neighbor in that topology's exact 26-cell rectangular or 20-cell hex lattice. An
adjacent grid participates only when it issues an exactly coincident, congruent
prism in the same aligned topology lattice, which allows aligned maps to support
one large body across their boundary. A missing outer neighbor rejects a body
that penetrates beyond all returned prisms; exact boundary tangency remains
owned by the interior cell. Unaligned or differently shaped cross-grid coverage
is rejected conservatively. In particular, multiple heterogeneous partial prisms
are not combined as a general CSG replacement for one required source-lattice
prism.

Exact duplicate prisms from overlapping grids are alternatives, not additional
requirements. Distinct source and target identities remain pinned even when
their prisms coincide; for other exact duplicates the certificate prefers a
physically present address and then the stable canonical grid/address order.
When every non-endpoint alternative is missing, one is marked `RequiredCoverage`
and the other missing identities are published as
`PhysicalAlternativeDependency`. Those dependency cells are invalidation-only OR
evidence, not jointly required physical coverage.

Unlike ordinary sparse voxel coverage, this API publishes required missing
addresses. Every result carries canonical world/grid generation identity,
physical presence, role, and the owning grid's last committed change sequence.
The report also carries the world run stamp. `IncompletePhysicalCoverage`
therefore gives callers a reusable negative proof whose complete per-grid
evidence stales when any satisfying alternative changes without staling a trace
that depends only on an unrelated grid.

Pass `excludedGridSpawnTokens` when a caller needs to keep exact grid
generations out of a 3D proof. Supply spawn tokens from the trace's world and
keep the caller-owned set unchanged during the trace. An excluded generation
supplies neither required coverage nor alternative cell evidence. Its
broad-phase grid inspection still counts against the grid and combined budgets.
A replacement grid has a new token, so a stale exclusion cannot hide it. Source
and target grids must remain eligible.

Pass a reusable `excludedGridCandidates` list to collect the configuration keys
of excluded grids encountered by the same candidate traversal. The trace clears
the list before writing. It retains the list for a coverage miss so the caller
can track its exclusion dependencies. A budget or other early abort can leave a
prefix and carries no complete proof.

### Budgets and terminal outcomes

Grid, address, output, and combined candidate-work ceilings are exact and
independent. `GridCandidateLimitExceeded` identifies the grid ceiling;
`CandidateWorkLimitExceeded` identifies the combined ceiling only when it is
strictly tighter. Raw alternatives consume address/work budget. `outputLimit` is
preflighted against the full required plus dependency-evidence result, so a
one-below failure does not publish a partial proof. Checked body-top and query
bounds failures report `ArithmeticOverflow`; invalid or unrepresentable topology
and union geometry report `InvalidOrUnrepresentableGeometry`. This also covers
an endpoint absent from the retained candidates, such as an address outside its
registered grid. An in-range sparse address can still contribute missing-cell
evidence. Capacity, budget, invalid-input, and unrepresentable-geometry failures
clear the result. Complete and incomplete-physical results retain their full
canonical evidence.

### Crouching, rolling and changing size

Describe each posture by its horizontal radius, height and foot position. Use a
stationary trace (the same source, target and foot) to check room to change
posture. Use a moving trace for each leg traveled in that posture. For an
upright cylinder, the foot is the center of its bottom face. Keeping the foot
fixed when changing height keeps the unit on the same floor.

For a fixed foot path, a cylinder that contains every allowed radius and height
can certify clearance for the whole range. Use endpoint cells that each posture
still contacts. For example, a standing body and a half-height crouch with the
same radius are nested. A successful standing sweep covers the intermediate
heights. A crouch-only passage needs space to lower at the entry, move through
the low section, and stand again at the exit. Check the return journey if the
passage must work both ways.

A ball can be shorter **and wider** than the standing unit. For a sphere of
radius `r`, an upright cylinder of radius `r` and height `2r` encloses it when
the foot is directly below its center. A successful cylinder trace is sufficient
physical coverage for that sphere. A failed trace can include space the sphere
never occupies.

For a continuous change of shape, also cover the intermediate poses. In a bay
with a low side shelf, a tall narrow body can stand beside the shelf and a short
wide body can fit underneath it. Widening too early can hit the shelf even when
both final poses fit. Lower first at the narrow radius, then widen at the low
height, and check the containing cylinder for each stage. If the foot also
moves, include that motion in the sweep. A single cylinder combining maximum
radius and height is a conservative first check.

The host chooses the permitted postures, where to switch, and whether a change
is atomic or animated. A `Complete` trace certifies physical voxel coverage at
the captured revisions. The navigation and collision owners still decide whether
the unit may occupy that space. See
[body-sized generated passages](Sparse-Grid-Storage.md#size-a-generated-passage-for-its-occupants).

## Native Planar Navigation Bodies

`GridTracer.TracePlanarNavigationBodyInto(...)` proves one same-footprint or
immediate planar neighbor leg for an upright capsule. Pass `axisLength = 0` for
a circle; radius must be positive. The axis follows `Vector2d.Forward`, and
total planar height is `axisLength + 2 * radius`. This is native footprint
geometry: world Y is an embedding coordinate, not gameplay height, and the world
is neither rotated nor treated as a thin 3D navigation body.

The caller supplies a strictly configuration-ordered span of `GridPlanarLayer`
values, each pairing an exact `GridCoveredAddressGeneration` with one
nonnegative topology-local layer index. All selected layers must contain
`embeddingY`. Source and target must belong to those exact generations and
layers; stale revisions, duplicates, unsorted selections, unselected endpoints,
and non-neighbor legs fail closed. Longer movement is decomposed by the caller.
No active-world registry discovery or semantic/map admission is performed.

Closed capsule contact admits each declared endpoint. Coverage of other cells
uses exact strict continuous swept overlap, including odd raw half-axis lengths,
rounded corners, capsule middles, and wide bodies. Rectangular diagonals also
require both side cells. Both hex orientations support their planar neighbors.
Congruent aligned cross-grid footprints can complete a union even when their
selected layer heights differ. Incompatible or unaligned footprints cannot fill
a required source-lattice cell. Virtual positive-overlap neighbors outside all
eligible bounds invalidate the proof instead of silently clipping the body.

`GridTracer.ArePlanarCoverageNeighborsOrCoincident(...)` checks the same exact
footprint relationship between two grid addresses. Use it to classify an
additional closed contact against a retained coverage member. It uses the source
topology's forward neighbor offsets and ignores vertical layers and physical
voxel presence. Callers still validate generation, layer, and contact before
treating an address as evidence.

Results reuse the navigation-body evidence contract above: canonical identities,
physical presence, committed grid revisions, pinned endpoints, and missing
`PhysicalAlternativeDependency` OR evidence. A complete negative proof returns
`IncompletePhysicalCoverage`; aborted proofs leave no partial output. Other
layers and noneligible grids cannot satisfy missing coverage.

### Priority-selected planar movement

Use `TraceEffectivePlanarNavigationBodyInto` for one planar leg across
world-owned layers. Pass the embedding Y and exact endpoint identities. The
query discovers candidate grids from the body bounds, including grids without
navigation maps. It uses the nearest physical Y layer in each candidate grid and
ignores layers separated from the embedding plane. A contributing horizontal
layer face is ambiguous for this query and yields
`InvalidOrUnrepresentableGeometry`. Use an explicitly selected layer when the
host owns that choice.

Priority selection composes rectangular cells with matching X/Z dimensions
across different layer heights. A sparse winning hole emits required missing
evidence. A hidden endpoint or an incompatible footprint affecting the leg
invalidates it. A closed endpoint can touch a foreign cell that overlaps its
declared cell even when the swept interiors miss. Both effective body queries
check that case. Cells that only share an edge or face can still admit the
endpoint.

The grid ceiling counts broad-phase candidates, including candidates later
discarded by layer and footprint checks. With a tight ceiling the world can
inspect other resident bounds during discovery. Address/work budgets charge
hidden candidates. Recheck the world run stamp when retaining the proof across
overlay mutations. A navigator still needs map data on the winning identities.

### Pre-size caller storage

Unlike the 3D body's growing scratch path, this entry treats **existing scratch
and result capacities as hard insertion ceilings**, in addition to the caller
budgets. Pre-size `GridNavigationBodyTraceScratch` and the result
`SwiftList<GridNavigationBodyTraceCell>` before entering a steady-state loop.
Grid scratch exhaustion reports `GridCandidateLimitExceeded`, address/union
scratch exhaustion reports `AddressLimitExceeded`, and result exhaustion reports
`OutputLimitExceeded`. Scratch is cleared on each normal return, retaining its
capacity. Storage and scratch must not be shared by concurrent calls.

### Work accounting and complexity

Every selected generation is charged before validation, and every bounded
address candidate before its geometry inspection. `CandidateWorkCount` is
exactly their sum, **not an exact count of all arithmetic operations**.
Candidate index bounds use the actual quantized forward lattice, not an ideal
hex inverse: at most four binary searches of 31 coordinate probes per selected
grid, without physical-cell or storage reads. This remains conservative for very
small representable hex metrics and translated grids. For N retained candidates,
sorting and lattice lookup cost O(N log N); closure has at most eight planar
neighbors per member, and duplicate-alternative evidence scans are bounded by
O(N squared). There are no hidden world scans or storage growth. Checked
body/query expansion overflow returns `ArithmeticOverflow`.

### Snapshot and locking scope

The bounded proof holds the world lifetime read lock, then the committed-change
lock, in the same order as sparse mutations. It validates revisions and
snapshots physical presence under that lock, without invoking host callbacks or
acquiring grid obstacle/occupant locks. The returned evidence is coherent at its
run stamp; later edits can still stale it, so consumers must retain the revision
checks. Large caller budgets also lengthen the period during which edits wait
for the proof. This API does not provide a wall-clock execution-time bound.

## Related guides

- [Cell Geometry and Navigation](Cell-Geometry-and-Navigation.md) for exact
  contact, portals, and corridor validation.
- [Segment Intervals and Slabs](Segment-Intervals-and-Slabs.md) for ray
  certificates.
- [GridTracer and Coverage](GridTracer-and-Coverage.md) for ordinary coverage.
