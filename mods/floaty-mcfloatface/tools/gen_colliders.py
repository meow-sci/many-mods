#!/usr/bin/env python3
"""Generate the Floaty McFloatface pod's hollow collider set and write it into assets/FloatyMcFloatface.xml.

Development tool, standard library only. It reads the stock interior layout (CoreIVASpaceAAssets.xml from the
ksa-game-assemblies Content snapshot beside this repository) and the stock prop meshes (CoreIVAPropA_MeshAtlas.glb
from a KSA installation, read only), then replaces everything between the BEGIN/END generated markers in the
asset file. Re-run it after a KSA upgrade that moves the interior; check_assets.py validates the result without
any game files (CI runs that one).

    python3 tools/gen_colliders.py [--game "C:/Program Files/Ahwoo/Games/Kitten Space Agency"] [--content DIR]
                                   [--dry-run]

The shapes, in the pod's assembly frame (see capsule_geometry.py and ../docs/colliders.md):

* a ring of 12 flat boxes in three slanted bands, inscribed in the stock hull's cone: the outside of the pod and
  the cabin walls and ceiling at once (the stock collider is one convex hull, which would fill the cabin);
* the heat-shield end, the instrument-panel bulkhead and a solid nose plug (the docking tunnel is closed);
* floor plates at the floor grates;
* one oriented box per large interior prop (seats, headrests, consoles, instrument panels, sticks, levers, the bag),
  each the prop mesh's own bounding box placed and turned exactly as the stock interior places it;
* a capsule per seat for the kitten sitting in it (assumed always seated: colliders cannot change at run time),
  from the interior's IVASeat rows (CoreIVASpaceAGameData.xml) and the game's seated-kitten offset;
* a slab behind each window, its cabin face on the window glass (fitted to the stock glass mesh): the windows sit in
  wells below the hull's cone, where the hull ring does not reach.
"""

import argparse
import json
import math
import os
import re
import struct
import sys
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from capsule_geometry import (Box, Capsule, Cylinder, fmt, outside_hull, quat_from_axes, quat_from_xyz, quat_to_xyz,  # noqa: E402
                              r_out, rotate)

MOD_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REPO_ROOT = os.path.dirname(os.path.dirname(MOD_DIR))
ASSET_FILE = os.path.join(MOD_DIR, "assets", "FloatyMcFloatface.xml")
LAYOUT_FILE = os.path.join(MOD_DIR, "src", "Core", "CabinLayout.cs")
BEGIN, END = "<!-- BEGIN generated colliders (tools/gen_colliders.py) -->", "<!-- END generated colliders -->"

RING_SIDES = 12
# (x0, x1, thickness): two cabin bands and the nose band.
RING_BANDS = [(-0.996, -0.35, 0.13), (-0.35, 0.34, 0.13), (0.34, 1.036, 0.10)]
FLOOR_TOP, FLOOR_THICKNESS = 0.42, 0.08
FLOOR_BANDS = [(-0.93, -0.45), (-0.45, 0.0), (0.0, 0.24)]

# Interior props that get a box: large enough to hit, and part of the cabin's shape.
PROPS = ("ChairA", "ChairAHeadrest", "CentralConsoleA", "ConsoleAPanelA", "ConsoleAPanelB", "ConsoleAPanelC",
         "ConsoleAPanelD", "ConsoleAPanelE", "ConsoleAPanelF", "JoystickA", "ThrottleABase", "InternalLeverABase",
         "UtilityBagA")
MIN_PROP_THICKNESS = 0.04  # thin panels get at least this much depth, so a fast sardine does not tunnel through

# The seated kitten: KSA.KittenLocomotionTuning.SeatedOffset puts the model origin 0.63 m below the IVASeat position
# along the seat's up axis, and KSA.CrewPortraitPanel takes the eyes 0.7552 m above that origin. The capsule runs from
# just above the origin to the top of the head, a little behind the seat position (the body, not the eyes).
SEATED_OFFSET_UP = -0.63
KITTEN_BOTTOM, KITTEN_TOP = 0.10, 0.95  # metres above the seated model origin
KITTEN_RADIUS = 0.17
KITTEN_BACK = 0.03  # metres behind the seat position, along -forward

# Window slabs: the glass's extent plus this margin on each side, this thick, the cabin face this far behind the
# glass surface's innermost point (the glass is slightly curved).
WINDOW_MARGIN, WINDOW_THICKNESS, WINDOW_INSET = 0.01, 0.04, 0.0


def mesh_vertices(js, binary, name):
    mesh = next((m for m in js["meshes"] if m.get("name") == name), None)
    if mesh is None:
        raise SystemExit(f"mesh {name} not found")
    out = []
    for prim in mesh["primitives"]:
        acc = js["accessors"][prim["attributes"]["POSITION"]]
        view = js["bufferViews"][acc["bufferView"]]
        offset = view.get("byteOffset", 0) + acc.get("byteOffset", 0)
        stride = view.get("byteStride", 12)
        out += [struct.unpack_from("<3f", binary, offset + i * stride) for i in range(acc["count"])]
    return out


def eigen3(m):
    """Jacobi eigen-decomposition of a symmetric 3x3 matrix: (eigenvalues, eigenvectors)."""
    a = [row[:] for row in m]
    v = [[1.0 if i == j else 0.0 for j in range(3)] for i in range(3)]
    for _ in range(60):
        p, q = max(((0, 1), (0, 2), (1, 2)), key=lambda pq: abs(a[pq[0]][pq[1]]))
        if abs(a[p][q]) < 1e-15:
            break
        theta = 0.5 * math.atan2(2 * a[p][q], a[q][q] - a[p][p])
        c, s = math.cos(theta), math.sin(theta)
        for k in range(3):
            a[k][p], a[k][q] = c * a[k][p] - s * a[k][q], s * a[k][p] + c * a[k][q]
        for k in range(3):
            a[p][k], a[q][k] = c * a[p][k] - s * a[q][k], s * a[p][k] + c * a[q][k]
        for k in range(3):
            v[k][p], v[k][q] = c * v[k][p] - s * v[k][q], s * v[k][p] + c * v[k][q]
    return [a[i][i] for i in range(3)], [tuple(v[k][i] for k in range(3)) for i in range(3)]


def load_glb(path):
    data = open(path, "rb").read()
    if data[:4] != b"glTF":
        raise SystemExit(f"{path} is not a GLB file")
    offset, js, binary = 12, None, None
    while offset < len(data):
        length, kind = struct.unpack_from("<II", data, offset)
        chunk = data[offset + 8:offset + 8 + length]
        offset += 8 + length
        if kind == 0x4E4F534A:
            js = json.loads(chunk)
        else:
            binary = chunk
    return js, binary


def mesh_bounds(js, binary, name):
    mesh = next((m for m in js["meshes"] if m.get("name") == name), None)
    if mesh is None:
        raise SystemExit(f"mesh {name} not found in the prop atlas")
    lo, hi = [math.inf] * 3, [-math.inf] * 3
    for prim in mesh["primitives"]:
        acc = js["accessors"][prim["attributes"]["POSITION"]]
        lo = [min(a, b) for a, b in zip(lo, acc["min"])]
        hi = [max(a, b) for a, b in zip(hi, acc["max"])]
    return lo, hi


def placements(content_dir):
    root = ET.parse(os.path.join(content_dir, "CoreIVASpaceAAssets.xml")).getroot()
    part = next(p for p in root.findall("Part") if p.get("Id") == "CoreIVASpaceA_Prefab_MediumCapsuleA")
    for sub in part.find("SubParts").findall("SubPart"):
        values = {"Position": (0.0, 0.0, 0.0), "Rotation": (0.0, 0.0, 0.0), "Scale": (1.0, 1.0, 1.0)}
        transform = sub.find("Transform")
        if transform is not None:
            for name, default in (("Position", 0.0), ("Rotation", 0.0), ("Scale", 1.0)):
                element = transform.find(name)
                if element is not None:
                    values[name] = tuple(float(element.get(axis, default)) for axis in "XYZ")
        yield sub.get("Key"), sub.get("Ref"), values


def ring():
    shapes = []
    half_angle = math.pi / RING_SIDES
    for band, (x0, x1, thickness) in enumerate(RING_BANDS):
        d0, d1 = r_out(x0) * math.cos(half_angle), r_out(x1) * math.cos(half_angle)
        width = 2 * max(r_out(x0), r_out(x1)) * math.sin(half_angle) * 1.02
        length = math.hypot(x1 - x0, d1 - d0)
        sx, sr = (x1 - x0) / length, (d1 - d0) / length
        ox, orad = -sr, sx  # outward normal of the band in the (x, radius) plane
        for k in range(RING_SIDES):
            a = 2 * math.pi * (k + 0.5) / RING_SIDES
            radial, tangent = (0.0, math.cos(a), math.sin(a)), (0.0, -math.sin(a), math.cos(a))
            ex = tuple(sx * (1 if i == 0 else 0) + sr * radial[i] for i in range(3))
            ez = tuple(ox * (1 if i == 0 else 0) + orad * radial[i] for i in range(3))
            ey = tuple(-v for v in tangent)  # keeps (ex, ey, ez) right-handed
            mx, md = (x0 + x1) / 2 - ox * thickness / 2, (d0 + d1) / 2 - orad * thickness / 2
            centre = (mx, md * radial[1], md * radial[2])
            euler = quat_to_xyz(quat_from_axes(ex, ey, ez))
            shapes.append(Box(f"Hull{band + 1}_{k + 1:02d}", centre, (length, width, thickness), euler,
                              "hull band" if band < 2 else "nose band"))
    return shapes


def bulkheads():
    return [
        Cylinder("HeatShield", -0.996, -0.93, 1.22, "aft wall"),
        Cylinder("PanelBulkhead", 0.24, 0.34, 0.70, "behind the instrument panel"),
        Cylinder("NosePlug", 0.34, 1.03, 0.48, "closes the docking tunnel"),
    ]


def floors():
    shapes = []
    bottom = FLOOR_TOP + FLOOR_THICKNESS
    for i, (x0, x1) in enumerate(FLOOR_BANDS):
        # As wide as the hull lets the plate's lower corners be at the band's narrow (nose-side) end.
        limit = r_out(x1) * math.cos(math.pi / RING_SIDES)
        half_width = math.sqrt(max(limit * limit - bottom * bottom, 0.0))
        shapes.append(Box(f"Floor{i + 1}", ((x0 + x1) / 2, 0.0, FLOOR_TOP + FLOOR_THICKNESS / 2),
                          (x1 - x0, 2 * half_width, FLOOR_THICKNESS), note="floor"))
    return shapes


def props(content_dir, game_dir):
    js, binary = load_glb(os.path.join(game_dir, "Content", "Core", "Meshes", "CoreIVAPropA_MeshAtlas.glb"))
    shapes = []
    for key, ref, values in placements(content_dir):
        name = ref.replace("CoreIVAPropA_Subpart_", "")
        if not ref.startswith("CoreIVAPropA_Subpart_") or name not in PROPS:
            continue
        lo, hi = mesh_bounds(js, binary, ref)
        scale = values["Scale"]
        local_centre = tuple((a + b) / 2 * s for a, b, s in zip(lo, hi, scale))
        lengths = tuple(max((b - a) * abs(s), MIN_PROP_THICKNESS) for a, b, s in zip(lo, hi, scale))
        q = quat_from_xyz(values["Rotation"])
        centre = tuple(p + c for p, c in zip(values["Position"], rotate(q, local_centre)))
        shapes.append(Box(key.replace("CoreIVAPropA_Subpart_", ""), centre, lengths, values["Rotation"], name))
    return shapes


def seats(content_dir):
    """A capsule along each IVASeat's up axis where its kitten sits."""
    root = ET.parse(os.path.join(content_dir, "CoreIVASpaceAGameData.xml")).getroot()
    part = next(p for p in root.findall("Part") if p.get("Id") == "CoreIVASpaceA_Prefab_MediumCapsuleA")
    shapes = []
    for seat in part.iter("IVASeat"):
        def vec(tag, default):
            e = seat.find(tag)
            return tuple(float(e.get(a, 0.0)) for a in "XYZ") if e is not None else default
        position, forward, up = vec("Position", (0.0, 0.0, 0.0)), vec("ForwardAxis", (1.0, 0.0, 0.0)), vec("UpAxis", (0.0, 0.0, -1.0))
        n = math.sqrt(sum(c * c for c in up))
        up = tuple(c / n for c in up)
        n = math.sqrt(sum(c * c for c in forward))
        forward = tuple(c / n for c in forward)
        origin = tuple(p + u * SEATED_OFFSET_UP for p, u in zip(position, up))
        mid = (KITTEN_BOTTOM + KITTEN_TOP) / 2
        centre = tuple(o + u * mid - f * KITTEN_BACK for o, u, f in zip(origin, up, forward))
        # Bepu's capsule axis is local Y: the rotation takes local Y to the seat's up axis.
        side = tuple(forward[(i + 1) % 3] * up[(i + 2) % 3] - forward[(i + 2) % 3] * up[(i + 1) % 3] for i in range(3))
        euler = quat_to_xyz(quat_from_axes(forward, up, side))
        key = "Kitten" + seat.get("Key").rsplit("_", 1)[-1].replace("Seat", "")
        shapes.append(Capsule(key, centre, euler, KITTEN_TOP - KITTEN_BOTTOM - 2 * KITTEN_RADIUS, KITTEN_RADIUS,
                              "a seated kitten"))
    return shapes


def windows(game_dir):
    """A slab behind each pane of the stock window glass, its cabin face on the glass."""
    js, binary = load_glb(os.path.join(game_dir, "Content", "Core", "Meshes", "CoreIVASpaceA_MeshAtlas.glb"))
    glass = mesh_vertices(js, binary, "CoreIVASpaceA_Subpart_MediumCapsuleAWindowGlass")
    shapes = []
    for name, sign in (("WindowA", 1), ("WindowB", -1)):
        pts = [p for p in glass if p[1] * sign > 0]
        c = tuple(sum(p[i] for p in pts) / len(pts) for i in range(3))
        cov = [[sum((p[i] - c[i]) * (p[j] - c[j]) for p in pts) for j in range(3)] for i in range(3)]
        values, vectors = eigen3(cov)
        order = sorted(range(3), key=lambda i: values[i])
        normal, minor, major = (vectors[i] for i in order)
        dot = lambda a, b: sum(x * y for x, y in zip(a, b))
        if dot(normal, (0.0, c[1], c[2])) < 0:  # outward: away from the pod's axis
            normal = tuple(-x for x in normal)
        cross = tuple(major[(i + 1) % 3] * minor[(i + 2) % 3] - major[(i + 2) % 3] * minor[(i + 1) % 3] for i in range(3))
        if dot(cross, normal) < 0:
            minor = tuple(-x for x in minor)
        rel = [tuple(p[i] - c[i] for i in range(3)) for p in pts]
        along_a, along_b, depth = ([dot(r, axis) for r in rel] for axis in (major, minor, normal))
        inner = min(depth) - WINDOW_INSET
        mid_a, mid_b = (max(along_a) + min(along_a)) / 2, (max(along_b) + min(along_b)) / 2
        centre = tuple(c[i] + major[i] * mid_a + minor[i] * mid_b + normal[i] * (inner + WINDOW_THICKNESS / 2)
                       for i in range(3))
        lengths = (max(along_a) - min(along_a) + 2 * WINDOW_MARGIN, max(along_b) - min(along_b) + 2 * WINDOW_MARGIN,
                   WINDOW_THICKNESS)
        shapes.append(Box(name, centre, lengths, quat_to_xyz(quat_from_axes(major, minor, normal)), "behind the window glass"))
    return shapes


def to_xml(shapes):
    lines = [BEGIN]
    for s in shapes:
        if isinstance(s, Capsule):
            c, e = s.centre, s.euler
            lines.append(
                f'<Capsule Key="{s.key}"><LocationAsmb X="{fmt(c[0])}" Y="{fmt(c[1])}" Z="{fmt(c[2])}" />'
                f'<Collider2Asmb X="{fmt(e[0])}" Y="{fmt(e[1])}" Z="{fmt(e[2])}" />'
                f'<LengthY M="{fmt(s.length)}" /><Radius M="{fmt(s.radius)}" /></Capsule> <!-- {s.note} -->')
        elif isinstance(s, Cylinder):
            e = Cylinder.EULER
            lines.append(
                f'<Cylinder Key="{s.key}"><LocationAsmb X="{fmt(s.centre[0])}" Y="0" Z="0" />'
                f'<Collider2Asmb X="{fmt(e[0])}" Y="{fmt(e[1])}" Z="{fmt(e[2])}" />'
                f'<LengthY M="{fmt(s.length)}" /><Radius M="{fmt(s.radius)}" /></Cylinder> <!-- {s.note} -->')
        else:
            c, e, l = s.centre, s.euler, s.lengths
            lines.append(
                f'<Box Key="{s.key}"><LocationAsmb X="{fmt(c[0])}" Y="{fmt(c[1])}" Z="{fmt(c[2])}" />'
                f'<Collider2Asmb X="{fmt(e[0])}" Y="{fmt(e[1])}" Z="{fmt(e[2])}" />'
                f'<LengthX M="{fmt(l[0])}" /><LengthY M="{fmt(l[1])}" /><LengthZ M="{fmt(l[2])}" /></Box>'
                + (f" <!-- {s.note} -->" if s.note else ""))
    lines.append(END)
    return lines


def spawn_points():
    text = open(LAYOUT_FILE, encoding="utf-8").read()
    return [tuple(float(v) for v in m) for m in re.findall(
        r"new\(\s*([-\d.]+)\s*,\s*([-\d.]+)\s*,\s*([-\d.]+)\s*\)", text.split("SpawnPoints =", 1)[1].split(";", 1)[0])]


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--game", default=os.environ.get("KSA_GAME_DIR",
                                                         r"C:/Program Files/Ahwoo/Games/Kitten Space Agency"))
    parser.add_argument("--content", default=os.path.join(REPO_ROOT, "..", "ksa-game-assemblies", "current",
                                                          "Content", "Core"))
    parser.add_argument("--dry-run", action="store_true", help="print the block instead of writing it")
    args = parser.parse_args()

    shapes = ring() + bulkheads() + floors() + windows(args.game) + props(args.content, args.game) + seats(args.content)
    worst = max(outside_hull(list(s.corners()), 0.0) for s in shapes)
    print(f"{len(shapes)} colliders; worst corner outside the stock hull: {worst * 100:.1f} cm", file=sys.stderr)
    for p in spawn_points():
        clearance = min(s.distance_outside(p) for s in shapes)
        print(f"spawn point {p}: {clearance * 100:.1f} cm from the nearest collider", file=sys.stderr)

    block = to_xml(shapes)
    if args.dry_run:
        print("\n".join(block))
        return
    text = open(ASSET_FILE, encoding="utf-8").read()
    start, end = text.index(BEGIN), text.index(END) + len(END)
    indent = text[text.rfind("\n", 0, start) + 1:start]
    text = text[:start] + ("\n" + indent).join(block) + text[end:]
    with open(ASSET_FILE, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print(f"wrote {ASSET_FILE}", file=sys.stderr)


if __name__ == "__main__":
    main()
