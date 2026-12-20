# Part blueprints

`blueprints.py` produces editable, dimensioned SVG drawings of canonical Blender
assemblies and prototype collections. It uses Blender's evaluated mesh and
collection-instance geometry, runs in background mode, and has no dependencies
outside the Blender Python distribution. Models use metres in Blender and the
drawings report millimetres.

From the repository root, with Blender on PATH:

```sh
blender --background --factory-startup --python-exit-code 1 --python tools/modeling/blueprints.py -- mods/ooo-electrics/art/blueprints.json
```

Use `--sheet projector-family` to regenerate one sheet or repeat `--sheet` to
choose several. Use `--output path/to/review` to write draft drawings elsewhere.
Otherwise the output directory is relative to the manifest. Each sheet is
written as `<sheet-id>.svg`. The script does not save or edit Blender files.

## Manifest

Paths resolve relative to the manifest. Each sheet groups assemblies or
components that belong together in a design family. For example:

```json
{
  "title": "Equipment design",
  "output": "blueprints",
  "sheets": [
    {
      "id": "projectors",
      "title": "Projector family",
      "number": "A-01",
      "subtitle": "Common mounting and optical pitch",
      "pose_label": "Level rest pose, frame 0",
      "width": 1700,
      "views": ["front", "rear", "top", "right"],
      "view_scales": {"right": 2},
      "notes": ["The mounting plane is at Z = 0."],
      "rows": [
        {
          "id": "LightPod",
          "source": "LightPod.blend",
          "label": "Single projector",
          "frame": 0,
          "mount_axis": "Z",
          "hinge": "Hinge",
          "notes": ["Shared optical module"]
        },
        {
          "id": "LightPod_Head",
          "source": "Library.blend",
          "collection": "LightPod_Head",
          "label": "Projector housing",
          "frame": 0
        }
      ]
    }
  ]
}
```

Required fields are the manifest `title`, `sheets`, each sheet's unique `id`,
`title`, `rows`, and each row's `id` and `source`. A row can select the saved
scene, an explicitly named `scene`, or a prototype `collection` in its source.
Set `frame` to evaluate an animation pose, and select a `hinge` empty to draw its
axis and height above a horizontal mount. Mark a mounting plane using
`mount_axis` (`X`, `Y` or `Z`) and optional `mount_mm` (default `0`).

The available views are `front`, `rear`, `top`, `right`, `bottom` and `left`.
The first four form the default. Every view is orthographic in author space,
with W = X across, H = Z up, D = Y forward. Positive Y faces the front viewer.
The scale bar is based on the common scale of all unmodified columns. For
unusually shallow or small profiles, `view_scales` enlarges a column by the
stated multiplier consistently for every row. The dimension values remain
physical measurements. `max_drawing_height` in SVG pixels controls vertical
spacing and maximum geometry size. Increase `width` to accommodate large
families and review the SVG at its final size.

Optional row `callouts` and `feature_dimensions` add design-specific labels and
measurements that otherwise would require semantic knowledge of the geometry:

```json
{
  "callouts": [
    {"view": "rear", "point": [-16, -29.4, 9], "offset": [-28, -51], "label": "V-notch"}
  ],
  "feature_dimensions": [
    {"view": "front", "points": [[-62.5, 39, 72], [62.5, 39, 72]], "offset": 62, "prefix": "P "}
  ]
}
```

Points are in source author space in millimetres. Offsets are in SVG pixels.
`callouts` use `[dx, dy]` towards the label, and feature dimensions use a
signed distance from the two projected points. Set `vertical` to `true` for
a vertical feature dimension. Check these explicit points after model changes.
Notes and color `swatch` values are similarly authored in the manifest. The
overall W/H/D values in the sheet and the dimension label values derived from
them are recalculated on every run.

## Geometry and review

The generator evaluates visible render geometry in the selected scene or
collection at its selected frame, including instance matrices and modifiers.
Editor picking, collision and hidden render meshes are excluded. It welds
coincident vertices per instance, extracts silhouettes, creases, boundaries
and material-index transitions, and clips hidden portions with orthographic
ray casts against the actual mesh. Coplanar triangulation remains out of the
drawing. Change optional `feature_angle` (default 25 degrees) on a row to
show more or fewer creases. Visibility is sampled at approximately one SVG
pixel, so fine curves and partially occluded intersections remain approximate.

The SVG dimensions describe render geometry for design review and reuse.
They do not derive a tolerance, section cut, or collision envelope. Validate
functional clearances with the native part checks. Inspect the final SVG,
including feature annotations, at readable scale before checking it in.

Keep approved conceptual drawings as distinct design records, and regenerate
the current as-built sheets when the model geometry or dimensions change.
