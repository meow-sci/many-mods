"""Draw dimensioned, orthographic SVG sheets from authored Blender geometry.

Run with Blender in background mode. Coordinates follow the modeling convention
of +X across, +Y forward, +Z up. The manifest selects assemblies or library
collections; all drawing measurements are taken from evaluated mesh vertices.
"""

import argparse
from dataclasses import dataclass
from html import escape
import json
import math
from pathlib import Path
import re
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
from showcase import GEOMETRY_TYPES, rendered_objects, source_scene


PAPER = "#EEF1F3"
PANEL = "#F8FAFB"
INK = "#18364E"
SECONDARY = "#637788"
RULE = "#C5D0D8"
ACCENT = "#AC752B"
FEATURE = "#526D80"

# Each view has screen-right, screen-up, and direction towards the viewer.
# Thus a rear view is naturally reversed relative to the front view.
VIEWS = {
    "front": ((-1, 0, 0), (0, 0, 1), (0, 1, 0)),
    "rear": ((1, 0, 0), (0, 0, 1), (0, -1, 0)),
    "top": ((-1, 0, 0), (0, -1, 0), (0, 0, 1)),
    "right": ((0, -1, 0), (0, 0, 1), (-1, 0, 0)),
    "bottom": ((-1, 0, 0), (0, 1, 0), (0, 0, -1)),
    "left": ((0, 1, 0), (0, 0, 1), (1, 0, 0)),
}
DEFAULT_VIEWS = ("front", "rear", "top", "right")
AXES = {"X": Vector((1, 0, 0)), "Y": Vector((0, 1, 0)), "Z": Vector((0, 0, 1))}


@dataclass
class Face:
    normal: Vector
    material: int


@dataclass
class Geometry:
    points: list
    faces: list
    edges: dict
    tree: BVHTree
    minimum: Vector
    maximum: Vector
    hinge: Vector | None

    @property
    def size(self):
        return self.maximum - self.minimum


def snapshot(row):
    """Read source geometry without modifying or saving the authored files."""
    scene = source_scene(row)
    allowed = rendered_objects(scene.collection)
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    entries = []
    for instance in graph.object_instances:
        obj = instance.object
        if obj.type not in GEOMETRY_TYPES or not instance.show_self:
            continue
        if obj.original.as_pointer() not in allowed:
            continue
        if instance.parent and instance.parent.original.as_pointer() not in allowed:
            continue
        entries.append((obj.original, instance.matrix_world.copy()))

    points, faces, edges, polygons = [], [], {}, []
    for original, matrix in entries:
        obj = original.evaluated_get(graph)
        mesh = obj.to_mesh()
        try:
            # Weld coincident vertices within each mesh instance, including UV
            # splits. Otherwise triangulation seams can become false outlines.
            welded, indices = {}, []
            for vertex in mesh.vertices:
                point = matrix @ vertex.co * 1000.0
                key = tuple(round(n, 4) for n in point)
                if key not in welded:
                    welded[key] = len(points)
                    points.append(point)
                indices.append(welded[key])
            normal_transform = matrix.to_3x3().inverted().transposed()
            for polygon in mesh.polygons:
                vertices = tuple(indices[i] for i in polygon.vertices)
                if len(set(vertices)) < 3:
                    continue
                index = len(faces)
                normal = (normal_transform @ polygon.normal).normalized()
                faces.append(Face(normal, polygon.material_index))
                polygons.append(vertices)
                for a, b in zip(vertices, vertices[1:] + vertices[:1]):
                    if a != b:
                        edges.setdefault(tuple(sorted((a, b))), []).append(index)
        finally:
            obj.to_mesh_clear()

    if not polygons:
        raise ValueError(f"{row['id']}: no visible rendered mesh faces")
    minimum = Vector(min(p[i] for p in points) for i in range(3))
    maximum = Vector(max(p[i] for p in points) for i in range(3))
    if not all(math.isfinite(n) for n in (*minimum, *maximum)):
        raise ValueError(f"{row['id']}: non-finite geometry")
    hinge = None
    if row.get("hinge"):
        joint = scene.objects.get(row["hinge"])
        if joint is None:
            raise ValueError(f"{row['id']}: missing hinge {row['hinge']}")
        hinge = joint.matrix_world.translation * 1000.0
    print(f"MEASURE {row['id']}: W{maximum.x-minimum.x:.2f} "
          f"H{maximum.z-minimum.z:.2f} D{maximum.y-minimum.y:.2f} mm", flush=True)
    return Geometry(points, faces, edges, BVHTree.FromPolygons(points, polygons),
                    minimum, maximum, hinge)


def view_bounds(geometry, u, v):
    corners = [Vector((x, y, z)) for x in (geometry.minimum.x, geometry.maximum.x)
               for y in (geometry.minimum.y, geometry.maximum.y)
               for z in (geometry.minimum.z, geometry.maximum.z)]
    return (min(p.dot(u) for p in corners), min(p.dot(v) for p in corners),
            max(p.dot(u) for p in corners), max(p.dot(v) for p in corners))


def visible_edges(geometry, u, v, direction, scale, feature_angle):
    """Project exterior edges, clipping hidden segments with mesh ray casts.

    Coplanar tessellation is omitted. Creases, boundaries and material seams
    contribute only when visible along the orthographic viewing direction.
    The clipping interval is approximately one drawing pixel in the final SVG.
    """
    span = max(geometry.size)
    distance = max(span * 2, 1)
    tolerance = max(span * 0.00004, 0.002)
    threshold = math.cos(math.radians(feature_angle))
    facing = [face.normal.dot(direction) for face in geometry.faces]
    result = {"outline": [], "feature": []}

    def visible(point):
        hit, _, _, _ = geometry.tree.ray_cast(point + direction * distance, -direction, distance)
        return hit is None or (hit - point).dot(direction) <= tolerance

    for (a, b), adjacent in geometry.edges.items():
        sides = [facing[index] for index in adjacent]
        if max(sides) < 1e-5:
            continue
        normals = [geometry.faces[index].normal for index in adjacent]
        outline = len(sides) == 1 or min(sides) <= 1e-5
        crease = any(first.dot(second) < threshold for i, first in enumerate(normals)
                     for second in normals[i + 1:])
        seam = len({geometry.faces[index].material for index in adjacent}) > 1
        if not (outline or crease or seam):
            continue
        start, end = geometry.points[a], geometry.points[b]
        x1, y1 = start.dot(u), start.dot(v)
        x2, y2 = end.dot(u), end.dot(v)
        length = math.hypot(x2-x1, y2-y1) * scale
        if length < 0.20:
            continue
        # Use short, merged sampling intervals rather than outputting thousands
        # of tiny independent lines. At ordinary review magnification the
        # remaining subpixel clipping uncertainty is visually insignificant.
        samples = max(1, math.ceil(length / 1.4))
        run_start = None
        target = result["outline" if outline else "feature"]
        for step in range(samples):
            is_visible = visible(start.lerp(end, (step + 0.5) / samples))
            if is_visible and run_start is None:
                run_start = step / samples
            if run_start is not None and (not is_visible or step == samples - 1):
                stop = (step + 1 if is_visible else step) / samples
                target.append((x1 + (x2-x1)*run_start, y1 + (y2-y1)*run_start,
                               x1 + (x2-x1)*stop, y1 + (y2-y1)*stop))
                run_start = None
    return result


def mm(n):
    value = f"{n:.2f}".rstrip("0").rstrip(".")
    return value if value != "-0" else "0"


class Drawing:
    def __init__(self, width, height, title):
        self.items = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" '
                      f'viewBox="0 0 {width} {height}" role="img">',
                      f'<title>{escape(title)}</title>',
                      '<style>text{font-family:"Segoe UI",Arial,sans-serif;'
                      'font-variant-numeric:tabular-nums} .dim{paint-order:stroke;'
                      f'stroke:{PANEL};stroke-width:6;stroke-linejoin:round;}}</style>']
        self.rect(0, 0, width, height, PAPER)

    def rect(self, x, y, w, h, fill, stroke="none"):
        self.items.append(f'<rect x="{x:.2f}" y="{y:.2f}" width="{w:.2f}" height="{h:.2f}" '
                          f'fill="{fill}" stroke="{stroke}"/>')

    def line(self, x1, y1, x2, y2, stroke=RULE, width=1, dash=""):
        style = f' stroke-dasharray="{dash}"' if dash else ""
        self.items.append(f'<path d="M{x1:.2f},{y1:.2f} L{x2:.2f},{y2:.2f}" '
                          f'fill="none" stroke="{stroke}" stroke-width="{width}"{style}/>')

    def text(self, x, y, value, size=16, fill=INK, weight=400, anchor="start", rotation=0, dim=False):
        transform = f' transform="rotate({rotation} {x:.2f} {y:.2f})"' if rotation else ""
        css = ' class="dim"' if dim else ""
        self.items.append(f'<text x="{x:.2f}" y="{y:.2f}" font-size="{size}" fill="{fill}" '
                          f'font-weight="{weight}" text-anchor="{anchor}"{transform}{css}>'
                          f'{escape(str(value))}</text>')

    def projected_edges(self, segments, xy, color, width):
        commands = []
        for x1, y1, x2, y2 in segments:
            a, b = xy(x1, y1), xy(x2, y2)
            commands.append(f'M{a[0]:.2f},{a[1]:.2f}L{b[0]:.2f},{b[1]:.2f}')
        self.items.append(f'<path d="{" ".join(commands)}" stroke="{color}" stroke-width="{width}" '
                          f'fill="none" stroke-linecap="round" stroke-linejoin="round"/>')

    def callout(self, point, offset, label):
        x, y = point
        end_x, end_y = x+offset[0], y+offset[1]
        direction = 1 if offset[0] >= 0 else -1
        self.line(x, y, end_x-8*direction, end_y, ACCENT, 1.2)
        self.line(end_x-8*direction, end_y, end_x, end_y, ACCENT, 1.2)
        self.items.append(f'<circle cx="{x:.2f}" cy="{y:.2f}" r="2.5" fill="{ACCENT}"/>')
        self.text(end_x+4*direction, end_y+4, label, 13, ACCENT, 600,
                  "start" if direction > 0 else "end", dim=True)

    def dimension(self, x1, y1, x2, y2, offset, label, vertical=False):
        # Extension lines and slanted architectural ticks fit small dimensions
        # more predictably than arrowheads, especially at a common family scale.
        if vertical:
            a, b = (x1+offset, y1), (x2+offset, y2)
            self.line(x1, y1, a[0] + math.copysign(5, offset), y1, ACCENT, .8)
            self.line(x2, y2, b[0] + math.copysign(5, offset), y2, ACCENT, .8)
        else:
            a, b = (x1, y1+offset), (x2, y2+offset)
            self.line(x1, y1, x1, a[1] + math.copysign(5, offset), ACCENT, .8)
            self.line(x2, y2, x2, b[1] + math.copysign(5, offset), ACCENT, .8)
        self.line(*a, *b, ACCENT, 1.2)
        for x, y in (a, b):
            self.line(x-3.5, y+3.5, x+3.5, y-3.5, ACCENT, 1.5)
        if vertical:
            self.text(a[0]-6 if offset < 0 else a[0]+11, (a[1]+b[1])/2, label,
                      15, ACCENT, 600, "middle", -90, dim=True)
        else:
            self.text((a[0]+b[0])/2, a[1]-7, label, 15, ACCENT, 600, "middle", dim=True)

    def write(self, path):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text("\n".join(self.items + ["</svg>", ""]), encoding="utf-8")


def draw_view(drawing, row, geometry, name, cell, scale):
    x, y, width, height = cell
    u, v, direction = map(Vector, VIEWS[name])
    u0, v0, u1, v1 = view_bounds(geometry, u, v)
    cx, cy = x+width/2, y+height/2+4

    def xy(a, b):
        return cx+(a-(u0+u1)/2)*scale, cy-(b-(v0+v1)/2)*scale

    left, top = xy(u0, v1)
    right, bottom = xy(u1, v0)
    drawing.rect(x+1, y+1, width-2, height-2, PANEL)
    segments = visible_edges(geometry, u, v, direction, scale, row.get("feature_angle", 25))
    drawing.projected_edges(segments["feature"], xy, FEATURE, 1.05)
    drawing.projected_edges(segments["outline"], xy, INK, 1.45)

    if name == "front":
        drawing.dimension(left, top, right, top, -19, f"W {mm(u1-u0)}")
        drawing.dimension(right, top, right, bottom, 24, f"H {mm(v1-v0)}", vertical=True)
    elif name == "top":
        drawing.dimension(right, top, right, bottom, 24, f"D {mm(v1-v0)}", vertical=True)
    elif name in ("left", "right"):
        drawing.dimension(left, top, right, top, -19, f"D {mm(u1-u0)}")
        if row.get("mount_axis"):
            axis = AXES[row["mount_axis"]]
            if abs(v.dot(axis)) > .9:
                _, mount_y = xy(0, v.dot(axis) * row.get("mount_mm", 0))
                drawing.line(left-13, mount_y, right+13, mount_y, ACCENT, 1.3, "6 4")
                drawing.text(cx, mount_y+14, "MOUNT", 11, ACCENT, 600, "middle")
                if geometry.hinge is not None:
                    hu, hv = geometry.hinge.dot(u), geometry.hinge.dot(v)
                    hx, hy = xy(hu, hv)
                    drawing.line(hx-8, hy, hx+8, hy, ACCENT, 1.3)
                    drawing.line(hx, hy-8, hx, hy+8, ACCENT, 1.3)
                    drawing.dimension(left-9, hy, left-9, mount_y, -22,
                                      f"AXIS {mm(abs(geometry.hinge.dot(axis)-row.get('mount_mm', 0)))}",
                                      vertical=True)
            elif abs(u.dot(axis)) > .9:
                mount_x, _ = xy(u.dot(axis) * row.get("mount_mm", 0), 0)
                drawing.line(mount_x, top-7, mount_x, bottom+11, ACCENT, 1.3, "6 4")
                drawing.text(mount_x, bottom+24, "MOUNT", 11, ACCENT, 600, "middle")

    def project(point):
        p = Vector(point)
        return xy(p.dot(u), p.dot(v))

    for mark in row.get("callouts", []):
        if mark["view"] == name:
            drawing.callout(project(mark["point"]), mark["offset"], mark["label"])
    for mark in row.get("feature_dimensions", []):
        if mark["view"] != name:
            continue
        a, b = map(Vector, mark["points"])
        vertical = mark.get("vertical", False)
        measured = abs((b-a).dot(v if vertical else u))
        drawing.dimension(*project(a), *project(b), mark["offset"],
                          f"{mark.get('prefix', '')}{mm(measured)}", vertical)


def sheet_layout(sheet, rows):
    """Choose one consistent scale per sheet; deliberately reserve dimension margins."""
    views = sheet.get("views", DEFAULT_VIEWS)
    width = sheet.get("width", 1800)
    if not views or len(set(views)) != len(views) or set(views) - VIEWS.keys():
        raise ValueError(f"{sheet['id']}: invalid or duplicate orthographic views")
    if width < 900:
        raise ValueError(f"{sheet['id']}: width must be at least 900")
    dimensions = []
    view_scales = sheet.get("view_scales", {})
    if set(view_scales) - set(views) or any(not math.isfinite(n) or n <= 0 for n in view_scales.values()):
        raise ValueError(f"{sheet['id']}: view scale factors must be positive for selected views")
    for name in views:
        u, v, _ = map(Vector, VIEWS[name])
        bounds = [view_bounds(geometry, u, v) for _, geometry in rows]
        factor = view_scales.get(name, 1)
        dimensions.append((max(b[2]-b[0] for b in bounds)*factor, max(b[3]-b[1] for b in bounds)*factor))
    available = width - 104 - 238
    margins = [120 if name in ("right", "left") else 96 for name in views]
    span = sum(d[0] for d in dimensions)
    max_height = max(d[1] for d in dimensions)
    if not span or not max_height:
        raise ValueError(f"{sheet['id']}: selected views have no drawable geometry")
    target = (available-sum(margins)) / span
    target = min(target, sheet.get("max_drawing_height", 174) / max_height)
    if target <= 0:
        raise ValueError(f"{sheet['id']}: sheet too narrow for the requested views")
    widths = [margin + target*d[0] for margin, d in zip(margins, dimensions)]
    extra = (available-sum(widths))/len(widths)
    columns = [width+extra for width in widths]
    row_height = max(180, math.ceil(max_height*target+100),
                     max(136 + 22*len(row.get("notes", [])) for row, _ in rows))
    return target, row_height, columns


def draw_sheet(title, sheet, rows, output):
    width = sheet.get("width", 1800)
    views = sheet.get("views", DEFAULT_VIEWS)
    view_scales = sheet.get("view_scales", {})
    scale, row_height, columns = sheet_layout(sheet, rows)
    notes = sheet.get("notes", [])
    height = 182 + row_height*len(rows) + 95 + len(notes)*23
    drawing = Drawing(width, height, f"{title} / {sheet['title']}")
    drawing.text(52, 42, title.upper(), 19, ACCENT, 700)
    drawing.text(52, 86, sheet["title"], 40, INK, 700)
    drawing.text(53, 116, sheet.get("subtitle", "Dimensioned authoring geometry"), 19, SECONDARY)
    drawing.text(width-52, 48, sheet.get("number", sheet["id"]).upper(), 18, SECONDARY, 600, "end")
    drawing.text(width-52, 75, "AS BUILT  /  MM", 18, INK, 700, "end")
    drawing.text(width-52, 104, "ORTHOGRAPHIC  ·  SCALES BY COLUMN" if view_scales else "ORTHOGRAPHIC  ·  COMMON SCALE",
                 14, SECONDARY, 500, "end")
    drawing.line(52, 137, width-52, 137, RULE, 1.4)
    drawing.text(52, 164, "PART / MEASURED ENVELOPE", 14, SECONDARY, 700)
    x = 52+238
    for name, col_width in zip(views, columns):
        title = name.upper()
        if view_scales.get(name, 1) != 1:
            title += f" ×{view_scales[name]:g}"
        drawing.text(x+col_width/2, 164, title, 16, SECONDARY, 700, "middle")
        x += col_width

    for index, (row, geometry) in enumerate(rows):
        y = 182 + index*row_height
        drawing.line(52, y, width-52, y, RULE, 1)
        drawing.text(52, y+29, row.get("label", row["id"]), 20, INK, 700)
        drawing.text(52, y+52, row["id"], 14, SECONDARY, 500)
        drawing.text(52, y+83, f"W {mm(geometry.size.x)}   H {mm(geometry.size.z)}", 17, INK, 600)
        drawing.text(52, y+105, f"D {mm(geometry.size.y)} mm", 17, INK, 600)
        note_y = y+131
        if row.get("swatch"):
            drawing.rect(53, note_y-13, 12, 12, row["swatch"], RULE)
        for note_index, note in enumerate(row.get("notes", [])):
            drawing.text(72 if note_index == 0 and row.get("swatch") else 52, note_y, note, 15, SECONDARY)
            note_y += 22
        x = 52+238
        for name, col_width in zip(views, columns):
            draw_view(drawing, row, geometry, name, (x, y+1, col_width, row_height-2),
                      scale*view_scales.get(name, 1))
            x += col_width

    footer_y = 182+row_height*len(rows)
    drawing.line(52, footer_y, width-52, footer_y, RULE, 1.4)
    for index, note in enumerate(notes):
        drawing.text(52, footer_y+28+index*23, note, 16, SECONDARY)
    end = footer_y+32+len(notes)*23
    # A physical scale bar remains correct if the SVG is resized or printed.
    bar = 0.1
    for candidate in (0.2, 0.5, 1, 2, 5, 10, 20, 50, 100, 200, 500):
        if candidate*scale > 160:
            break
        bar = candidate
    bx = width-52-bar*scale
    drawing.line(bx, end, width-52, end, INK, 2)
    for pos in (bx, bx+bar*scale/2, width-52):
        drawing.line(pos, end-6, pos, end+6, INK, 1.4)
    drawing.text(bx, end+24, "0", 12, SECONDARY, 500, "middle")
    drawing.text(width-52, end+24, f"{bar} mm", 12, SECONDARY, 500, "end")
    if view_scales:
        drawing.text(width-52, end-14, "BASE SCALE", 11, SECONDARY, 500, "end")
    pose_label = sheet.get("pose_label", "Authored pose")
    drawing.text(52, end+8, f"Evaluated render geometry · {pose_label} · W = X, H = Z, D = Y", 14, SECONDARY)
    drawing.write(output / f"{sheet['id']}.svg")


def identifier(value):
    if not isinstance(value, str) or not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_-]*", value):
        raise ValueError(f"Invalid sheet id {value!r}")
    return value


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path)
    parser.add_argument("--sheet", action="append", help="draw only this sheet (repeatable)")
    parser.add_argument("--output", type=Path, help="override the manifest output directory")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    manifest = args.manifest.resolve()
    config = json.loads(manifest.read_text(encoding="utf-8"))
    sheets = {identifier(sheet["id"]): sheet for sheet in config["sheets"]}
    if len(sheets) != len(config["sheets"]):
        raise ValueError("Sheet IDs must be distinct")
    selected = args.sheet or list(sheets)
    if set(selected) - sheets.keys():
        raise ValueError(f"Unknown sheets: {sorted(set(selected)-sheets.keys())}")
    output = args.output.resolve() if args.output else manifest.parent / config.get("output", "blueprints")
    for sheet_id in selected:
        sheet = sheets[sheet_id]
        rows = []
        for row in sheet["rows"]:
            if row.get("mount_axis") and row["mount_axis"] not in AXES:
                raise ValueError(f"{row['id']}: mount_axis must be X, Y or Z")
            source = (manifest.parent / row["source"]).resolve()
            if not source.is_file():
                raise ValueError(f"{row['id']}: missing authored source {source}")
            definition = {**row, "source": source}
            rows.append((definition, snapshot(definition)))
        if not rows:
            raise ValueError(f"{sheet_id}: no rows")
        draw_sheet(config["title"], sheet, rows, output)
        print(f"WROTE {output / (sheet_id+'.svg')}", flush=True)


if __name__ == "__main__":
    main()
