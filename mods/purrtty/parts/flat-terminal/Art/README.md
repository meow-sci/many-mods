# Flat Terminal art

`FlatTerminal.blend` is the editable source: the `purrTTY_FlatTerminal` collection with the bezel,
the screen glass, the picking twin, the orientation marker, the status light, and the five material
sets with their textures packed. Nothing
from Core is used. `Charcoal-preview.png` and `Beige-preview.png` show both finishes.

The part is a cockpit-scale flat screen: 0.272 × 0.221 m outside, 31.5 mm deep, with a slim bezel
(about 10 mm) whose inner edge slopes down to the glass like a CRT bezel, and a back that tapers to
the mounting face. It is deliberately low poly: each outer corner is a small three-segment arc (8 mm radius) and every
surface is flat shaded. The screen opening is a plain rectangle with square corners whose bottom
edge is exactly the terminal panel area, 0.252 × 0.200 m, so a terminal panel fills it edge to edge
with no rounded corners to clip. The panel plane is 3 mm behind the bezel's front face; the glass
is one quad 1.5 mm behind the panel whose edge tucks into the inset slope. A small red triangle
(8 mm wide, 5.5 mm tall) inlaid in the top border points down at the screen, its tip just over the
inset slope, and stands 1.2 mm proud of the front face, so the part's up is visible in the editor. A 3 mm hexagonal status light lens sits on
the bottom border. The landscape and portrait parts use all of these unchanged; the XML turns the
bezel and moves the marker and light.

| Mesh | Triangles | Material |
|---|---:|---|
| `purrTTY_FlatTerminal_Bezel` | 138 | Charcoal or Beige (per variant) |
| `purrTTY_FlatTerminal_Screen` | 2 | Screen (near-black glass) |
| `purrTTY_FlatTerminal_Bezel_VM` (picking, a box) | 12 | none |
| `purrTTY_FlatTerminal_Marker` (also its picking mesh) | 7 | Red |
| `purrTTY_FlatTerminal_StatusLight` | 16 | Led (with an emissive map) |

Textures are deterministic 64 px diffuse/normal/ORM maps from `terminal_textures.py`; colour maps
are sRGB, normal and ORM linear, AO/Roughness/Metallic in R/G/B. The Led set adds an all-white
emissive map: KSA's mesh shader tints emissive texels with the part's status-light colour. The GLB carries no materials: the
XML binds the PNGs.

## Frames

Authoring frame: metres, the mounting back at z = 0, +Z out of the screen, +Y up, +X right.

- The bezel and its picking twin are baked into KSA part space with `(x, y, z) -> (-y, -x, -z)`
  (the same bake as the Unscience Beverage Cooler), so the screen faces part -Z, its top is part -X,
  and the surface-mount connector is the cooler's.
- The screen is exported in the *screen frame* as a unit rectangle (1.01 overscan). The XML places the
  `Screen` sub-part at the panel centre (`Position Z="-0.0285"`), rotated by `X = pi, Z = -pi/2` (the
  inverse of the bake, which is its own inverse) and scaled to the panel size. That sub-part's frame is
  the in-world terminal's panel frame; see `docs/how-to.md`, "Showing a terminal on a Flat Terminal part".
- The marker and the status light are exported in that screen frame too, with their origin on the
  front face (the marker's on the top edge's midpoint), and placed with the same rotation.

Every node is exported untransformed (KSA reads meshes, not nodes) and every winding is explicit:
walls face out, the back cap faces the mount, the glass faces +Z. Faces buried in the bezel (the
marker's and the light's bottoms) are left out.

## Rebuild

In Blender's Python console, or through the Blender MCP's code execution, with the real path:

```python
from pathlib import Path
art = Path('/absolute/path/to/mods/purrtty/parts/flat-terminal/Art')
for name in ('create_terminal', 'preview_terminal'):
    p = art / (name + '.py')
    exec(compile(p.read_text(), str(p), 'exec'), {'__name__': '__main__', '__file__': str(p)})
```

`create_terminal.py` rebuilds only its own collection, writes `../Meshes/purrTTY_FlatTerminal.glb`,
`../Textures/*.png` and `FlatTerminal.blend` (only that collection's data). `preview_terminal.py`
renders the previews in a throwaway scene and removes it again. Then run
`dotnet test mods/purrtty/tests/purrTTY.Display.Tests -c Release` from the repository root:
`FlatTerminalPartAssetTests` checks paths, refs, untransformed nodes, unique model keys and the
screen placement. Only the XML, GLB and PNGs ship; this folder stays in the repository.
