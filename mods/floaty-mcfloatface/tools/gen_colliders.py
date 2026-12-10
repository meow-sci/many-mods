#!/usr/bin/env python3
"""Generate the Floaty McFloatface pod's hollow collider set and write it into assets/FloatyMcFloatface.xml.

Development tool, standard library only. It reads the stock interior layout (CoreIVASpaceAAssets.xml from the
ksa-game-assemblies Content snapshot beside this repository) and the stock interior and prop meshes
(CoreIVASpaceA_MeshAtlas.glb, CoreIVAPropA_MeshAtlas.glb from a KSA installation, read only), then replaces
everything between the BEGIN/END generated markers in the asset file and writes the convex pieces' points to
assets/Meshes/FloatyCabin_Collision.glb. Re-run it after a KSA upgrade that moves the interior; check_assets.py validates the result without
any game files (CI runs that one).

    python3 tools/gen_colliders.py [--game "C:/Program Files/Ahwoo/Games/Kitten Space Agency"] [--content DIR]
                                   [--dry-run]

The shapes, in the pod's assembly frame (see capsule_geometry.py and ../docs/colliders.md):

* convex hulls fitted to the cabin wall's padded covers, window frames and glass, and to the aft wall, by casting
  rays against the stock interior mesh (cabin_surface.py; the stock collider is one convex hull, which would fill
  the cabin);
* the heat-shield end, the instrument-panel bulkhead and a solid nose plug (the docking tunnel is closed);
* floor plates at the floor grates;
* one oriented box per large interior prop (seats, headrests, consoles, instrument panels, sticks, levers, the bag),
  each the prop mesh's own bounding box placed and turned exactly as the stock interior places it;
* a head and a body hull per seat for the kitten sitting in it (assumed always seated: colliders cannot change at
  run time), measured from the seated kitten model, placed from the interior's IVASeat rows
  (CoreIVASpaceAGameData.xml) and the game's seated-kitten offset.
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
from capsule_geometry import (Box, Capsule, Cylinder, Hull, fmt, outside_hull, quat_from_axes, quat_from_xyz,  # noqa: E402
                              quat_to_xyz, r_out, rotate)
import cabin_surface  # noqa: E402

MOD_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REPO_ROOT = os.path.dirname(os.path.dirname(MOD_DIR))
ASSET_FILE = os.path.join(MOD_DIR, "assets", "FloatyMcFloatface.xml")
COLLISION_GLB = os.path.join(MOD_DIR, "assets", "Meshes", "FloatyCabin_Collision.glb")
LAYOUT_FILE = os.path.join(MOD_DIR, "src", "Core", "CabinLayout.cs")
BEGIN, END = "<!-- BEGIN generated colliders (tools/gen_colliders.py) -->", "<!-- END generated colliders -->"

# The walls: the stock interior meshes a floating thing can see and touch (padded covers, ribs, window wells and
# glass, hatches), sampled by rays every WALL_STEP metres / WALL_STEP_DEG degrees.
INTERIOR_MESHES = ("CoreIVASpaceA_Subpart_MediumCapsuleA", "CoreIVASpaceA_Subpart_MediumCapsuleAWindowGlass",
                   "CoreIVASpaceA_Subpart_TempHatchesA")
WALL_X0, WALL_X1 = -0.90, 0.30  # the radial rays' span along the axis: the aft wall to the instrument-panel bulkhead
WALL_STEP, WALL_STEP_DEG = 0.025, 2.5
AFT_FROM_X, AFT_BACK_X = -0.60, -0.985  # the aft wall's rays start in the cabin here; its colliders reach back to here
WALL_MIN_THICKNESS = 0.04  # every wall piece is at least this deep behind its surface
WALL_BACK_INSET = 0.01  # wall pieces reach back to this far inside the stock hull's cone
# A convex piece bridges the dips (stitching, seams) of the surface under it; grow each piece while it stands at
# most this far in front of any sample it covers, and this far in front of nine in ten of them.
WALL_MAX_GAP, WALL_P90_GAP = 0.04, 0.02
WALL_MAX_CELLS = (16, 12)  # 40 cm along the axis, 30 degrees round it
# The aft wall is mostly behind the seats and kittens: coarser pieces there.
AFT_RINGS = 24
AFT_MAX_GAP, AFT_P90_GAP, AFT_MAX_CELLS = 0.06, 0.03, (12, 24)

FLOOR_TOP, FLOOR_THICKNESS = 0.42, 0.08
FLOOR_BANDS = [(-0.93, -0.45), (-0.45, 0.0), (0.0, 0.24)]

# Interior props that get a box: large enough to hit, and part of the cabin's shape.
PROPS = ("ChairA", "ChairAHeadrest", "CentralConsoleA", "ConsoleAPanelA", "ConsoleAPanelB", "ConsoleAPanelC",
         "ConsoleAPanelD", "ConsoleAPanelE", "ConsoleAPanelF", "JoystickA", "ThrottleABase", "InternalLeverABase",
         "UtilityBagA")
MIN_PROP_THICKNESS = 0.04  # thin panels get at least this much depth, so a fast sardine does not tunnel through

# The seated kitten: KSA.KittenLocomotionTuning.SeatedOffset puts the model origin 0.63 m below the IVASeat position
# along the seat's up axis (KSA.CrewPortraitPanel takes the eyes 0.7552 m above it). The kitten's size, measured from
# the stock model (Characters/Kitten/KSA_Cat.gltf) posed at frame 0 of ANI_CHA_KSA_Kitten_Seated_Idle.glb, in its own
# frame (x to its side, y up from the origin, z forward): per 5 cm slab of height, the half width and the back and
# front. Two hulls: the big round head (with ears) and the body (arms, legs and feet).
SEATED_OFFSET_UP = -0.63
KITTEN_MARGIN = 0.015
KITTEN_HEAD = [  # (y0, y1, half width, z back, z front)
    (0.50, 0.55, 0.21, -0.20, 0.19), (0.55, 0.60, 0.29, -0.24, 0.24), (0.60, 0.65, 0.33, -0.28, 0.27),
    (0.65, 0.70, 0.34, -0.30, 0.27), (0.70, 0.75, 0.34, -0.30, 0.26), (0.75, 0.80, 0.33, -0.30, 0.22),
    (0.80, 0.85, 0.33, -0.29, 0.21), (0.85, 0.90, 0.34, -0.27, 0.20), (0.90, 0.95, 0.34, -0.24, 0.16),
    (0.95, 1.00, 0.34, -0.17, 0.08), (1.00, 1.06, 0.33, -0.14, 0.01),
]
KITTEN_BODY = [
    (0.05, 0.10, 0.13, 0.02, 0.16), (0.10, 0.15, 0.18, -0.10, 0.17), (0.15, 0.20, 0.21, -0.14, 0.19),
    (0.20, 0.25, 0.31, -0.15, 0.20), (0.25, 0.30, 0.35, -0.16, 0.20), (0.30, 0.35, 0.35, -0.15, 0.14),
    (0.35, 0.40, 0.34, -0.14, 0.14), (0.40, 0.45, 0.28, -0.14, 0.11), (0.45, 0.50, 0.24, -0.22, 0.17),
    (0.50, 0.55, 0.20, -0.22, 0.17),
]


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


def wall_hulls(game_dir):
    """Convex pieces fitted to the stock interior's visible surface: radial rays from the axis for the side walls,
    rays along -X for the aft wall (cabin_surface.py; ../docs/colliders.md)."""
    tris = cabin_surface.mesh_triangles(os.path.join(game_dir, "Content", "Core", "Meshes", "CoreIVASpaceA_MeshAtlas.glb"),
                                        INTERIOR_MESHES)
    radial = cabin_surface.RadialCaster(tris)
    xs = [WALL_X0 + WALL_STEP * i for i in range(round((WALL_X1 - WALL_X0) / WALL_STEP) + 1)]
    angles = [math.radians(WALL_STEP_DEG * j) for j in range(round(360 / WALL_STEP_DEG))]
    point, direction, back, visible = [], [], [], []
    for x in xs:
        rows = ([], [], [], [])
        limit = r_out(x) - WALL_BACK_INSET
        for a in angles:
            d = (0.0, math.cos(a), math.sin(a))
            r = radial.cast(x, a)
            r = limit if r is None else r
            rb = max(limit, r + WALL_MIN_THICKNESS)
            rows[0].append((x, r * d[1], r * d[2]))
            rows[1].append(d)
            rows[2].append((x, rb * d[1], rb * d[2]))
            rows[3].append(r * d[2] <= FLOOR_TOP + 0.02)  # below the floor plates nothing floats
        for grid, row in zip((point, direction, back, visible), rows):
            grid.append(row)
    side = cabin_surface.Field(point, direction, back, visible, wrap=True)
    shapes = []
    for k, rect in enumerate(cabin_surface.cover(side, WALL_MAX_GAP, WALL_P90_GAP, WALL_MAX_CELLS)):
        pts, faces = cabin_surface.wedge(side, rect)
        shapes.append(Hull(f"Wall{k + 1:03d}", pts, faces, "wall"))

    # The aft wall: rays along -X from inside the cabin, on a polar grid of the cabin's cross-section there (rings
    # at fractions of the distance out to the side wall, so every ray starts in the cabin).
    axial = cabin_surface.AxialCaster(tris)
    point, direction, back, visible = [], [], [], []
    for k in range(AFT_RINGS + 1):
        rows = ([], [], [], [])
        for a in angles:
            reach = radial.cast(AFT_FROM_X, a) or r_out(AFT_FROM_X)
            r = (reach - 0.03) * k / AFT_RINGS
            y, z = r * math.cos(a), r * math.sin(a)
            t = axial.cast(AFT_FROM_X, y, z)
            hx = AFT_BACK_X if t is None else AFT_FROM_X - t
            rows[0].append((hx, y, z))
            rows[1].append((-1.0, 0.0, 0.0))
            rows[2].append((min(AFT_BACK_X, hx - WALL_MIN_THICKNESS), y, z))
            rows[3].append(z <= FLOOR_TOP + 0.02)
        for grid, row in zip((point, direction, back, visible), rows):
            grid.append(row)
    aft = cabin_surface.Field(point, direction, back, visible, wrap=True)
    for k, rect in enumerate(cabin_surface.cover(aft, AFT_MAX_GAP, AFT_P90_GAP, AFT_MAX_CELLS)):
        pts, faces = cabin_surface.wedge(aft, rect)
        shapes.append(Hull(f"Aft{k + 1:03d}", pts, faces, "aft wall"))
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
        limit = r_out(x1) * math.cos(math.pi / 12)  # inside a 12-sided ring inscribed in the hull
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


def kitten_hull(key, slabs, origin, side, up, forward, note):
    """A hull through rounded rings at each slab's bottom and top (a superellipse a little squarer than a circle,
    so it stays outside the measured width and depth), in the kitten's frame placed at origin."""
    pts = []
    rings = []
    for y0, y1, half, back, front in slabs:
        for y in (y0, y1):
            ring = []
            cz, hz = (front + back) / 2, (front - back) / 2 + KITTEN_MARGIN
            hx = half + KITTEN_MARGIN
            for k in range(16):
                a = 2 * math.pi * k / 16
                c, s_ = math.cos(a), math.sin(a)
                lx = hx * math.copysign(abs(c) ** (2 / 3), c) * 1.0
                lz = cz + hz * math.copysign(abs(s_) ** (2 / 3), s_)
                ring.append(len(pts))
                pts.append(tuple(o + side[i] * lx + up[i] * y + forward[i] * lz for i, o in enumerate(origin)))
            rings.append(ring)
    tris = []
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(16):
            a, b, c, d = r0[k], r0[(k + 1) % 16], r1[(k + 1) % 16], r1[k]
            tris += [(a, b, c), (a, c, d)]
    for ring, flip in ((rings[0], True), (rings[-1], False)):
        for k in range(1, 15):
            t = (ring[0], ring[k], ring[k + 1])
            tris.append((t[0], t[2], t[1]) if flip else t)
    return Hull(key, pts, tris, note)


def seats(content_dir):
    """A head and a body hull where each seat's kitten sits."""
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
        side = tuple(up[(i + 1) % 3] * forward[(i + 2) % 3] - up[(i + 2) % 3] * forward[(i + 1) % 3] for i in range(3))
        origin = tuple(p + u * SEATED_OFFSET_UP for p, u in zip(position, up))
        name = seat.get("Key").rsplit("_", 1)[-1].replace("Seat", "")
        shapes.append(kitten_hull(f"Kitten{name}Head", KITTEN_HEAD, origin, side, up, forward, "a seated kitten's head"))
        shapes.append(kitten_hull(f"Kitten{name}Body", KITTEN_BODY, origin, side, up, forward, "a seated kitten's body"))
    return shapes


def to_xml(shapes):
    lines = [BEGIN]
    for s in shapes:
        if isinstance(s, Hull):
            lines.append(f'<ConvexHull Key="{s.key}"><Mesh Ref="{s.mesh}" /></ConvexHull> <!-- {s.note} -->')
        elif isinstance(s, Capsule):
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

    shapes = wall_hulls(args.game) + bulkheads() + floors() + props(args.content, args.game) + seats(args.content)
    hulls = [s for s in shapes if isinstance(s, Hull)]
    print(f"{len(hulls)} hulls ({sum(1 for h in hulls if h.key.startswith('Wall'))} wall, "
          f"{sum(1 for h in hulls if h.key.startswith('Aft'))} aft), {sum(len(h.points) for h in hulls)} points",
          file=sys.stderr)
    worst = max(outside_hull(list(s.corners()), 0.0) for s in shapes)
    print(f"{len(shapes)} colliders; worst corner outside the stock hull: {worst * 100:.1f} cm", file=sys.stderr)
    for p in spawn_points():
        clearance = min(s.distance_outside(p) for s in shapes)
        print(f"spawn point {p}: {clearance * 100:.1f} cm from the nearest collider", file=sys.stderr)

    block = to_xml(shapes)
    if args.dry_run:
        print("\n".join(block))
        return
    cabin_surface.write_glb(COLLISION_GLB, [(h.mesh, h.points, h.triangles) for h in hulls])
    print(f"wrote {COLLISION_GLB}", file=sys.stderr)
    text = open(ASSET_FILE, encoding="utf-8").read()
    start, end = text.index(BEGIN), text.index(END) + len(END)
    indent = text[text.rfind("\n", 0, start) + 1:start]
    text = text[:start] + ("\n" + indent).join(block) + text[end:]
    with open(ASSET_FILE, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print(f"wrote {ASSET_FILE}", file=sys.stderr)


if __name__ == "__main__":
    main()
