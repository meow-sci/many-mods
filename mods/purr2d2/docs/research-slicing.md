---
type: Research
title: "Arbitrary slicing"
description: "How a part is cut along the blade's plane: the plane, the geometry that accepts any mesh, fragment export and the native replacement transaction, and what is tested."
tags: [slicing, geometry, native]
---

# Arbitrary slicing

One cut is one plane and two fragments. The plane goes through the point that was hit, along the blade and its movement,
and it is not adjusted, varied or retried. Every later step accepts whatever the one before it can produce, so **no mesh
is refused**: the only input without a result is one without any surface. This replaced the first design (2026-10), which
demanded proper closed solids, tried up to 25 planes and refused what still failed an audit.

| Step | Code | Where it runs |
|---|---|---|
| Plane | `Slicing/Detection/SwingWay.cs`, `Slicing/Planes/CutPlane.cs` | game thread |
| Copy the native buffers | `Cutting/SliceSourceCapture.cs`, `NativeMeshCopy.cs` | game thread, at most 2 ms a frame |
| Repair and load | `Cutting/SliceMesh.cs` | worker |
| Make every surface enclose something | `Cutting/SliceBody.cs` | worker |
| Cut and fill | `Cutting/SliceSection.cs`, `SectionTriangulator.cs` | worker |
| Mass, sides, fallback | `Slicing/SliceGeometryWork.cs` | worker |
| Collision hull | `Slicing/SliceColliderGeometry.cs` | worker |
| GLB, XML, upload bytes | `Rendering/FragmentAssetWriter.cs`, `FragmentGlbWriter.cs` | worker |
| Upload, native parts | `Rendering/RuntimeFragmentAssets*.cs` | worker and game thread |
| Isolation and swap | `Slicing/NativeSliceIsolation.cs`, `NativeSlicePhysics.cs` | game thread |

# The plane

There is one way to find it and no setting. `CutPlane` puts the plane through the point that was hit, along the blade and
along its movement; a blade that does not move still cuts along itself. For a clicked slice both are known. For a swing
`SwingWay` works them out.

**A swing has mostly yet to happen when the blade touches**, and a swing from the wrist bends: the blade at the first touch
lies differently from the blade half-way through. So `SwingWay` watches a little longer and then looks ahead:

1. It takes the last 5 cm before the touch and follows the blade for up to 20 cm after it, 50 ms, or half the way through a
   smaller part, whichever comes first.
2. The blade's mean position and the way of the touching point give the plane of what was seen.
3. The planes of the first and the second half differ by the bend. 70% of it is continued to the middle of the part, at most
   40 cm ahead and 20 degrees further.

The truth to compare with is the plane that fits the whole way of the blade through the part best. Candidates were replayed
offline over 24 recorded sessions with 900 cuts (hand-like strokes at 20 to 144 frames a second):

| | Angle, median / worst tenth | Distance, median / worst tenth |
|---|---|---|
| Blade and direction of the last 10 cm before the touch (before) | 9.4° / 34° | 3.6 / 19.5 cm |
| `SwingWay` | 3.1° / 17° | 1.4 / 8.8 cm |

In the game, with the same swings at the pod: 13.1° before (92 cuts; worst tenth 56°, 31 cm) and 6.3° now (121 cuts; worst
tenth 32°, 12.5 cm). Watching costs about 30 ms: from the touch to the pieces it takes 100 ms instead of 68 in the median and
168 instead of 123 in the worst tenth. What remains far off are strokes that curl right round inside a large part; no flat cut
fits those. `purr2d2.swings` gives both errors of every cut (`cutErrors`).

The offset is only moved when the plane would leave one side with less than 0.5% of the part's length
(`MinimumSlice`); `CpuSlice.MovedMetres` says by how much. A point exactly on the plane counts as above it, so no
position of the plane is special and none has to be avoided.

# The geometry

Coordinates are vehicle assembly metres in double precision. Each subpart's `MatrixAsmb2VehicleAsmb`, including scale, is
applied once, and normals use its inverse transpose. Impact dents are only in the game's shader, so the worker presses
them into the copied vertices first (`SliceSourceCapture.Dents`): `FxDeformation.GatherForSubPart` returns them with
`1 / r²` in `Radius`, as the shader wants it, and `DentField.Evaluate` takes the radius in metres.

1. **Load.** Missing or damaged normals, texture coordinates, positions and indices are repaired or dropped here, so that
   nothing after this has to consider them. Some stock normals have a length of 1e-17.
2. **Weld.** Positions within 10 microns become one point. Attributes stay with the vertices. A part with more triangles
   than `SliceTriangleLimit` is welded on a coarser grid until it fits: simplified, never refused.
3. **Bodies.** A surface is *closed* when each edge is used as often in one direction as in the other. That is weaker
   than a manifold, it survives any welding and self-intersection, and it is exactly what makes a filled cut possible.
   Edges that fail it separate and become borders. Open surfaces, which most stock hulls are, get a second side 4 mm
   behind them (`WallThickness`), joined along the borders. Pinholes are filled, and so are the ends of a bark tube.
4. **Cut.** Triangles on one side are taken over as they are. Crossing ones are split, and both neighbours use the same
   point on their shared edge. Since the surface is closed, the segments on the plane always link into closed lines.
5. **Fill.** Lines nest into outlines and holes by winding and are filled by ear clipping, with no point added, so a
   filling fits the cut sides vertex by vertex. A cut sheet is a strip between its front and back line, and those are zipped
   together. Lines that cross each other are first split where they cross; if that fails the filling may overlap itself,
   which shows as a slightly wrong cut face and nothing worse.
6. **Mass.** Signed volumes of both sides about one origin. A side without a meaningful volume (surfaces that are inside
   out or pass through each other) takes the one of its bounding box. The source's real dry mass is split in that ratio.
7. **Hull.** The outermost points in about 500 directions. Too flat for a hull: a box.

Leaves are open cards: they are cut without a filling and have no mass and no collision (`SliceSection.CutCards`).

Surfaces of one part that overlap stay separate bodies, so overlapping volume counts twice. The collider is the convex hull
of a fragment: holes and recesses are visible but filled for collisions. Both are deliberate.

# Preparation around it

Capture copies whole native buffers. The worker runs below normal priority and spreads independent loops over a few more
threads (`SliceWork`), with results placed by index, so the output does not depend on timing. The result is kept: commit
does not cut or export anything again. The swing starts at once and does not wait for the worker.

The same worker loads detached CPU meshes from the new GLB with `MeshReference.Load(createDeviceMesh: false)`. Nothing touches the disk: `MemoryGltf` hands the bytes to the game's loader ([pieces are saved with a game, if at all](saved-pieces.md)). It deserializes XML using a private, lazily cached serializer; it never runs the registry-mutating template `OnDataLoad`, native physics, or graphics calls. **The serializer must supply KSA's component element overrides.** `PartTemplate.Components` is not self-annotated, so a plain `XmlSerializer(typeof(AssetBundle))` silently discards `Collider`, `MeshView`, `PartModel` and `PartModelGlass`. That caused the reported missing-native-collider failure. `FragmentTemplateLoader` maps the exact four exported module types and rejects a missing collider, picking mesh, mass or render surface before registration. The serializer is cached to avoid generating another dynamic assembly for every cut. The regression check uses the actual KSA managed types and reproduces the plain-serializer failure. Mesh identity initialization touches only the detached mesh. These boundaries were inspected in KSA 2026.10.19.5638; the game does not provide a general thread-safe world API.

On the game thread, `RuntimeFragmentAssets.UploadJob` prepares registration incrementally with a 2 ms soft budget. Prepacked vertex/index data of all fragments is uploaded together, one batch of at most 4 MiB a frame, to the already-reserved arena; a batch does not wait for the previous one's fence. Registry insertion and native preparation happen only after the uploads are submitted, and submission order keeps every draw behind its copy. A template initialization, collider cooking operation, fragment construction or tree preparation ends the frame's work when it took more than 0.5 ms; short ones continue until the budget is spent. The budget cannot interrupt a single native call. Measured costs are in [slice performance](slice-performance.md).

`DetachedSliceFragment` retains the actual validated native Part and its detached PartTree for commit. It checks mass, collider modules and cooked handles during preparation. The final swap transfers these same objects into native vehicles rather than constructing validation, descriptor and spawned copies. Cached templates still receive a separate single-use instance for each cut. Only interrupted registration quarantines an ID; failed native preparation after completed registration can retry. Cancelled jobs finish already-started asset registration, skip unstarted fragments and unnecessary native construction, and dispose detached instances without touching transferred vehicles.

Render surfaces are grouped by durable material ID and glass flag; caps stay separate and keep their heat marker. One
identity subpart owns all render modules and the picking mesh. Compact XML metadata (`Purr2D2SliceTopology`) records where
each body starts, for the next cut of a fragment. Versions 1 to 3 are all read; fragments of older versions can be cut
again. A fragment's ID is a hash of what is exported, and saves refer to it. `FragmentAssetWriter.Version` changes when
the same bytes come to mean something else. Old files are never rewritten.

`AssistedSliceSequence` runs a clicked stroke in the 0.62 seconds of an ordinary swing. The blade passes the clicked point
half-way. Once the main view has drawn that and the result is ready, the part is isolated, and replaced on the next
settled update; the arm finishes its stroke by itself. A result that is later lands when it is ready. Cancellation never
joins the CPU task. Uploads and registrations already started drain over later frames without creating anything, which keeps
registered IDs reusable. Source ownership, transforms, mesh and material identities and mass are checked again before the
replacement.

Native isolation and replacement both remain on the joined game thread. Isolation splits the parent boundary first, then the snapshotted child boundaries, resolving the owner again for every split. Each touched owning tree has an exception-safe bulk-change scope closed before returning to the engine. The later fragment creation/source removal swap remains atomic within one hook; no physics step sees source and replacement colliders together. Cancellation after isolation retains the source and separated neighboring vessels; native connections are not rejoined. The source capture and selected hit are rebased only for the mod-owned isolation, and final validation rejects later ownership or geometry changes. Replacement reads the latest native pose and motion after the intervening physics step. Native vehicle creation adopts the prepared tree with exact template inertia, eliminating the box-inertia override and second configuration pass previously incurred through SpawnSubPartDebris. Each fragment refreshes its orbit/navigation once after final motion is assigned; sources with no resource stores skip draining and the associated configuration refresh. Diagnostics record background preparation, the longest update and individual preparation unit, and separate isolation and final validation/drain/registration/motion/removal times. No native FPS claim follows from managed fixtures.

`Vehicle.Split` releases only the connection it is given. `NativeSliceIsolation.Crossing` therefore releases every other
connection between the two sides first (snapped connectors, braces, links to subparts), and makes one when there is none.
Open parachutes are cut loose with the game's own `CutAway`.

# What can still stop a cut

- The part left native physics, or the vessel, the part or its meshes changed while the cut was prepared.
- The vehicle limit or the mesh memory from Settings > Slicing is used up.
- The part has no mass at all, after the game's own fallback for massless structure.
- KSA changed one of the seams in [compatibility](COMPATIBILITY.md).

# Tests

`tools/check_slices.py` runs `tests/slices/` on the production code:

- **Shapes** with known volumes, sections and caps; **planes** from blade movements.
- **Content**: every part of any folder with `*Assets.xml` and `Meshes/*.glb`, cut by eight planes and, for four of them, cut
  again twice from the exported files. CI has the [KSACars](https://github.com/LaurensDeV/KSACars) models in
  `tests/fixtures/ksacars/` (MIT): open shells, plates that pass through each other, three faces on one edge. Locally, pass the
  installed `Content/Core`.
- **Damage**: missing, reversed, doubled and swapped faces, torn corners, broken normals, indices and positions.
- **Fragments**: old saved files load and can be cut.

`SliceCutOracle` checks each result independently of the slicer: both fragments closed, everything on its own side of the
plane, masses that add up to the source and follow the volumes, valid inertia, and a hull that encloses the fragment to
within 3% of its size.

Not covered: exact moving-mesh collision. A hull cannot represent the bore of a cut tube; cutting the part's own convex
colliders one by one would be the next step if that matters.
