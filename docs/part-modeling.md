---
type: Repository Guide
title: Shared Blender part authoring
description: Author reusable Blender subparts and individual assemblies, then export native KSA XML, mesh and animation assets.
---

# Shared Blender part authoring

The tools in [tools/modeling](../tools/modeling/) support a collection library and an assembly per part. In a
mod's `art/` directory, keep the canonical `Library.blend`, assembly `.blend` files, an XML source file and
texture masters under version control. Exported XML and GLBs go into the mod's normal `assets/` folder.
The Release build ships those generated assets through the existing distribution layer. It does not invoke
Blender.

The Blender library holds the authoritative mesh UVs and authoring material assignments. Edit the source
texture masters to change the pixels those UVs map onto. Native KSA texture payloads (such as KTX2) still
need the mod's texture encoder step, including the correct texture metadata and material references. The
part exporter generates mesh, animation and placement assets without repacking texture atlases.

## Model library

In Blender, work in metres with +Z up, +X lateral and +Y forward. Organize the active library scene into flat
root collections, one reusable model per collection. Model names must be unique, including across all asset
atlases loaded by KSA. For a collection called `Example_Projector`, the valid contents are:

| Object | Purpose |
| --- | --- |
| `Example_Projector` | A single render mesh with an active UV map. Material slots are authoring aids. Required unless the collection is collider-only. |
| `Example_Projector_VM` | Optional simplified mesh for editor picking when the collection has a render mesh. |
| `Example_Projector_Collision` | Optional convex-hull collider. Additional hulls may use `_Collision_<suffix>`. |

The collection origin is the subpart pivot. Keep the collection's Instance Offset zero and its mesh objects
unparented. Local mesh transforms are baked into the exported vertices. Modifiers are evaluated;
triangulated corner positions, normals and UVs are preserved. The exporter removes Blender materials because
KSA selects its PBR material in XML and draws each mesh's first primitive. Meshes for picking and collision
can be hidden in the library and assembly viewport.

A collider-only collection contains one or more hull meshes with the same naming convention and no render
or picking mesh. Use it to share invisible collision geometry independently of visual assemblies.

Edit a shared collection once to change every assembly that links it. The exporter reads the library directly
and emits each referenced collection's geometry once per asset pack, even when several parts and wrappers use it.
Use one unique mesh ID and one consistent native `PartModel Key` for the same render model and material.

For different materials on the same render geometry, keep a canonical render-only collection and create a
separate flat root collection for each alternate material preview. Create a linked object duplicate (Alt+D)
in each preview collection and give the object the collection's name. The duplicates share the canonical
mesh datablock and local transform. Set alternate Blender material slots to Object link mode to choose
materials independently of the shared mesh. Apply modifiers and keep these render objects static and unparented.

## Assemble a part

1. In a separate `.blend` in the art folder, use **File > Link** to link a collection from `Library.blend`;
   ensure **Relative Path** is enabled. Blender creates a local Empty referencing the linked collection.
   The linked path should be `//Library.blend`. Save the assembly alongside the library.
2. Set two string custom properties on the Empty: `ksa_key` is its unique placement key within the part
   (for example, `HeadLeft`), and `ksa_template` is the ID of the native SubPart wrapper (for example,
   `Example_VisualHead`).
3. Position, rotate and scale the Empty in the assembly scene. Add further instances as needed, assigning a
   different key to each. Positive nonuniform scale is supported when the resulting transform contains no shear.
4. Optionally parent several instances to one local, uninstanced Empty at the pivot of a moving assembly.
   Keyframe only that parent to articulate them. Leave stationary pieces outside the parent hierarchy.

The assembly can be reopened and rendered with Blender's regular collection instances. There is a single
source of placement transforms even when a library model is reused across multiple wrappers.

## Native source XML

Use the game's familiar XML as a source file. The following is a minimal template for a part with one
collection containing a render mesh, picking mesh and hull:

```xml
<Assets Library="Library.blend" Atlas="Example_Shared">
  <PbrMaterial Id="Example_Material">
    <!-- Native texture references go here. -->
  </PbrMaterial>
  <SubPart Id="Example_VisualHead" Model="Example_Projector">
    <Components>
      <PartModel Key="Example_Projector_Model">
        <Material Ref="Example_Material" />
        <RayTracing>Enabled</RayTracing>
      </PartModel>
      <Collider Key="Example_Projector_Collider" />
      <!-- Native Light and other components go here. -->
    </Components>
  </SubPart>
  <Part Id="Example_Lamp" DisplayName="Lamp" Assembly="Lamp.blend">
    <!-- Native connectors, editor tags, inert masses and part components go here. -->
  </Part>
</Assets>
```

The source-only `Model` attribute ties a SubPart definition to its canonical library collection. Its PartModel needs
an explicit material and key; the exporter supplies `Mesh`, optionally `MeshView`, and the `Collider/Colliders`
list if the collection has hulls. Author a Collider component with a key only when the collection includes
hulls. A second SubPart can use the same collection and PartModel key with a different native Light component.
KSA caches models by PartModel key, so the mesh, material and other PartModel properties must agree wherever
a key is reused.

A SubPart using a collider-only collection supplies just the Collider component with its key. The exporter
generates the convex hull references and the native HostOnly atlas entries.

For alternate material previews, the source-only `Preview` attribute selects the linked collection used
in the Blender assembly. It defaults to `Model` when omitted. The canonical collection must contain only
its render mesh, and the preview collection must meet the shared mesh and transform requirements above.
The following wrapper selects a red material for one shared lens.

```xml
<SubPart Id="Example_RedLens" Model="Example_Lens" Preview="Example_RedLensPreview">
  <Components>
    <PartModel Key="Example_RedLensModel"><Material Ref="Example_RedMaterial" /></PartModel>
  </Components>
</SubPart>
```

Link `Example_RedLensPreview` in the assembly and set `ksa_template` to `Example_RedLens`. The exporter emits
the native PartModel with `Mesh Ref="Example_Lens"` and the specified material. Give differently coloured
native PartModels distinct keys. Each material preview uses the same exported geometry.

The exporter supplies the part's `SubParts` from the Blender instance empties and their transforms. Other
KSA XML, including connectors, masses, light transforms, texture references and other components, remains
editable in the source. All native placements and component transforms use KSA axes and units. The exporter
converts Blender coordinates into KSA's +X up, +Y lateral and +Z forward by `(x,y,z) -> (z,x,y)`. Rotation
uses the same basis change and is emitted as XYZ Euler angles in radians, or as a quaternion for animations.

Optional `<Include Path="Legacy.xml" />` expands the children of a native `<Assets>` fragment before
export. This lets asset packs combine generated definitions with already authored native resources without
making the output XML a second editable source. Included files have no generator-specific attributes.
External stock resource IDs inside gameplay metadata are resolved by KSA when the mod loads.

### Animations

To generate a native KSA Actuate clip, parent the moving collection instances to a single uninstanced root
Empty and keyframe the Empty with a regular Blender action. Keep a neutral frame for the XML placements, and
declare the animation range and step in the XML source. For example, at 24 fps, a two-second rotation
sampled at quarter-turns can be authored at frames 1, 13, 25, 37 and 49, with frame 0 as neutral rest:

```xml
<KeyframeAnimation Id="Example_Aim" Path="Animations/ExampleAim.glb"
                   Assembly="Lamp.blend" StartFrame="1" EndFrame="49" Step="12" RestFrame="0" />
```

Reference that native ID from the Part's `KeyframeAnimationModule`. The export samples the parent at the
specified frames, uses linear interpolation and preserves quaternion sign continuity. Sample a turn often
enough that each successive quaternion represents the intended short arc. The native clip's child nodes
use the `ksa_key` placement keys and their static parent-relative TRS. KSA uses those children as the
animated subparts and replaces their XML transforms during playback. Keeping them unanimated in the clip
is required for KSA's `KeyframeAnimationData` lookup.

## Export and check

From the repository root, using Blender 5.3 or the executable selected for the mod:

```sh
blender --background --factory-startup --python-exit-code 1 \
  --python tools/modeling/export_parts.py -- \
  --source mods/example/art/Parts.source.xml \
  --output mods/example/assets
```

Use `--xml-name Example.xml` if the output needs a different name from `Parts.xml`.
The `Atlas` prefix determines the generated paths `Meshes/Example_Shared.glb` and
`Meshes/Example_Shared_Collision.glb` and the native atlas IDs. The collider atlas is HostOnly.
The exporter generates each atlas only if it contains geometry. Keep exported resources with their matching
textures, metadata and animations in the normal asset folder. Retire old generated resources explicitly
when replacing a previous exporter.

Re-run the command with `--check` to compare generated files without writing. Binary GLB files are compared
byte-for-byte. XML also accepts the CRLF line endings produced by Git on Windows. The
exporter rejects generated paths that target the source XML, included fragments or any authored `.blend`
file, or point outside the output directory. It validates model and placement names, linked library
identity, references to local mesh and animation assets, positive scales, representable transforms,
unique IDs within each typed KSA asset category (a material, mesh and part may share a name), shared preview mesh
datablocks and transforms, and consistent reused PartModel keys before writing.

Run the shared tests from the repository root:

```sh
python tools/modeling/test_part_format.py
blender --background --factory-startup --python-exit-code 1 \
  --python tools/modeling/test_blender_parts.py
```

The Blender test builds a temporary linked library and animated assembly with nonidentity transforms,
shared models, custom split normals, UVs, a modifier and hidden picking/collision geometry. It verifies
the binary geometry attributes, native XML placements, clip samples, source immutability and repeatable output.
It also checks material-only preview sharing, collider-only wrappers and rejection of invalid preview links.

## Measured blueprints

Use the shared [blueprint generator](../tools/modeling/blueprints.md) to produce orthographic SVG drawings
with dimensions derived from the canonical Blender geometry. The manifest describes the assemblies,
reusable components, dimension annotations and sheet organization. Keep approved design studies and
as-built SVGs with the mod's source art so that their geometry, reuse decisions and dimensions remain
available alongside the native assets.

## Reusable equipment branding and texture encoding

The [OOPS placard artwork](../branding/meowsci/out-of-power-systems/README.md) and
`tools/modeling/oops_placard.py` provide the common 50 × 18 × 1 mm sheet-metal
plate, weathered PBR maps and bolt positions. Each asset pack may export the common
geometry and texture recipe under its own IDs. Locate the placard in the assembly
and orient it for readability without changing the shared artwork.

Per-atlas `ship` settings in a mod's `art/dims.json` select the maximum texture
dimensions. An optional `uastc` mapping sets an explicit compression quality per map
channel when the automatic ETC1S encoding causes visible artifacts. The encoder
records the override in its fingerprint alongside the master hash and ship size.

## Showcase renders

Use the shared [showcase tool](../tools/modeling/showcase.md) with its default `ksa` profile for fast
visual design iterations before exporting the approved source art to KSA. It applies perspective framing,
direct solar lighting, the KSA metallic shader approximation and the Hable display curve. Render only the
changed parts and relevant angles at modest resolution with 8–12 samples. The JSON manifest identifies the
assembly files and saved frames; the renderer excludes picking and collision objects and leaves the authored
files intact. Native KSA lighting and exported assets are reviewed after the design is approved. Run the
Blender self-check from the repository root:

```sh
blender --background --factory-startup --python-exit-code 1 \
  --python tools/modeling/test_showcase.py
```

### Matching isolated KSA lighting

Use [the solar shader](../tools/modeling/ksa_preview_lighting.py) and
[the SDR display transform](../tools/modeling/ksa_preview_display.py) in disposable Blender scenes.
The [rover core preview](../mods/ooo-rovers/art/core_preview.py) shows how to set the camera, choose the
Cycles device and render an EXR. Each part family owns its camera distances, angles and framing.

The default showcase uses these functions automatically. For custom cameras, call `preview_materials(meshes, contact=True)` on evaluated copies from `showcase.snapshot_part`. The
material needs a Principled shader. Linked Base Color, Metallic, Roughness and Normal inputs use the authored maps.
Name color images with `_Diffuse.png` and `_Emissive.png` suffixes for the game's power-law decode.
Set the three inputs of each returned direction node to the normalized world vector toward the sun.
The preview emits the direct response and uses a black world. Leave indirect bounces off.
Save the linear frame to `<stem>.exr` and call `render_hable(Path(stem), glow=True)` for a display PNG.
Disable contact and glow to examine the direct lighting alone. The controls and limitations are in
[the rover art guide](../mods/ooo-rovers/docs/rovers/art.md#comparing-blender-and-the-isolated-ksa-studio).
