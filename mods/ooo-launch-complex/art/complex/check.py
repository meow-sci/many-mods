"""Checks of the exported launch complex (needs numpy: run it with Blender's Python, as make.ps1 does).

    <blender>/5.3/python/bin/python.exe check.py [--module M] [--no-walk] [--no-craft]

Reads what export.py wrote: assets/Meshes/Complex/*.glb, art/complex/scene/*.json and out/<module>.check.json (collider
shapes as convex polytopes). Checks:
  meshes     one primitive (one material) per mesh, closed shells, no shell inside out, known material, Jazzy foil UVs and binding
  budgets    triangles per module (kit.BUDGETS) and per prop (kit.PROPS)
  pieces     indoor pieces at most 40 m across (shell sectors and outdoor pieces exempt)
  roverlab   original OutOfOptions render meshes, materials and rest pivots within the display bounds
  colliders  every collider touches something drawn (no invisible walls)
  walk       a kitten (capsule r 0.35, clearance 1.8 m, steps up to 0.03 m: joints must be flush or ramps) walks every route without bumping into a collider
             or a mesh and without falling more than a step: plaza, reception, the stair, Mission Control, the VAB
             gallery, VAB floor and gallery, the platform, Science Center, Astronaut Hall, the paths and the ramp to the pad
  craft      nothing drawn or colliding inside the largest craft's room (the platform outline up to 4 m above the deck,
             a 26 m cylinder above it up to 112 m, narrowed to the VAB arch less 0.5 m) anywhere from the VAB to the pad
Exit code 1 on any failure."""
import json
import math
import struct
import sys
import time
import xml.etree.ElementTree as ET
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import kit  # noqa: E402
import layout as lay  # noqa: E402
import materials  # noqa: E402

L = lay.L
KIT = L['kitten']
R_K, CLEAR, STEP = KIT['radius'], KIT['clearance'], KIT['step']
FAILS = []


def fail(msg):
    FAILS.append(msg)
    print('FAIL', msg, flush=True)


# -- glb ------------------------------------------------------------------------------------------------------------------------
def check_foil(name, uv, tris):
    """Check the shipped UVs after glTF's V flip. The static shader derives its normal frame from UV gradients."""
    xml = ET.parse(lay.ASSETS / 'PreGameComplex_Proving.xml')
    model = xml.find(f'StaticObject[@Id="{name}"]/PartModels/PartModel')
    if (model is None or model.find(f'Mesh[@Ref="{name}"]') is None
            or model.find('Material[@Ref="CoreSurfacesB_Material"]') is None):
        fail(f'{name}: expected the stock CoreSurfacesB_Material binding')
    if uv is None:
        fail(f'{name}: missing foil UVs')
        return
    u0, v0, u1, v1 = materials.CORE_FOIL_UV
    if not (np.isfinite(uv).all() and (uv >= (u0 - 1e-7, 1 - v1 - 1e-7)).all()
            and (uv <= (u1 + 1e-7, 1 - v0 + 1e-7)).all()):
        fail(f'{name}: UVs outside the Core gold foil patch')
        return
    a, b, c = uv[tris].transpose(1, 0, 2)
    du, dv = (b - a).T
    eu, ev = (c - a).T
    if np.any(np.abs(du * ev - dv * eu) < 1e-12):
        fail(f'{name}: degenerate foil UVs')


def check_engine_scorch(pos, uv, tris, piece):
    """Check the atlas fan's root and downstream axis in exported site coordinates."""
    if uv is None:
        fail('engines: missing decal UVs')
        return
    # ScorchFan is the top-left quarter of the atlas. glTF V increases down the image.
    fans = np.all((uv[tris] >= -1e-6) & (uv[tris] <= .5 + 1e-6), axis=(1, 2))
    expected = [((95., -407.2), (0., -1.)), ((87.2, -407.5), (-.5, -1.)), ((102.8, -407.5), (.5, -1.)),
                ((128., -368.), (1., 0.))]
    expected.extend(((x, -394.), (0., -1.)) for x in (-32.9, -27.3, -21.7))
    roots = np.array([p for p, _ in expected])
    seen = np.zeros(len(expected), dtype=int)
    site = to_site(pos, piece['pos'], piece['yaw'])
    for t in tris[fans]:
        basis = np.column_stack((uv[t], np.ones(3)))
        if abs(np.linalg.det(basis)) < 1e-7:
            continue
        mapping = np.linalg.solve(basis, site[t, :2])
        root = np.array([.25, .5, 1.]) @ mapping
        end = np.array([.25, 0., 1.]) @ mapping
        i = np.argmin(np.linalg.norm(roots - root, axis=1))
        axis = end - root
        direction = np.array(expected[i][1])
        if np.linalg.norm(root - roots[i]) > .03 or np.dot(axis, direction) < .999 * np.linalg.norm(axis) * np.linalg.norm(direction):
            fail(f'engines: scorch fan at {tuple(root.round(2))} does not follow exhaust {expected[i]}')
        seen[i] += 1
    if not np.all(seen == 2):
        fail(f'engines: expected two top triangles per scorch fan, found {seen}')
    elif not FAILS:
        print('  ok  engines: seven scorch fans follow their exhaust axes', flush=True)


def read_glb(path, foil=None, scorch=None):
    raw = path.read_bytes()
    n = struct.unpack_from('<I', raw, 12)[0]
    doc = json.loads(raw[20:20 + n])
    off = 20 + n
    blob = raw[off + 8:off + 8 + struct.unpack_from('<I', raw, off)[0]]

    def accessor(i, comps):
        a = doc['accessors'][i]
        v = doc['bufferViews'][a['bufferView']]
        dtype = {5126: np.float32, 5125: np.uint32, 5123: np.uint16, 5121: np.uint8}[a['componentType']]
        return np.frombuffer(blob, dtype, a['count'] * comps, v.get('byteOffset', 0) + a.get('byteOffset', 0)).reshape(a['count'], comps)

    meshes = {}
    for m in doc['meshes']:
        prims = []
        for pr in m['primitives']:
            pos = accessor(pr['attributes']['POSITION'], 3).astype(np.float64)
            idx = accessor(pr['indices'], 1).ravel().astype(np.int64).reshape(-1, 3)
            if m['name'] == foil:
                channel = pr['attributes'].get('TEXCOORD_0')
                check_foil(foil, accessor(channel, 2) if channel is not None else None, idx)
            if scorch is not None and m['name'] == scorch['object']:
                channel = pr['attributes'].get('TEXCOORD_0')
                check_engine_scorch(pos, accessor(channel, 2) if channel is not None else None, idx, scorch)
            prims.append((pos, idx))
        meshes[m['name']] = prims
    if foil and not meshes.get(foil):
        fail(f'{foil}: missing foil mesh')
    return meshes


def check_rover_displays(frag):
    """The exhibits are culled as five independent, render-only assemblies of OutOfOptions meshes."""
    def pivot(node):
        point = node.find('Transform/Position')
        return np.array([float(point.get(k)) for k in 'XYZ'])

    def scale(node):
        value = node.find('Transform/Scale')
        return np.array([float(value.get(k, 1)) if value is not None else 1 for k in 'XYZ'])

    def rotation(node):
        value = node.find('Transform/Rotation')
        x, y, z = [float(value.get(k, 0)) if value is not None else 0 for k in 'XYZ']
        cx, cy, cz = np.cos((x, y, z))
        sx, sy, sz = np.sin((x, y, z))
        return (np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]])
                @ np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
                @ np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]]))

    if any(frag[k] for k in ('colliders', 'lights', 'interactables', 'places')):
        fail('roverlab: the exhibit must remain scenery')
    source = lay.MOD.parent / 'ooo-rovers/assets'
    parts = ET.parse(source / 'OutOfOptionsRovers.xml')
    doc = ET.parse(lay.ASSETS / 'PreGameComplex_RoverDisplays.xml')
    allowed = {'Assets', 'StaticObject', 'SubObjects', 'SubObject', 'Transform', 'Position', 'Rotation', 'Scale',
               'StaticSubObject', 'PartModels', 'PartModel', 'Mesh', 'Material', 'ShadowCaster'}
    if any(el.tag not in allowed for el in doc.iter()):
        fail('roverlab: unexpected non-render data in display XML')
    scene = json.loads(lay.SCENE.with_name('scene-actions.json').read_text(encoding='utf-8'))
    prefix = 'PreGameComplex_Display_'
    stations = [p for p in scene['pieces'] if p['object'].startswith(prefix)]
    expected = {prefix + part for part in ('WheelChevron', 'CornerXL', 'CoreM', 'WheelScout', 'CoreS')}
    if (len(stations) != len(expected) or {p['object'] for p in stations} != expected
            or {o.get('Id') for o in doc.findall('StaticObject')} != expected):
        fail('roverlab: expected one scene placement for each of the five exhibits')
        return
    total = 0
    modular_meshes = read_glb(source / 'Meshes/OutOfOptions_Rover_Modular.glb')
    for piece in stations:
        name = piece['object']
        part = name.removeprefix(prefix)
        limit = 18 if part in ('WheelScout', 'CoreS') else 24
        if piece['zone'] != 'science' or piece['distance'] > limit or piece['shadow'] or piece.get('moves'):
            fail(f'{name}: expected a stationary, short-range science display')
        individual = source / f'Meshes/OutOfOptions_Rover_{part}.glb'
        meshes = read_glb(individual) if individual.exists() else modular_meshes
        original = parts.findall(f'Part[@Id="OutOfOptions_Rover_{part}"]/SubParts/SubPart')
        refs = doc.findall(f'StaticObject[@Id="{name}"]/SubObjects/SubObject')
        if not original or [s.get('Key') for s in original] != [s.get('Key') for s in refs]:
            fail(f'{name}: OutOfOptions sub-part list changed')
            continue
        origin = None
        station_turn = None
        for sub, ref in zip(original, refs):
            model = parts.find(f'SubPart[@Id="{sub.get("Ref")}"]/Components/PartModel')
            display = doc.find(f'StaticSubObject[@Id="{ref.get("Ref")}"]/PartModels/PartModel')
            if any(display.find(k).get('Ref') != model.find(k).get('Ref') for k in ('Mesh', 'Material')):
                fail(f'{name}: display must bind the original mesh and material')
                continue
            if display.findtext('ShadowCaster') != 'false':
                fail(f'{name}: display must not submit shadow geometry')
            vertices, indices = meshes[display.find('Mesh').get('Ref')][0]
            total += len(indices)
            turn = rotation(ref)
            relative_turn = turn @ rotation(sub).T
            offset = pivot(ref) - relative_turn @ pivot(sub)
            if origin is None:
                origin = offset
                station_turn = relative_turn
            elif np.linalg.norm(offset - origin) > 2e-6 or np.max(np.abs(relative_turn - station_turn)) > 2e-6:
                fail(f'{name}: sub-part pivots differ from the OutOfOptions assembly at rest')
            if not np.allclose(scale(ref), scale(sub), atol=1e-7, rtol=1e-7):
                fail(f'{name}: display scale differs from the OutOfOptions assembly')
            site = to_site((vertices * scale(ref)) @ turn.T + pivot(ref), piece['pos'], piece['yaw'])
            if np.linalg.norm(site - piece['sphere'][:3], axis=1).max() > piece['sphere'][3]:
                fail(f'{name}: original render mesh outside its culling sphere')
    print(f'  roverlab: {total} referenced triangles in {len(stations)} displays', flush=True)


def welded(pos, tris):
    key = np.round(pos / 1e-4).astype(np.int64)
    _, weld = np.unique(key, axis=0, return_inverse=True)
    return weld.ravel()[tris]


def open_edges(pos, tris):
    """Edges without a partner running the other way, after welding equal positions (glTF splits vertices at seams):
    holes and flipped triangles. Separate closed shells that touch along an edge are fine."""
    t = welded(pos, tris)
    e = np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]])
    e = e[e[:, 0] != e[:, 1]]
    sign = np.where(e[:, 0] < e[:, 1], 1, -1)
    e.sort(axis=1)
    uniq, inv = np.unique(e, axis=0, return_inverse=True)
    bal = np.zeros(len(uniq), np.int64)
    np.add.at(bal, inv.ravel(), sign)
    return int((bal != 0).sum())


def inside_out(pos, tris):
    """Connected shells with negative signed volume."""
    t = welded(pos, tris)
    n = t.max() + 1
    parent = np.arange(n)

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a
    for a, b, c in t:
        ra, rb, rc = find(a), find(b), find(c)
        parent[rb] = ra
        parent[find(rc)] = ra
    roots = np.array([find(t[i, 0]) for i in range(len(t))])
    p = pos[tris]
    vol = np.einsum('ij,ij->i', p[:, 0], np.cross(p[:, 1], p[:, 2])) / 6
    bad = 0
    for r in np.unique(roots):
        v = vol[roots == r].sum()
        if v < -1e-9:
            bad += 1
    return bad


def to_site(pos, place, yaw, scale=1.0):
    """Asset frame (+X up, +Y east, +Z north) of a piece or prop placed at `place`, turned by yaw degrees -> site."""
    local = pos[:, [1, 2, 0]] * scale
    a = math.radians(yaw)
    c, s = math.cos(a), math.sin(a)
    out = np.empty_like(local)
    out[:, 0] = local[:, 0] * c - local[:, 1] * s + place[0]
    out[:, 1] = local[:, 0] * s + local[:, 1] * c + place[1]
    out[:, 2] = local[:, 2] + place[2]
    return out


# -- loading -----------------------------------------------------------------------------------------------------------------------
def load(modules):
    frags, checks, glbs = {}, {}, {}
    for m in kit.MODULES:
        f = lay.FRAGMENTS / f'{m}.json'
        if f.exists():
            frags[m] = json.loads(f.read_text(encoding='utf-8'))
        c = lay.OUT / f'{m}.check.json'
        if c.exists():
            checks[m] = json.loads(c.read_text(encoding='utf-8'))
        g = lay.MESHES / f'{m.capitalize()}.glb'
        if g.exists():
            foil = kit.mesh_id(m, 'JazzyLetters') if m == 'proving' and m in modules else None
            scorch = None
            if m == 'engines' and m in modules and m in frags:
                scorch = next((p for p in frags[m]['pieces'] if p['object'] == 'PreGameComplex_Engines_Decals'), None)
            glbs[m] = read_glb(g, foil, scorch)
    for m in list(modules):
        if m not in frags and not (Path(__file__).resolve().parent / f'm_{m}.py').exists():
            print(f'  --  {m}: no m_{m}.py yet, left out', flush=True)
            modules.remove(m)
            continue
        if m not in frags or m not in glbs and frags[m]['pieces']:
            fail(f'{m}: not exported (run make.ps1 -Module {m})')
        if m not in checks:
            fail(f'{m}: out/{m}.check.json missing: export it again')
    return frags, checks, glbs


def check_meshes(frags, glbs, modules):
    print('-- meshes and budgets', flush=True)
    owned = {}
    for m in modules:
        fr, meshes = frags.get(m), glbs.get(m, {})
        if not fr:
            continue
        total = 0
        for p in fr['pieces']:
            total += p['triangles']
            if p['material'] not in materials.TABLE:
                fail(f'{p["object"]}: unknown material {p["material"]}')
            if p['interior'] and m != 'shells' and p['sphere'][3] * 2 > 40.5 and not p.get('moves'):
                fail(f'{p["object"]}: indoor piece {p["sphere"][3] * 2:.1f} m across (at most 40)')
        for p in fr['pieces'] + fr['props']:
            prims = meshes.get(p['object'])
            if prims is None:
                fail(f'{p["object"]}: not in {m.capitalize()}.glb')
                continue
            if len(prims) != 1:
                fail(f'{p["object"]}: {len(prims)} primitives (one material, one primitive per mesh)')
            pos, tris = prims[0]
            if 'open' in materials.TABLE.get(p.get('material'), (0,) * 7)[6]:
                continue                                    # brought meshes, one-sided by design (materials.py 'open')
            oe = open_edges(pos, tris)
            if oe:
                fail(f'{p["object"]}: {oe} open edges (shells must be closed)')
            io = inside_out(pos, tris)
            if io:
                fail(f'{p["object"]}: {io} shells inside out')
        for p in fr['props']:
            owned[p['name']] = m
            if 'bounds' in p:   # a repeated structure contributes one mesh to the module budget
                total += p['triangles']
                if p['interior'] and p['bounds'][3] * 2 > 40.5:
                    fail(f'{p["object"]}: indoor structure {p["bounds"][3] * 2:.1f} m across (at most 40)')
            budget = kit.PROPS[p['name']][1]
            if p['triangles'] > budget:
                fail(f'prop {p["name"]}: {p["triangles"]} triangles, budget {budget}')
        budget = kit.BUDGETS[m]
        print(f'  {m:8s} {total:7d} / {budget:6d} triangles, {len(fr["pieces"])} pieces, {len(fr["props"])} props', flush=True)
        if total > budget:
            fail(f'{m}: {total} triangles, budget {budget}')
    return owned


# -- the world as points and polytopes ----------------------------------------------------------------------------------------------
class World:
    def __init__(self, frags, checks, glbs):
        self.frags = frags
        # Colliders: planes (k x 4), corners, bounding boxes.
        self.cols = []
        for m, c in checks.items():
            for sh in c['colliders']:
                pl = np.array(sh['planes'], dtype=np.float64)
                cr = np.array(sh['corners'], dtype=np.float64)
                self.cols.append(dict(module=m, building=sh['building'], moves=sh['moves'], type=sh['type'], planes=pl,
                                      corners=cr, lo=cr.min(0), hi=cr.max(0)))
        self.col_lo = np.array([c['lo'] for c in self.cols])
        self.col_hi = np.array([c['hi'] for c in self.cols])
        # Drawn geometry: every triangle of every piece and placed prop, in site metres.
        tris, owner = [], []
        props = {}
        for m, fr in frags.items():
            meshes = glbs.get(m, {})
            for p in fr['pieces']:
                if p['object'] in meshes:
                    pos, t = meshes[p['object']][0]
                    tris.append(to_site(pos, p['pos'], p['yaw'])[t])
                    owner += [(m, p['object'], p.get('moves'))] * len(t)
            for p in fr['props']:
                if p['object'] in meshes:
                    props[p['name']] = meshes[p['object']][0]
        for m, fr in frags.items():
            for pl in fr['placements']:
                if pl['prop'] in props and pl['prop'] != 'Cart':
                    pos, t = props[pl['prop']]
                    tris.append(to_site(pos, pl['pos'], pl['yaw'], pl['scale'])[t])
                    owner += [(m, 'Prop_' + pl['prop'], None)] * len(t)
        self.tris = np.concatenate(tris) if tris else np.zeros((0, 3, 3))
        self.owner = owner
        print(f'  world: {len(self.tris)} triangles, {len(self.cols)} colliders', flush=True)

    def colliders_near(self, lo, hi, skip_moves=()):
        m = np.all(self.col_lo <= hi, axis=1) & np.all(self.col_hi >= lo, axis=1)
        return [i for i in np.nonzero(m)[0] if self.cols[i]['moves'] not in skip_moves]

    def samples(self, spacing, mask=None):
        """Points on the triangles (vertices, centroids, and a grid of about `spacing`), with the triangle index."""
        T = self.tris if mask is None else self.tris[mask]
        idx = np.arange(len(self.tris)) if mask is None else np.nonzero(mask)[0]
        pts, own = [T.reshape(-1, 3), T.mean(1)], [np.repeat(idx, 3), idx]
        e1, e2 = T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]
        area = np.linalg.norm(np.cross(e1, e2), axis=1) / 2
        k = np.clip(np.ceil(np.sqrt(area * 2) / spacing), 1, 60).astype(int)
        for kk in np.unique(k):
            if kk < 2:
                continue
            sel = np.nonzero(k == kk)[0]
            uv = np.array([(i / kk, j / kk) for i in range(kk + 1) for j in range(kk + 1 - i)])
            P = T[sel, 0][:, None, :] + uv[None, :, 0:1] * e1[sel][:, None, :] + uv[None, :, 1:2] * e2[sel][:, None, :]
            pts.append(P.reshape(-1, 3))
            own.append(np.repeat(idx[sel], len(uv)))
        return np.concatenate(pts), np.concatenate(own)


def inside(planes, pts, grow=0.0):
    """pts (n x 3) inside the polytope grown by `grow`."""
    return np.all(pts @ planes[:, :3].T <= planes[:, 3] + grow, axis=1)


# -- colliders against drawn things ------------------------------------------------------------------------------------------------
def check_colliders(world, modules):
    print('-- colliders against meshes', flush=True)
    pts, _ = world.samples(1.0)
    cell = 8.0
    keys = np.floor(pts[:, :2] / cell).astype(np.int64)
    order = np.lexsort((keys[:, 1], keys[:, 0]))
    sk = keys[order]
    uniq, start = np.unique(sk, axis=0, return_index=True)
    index = {tuple(u): (s, e) for u, s, e in zip(uniq, start, list(start[1:]) + [len(sk)])}
    bad = {}
    for c in world.cols:
        if c['module'] not in modules:
            continue
        i0 = np.floor((c['lo'][:2] - .3) / cell).astype(int)
        i1 = np.floor((c['hi'][:2] + .3) / cell).astype(int)
        hit = False
        for ix in range(i0[0], i1[0] + 1):
            for iy in range(i0[1], i1[1] + 1):
                r = index.get((ix, iy))
                if r and inside(c['planes'], pts[order[r[0]:r[1]]], .3).any():
                    hit = True
                    break
            if hit:
                break
        if not hit:
            bad.setdefault(c['module'], []).append(c)
    for m, cs in bad.items():
        where = ', '.join(f'{c["type"]} at ({(c["lo"][0] + c["hi"][0]) / 2:.1f}, {(c["lo"][1] + c["hi"][1]) / 2:.1f}, '
                          f'{(c["lo"][2] + c["hi"][2]) / 2:.1f})' for c in cs[:6])
        fail(f'{m}: {len(cs)} colliders with nothing drawn in them: {where}')
    counts = {}
    for c in world.cols:
        counts.setdefault((c['module'], c['moves'] or c['building']), 0)
        counts[(c['module'], c['moves'] or c['building'])] += 1
    for (m, b), n in sorted(counts.items()):
        if m in modules:
            print(f'  {m:8s} {b:12s} {n:5d} colliders', flush=True)


def check_pad_ramp(world):
    """The entire cart ramp has one visible top and one supporting solid, including its flush deck join."""
    (rx, ry0, _), (_, ry1, top), rw = lay.pad_ramp()
    end = lay.pad_ramp_landing_end()
    ys = list(np.arange(ry0 + .137, end + .75, .47)) + [ry1 - .05, ry1 + .05, end - .05, end + .05]
    xy = np.array([(rx + rw * u, y) for u in (-.39, -.18, .013, .19, .38) for y in ys])
    surface = top * np.clip((xy[:, 1] - ry0) / (ry1 - ry0), 0, 1)
    support = np.vstack((np.column_stack((xy, surface - .04)),
                         np.column_stack((xy, np.full(len(xy), lay.TERRAIN + .05)))))
    counts = np.zeros(len(support), dtype=int)
    for i in world.colliders_near(support.min(0), support.max(0)):
        c = world.cols[i]
        if c['module'] == 'pad':
            counts += inside(c['planes'], support, -.0001)
    bad = np.flatnonzero(counts != 1)
    if len(bad):
        i = bad[0]
        fail(f'pad ramp: {len(bad)} support points with zero or multiple statics; {tuple(support[i].round(3))}: {counts[i]}')
    # Ignore paint, barriers and the underside. A second top triangle at the same height is z-fighting.
    owner = [i for i, (m, name, _) in enumerate(world.owner)
             if m == 'pad' and name.startswith(('PreGameComplex_Pad_Deck', 'PreGameComplex_Pad_Banks',
                                               'PreGameComplex_Pad_Ramp'))
             and not name.startswith('PreGameComplex_Pad_RampWalls')]
    tops = np.zeros(len(xy), dtype=int)
    for t in world.tris[owner]:
        a, b, c = t
        u, v = b[:2] - a[:2], c[:2] - a[:2]
        det = u[0] * v[1] - u[1] * v[0]
        if det <= 1e-6:
            continue
        d = xy - a[:2]
        w1 = (d[:, 0] * v[1] - d[:, 1] * v[0]) / det
        w2 = (u[0] * d[:, 1] - u[1] * d[:, 0]) / det
        z = a[2] + w1 * (b[2] - a[2]) + w2 * (c[2] - a[2])
        tops += (w1 > 1e-7) & (w2 > 1e-7) & (w1 + w2 < 1 - 1e-7) & (np.abs(z - surface) < .015)
    bad_top = np.flatnonzero(tops != 1)
    if len(bad_top):
        i = bad_top[0]
        fail(f'pad ramp: {len(bad_top)} samples without exactly one rendered driving surface; {tuple(xy[i].round(3))}: {tops[i]}')
    if not len(bad) and not len(bad_top):
        print(f'  ok  pad ramp: {len(support)} unique support points and {len(xy)} unique top surfaces', flush=True)


def check_plaza_cart_bays(world):
    """The pavers alone support the parked cart and its first metres backing out of the bay."""
    points = []
    for bay in lay.bays():
        if bay['row'] != 'admin':
            continue
        c = np.array(bay['centre'])
        forward = np.array([math.cos(bay['heading']), math.sin(bay['heading'])])
        across = np.array([-forward[1], forward[0]])
        for x in (-.43, -.17, .13, .42):
            for y in np.arange(-9.87, 1.5, .37):
                xy = c + forward * y + across * x
                for z in (-.04, -.22):
                    points.append((*xy, z))
    support = np.array(points)
    counts = np.zeros(len(support), dtype=int)
    for i in world.colliders_near(support.min(0), support.max(0)):
        counts += inside(world.cols[i]['planes'], support, -.0001)
    bad = np.flatnonzero(counts != 1)
    if len(bad):
        i = bad[0]
        fail(f'plaza cart bays: {len(bad)} support points with zero or multiple statics; {tuple(support[i].round(3))}: {counts[i]}')
    else:
        print(f'  ok  plaza cart bays: {len(support)} unique support points', flush=True)


# -- kitten walks --------------------------------------------------------------------------------------------------------------------
def frame_pts(frame, uvz):
    return [frame.site(u, v, z) for u, v, z in uvz]


def routes():
    """Named walks: lists of (x, y, z hint) waypoints; the walker keeps to the floor under it."""
    A, V = lay.ADMIN, lay.VAB
    S, C = lay.BUBBLES['science'].frame, lay.BUBBLES['crew'].frame
    F0, D = lay.FLOOR, lay.DECK
    MZ, GA = L['admin']['mezzanine'], L['admin']['gallery']
    Z = MZ['z']
    SR, SW, SA0, SA1 = lay.stair_arc()
    half = (SA0 - SA1) / 2
    land = 4.0 / SR

    def arc(a0, a1, z0, z1, n):
        return [A.polar(SR, a0 + (a1 - a0) * i / n, z0 + (z1 - z0) * i / n) for i in range(n + 1)]
    stair = ([A.polar(SR, SA0 + math.radians(6), F0)] + arc(SA0, SA0 - (half - land / 2), F0, (F0 + Z) / 2, 8)
             + arc(SA0 - (half + land / 2), SA1, (F0 + Z) / 2, Z, 8) + [A.polar(SR, SA1 - math.radians(12), Z)])
    ent = math.radians(sum(L['domes']['admin']['steps']) / 2)              # the middle of the entrance (between posts)
    reception = A.site(L['admin']['reception']['u'] + L['admin']['reception']['radius'] + 2.0, 0, F0)
    mc = A.site(MZ['frontU'] - 1.0, 0.0, Z)                              # at the front balustrade, in the middle
    # the gallery's end: 1.5 m short of the cut at the VAB wall, on the arc through its middle
    WO, _, WN = lay.wall_frame(lay.BUBBLES['vab'], lay.BUBBLES['admin'])
    rg = (GA['inner'] + GA['outer']) / 2
    az = GA['azimuth'][1]
    while az > GA['azimuth'][0]:
        p = A.polar(rg, math.radians(az), Z)
        if lay.dot(lay.sub(p, WO), WN) < .6 + 1.5:
            break
        az -= .5
    gallery_end = A.polar(rg, math.radians(az + 1.0), Z)
    o, al, n, w, h = lay.portal_door('vab', 'admin')                    # n: VAB -> admin
    vab_door = [lay.add(o, lay.mul(n, 4.0)), lay.add(o, lay.mul(n, -4.0))]
    o2, _, n2, _, _ = lay.portal_door('admin', 'science')               # admin -> science
    sci_door = [lay.add(o2, lay.mul(n2, -4.0)), lay.add(o2, lay.mul(n2, 4.0))]
    o3, _, n3, _, _ = lay.portal_door('admin', 'crew')
    crew_door = [lay.add(o3, lay.mul(n3, -4.0)), lay.add(o3, lay.mul(n3, 4.0))]
    G = L['vab']['gallery']
    rise = D - F0
    run = rise / 2 / math.tan(math.radians(30))
    vab_stair = frame_pts(V, [(4.0, -(G['outer'] + 2 * run + 3.0), F0), (4.0, -(G['outer'] + 2 * run + 2.0), F0),
                              (4.0, -(G['outer'] + run + 2.0), F0 + rise / 2), (4.0, -(G['outer'] + run), F0 + rise / 2),
                              (4.0, -(G['outer'] - .2), D), (4.0, -14.0, D)])
    P = L['paths']
    loop = lay.spline(P['loop'], True)
    hall = lay.spline(P['hall'], False)
    ramp0, ramp1, _ = lay.pad_ramp()
    loop_part = loop[14 * 14:] + loop[:5 * 14 + 1]                           # (-214, -185) round the north to (12, -119)
    return {
        'plaza to reception': [(-280.0, -75.0, 0.0), A.polar(70, ent, 0.0), A.polar(44, ent, F0), reception],
        'reception, stair, Mission Control': [reception, A.site(16, -12, F0)] + stair
        + [A.site(-20, -23, Z), A.site(MZ['frontU'] - .9, -23, Z), mc],
        'Mission Control to the VAB gallery': [mc, A.site(MZ['frontU'] - .9, 16, Z), A.site(MZ['frontU'] - .9, rg, Z)]
        + [A.polar(rg, math.radians(a), Z) for a in range(int(math.degrees(math.atan2(rg, MZ['frontU'] - .9))) + 4, 86, 4)]
        + [A.polar(rg, math.radians(85), Z), gallery_end],                 # along the gallery's arc, clear of its inner rail
        'atrium to the VAB floor': [stair[0], A.site(25, -12, F0), A.site(28, 12, F0), A.site(24, 30, F0)] + vab_door
        + [V.site(-6, -24, F0)],
        'VAB floor, gallery, platform': [V.site(-6, -24, F0), V.site(0, -(G['outer'] + 2 * run + 3.0), F0)] + vab_stair + [V.site(-2, -14, D), V.site(-2, -5, D), V.site(0, 0, D)],
        'atrium to the Science Center': [reception, A.site(26, -20, F0)] + sci_door
        + [S.site(-20, 9.8, F0), S.site(14, 9.8, F0), S.site(17, 2, F0)],
        'atrium, offices, Astronaut Hall': [reception, A.site(16, -12, F0), A.site(2, -6, F0), A.site(-8, -1, F0), A.site(-36, -1, F0)]
        + crew_door + [C.site(20, 8, F0), C.site(30, 0, F0), C.site(42, 0, 0.0)],
        'paths and ramp to the pad': [C.site(42, 0, 0.0)] + [(x, y, 0.0) for x, y in hall[1:]]
        + [(x, y, 0.0) for x, y in loop_part] + [(ramp0[0], ramp0[1] - 3, 0.0), ramp0, ramp1,
                                                 (ramp1[0], ramp1[1] + 6, ramp1[2]), (0.0, -32.0, ramp1[2])],
    }


class Walker:
    def __init__(self, world):
        self.w = world
        T = world.tris
        nz = np.abs(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]))[:, 2]
        area2 = np.linalg.norm(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]), axis=1) + 1e-12
        self.steep = (nz / area2) < .9                                   # walls, not floors or ceilings

    def prepare(self, route_pts):
        """Points of the drawn geometry near the routes (walls and the like, sampled every 0.15 m)."""
        xy = np.array([p[:2] for p in route_pts])
        lo, hi = xy.min(0) - 3, xy.max(0) + 3
        T = self.w.tris
        tlo, thi = T.min(1), T.max(1)
        near = np.zeros(len(T), bool)
        for a, b in zip(route_pts, route_pts[1:]):
            blo = np.minimum(a[:2], b[:2]) - 2.5
            bhi = np.maximum(a[:2], b[:2]) + 2.5
            near |= np.all(tlo[:, :2] <= bhi, 1) & np.all(thi[:, :2] >= blo, 1)
        near &= self.steep
        pts, own = self.w.samples(.15, near)
        self.pts, self.own = pts, own
        cell = 2.0
        self.cell = cell
        keys = np.floor(pts[:, :2] / cell).astype(np.int64)
        order = np.lexsort((keys[:, 1], keys[:, 0]))
        sk = keys[order]
        if len(sk):
            uniq, start = np.unique(sk, axis=0, return_index=True)
            self.index = {tuple(u): order[s:e] for u, s, e in zip(uniq, start, list(start[1:]) + [len(sk)])}
        else:
            self.index = {}

    def ground(self, x, y, zmax, cols):
        best = lay.TERRAIN if lay.TERRAIN <= zmax else -1e9
        for i in cols:
            pl = self.w.cols[i]['planes']
            nz = pl[:, 2]
            rest = pl[:, 3] - pl[:, 0] * x - pl[:, 1] * y
            flat = np.abs(nz) < 1e-6
            if np.any(rest[flat] < -1e-6):
                continue
            up = nz > 1e-6
            dn = nz < -1e-6
            tops = rest[up] / nz[up] if up.any() else np.array([1e9])
            k = int(np.argmin(tops))
            top = tops[k]
            bot = np.max(rest[dn] / nz[dn]) if dn.any() else -1e9
            # a sloped top (a ramp or stair) is walked up along its slope, not stepped onto: allow for the rise
            # across the kitten's ring and one sample (0.55 m at most 40 degrees); flat tops keep the step limit
            slope = up.any() and nz[up][k] < .985
            if top >= bot - 1e-6 and top <= zmax + (.46 if slope else 0.0) and top > best:
                best = top
        return best

    def walk(self, name, wps):
        z = wps[0][2]
        p = np.array(wps[0][:2], float)
        cols = self.w.colliders_near(np.array([p[0] - 1, p[1] - 1, z - 2]), np.array([p[0] + 1, p[1] + 1, z + 2]))
        z = self.ground(p[0], p[1], z + .5, cols)
        dist, problems = 0.0, []
        ring = [(0, 0)] + [(.3 * math.cos(k * math.pi / 4), .3 * math.sin(k * math.pi / 4)) for k in range(8)]
        for a, b in zip(wps, wps[1:]):
            a2, b2 = np.array(a[:2], float), np.array(b[:2], float)
            n = max(1, int(math.ceil(np.linalg.norm(b2 - a2) / .25)))
            for i in range(1, n + 1):
                q = a2 + (b2 - a2) * i / n
                lo = np.array([q[0] - 1.2, q[1] - 1.2, z - 2.0])
                hi = np.array([q[0] + 1.2, q[1] + 1.2, z + CLEAR + 1.0])
                cols = self.w.colliders_near(lo, hi)
                g = max(self.ground(q[0] + dx, q[1] + dy, z + STEP + .05, cols) for dx, dy in ring)
                if g < z - STEP - .05:
                    problems.append(f'falls {z - g:.2f} m at ({q[0]:.1f}, {q[1]:.1f}, {z:.2f})')
                    break
                z = g
                seg = np.array([[q[0], q[1], z + .66 + k * (CLEAR - R_K - .66) / 4] for k in range(5)])
                hit = None
                for ci in cols:
                    c = self.w.cols[ci]
                    if inside(c['planes'], seg, R_K - .02).any():
                        hit = f'{c["module"]} {c["type"]} collider ({c["building"]})'
                        break
                if hit is None:
                    key = (int(math.floor(q[0] / self.cell)), int(math.floor(q[1] / self.cell)))
                    cand = [self.index.get((key[0] + dx, key[1] + dy)) for dx in (-1, 0, 1) for dy in (-1, 0, 1)]
                    cand = [c for c in cand if c is not None]
                    if cand:
                        idx = np.concatenate(cand)
                        P = self.pts[idx]
                        dz = (P[:, 2] >= z + .66 - .05) & (P[:, 2] <= z + CLEAR)
                        dxy = np.hypot(P[:, 0] - q[0], P[:, 1] - q[1]) < R_K - .02
                        m = dz & dxy
                        if m.any():
                            t = self.own[idx[np.argmax(m)]]
                            hit = f'mesh {self.w.owner[t][1]}'
                if hit:
                    problems.append(f'bumps into {hit} at ({q[0]:.1f}, {q[1]:.1f}, {z:.2f})')
                    break
                dist += np.linalg.norm(b2 - a2) / n
            if problems:
                break
        end = wps[-1]
        if not problems and abs(z - end[2]) > .4:
            problems.append(f'ends at height {z:.2f}, expected {end[2]:.2f}')
        return dist, z, problems


def check_walks(world):
    print('-- kitten walks', flush=True)
    wk = Walker(world)
    R = routes()
    wk.prepare([p for r in R.values() for p in r])
    for name, wps in R.items():
        t0 = time.time()
        dist, z, problems = wk.walk(name, wps)
        if problems:
            fail(f'walk "{name}": {problems[0]} (after {dist:.0f} m)')
        else:
            print(f'  ok  {name}: {dist:.0f} m, ends at z {z:.2f} ({time.time() - t0:.1f} s)', flush=True)


# -- the craft's room ------------------------------------------------------------------------------------------------------------
def check_craft(world):
    print('-- craft clearance from the VAB to the pad', flush=True)
    P = L['platform']
    C = L['craft']
    D = lay.DECK
    RAIL = lay.RAIL
    radius = L['vab']['craftMaxWidth'] / 2
    top = D + L['vab']['craftMaxHeight']
    s_end = RAIL.length
    ss = np.arange(RAIL.start, RAIL.end + .01, .25)
    rail = np.array([RAIL.at(s) for s in ss])
    lo = np.array([rail[:, 0].min() - 30, rail[:, 1].min() - 30, D + .02])
    hi = np.array([rail[:, 0].max() + 30, rail[:, 1].max() + 30, top + 1])
    # drawn points (not the platform itself), and collider corners and box faces
    keep = np.array([o[2] != 'platform' for o in world.owner], bool)
    T = world.tris
    keep &= np.all(T.max(1) >= lo, 1) & np.all(T.min(1) <= hi, 1)
    pts, own = world.samples(1.0, keep)
    src = [f'mesh {world.owner[t][1]}' for t in own]
    extra, esrc = [], []
    for c in world.cols:
        if c['moves'] == 'platform' or np.any(c['hi'] < lo) or np.any(c['lo'] > hi):
            continue
        cr = c['corners']
        pts_c = [cr]
        if c['type'] == 'box':                                     # a grid on each face
            g = np.linspace(0, 1, 9)
            u = np.array([[i, j, k] for i in g for j in g for k in (0, 1)])
            for perm in ((0, 1, 2), (0, 2, 1), (2, 0, 1)):
                uu = u[:, perm]
                base, ex, ey, ez = cr[0], cr[4] - cr[0], cr[2] - cr[0], cr[1] - cr[0]
                pts_c.append(base + uu[:, 0:1] * ex + uu[:, 1:2] * ey + uu[:, 2:3] * ez)
        q = np.concatenate(pts_c)
        extra.append(q)
        esrc += [f'{c["module"]} {c["type"]} collider ({c["building"]})'] * len(q)
    if extra:
        pts = np.concatenate([pts] + extra)
        src = src + esrc
    m = (pts[:, 2] > D + .02) & (pts[:, 2] < top)
    pts = pts[m]
    src = [s for s, k in zip(src, m) if k]
    # nearest rail sample of each point (a grid of the samples)
    cell = 4.0
    rk = np.floor(rail[:, :2] / cell).astype(int)
    grid = {}
    for i, k in enumerate(map(tuple, rk)):
        grid.setdefault(k, []).append(i)
    bad = []
    for j, p in enumerate(pts):
        k = (int(math.floor(p[0] / cell)), int(math.floor(p[1] / cell)))
        cand = [i for dx in range(-4, 5) for dy in range(-4, 5) for i in grid.get((k[0] + dx, k[1] + dy), [])]
        if not cand:
            continue
        r = rail[cand]
        d = np.hypot(r[:, 0] - p[0], r[:, 1] - p[1])
        i = cand[int(np.argmin(d))]
        s = ss[i]
        h = rail[i, 2]
        t = (math.cos(h), math.sin(h))
        rel = (p[0] - rail[i, 0], p[1] - rail[i, 1])
        along = s + rel[0] * t[0] + rel[1] * t[1]
        lat = -rel[0] * t[1] + rel[1] * t[0]
        if p[2] <= D + C['skirt']:
            if -P['length'] / 2 <= along <= s_end + P['length'] / 2 and abs(lat) <= P['width'] / 2:
                bad.append((j, along, lat))
        else:
            r_eff = radius
            if 20 <= along <= 55:                                   # through the VAB's opening
                r_eff = min(radius, lay.door_halfwidth(p[2]) - C['margin'])
            if -radius <= along <= s_end + radius and math.hypot(max(0.0, -along, along - s_end), lat) < r_eff:
                bad.append((j, along, lat))
    if bad:
        by = {}
        for j, along, lat in bad:
            by.setdefault(src[j], []).append((pts[j], along))
        for what, lst in sorted(by.items(), key=lambda kv: -len(kv[1]))[:12]:
            p, along = lst[0]
            fail(f'craft room: {what}: {len(lst)} points, e.g. ({p[0]:.1f}, {p[1]:.1f}, {p[2]:.1f}) at rail {along:.1f} m')
    else:
        print(f'  ok  {len(pts)} points clear of a craft {2 * radius:.0f} m wide and {top - D:.0f} m tall over {s_end:.0f} m of rail', flush=True)


def main():
    argv = sys.argv[1:]
    modules = [argv[argv.index('--module') + 1]] if '--module' in argv else list(kit.MODULES)
    frags, checks, glbs = load(modules)
    check_meshes(frags, glbs, modules)
    if 'roverlab' in modules and 'roverlab' in frags:
        check_rover_displays(frags['roverlab'])
    world = World(frags, checks, glbs)
    check_colliders(world, modules)
    if 'pad' in modules and 'pad' in checks:
        check_pad_ramp(world)
    if 'grounds' in modules and 'grounds' in checks:
        check_plaza_cart_bays(world)
    if '--no-walk' not in argv:
        check_walks(world)
    if '--no-craft' not in argv:
        check_craft(world)
    print(f'CHECK {"FAILED" if FAILS else "OK"}: {len(FAILS)} problems', flush=True)
    sys.exit(1 if FAILS else 0)


if __name__ == '__main__':
    main()
