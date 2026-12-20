"""Rocks of the proving grounds: five reusable boulder shapes, a rock field along the inner spur, and gravel.

A boulder is a convex body (a jittered superellipsoid, convex hull) cut by its beds: every bedding plane, tilted a few
degrees, is a groove 12 mm deep at 1 m size, and a crack runs down one side, 16 mm deep. So its convex hull, the
collider, stands at most 16 mm off the drawn rock at 1 m, 48 mm at 3 m; the bake paints the
beds (surface 'Sandstone' or 'Limestone', pattern 'strata') and the dust settled on top.

Every prop is built at 1 m: its longest side is 1. Placed with `scale` = its size in metres, sunk by a tenth of it below
the lowest ground under it (proving_terrain.height), so nothing floats on a slope. Embedded ramps sit deeper in the
terrain, leaving a low driveable cap.
Colliders: one hull per boulder of 0.15 m and more (the coordinator's rover rules: at most about 20 in any 6 m circle,
checked by count_crowding)."""
import json
import math
import random
import struct
from collections import deque
from pathlib import Path

import proving_terrain as PT
from kit import layout as lay, prop_id

T0 = lay.TERRAIN

# name: (dims at 1 m (x, y, z), blockiness (2 round .. 6 square), beds, bed dip (deg), surface, seed)
SHAPES = {
    'Boulder1': dict(dims=(1.0, .78, .62), block=3.2, beds=5, dip=6, surface='Sandstone', seed=11),    # rounded block
    'Boulder2': dict(dims=(1.0, .82, .3), block=4.0, beds=3, dip=3, surface='Sandstone', seed=12),     # slab
    'Boulder3': dict(dims=(.72, .66, 1.0), block=4.5, beds=8, dip=9, surface='Sandstone', seed=13),    # tall, angular
    'Boulder4': dict(dims=(1.0, .64, .55), block=2.6, beds=4, dip=14, surface='Sandstone', seed=14),   # wedge, steep beds
    'Boulder5': dict(dims=(1.0, .92, .66), block=2.2, beds=4, dip=4, surface='Limestone', seed=15),    # rounded erratic
}
GROOVE, CRACK = .012, .016
ROCK_RAMPS = (
    # Shape, distance along the inner spur, lateral offset, size, exposed height.
    ('Boulder2', 30.0, -1.3, 4.6, .28),
    ('Boulder4', 19.0, 7.2, 3.7, .38),
    ('Boulder5', 43.0, -6.1, 4.2, .40),
    ('Boulder2', 51.0, 5.9, 4.0, .35),
)


def _superellipsoid(rng, dims, e, n=74):
    """Points on |x/a|^e + |y/b|^e + |z/c|^e = 1, jittered inward, the bottom flattened (it stands, sunk)."""
    a, b, c = (d / 2 for d in dims)
    pts = []
    for i in range(n):
        z = 1 - 2 * (i + .5) / n
        r = math.sqrt(max(0., 1 - z * z))
        t = i * math.pi * (3 - math.sqrt(5)) + rng.uniform(-.2, .2)
        v = (r * math.cos(t), r * math.sin(t), z)
        k = (abs(v[0]) ** e + abs(v[1]) ** e + abs(v[2]) ** e) ** (-1 / e)
        j = rng.uniform(.9, 1.0)
        p = [v[0] * k * a * j, v[1] * k * b * j, v[2] * k * c * j]
        p[2] = max(p[2], -c * .82)                       # flat-ish base
        pts.append(p)
    return pts


def shape_bm(name):
    """bmesh of one boulder at 1 m, origin at the middle of its base; also its convex points (collider)."""
    import bmesh
    from mathutils import Vector
    sh = SHAPES[name]
    rng = random.Random(sh['seed'])
    pts = _superellipsoid(rng, sh['dims'], sh['block'])
    zmin = min(p[2] for p in pts)
    pts = [(p[0], p[1], p[2] - zmin) for p in pts]
    bm = bmesh.new()
    for p in pts:
        bm.verts.new(p)
    bmesh.ops.convex_hull(bm, input=bm.verts[:])
    for v in [v for v in bm.verts if not v.link_faces]:
        bm.verts.remove(v)
    hull = [tuple(v.co) for v in bm.verts]
    h = max(p[2] for p in hull)
    # beds: tilted planes, each cut pushed in to a groove
    dip = math.radians(sh['dip'])
    az = rng.uniform(0, math.tau)
    nrm = Vector((math.sin(dip) * math.cos(az), math.sin(dip) * math.sin(az), math.cos(dip)))
    cx = sum(p[0] for p in hull) / len(hull)
    cy = sum(p[1] for p in hull) / len(hull)
    for k in range(sh['beds']):
        z = h * (k + .6 + rng.uniform(-.2, .2)) / (sh['beds'] + .4)
        res = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(cx, cy, z), plane_no=nrm)
        depth = GROOVE * rng.uniform(.6, 1.0)
        for v in [g for g in res['geom_cut'] if isinstance(g, bmesh.types.BMVert)]:
            d = Vector((v.co.x - cx, v.co.y - cy, 0))
            if d.length > 1e-6 and v.co.z > .02:
                v.co -= d.normalized() * depth
    # a crack down one side
    a = rng.uniform(0, math.tau)
    res = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(cx + .1 * math.cos(a), cy + .1 * math.sin(a), 0),
                                 plane_no=(math.cos(a + 1.3), math.sin(a + 1.3), .15))
    side = Vector((math.cos(a), math.sin(a), 0))
    for v in [g for g in res['geom_cut'] if isinstance(g, bmesh.types.BMVert)]:
        if (v.co - Vector((cx, cy, v.co.z))).dot(side) > 0 and v.co.z > .03:
            n = sum((f.normal for f in v.link_faces), Vector()).normalized()
            v.co -= n * CRACK
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm, hull


def build_props(M):
    for name, sh in SHAPES.items():
        bm, hull = shape_bm(name)
        sh['hull'] = hull
        sh['height'] = max(p[2] for p in hull)
        with M.prop(name, 'Proving', distance=400) as s:
            with s.surface(sh['surface']):
                s.merge(bm)


def _index_lists(raw):
    """Views into Blender's GLB. Require dedicated, tightly packed triangle lists in the binary chunk."""
    import numpy as np
    magic, version, size, length, kind = struct.unpack_from('<4sIII4s', raw)
    binary_size, binary_kind = struct.unpack_from('<I4s', raw, 20 + length)
    start = 28 + length
    if ((magic, version, size, kind, binary_kind) != (b'glTF', 2, len(raw), b'JSON', b'BIN\0')
            or start + binary_size != len(raw)):
        raise ValueError('expected GLB 2 with JSON and binary chunks')
    doc = json.loads(raw[20:20 + length])
    if doc.get('extensionsUsed') or len(doc['buffers']) != 1 or 'uri' in doc['buffers'][0]:
        raise ValueError('expected a single embedded buffer without extensions')
    meshes = {m['name']: m['primitives'] for m in doc['meshes']}
    indices = [p.get('indices') for primitives in meshes.values() for p in primitives]
    views = [a['bufferView'] for a in doc['accessors']]
    ranges = [(v.get('byteOffset', 0), v.get('byteOffset', 0) + v['byteLength']) for v in doc['bufferViews']]
    for name in SHAPES:
        prim, = meshes[prop_id(name)]
        index = prim['indices']
        acc = doc['accessors'][index]
        key = acc['bufferView']
        view = doc['bufferViews'][key]
        lo, hi = ranges[key]
        if (prim.get('mode', 4) != 4 or indices.count(index) != 1 or views.count(key) != 1 or 'sparse' in acc
                or acc['componentType'] != 5123 or acc['type'] != 'SCALAR' or acc.get('byteOffset', 0)
                or view['buffer'] != 0 or view.get('target') != 34963 or 'byteStride' in view
                or lo < 0 or hi > binary_size or hi - lo != acc['count'] * 2
                or any(i != key and a < hi and lo < b for i, (a, b) in enumerate(ranges))):
            raise ValueError(f'{name}: expected a dedicated 16-bit triangle index buffer')
        yield np.frombuffer(raw, '<u2', acc['count'], start + lo).reshape(-1, 3)


def order_indices(path):
    """Keep adjacent opaque rock triangles together after glTF splits the UVs and normals at seams."""
    raw = bytearray(path.read_bytes())
    try:
        lists = list(_index_lists(raw))
    except (KeyError, IndexError, ValueError, TypeError, struct.error) as error:
        print(f'WARN {path}: leaving boulder index order unchanged ({error})', flush=True)
        return
    for tris in lists:
        # Breadth-first walk from each island's first face. Never rotate or reverse a triangle.
        adjacent = {}
        for face, row in enumerate(tris):
            for vertex in row:
                adjacent.setdefault(vertex, []).append(face)
        seen, order = set(), []
        for start in range(len(tris)):
            if start in seen:
                continue
            queue = deque([start])
            seen.add(start)
            while queue:
                face = queue.popleft()
                order.append(face)
                for vertex in tris[face]:
                    for neighbour in adjacent.pop(vertex, ()):
                        if neighbour not in seen:
                            queue.append(neighbour)
                            seen.add(neighbour)
        tris[:] = tris[order]
    path.write_bytes(raw)


# -- placing ---------------------------------------------------------------------------------------------------------------------
PLACED = []          # (x, y, size, has collider)


def ground_under(x, y, r):
    hs = [PT.height(x + r * math.cos(a), y + r * math.sin(a)) for a in (0, 1.57, 3.14, 4.71)] + [PT.height(x, y)]
    return min(hs)


def place(M, name, x, y, size, yaw, exposed_height=None):
    """Place a boulder and its matching solid hull. Size is the longest side in metres."""
    sh = SHAPES[name]
    if exposed_height is None:
        z = T0 + ground_under(x, y, .35 * size) - .1 * size
    else:
        z = T0 + PT.height(x, y) + exposed_height - sh['height'] * size
    # Small rocks share the same mesh and atlas as the large ones. The shortest bands start after the rocks
    # reach a few pixels across, while driveable large rocks retain the original range and collision hulls.
    distance = 120 if size <= .35 else 180 if size <= .55 else 260 if size < 1 else None
    M.place(name, (x, y, z), yaw, size, collider=False, distance=distance)
    c, s_ = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    M.collider_hull([(x + size * (p[0] * c - p[1] * s_), y + size * (p[0] * s_ + p[1] * c), z + size * p[2]) for p in sh['hull']],
                    building='proving')
    PLACED.append((x, y, size))


def _free(x, y, r, gap=.15):
    return all(math.hypot(x - a, y - b) > (r + s / 2 * .9 + gap) for a, b, s in PLACED)


def garden(M, rng, lines):
    """Concentrate obstacles along the inner spur while keeping the other courses open."""
    line = lines['inner']
    other_tracks = [point for name, track in lines.items() if name != 'inner' for point in track.q[::4]]

    def at(t, off):
        x, y, h = line.at(t, off)
        return x, y, math.degrees(h)

    def clear(x, y, size):
        return all(math.hypot(x - a, y - b) > PT.WR + 1.0 + size / 2 for a, b in other_tracks)

    for kind, t, off, size, exposed in ROCK_RAMPS:
        x, y, yaw = at(t, off)
        if not clear(x, y, size):
            raise ValueError(f'Embedded ramp at {t} m obstructs another course')
        place(M, kind, x, y, size, yaw, exposed)

    # Stagger small lane obstacles and leave a straight approach to the first slab.
    for i, t in enumerate((11, 15, 19, 36, 40, 44, 48, 52, 56, 60)):
        off = (-1 if i % 2 else 1) * rng.uniform(1.2, 2.2)
        size = rng.uniform(.3, .55)
        x, y, yaw = at(t, off)
        if clear(x, y, size) and _free(x, y, size / 2, .6):
            place(M, rng.choice(('Boulder1', 'Boulder2', 'Boulder5')), x, y, size, yaw)

    # Use all five shapes, with more small rocks than large blocks and broad, irregular shoulders.
    for count, low, high, gap in ((9, 1.6, 3.5, 1.5), (52, .55, 1.45, .65), (155, .18, .55, .38)):
        left = count
        for _ in range(count * 30):
            size = rng.uniform(low, high)
            off = rng.choice((-1, 1)) * rng.uniform(PT.WR + size / 2, 14.0)
            x, y, _ = at(rng.uniform(8, 61), off)
            if clear(x, y, size) and _free(x, y, size / 2, gap):
                place(M, rng.choice(tuple(SHAPES)), x, y, size, rng.uniform(-45, 65))
                left -= 1
                if not left:
                    break
        if left:
            raise ValueError(f'Could not fit {left} of {count} rocks of size {low}–{high} m')


def gravel(M, rng, lines):
    """Stones under 0.15 m (no colliders) as one piece per area: along the garden, on the shoulders of the main loop,
    round the boulders, flat slabs half buried on the link's south side."""
    def stone(s, x, y, sz):
        k = rng.randint(6, 8)
        z0 = T0 + PT.height(x, y)
        pts = []
        for i in range(k):
            a = math.tau * i / k + rng.uniform(-.3, .3)
            r = sz / 2 * rng.uniform(.6, 1.0)
            pts.append((x + r * math.cos(a), y + r * math.sin(a) * rng.uniform(.6, 1.0), z0 - sz * .25))
        pts.append((x + rng.uniform(-.2, .2) * sz, y + rng.uniform(-.2, .2) * sz, z0 + sz * rng.uniform(.25, .45)))
        s.hull(pts)

    with M.piece('Gravel', 'Proving', interior=False, distance=150, shadow=False) as s, s.surface('Sandstone'):
        for x, y, size in PLACED:
            for _ in range(int(min(6, 1 + size * 2.5))):
                a = rng.uniform(0, math.tau)
                r = size * rng.uniform(.5, 1.0)
                stone(s, x + r * math.cos(a), y + r * math.sin(a), rng.uniform(.04, .14))
        q = lines['main'].q
        for i in range(0, len(q), 4):
            if rng.random() < .65:
                continue
            j = min(i + 1, len(q) - 1)
            d = (q[j][0] - q[i - 1][0], q[j][1] - q[i - 1][1])
            n = math.hypot(*d) or 1
            off = rng.choice((-1, 1)) * rng.uniform(PT.WR + .2, PT.WR + 2.5)
            x, y = q[i][0] - d[1] / n * off, q[i][1] + d[0] / n * off
            if PT.flat_mask(x, y) < .5:
                stone(s, x, y, rng.uniform(.04, .12))


def bands(M):
    """Use ten hill and crater strips (seed 614, sampled once against the original garden).

    Each row records site x, y, longest side in metres, yaw, reusable shape and exposed cap height. The training
    category and recommended traverse heading describe the selected profile and are checked by the layout test.
    Small rounded shoulders, broad deeply embedded rocks, low slabs and a few harder wedges leave weaving gaps.
    Load it after the original garden and gravel so those placements and their random sequence stay stable.
    """
    strips = json.loads(Path(__file__).with_name('proving_bands.json').read_text())
    for name, stones in strips.items():
        for x, y, size, yaw, shape, cap, _, _ in stones:
            if not _free(x, y, size / 2, .2):
                raise ValueError(f'{name}: rock at {x}, {y} overlaps an earlier rock')
            place(M, shape, x, y, size, yaw, cap)


def count_crowding(r=3.0):
    """The most colliding boulders in any circle of radius r (6 m across) around a boulder."""
    cols = [(x, y) for x, y, _ in PLACED]
    return max((sum(1 for a, b in cols if math.hypot(a - x, b - y) < r) for x, y in cols), default=0)
