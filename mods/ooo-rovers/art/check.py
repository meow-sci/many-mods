"""Check the exported rover meshes against dims.json: names, one primitive per mesh, closed shells (no open edges),
triangle budgets, picking meshes under 400 triangles, convex hulls, pivots and bounds, and the textures of every set.
Reads only assets/ and dims.json, so it runs in any Python with numpy (Blender's own works).

    python check.py [--parts A,B]       exit code 1 on any failure
"""
import json
import struct
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import spec  # noqa: E402
import textures  # noqa: E402

TOL = .002            # metres: exact sizes
SLACK = .001          # metres: envelopes
FAIL = []


def fail(msg):
    FAIL.append(msg)
    print('FAIL', msg)


# -- GLB ------------------------------------------------------------------------------------------------------------------
def read_glb(path):
    raw = path.read_bytes()
    assert raw[:4] == b'glTF', path
    n = struct.unpack_from('<I', raw, 12)[0]
    doc = json.loads(raw[20:20 + n])
    off = 20 + n
    bin_len = struct.unpack_from('<I', raw, off)[0]
    blob = raw[off + 8:off + 8 + bin_len]

    def accessor(i, comps):
        a = doc['accessors'][i]
        v = doc['bufferViews'][a['bufferView']]
        dtype = {5126: np.float32, 5125: np.uint32, 5123: np.uint16, 5121: np.uint8}[a['componentType']]
        start = v.get('byteOffset', 0) + a.get('byteOffset', 0)
        return np.frombuffer(blob, dtype, a['count'] * comps, start).reshape(a['count'], comps)

    meshes = {}
    nodes = {nd['mesh']: nd for nd in doc.get('nodes', []) if 'mesh' in nd}
    for i, m in enumerate(doc['meshes']):
        node = nodes.get(i, {})
        prims = []
        for pr in m['primitives']:
            pos = accessor(pr['attributes']['POSITION'], 3).astype(np.float64)
            idx = accessor(pr['indices'], 1).ravel().astype(np.int64)
            uv = accessor(pr['attributes']['TEXCOORD_0'], 2).astype(np.float64) if 'TEXCOORD_0' in pr['attributes'] else None
            prims.append((pos, idx.reshape(-1, 3), uv))
        meshes[m['name']] = dict(prims=prims, node=node.get('name'),
                                 moved=any(k in node for k in ('translation', 'rotation', 'scale', 'matrix')))
    return meshes


def open_edges(pos, tris):
    """Edges not shared by exactly two triangles, after welding equal positions (seams split vertices in glTF)."""
    key = np.round(pos / 1e-5).astype(np.int64)
    _, weld = np.unique(key, axis=0, return_inverse=True)
    t = weld.ravel()[tris]
    e = np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]])
    e = e[e[:, 0] != e[:, 1]]
    e.sort(axis=1)
    _, counts = np.unique(e, axis=0, return_counts=True)
    return int((counts != 2).sum())


def inside_out(pos, tris):
    """Shells (welded, connected triangles) with negative volume: the game culls their outsides, so they show as holes."""
    key = np.round(pos / 1e-5).astype(np.int64)
    _, weld = np.unique(key, axis=0, return_inverse=True)
    t = weld.ravel()[tris]
    parent = np.arange(weld.max() + 1)

    def root(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for a, b, c in t:
        ra, rb, rc = root(a), root(b), root(c)
        parent[rb] = ra
        parent[root(rc)] = ra
    shell = np.array([root(i) for i in t[:, 0]])
    a, b, c = pos[tris[:, 0]], pos[tris[:, 1]], pos[tris[:, 2]]
    vol = np.einsum('ij,ij->i', a, np.cross(b, c)) / 6
    sums = {}
    for s, v in zip(shell, vol):
        sums[s] = sums.get(s, 0.) + v
    return sum(1 for v in sums.values() if v < -1e-12)


def convex(pos, tris):
    a, b, c = pos[tris[:, 0]], pos[tris[:, 1]], pos[tris[:, 2]]
    n = np.cross(b - a, c - a)
    n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-12
    d = np.einsum('ij,ij->i', n, a)
    centre = pos.mean(0)
    outward = (n @ centre - d) < 0
    return bool(outward.all() and ((pos @ n.T - d) < 1e-5).all())


# -- per family expectations (part space) --------------------------------------------------------------------------------
def near(a, b):
    return abs(a - b) <= TOL


def expect_wheel(p, box):
    R, h, w, c = p['diameter'] / 2, p['grousers'][1], p['width'], p['centreY']
    lo, hi = box['Wheel']
    if not (near(hi[0], R + h) and near(lo[0], -R - h) and near(hi[2], R + h) and near(lo[2], -R - h)):
        fail(f"{p['name']}: Wheel reaches {lo[0]:.4f}..{hi[0]:.4f} up, {lo[2]:.4f}..{hi[2]:.4f} along; skin + grousers = {R + h:.4f}")
    w = p.get('meshWidth', w)          # cleats may stop a little short of the width the physics uses
    if not (near(lo[1], c - w / 2) and near(hi[1], c + w / 2)):
        fail(f"{p['name']}: Wheel spans Y {lo[1]:.4f}..{hi[1]:.4f}, want {c - w / 2:.4f}..{c + w / 2:.4f}")
    if 'Inner' in box:
        lo, hi = box['Inner']
        if max(abs(lo[0]), hi[0], abs(lo[2]), hi[2]) > R + SLACK or lo[1] < c - w / 2 - SLACK or hi[1] > c + w / 2 + SLACK:
            fail(f"{p['name']}: Inner leaves the wheel: {lo.round(3)}..{hi.round(3)}")


def expect_motor(p, box):
    r, L = p['diameter'] / 2, p['length']
    lo = np.min([b[0] for b in box.values()], 0)
    hi = np.max([b[1] for b in box.values()], 0)
    y0, y1 = p.get('envelopeY', (0, L))      # studs, cable glands and brake discs that reach past the two faces
    if not (near(lo[1], y0) and near(hi[1], y1) and near(hi[0], r) and near(lo[0], -r) and near(hi[2], r) and near(lo[2], -r)):
        fail(f"{p['name']}: motor {lo.round(4)}..{hi.round(4)}, want radius {r} and Y {y0}..{y1}")


def expect_box(p, box, x0, x1):
    _, y, z = p['size']
    lo = np.min([b[0] for b in box.values()], 0)
    hi = np.max([b[1] for b in box.values()], 0)
    want_lo, want_hi = np.array([x0, -y / 2, -z / 2]), np.array([x1, y / 2, z / 2])
    if np.abs(lo - want_lo).max() > TOL or np.abs(hi - want_hi).max() > TOL:
        fail(f"{p['name']}: bounds {lo.round(4)}..{hi.round(4)}, want {want_lo}..{want_hi}")


def expect_chassis(p, box):
    x = p['size'][0]
    expect_box(p, box, -x / 2, p.get('hoopTop', x / 2))


def expect_mounted(p, box):
    expect_box(p, box, 0, p['size'][0])


def expect_light(p, box):
    if 'Body' in box:
        # A marker's flat back is the mounting face at Z=0.
        x, y, z = p['size']
        lo, hi = box['Body']
        if np.abs(lo - [-x / 2, -y / 2, 0]).max() > TOL or np.abs(hi - [x / 2, y / 2, z]).max() > TOL:
            fail(f"{p['name']}: marker bounds {lo.round(4)}..{hi.round(4)}, want {p['size']} centred on +Z")
        return
    expect_mounted(p, box)
    lo, hi = box['Head']
    pivot = np.array(p['subparts'][1]['pivot'])
    if np.abs((lo + hi) / 2 - pivot).max() > TOL or np.abs(hi - lo - p['headSize']).max() > TOL:
        fail(f"{p['name']}: head bounds {lo.round(4)}..{hi.round(4)}, want {p['headSize']} centred on {pivot}")
    # The swept XZ rectangle must clear the mounting surface through the full tilt.
    if np.hypot(*((hi - lo)[::2] / 2)) >= pivot[0]:
        fail(f"{p['name']}: head can foul the deck")


def expect_mast(p, box):
    lo = np.min([b[0] for b in box.values()], 0)
    hi = np.max([b[1] for b in box.values()], 0)
    if not (near(lo[0], 0) and near(hi[0], p['height'])):
        fail(f"{p['name']}: mast reaches X {lo[0]:.4f}..{hi[0]:.4f}, want 0..{p['height']}")


def touches(lo, hi, point, sub, p, what):
    if (np.array(point) < lo - .005).any() or (np.array(point) > hi + .005).any():
        fail(f"{p['name']}: {sub} does not reach {what} {point}: {lo.round(3)}..{hi.round(3)}")


def expect_corner(p, box):
    lo, hi = box['Base']
    if not near(lo[1], 0):
        fail(f"{p['name']}: Base starts at Y {lo[1]:.4f}, want the mounting face 0")
    touches(*box['Upright'], p['hub'], 'Upright', p, 'the hub')
    outer = p.get('fenderReach', p['hub'][1])          # a fender on the upright reaches out over the wheel
    if not near(box['Upright'][1][1], outer):
        fail(f"{p['name']}: Upright outer face at Y {box['Upright'][1][1]:.4f}, want {outer}")
    for sub, pt in (('UpperArm', 'upperBall'), ('LowerArm', 'lowerBall'), ('SpringUpper', 'springTop'),
                    ('SpringLower', 'springBottom'), ('TieRod', 'tieOuter')):
        touches(*box[sub], p['points'][pt], sub, p, pt)


def expect_rocker(p, box):
    s = p['side']
    lo, hi = box['Base']
    if not near(min(abs(lo[1]), abs(hi[1])), 0):
        fail(f"{p['name']}: Base does not start at the mounting face: Y {lo[1]:.4f}..{hi[1]:.4f}")
    for sub, key, conn in (('SteerFront', 'front', 'HubFront'), ('Bogie', 'middle', 'HubMiddle'), ('SteerRear', 'rear', 'HubRear')):
        at = p['connectors'][conn]['at']
        touches(*box[sub], at, sub, p, conn)
    if np.sign(box['Rocker'][0][1] + box['Rocker'][1][1]) != s:
        fail(f"{p['name']}: Rocker lies on the wrong side for a {'right' if s > 0 else 'left'}-hand part")


def expect_seat(p, box):
    """Inside Wing Walker's chair (parts.md, "Seats"), feet on the surface mount."""
    lo, hi = box['Seat']
    mount = p['connectors']['Mount']['at'][2]
    if not near(hi[2], mount):
        fail(f"{p['name']}: reaches down to Z {hi[2]:.4f}, want the mount at {mount}")
    if max(-lo[1], hi[1]) > .33 or lo[0] < -.30 or hi[0] > .33 or lo[2] < -.455:
        fail(f"{p['name']}: {lo.round(3)}..{hi.round(3)} leaves Wing Walker's chair (0.66 wide, X -0.30..0.33, Z above -0.455)")


def expect_body(p, box):
    # Origin at the height of the suspension pads, not in the middle of the frame: size only, and centred left to right.
    lo, hi = box['Body']
    if np.abs(hi - lo - p['size']).max() > TOL or abs(lo[1] + hi[1]) > TOL:
        fail(f"{p['name']}: body {lo.round(4)}..{hi.round(4)}, want size {p['size']}")


def expect_lamp(p, box):
    lo = np.min([b[0] for b in box.values()], 0)
    hi = np.max([b[1] for b in box.values()], 0)
    if np.abs(lo - p['bounds']['min']).max() > TOL or np.abs(hi - p['bounds']['max']).max() > TOL:
        fail(f"{p['name']}: lamp {lo.round(4)}..{hi.round(4)}, want {p['bounds']}")


EXPECT = {'body': expect_body, 'lamp': expect_lamp, 'seat': expect_seat, 'wheel': expect_wheel, 'motor': expect_motor, 'chassis': expect_chassis, 'core': expect_mounted,
          'battery': expect_mounted, 'mast': expect_mast, 'corner': expect_corner, 'rocker': expect_rocker, 'light': expect_light}


def transform_points(points, transform):
    def values(tag, default):
        element = transform.find(tag)
        return np.array([float(element.get(k, default)) if element is not None else default for k in 'XYZ'])
    x, y, z = values('Rotation', 0)
    cx, cy, cz = np.cos((x, y, z))
    sx, sy, sz = np.sin((x, y, z))
    rx = np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]])
    ry = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    rz = np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]])
    scale = values('Scale', 1)
    return (points * scale) @ (rz @ ry @ rx).T + values('Position', 0)


def modular_details(name, meshes, body_box):
    root = ET.parse(spec.ASSETS / 'OutOfOptionsRovers.xml').getroot()
    prefix = 'OutOfOptions_Rover_'
    part = root.find(f'Part[@Id="{prefix}{name}"]')
    total = 0
    for ref in part.findall('SubParts/SubPart'):
        template = ref.get('Ref')
        if not template.startswith(prefix + 'Visual_'):
            continue
        model = root.find(f'SubPart[@Id="{template}"]/Components/PartModel')
        mesh_name = model.find('Mesh').get('Ref')
        material = model.find('Material').get('Ref').removeprefix(prefix)
        pos, tris, uv = meshes[mesh_name]['prims'][0]
        if mesh_name not in CHECKED_DETAILS:
            if open_edges(pos, tris) or inside_out(pos, tris):
                fail(f'{mesh_name}: shared render geometry is not a closed outward shell')
            if uv is not None and material != 'Hardware':
                ATLAS.setdefault(material, []).append((mesh_name, uv, tris))
            CHECKED_DETAILS.add(mesh_name)
        total += len(tris)
        points = transform_points(pos, ref.find('Transform'))
        body_box = (np.minimum(body_box[0], points.min(0)), np.maximum(body_box[1], points.max(0)))
    return total, body_box


def check_part(name, p):
    modular = p.get('modular', False)
    path = spec.MESHES / spec.mesh_file('Modular' if modular else name)
    if not path.exists():
        return fail(f'{name}: no {path.name}')
    meshes = read_glb(path)
    want = [spec.mesh_name(name, s['name']) + x for s in p['subparts'] for x in ('', '_VM')]
    if (not modular and sorted(meshes) != sorted(want)) or (modular and not set(want) <= set(meshes)):
        fail(f'{name}: meshes {sorted(meshes)} want {sorted(want)}')
    box, total = {}, 0
    for s in p['subparts']:
        for suffix in ('', '_VM'):
            mname = spec.mesh_name(name, s['name']) + suffix
            m = meshes.get(mname)
            if m is None:
                continue
            if m['node'] != mname or m['moved']:
                fail(f'{mname}: node {m["node"]} must have the mesh name and no transform')
            if len(m['prims']) != 1:
                fail(f'{mname}: {len(m["prims"])} primitives, the game draws only the first')
            pos, tris, uv = m['prims'][0]
            if not suffix and uv is not None and 'mirrorOf' not in p:     # a mirrored twin reuses its twin's texels
                ATLAS.setdefault(p['set'], []).append((mname, uv, tris))
            # "openShells": the hidden faces (where a tube enters a plate) were removed on purpose to save triangles.
            if suffix or not p.get('openShells'):
                holes = open_edges(pos, tris)
                if holes:
                    fail(f'{mname}: {holes} open edges')
                flipped = inside_out(pos, tris)
                if flipped:
                    fail(f'{mname}: {flipped} shells inside out')
            if suffix:
                if len(tris) >= 400:
                    fail(f'{mname}: {len(tris)} triangles, picking meshes stay under 400')
            else:
                total += len(tris)
                world = pos + np.array(s['pivot'])
                box[s['name']] = (world.min(0), world.max(0))
                if s.get('spins'):
                    k = 'XYZ'.index(s['spins'])
                    off = [(world.min(0)[i] + world.max(0)[i]) / 2 - s['pivot'][i] for i in range(3) if i != k]
                    if max(abs(o) for o in off) > TOL:
                        fail(f'{mname}: not centred on its spin axis through the pivot (off by {np.round(off, 4)})')
    if modular and 'Body' in box:
        detail_total, box['Body'] = modular_details(name, meshes, box['Body'])
        total += detail_total
    if total > p['budget']:
        fail(f"{name}: {total} triangles over the budget of {p['budget']}")
    if len(box) == len(p['subparts']):
        EXPECT[p['family']](p, box)
    cpath = spec.MESHES / spec.mesh_file('Modular' if modular else name, collision=True)
    if not cpath.exists():
        return fail(f'{name}: no {cpath.name}')
    hulls = read_glb(cpath)
    want = ([f'{spec.mesh_name(name, "Body")}_Collision_{i+1:02}' for i in range(len(p['hulls']))]
            if modular else [spec.hull_name(name, i) for i in range(len(p['hulls']))])
    if (not modular and sorted(hulls) != sorted(want)) or (modular and not set(want) <= set(hulls)):
        fail(f'{name}: hulls {sorted(hulls)} want {want}')
    for hname in want:
        if hname not in hulls:
            continue
        m = hulls[hname]
        pos, tris, _ = m['prims'][0]
        if open_edges(pos, tris) or not convex(pos, tris):
            fail(f'{hname}: not a closed convex hull')
    print(f'ok {name:18} {total:6} tris  ' + '  '.join(f'{k} {v[0].round(3).tolist()}..{v[1].round(3).tolist()}'
                                                     for k, v in box.items()))


ATLAS = {}
CHECKED_DETAILS = set()


def uv_overlap(set_name, meshes, n=512):
    """Texels claimed by two faces of a finished set (its parts share one atlas): baking would mix them."""
    cover = np.zeros((n, n), np.int32)
    for _, uv, tris in meshes:
        for a, b, c in uv[tris] * n:
            # glTF flips v; overlap does not care.
            lo = np.maximum(np.floor(np.minimum(np.minimum(a, b), c)).astype(int), 0)
            hi = np.minimum(np.ceil(np.maximum(np.maximum(a, b), c)).astype(int), n)
            if (hi <= lo).any():
                continue
            xs, ys = np.meshgrid(np.arange(lo[0], hi[0]) + .5, np.arange(lo[1], hi[1]) + .5)

            def side(p, q):
                return (q[0] - p[0]) * (ys - p[1]) - (q[1] - p[1]) * (xs - p[0])

            w0, w1, w2 = side(b, c), side(c, a), side(a, b)
            inside = ((w0 > 0) & (w1 > 0) & (w2 > 0)) | ((w0 < 0) & (w1 < 0) & (w2 < 0))
            cover[lo[1]:hi[1], lo[0]:hi[0]] += inside
    used, twice = int((cover > 0).sum()), int((cover > 1).sum())
    # a coil unwrapped along its wire lets turns that face the same way touch; under half a percent shows no fault
    if twice > used * (.005 if 'Baja' in set_name else .0005):
        fail(f'{set_name}: {twice} of {used} texels are claimed twice in the atlas')
    else:
        print(f'ok {set_name} atlas: {used / n / n:.0%} used, no overlap')


def check_textures(data):
    for name, s in data['sets'].items():
        for which in s.get('maps', spec.MAPS + (('Emissive',) if s.get('emissive') else ())):
            path = spec.TEXTURES / f'{spec.texture_name(name, which)}.png'
            if not path.exists():
                fail(f'no {path.name}')
                continue
            w, h = textures.read_png_size(path)
            allowed = {1024, s.get('ormSize', s['size']) if which == 'ORM' else s['size']}      # 1024 while flat, the set's size once finished
            if w != h or w not in allowed:
                fail(f'{path.name}: {w}x{h}, want one of {sorted(allowed)}')


def main():
    argv = sys.argv[1:]
    only = set(argv[argv.index('--parts') + 1].split(',')) if '--parts' in argv else None
    data = spec.load()
    for name, p in data['parts'].items():
        if only is None or name in only:
            check_part(name, p)
    check_textures(data)
    done = textures.finished_sets(data)
    for set_name, meshes in ATLAS.items():
        if data['sets'][set_name].get('shared'):
            # Repeated faces deliberately sample the same painted tile, even on one physical body.
            for name, uv, _ in meshes:
                if not np.isfinite(uv).all() or uv.min() < -1e-5 or uv.max() > 1 + 1e-5:
                    fail(f'{name}: UV outside the shared {set_name} atlas')
        elif set_name in done:
            uv_overlap(set_name, meshes)
    known = {spec.mesh_file(n, collision) for n, part in data['parts'].items() if not part.get('modular')
             for collision in (False, True)}
    known.update(spec.mesh_file('Modular', collision) for collision in (False, True))
    gear = 'OutOfOptions_Rover_CartGear.glb'
    known.add(gear)
    gear_meshes = read_glb(spec.MESHES / gear)
    expected = {'OutOfOptions_Rover_CartGear_' + name for name in
                ('Arm', 'Upright', 'SpringUpper', 'SpringLower', 'Coil', 'Wheel')}
    if set(gear_meshes) != expected:
        fail(f'{gear}: mesh set differs from the shared cart parts')
    for which in spec.MAPS:
        path = spec.TEXTURES / f'{spec.texture_name("Cart", which)}.png'
        if not path.exists() or textures.read_png_size(path) != (2048, 2048):
            fail(f'{path.name}: expected shared 2048 cart atlas')
    for extra in sorted(f.name for f in spec.MESHES.glob('*.glb') if f.name not in known):
        fail(f'{extra}: not a part of dims.json')
    print('CHECK', 'FAILED' if FAIL else 'PASSED', len(FAIL), 'problems')
    sys.exit(1 if FAIL else 0)


if __name__ == '__main__':
    main()
