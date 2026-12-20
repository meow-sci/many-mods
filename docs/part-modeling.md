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
| `Example_Projector` | The required single render mesh, with an active UV map. Material slots are authoring aids. |
| `Example_Projector_VM` | Optional simplified mesh for editor picking. |
| `Example_Projector_Collision` | Optional convex-hull collider. Additional hulls may use `_Collision_<suffix>`. |

The collection origin is the subpart pivot. Keep the collection's Instance Offset zero and its mesh objects
unparented. Local mesh transforms are baked into the exported vertices. Modifiers are evaluated;
triangulated corner positions, normals and UVs are preserved. The exporter removes Blender materials because
KSA selects its PBR material in XML and draws each mesh's first primitive. Meshes for picking and collision
can be hidden in the library and assembly viewport.

Edit a shared collection once to change every assembly that links it. The exporter reads the library directly
and emits each referenced collection's geometry once per asset pack, even when several parts and wrappers use it.
Use one unique mesh ID and one consistent native `PartModel Key` for the same render model and material.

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

The source-only `Model` attribute ties a SubPart definition to its library collection. Its PartModel needs
an explicit material and key; the exporter supplies `Mesh`, optionally `MeshView`, and the `Collider/Colliders`
list if the collection has hulls. Author a Collider component with a key only when the collection includes
hulls. A second SubPart can use the same collection and PartModel key with a different native Light component.
KSA caches models by PartModel key, so the mesh, material and other PartModel properties must agree wherever
a key is reused.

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
If no hulls are authored, only the render atlas is generated. Keep exported resources with their matching
textures, metadata and animations in the normal asset folder. Retire old generated resources explicitly
when replacing a previous exporter.

Re-run the command with `--check` to compare every generated file byte-for-byte without writing. The
exporter rejects generated paths that target the source XML, included fragments or any authored `.blend`
file, or point outside the output directory. It validates model and placement names, linked library
identity, references to local mesh and animation assets, positive scales, representable transforms,
unique asset IDs and consistent reused PartModel keys before writing.

Run the shared tests from the repository root:

```sh
python tools/modeling/test_part_format.py
blender --background --factory-startup --python-exit-code 1 \
  --python tools/modeling/test_blender_parts.py
```

The Blender test builds a temporary linked library and animated assembly with nonidentity transforms,
shared models, custom split normals, UVs, a modifier and hidden picking/collision geometry. It verifies
the binary geometry attributes, native XML placements, clip samples, source immutability and repeatable output.

## Showcase renders

Use the shared [showcase tool](../tools/modeling/showcase.md) to render the canonical Blender assemblies
with configurable studio lighting, camera views and contact sheets. Its JSON manifest identifies the
assembly files and saved frames to render. The tool excludes picking and collision objects and leaves
the authored files intact. Run its Blender self-check from the repository root:

```sh
blender --background --factory-startup --python-exit-code 1 \
  --python tools/modeling/test_showcase.py
```
