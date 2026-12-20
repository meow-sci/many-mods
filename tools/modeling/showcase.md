# Part showcases

`showcase.py` makes PNG studio renders and labeled contact sheets from editable
Blender assemblies or standalone models. It only needs Blender with Cycles
(tested with Blender 5.3). Paths and commands work with Blender installed on
Windows or Linux, including execution from a terminal without the game.

From the repository root, with `blender` on PATH:

```shell
blender --background --factory-startup --python-exit-code 1 --python tools/modeling/showcase.py -- mods/ooo-electrics/art/showcase.json --output artifacts/showcase/ooo-electrics
```

In PowerShell, use `& $env:BLENDER` in place of `blender` if the environment
variable holds the full executable path. All arguments after `--` belong to
the showcase script.

For a quicker proof of selected parts and views, add arguments such as:

```shell
--parts LightPod LightTwin --profiles studio dark --views three-quarter rear --size 768 512 --samples 16
```

An image is named `<part-id>--<profile>--<view>.png`. Each lighting profile
also gets a `sheet-<profile>.png` (or numbered pages when the number of parts
exceeds the page's row limit). Each sheet shows part names and optional
details in rows, with the same camera angles in columns. Panels frame their
individual objects, so they are not a common-scale size comparison. Output
directories can be regenerated with `--sheets-only` using the same image size
and selection, or skipped with `--no-sheets` when only individual renders are
needed.

## Showcase manifest

The JSON manifest is independent of the export and contains paths relative
to its own directory. A single-part example:

```json
{
  "title": "Equipment review",
  "size": [960, 640],
  "samples": 32,
  "views": ["three-quarter", "front", "rear"],
  "profiles": ["studio", "neutral", "dark"],
  "parts": [
    {
      "id": "Spotlight",
      "source": "LightPod.blend",
      "label": "Spotlight",
      "detail": "120 mm / 7 W",
      "frame": 0
    }
  ],
  "profile_overrides": {
    "studio": { "emission_scale": 0 },
    "neutral": { "emission_scale": 0 }
  }
}
```

Each part needs a unique `id` and source `.blend` path. Its `label` defaults to
the ID, and `detail` is optional. The script uses the saved active scene and
frame unless `scene` or `frame` selects another one. Set `collection` to a
collection name when a file contains several parts or when showcasing a
prototype in a library file.

The default views follow the authoring convention, with Blender +Z up, +X
across and +Y forward. `front`, `three-quarter`, `rear`, `side`, `top` and
`bottom` are available. Add or change a view in the manifest's
`view_directions` (a map from view names to camera directions from the
subject, such as `"rear": [0.8, -1, 0.2]`). A part can also override the
direction for a selected view through its own `view_directions` map.

The built-in lighting profiles have different ambient illumination,
softbox colors and strengths, and solid-color backdrops:

- `studio` uses a cool gray-blue backdrop and warm key, cool fill, rim and
  bounce lights.
- `neutral` uses a gray backdrop and balanced white illumination.
- `dark` uses a deep blue-charcoal backdrop, a lower key and fill, and
  comparatively strong rim lighting.

You can set these optional keys inside `profile_overrides.<profile>`:

| Key | Value |
| --- | --- |
| `background` | Backdrop color as `#RRGGBB` |
| `ambient_color` | Ambient light color as `#RRGGBB` |
| `ambient` | Nonnegative ambient strength |
| `light_scale` | One nonnegative multiplier for all four softboxes, or four ordered values (key, fill, rim, bounce) |
| `light_colors` | Four ordered `#RRGGBB` softbox colors |
| `emission_scale` | Nonnegative factor on authored top-level Principled and Emission shader strengths (default 1) |
| `exposure` | Blender AgX exposure adjustment, in stops (default 0) |
| `transparent` | Boolean flag to produce RGBA renders for this profile |

`--transparent` enables RGBA for every standalone image. Transparent renders
are composited over the profile backdrop on contact sheets. `margin` sets
the orthographic framing multiplier (default 1.22). `rows_per_sheet` sets the
maximum parts per page (default 5). The CLI can override parts, profiles,
views, resolution, samples and rows per sheet.

The script evaluates geometry at the selected saved frame, positions each
object and linked collection instance according to its evaluated world
transform, and derives an orthographic camera fit and softbox scale from the
visible world-space bounds. It retains material slots, linked textures and
evaluated mesh geometry in a disposable review scene. Use render-visible
geometry in the saved source view layer. Objects hidden from render and
objects named `*_VM`, `*_Collision` or `*_Collision_*` are excluded, as
are objects with `ksa_role` set to `picking`, `collision` or `collider`.
Source lights and cameras do not affect the renders. The source `.blend`
and any linked libraries are never saved by the showcase script.

## Check the authoring workflow

The Blender-side smoke check exercises a standalone collection and a file
containing translated instances of a linked collection. It checks geometry,
render-helper filtering and camera orientation:

```shell
blender --background --factory-startup --python-exit-code 1 --python tools/modeling/test_showcase.py
```
