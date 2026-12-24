"""Check the exported assets/Meshes/Home2.glb against assets/home2-dims.json, in game axes (+X spin axis, open end +X).

    blender --background --factory-startup --python-exit-code 1 --python art/check.py
"""
import json
import math
import random
import struct
import sys
from pathlib import Path

import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

MOD = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(MOD / 'art'))
import sheets  # noqa: E402

D = json.loads((MOD / 'assets' / 'home2-dims.json').read_text())
FLOOR, HALF, OUTER = D['floorRadiusM'], D['lengthM'] / 2, D['floorRadiusM'] + D['shellThicknessM']
RECTANGLES = [(-HALF, HALF, FLOOR, OUTER), (D['spokeSlabMinX'], D['spokeSlabMaxX'], 0, FLOOR), (-HALF - 1, D['spokeSlabMaxX'] + 1, 0, D['hubRadiusM']),
              (HALF - D['lipThicknessM'], HALF, FLOOR - D['lipHeightM'], FLOOR)]
MOVING = ('Home2_WeightEnd', 'Home2_WeightWall', 'Home2_LampEnd', 'Home2_LampWall', 'Home2_RoadLightLit',
          'Home2_TubeLightLit')                                                          # round their own centre
FREE = (*MOVING, 'Home2_Tubes', 'Home2_Tubes_VM', '_ColMesh_Home2_Foot')               # not bodies of revolution
EPS = 2e-3
problems = []


def expect(ok, text):
    print('ok  ' if ok else 'FAIL', text)
    if not ok:
        problems.append(text)


def read(path):
    data = path.read_bytes()
    size = struct.unpack_from('<I', data, 12)[0]
    doc, payload = json.loads(data[20:20 + size]), data[28 + size:]

    def array(index):
        a = doc['accessors'][index]
        view = doc['bufferViews'][a['bufferView']]
        width = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3}[a['type']]
        return np.frombuffer(payload, '<u4' if a['componentType'] == 5125 else '<f4', a['count'] * width,
                             view['byteOffset']).reshape(-1, width)
    out = {}
    for mesh in doc['meshes']:
        assert len(mesh['primitives']) == 1
        p = mesh['primitives'][0]
        out[mesh['name']] = (*(array(p['attributes'][k]) for k in ('POSITION', 'NORMAL', 'TEXCOORD_0')),
                             array(p['indices']).reshape(-1, 3))
    return out


drawn, hulls = (read(MOD / 'assets' / 'Meshes' / f) for f in ('Home2.glb', 'Home2_Collision.glb'))
expect(not any(n.startswith('_Col') for n in drawn) and all(n.startswith('_Col') for n in hulls), 'collision meshes are in the file the game reads them from')
meshes = {**drawn, **hulls}
visual = {n: m for n, m in meshes.items() if not n.endswith('_VM') and not n.startswith('_ColMesh')}
expect(set(meshes) == {'Home2_Shell', 'Home2_Floor', 'Home2_Farm', 'Home2_SpokeEnd', 'Home2_OpenRing', 'Home2_Shell_VM', 'Home2_SpokeEnd_VM',
                       'Home2_OpenRing_VM', *FREE}, f'mesh names: {sorted(meshes)}')
expect(not (MOD / 'assets' / 'Textures' / 'Floor_Emissive.png').exists(), 'nothing painted on the floor glows')
for name, (p, n, uv, tri) in meshes.items():
    x, r = p[:, 0], np.hypot(p[:, 1], p[:, 2])
    a, b, c = (p[tri[:, i]].astype(float) for i in range(3))
    face = np.cross(b - a, c - a)
    area = np.linalg.norm(face, axis=1) / 2
    agree = np.einsum('ij,ij->i', face, n[tri].mean(1)) > 0
    inside = np.zeros(len(tri), bool)                   # every triangle inside ONE rectangle, by corners
    for x0, x1, r0, r1 in RECTANGLES:
        corner = (x >= x0 - EPS) & (x <= x1 + EPS) & (r >= r0 - EPS) & (r <= r1 + EPS)
        inside |= corner[tri].all(1)
    print(f'{name}: {len(tri)} triangles, {len(p)} vertices, x {x.min():.2f}..{x.max():.2f}, radius {r.min():.2f}..{r.max():.3f}')
    expect(agree.all() and area.min() > 1e-6, f'{name}: winding follows the normals ({(~agree).sum()} wrong), '
                                              f'smallest triangle {area.min():.2e} m2')
    if name in FREE:
        continue
    # The spoke foot and hub root overlap two rectangles by design; test those by their corners.
    alone = np.zeros(len(p), bool)
    for x0, x1, r0, r1 in RECTANGLES:
        alone |= (x >= x0 - EPS) & (x <= x1 + EPS) & (r >= r0 - EPS) & (r <= r1 + EPS)
    expect(alone.all(), f'{name}: {(~alone).sum()} vertices outside the contract rectangles')
    if not inside.all():
        print('     note:', (~inside).sum(), 'triangles span two rectangles')

# The floor is two meshes, one for each of its texture sheets.
(p, n, _, tri), (q, m, _, more) = visual['Home2_Floor'], visual['Home2_Farm']
p, n, tri = np.concatenate([p, q]), np.concatenate([n, m]), np.concatenate([tri, more + len(p)])
expect(len(tri) == 47664, f'the floor has {len(tri)} triangles: paint does not add any')
phase, size = math.radians(D['floorFacetPhaseDeg']), math.tau / D['floorFacets']
mid = p[tri].astype(float).mean(1)
facet = np.round((np.arctan2(mid[:, 2], mid[:, 1]) - phase) / size)
out = np.stack([np.zeros(len(facet)), np.cos(phase + facet * size), np.sin(phase + facet * size)], 1)
distance = np.einsum('ijk,ik->ij', p[tri].astype(float), out)
expect(np.abs(distance - FLOOR).max() < 1e-4, f'floor facets at {distance.min():.6f}..{distance.max():.6f} m')
expect((np.einsum('ijk,ik->ij', n[tri], out) < -.9999).all(), 'floor normals point at the axis along each facet')
expect(len(np.unique(facet % D['floorFacets'])) == D['floorFacets'], 'all facets present')



# ---- lights: what is painted is where the dimensions file says ----

def painted(name, sheet, band, pitch, across):
    """Places in the part where the texture of this mesh shows the middle of a light: every `pitch` metres along the band (the
    first half a pitch in), `across` metres down it."""
    p, _, uv, tri = visual[name]
    tile = sheets.SHEETS[sheet][0]
    first, last, high = sheets.rows(sheet)[band]
    row = (first + (last - first) * across / high) / sheets.SIZE
    t, w = uv[tri].astype(float), p[tri].astype(float)
    inside = ((t[..., 1] > (first - .5) / sheets.SIZE) & (t[..., 1] < (last + .5) / sheets.SIZE)).all(1)
    out = []
    for (a, b, c), corners in zip(t[inside], w[inside]):
        lo, hi = min(a[0], b[0], c[0]) * tile, max(a[0], b[0], c[0]) * tile
        base = np.array([b - a, c - a]).T
        if abs(np.linalg.det(base)) < 1e-12:
            continue
        for i in range(math.ceil((lo - pitch / 2) / pitch - 1e-6), math.floor((hi - pitch / 2) / pitch + 1e-6) + 1):
            s, r = np.linalg.solve(base, np.array([(i + .5) * pitch / tile, row]) - a)
            if s > -1e-4 and r > -1e-4 and s + r < 1 + 1e-4:
                out.append(corners[0] + s * (corners[1] - corners[0]) + r * (corners[2] - corners[0]))
    out = np.array(out)
    _, keep = np.unique(np.round(out / .02).astype(int), axis=0, return_index=True)      # a light on an edge is found from both sides
    return out[keep]


def on_floor(x, deg):
    a, facet = math.radians(deg), math.tau / D['floorFacets']
    r = FLOOR / math.cos(math.remainder(a - math.radians(D['floorFacetPhaseDeg']), facet))
    return (x, r * math.cos(a), r * math.sin(a))


def steps(first, last, spacing):
    return [first + i * spacing for i in range(int(math.floor((last - first) / spacing + 1e-6)) + 1)]


def nearest(a, b):
    """For each point of a, the distance to the nearest of b."""
    return np.array([np.linalg.norm(b - point, axis=1).min() for point in a])


lights = D['roadLights']
wanted = []
for row in lights['rows']:
    if row['along'] == 'axis':
        wanted += [on_floor(x, a) for a in row['anglesDeg'] for x in steps(row['firstM'], row['lastM'], row['spacingM'])]
    else:
        wanted += [on_floor(x, a) for x in row['xsM'] for span in row['spansDeg'] for a in steps(*span, row['spacingDeg'])]
wanted = np.array(wanted)
found = painted('Home2_Floor', 'Floor', 'road', lights['rows'][0]['spacingM'], 0.)
miss = nearest(wanted, found)
expect(miss.max() < .005, f'{len(wanted)} road lights of the dimensions file are painted on the floor, at most {miss.max() * 1000:.1f} mm off')
extra = found[nearest(found, wanted) > .005]
tubes = [math.radians(rod['angleDeg']) for rod in D['counterweights']['rods'] if rod['along'] == 'axis']
cover = D['counterweights']['cover']
hidden = [any(abs(math.remainder(math.atan2(z, y) - t, math.tau)) * FLOOR + lights['sizeM'] / 2 < cover['footHalfWidthM'] for t in tubes)
          and cover['minX'] < x < cover['maxX'] for x, y, z in extra]
expect(all(hidden), f'{len(extra)} more are painted, all of them under the ramp of a tube ({len(extra) - sum(hidden)} are not)')
gap = max(np.sort(np.linalg.norm(found - point, axis=1))[1] for point in found[::7])
expect(gap <= 4.01, f'from one road light to the next is at most {gap:.2f} m')
p, n, _, tri = visual['Home2_RoadLightLit']
expect(len(tri) == 2 and np.allclose(p[:, 0].max(), lights['sizeM'] / 2) and np.allclose(p[:, 1], -lights['liftM']) and np.allclose(np.abs(p[:, 2]), lights['sizeM'] / 2)
       and (n[:, 1] < -.999).all(), 'the lit road light is one square of its size, liftM above its origin, facing the axis')

lamps = D['tubeLights']
found = painted('Home2_Tubes', 'Structure', 'lamps', sheets.SHEETS['Structure'][0] / sheets.TUBE_LAMPS_PER_TILE, lamps['insetM'])
wanted, side = [], cover['roofHalfWidthM'] + lamps['insetM']
for rod in D['counterweights']['rods']:
    if rod['along'] == 'axis':
        a, r = math.radians(rod['angleDeg']), FLOOR - cover['roofHeightM']
        wanted += [(x, r * math.cos(a) - side * math.sin(a), r * math.sin(a) + side * math.cos(a)) for x in steps(lamps['firstM'], lamps['lastM'], lamps['spacingM'])]
miss = nearest(np.array(wanted), found)
expect(miss.max() < .08, f'{len(wanted)} tube lamps of the dimensions file are painted on the ramps, at most {miss.max() * 1000:.0f} mm off')
off = np.abs((found[:, 0] - lamps['firstM']) / lamps['spacingM'] - np.round((found[:, 0] - lamps['firstM']) / lamps['spacingM'])).max() * lamps['spacingM']
expect(off < .002, f'{len(found)} lamps are painted in all, every one on the same spacing (the rest are at the tubes\' ends, where no weight goes)')
p, n, _, tri = visual['Home2_TubeLightLit']
rod = next(rod for rod in D['counterweights']['rods'] if rod['along'] == 'axis')
middle = p.astype(float).mean(0) + (0, rod['radiusM'], 0)
expect(len(tri) == 2 and np.linalg.norm(middle - (0, FLOOR - cover['roofHeightM'], side)) < .08,
       'the lit tube lamp is one quad over a painted lens when its origin is on the rod\'s line')

p, *_ = visual['Home2_OpenRing']
expect(p[:, 0].max() == HALF and p[:, 0].min() > 0, 'open ring is at game +X')
p, *_ = visual['Home2_SpokeEnd']
expect(p[:, 0].min() == -HALF and p[:, 0].max() < 0, 'spokes and hub are at game -X')

# With back faces culled a hole shows as a ray whose first hit is a back face. Fly rays through the free space.
points, triangles = [], []
for name, (p, _, _, tri) in visual.items():
    if name in MOVING:
        continue
    triangles += (tri + len(points)).tolist()
    points += [Vector(q) for q in p.tolist()]
tree = BVHTree.FromPolygons(points, triangles)


def in_column(p):
    """Whether a ray would start inside a column, its walls or the neck between two."""
    half = D['counterweights']['columnWidthM'] / 2 + 1
    if p.x < D['portInnerMountX'] and math.hypot(p.y, p.z) < 6:
        return True
    for rod in D['counterweights']['rods']:
        a = math.radians(rod['angleDeg'])
        along, aside = p.y * math.cos(a) + p.z * math.sin(a), p.z * math.cos(a) - p.y * math.sin(a)
        if rod['along'] == 'radius' and abs(p.x - rod['x']) < half and abs(aside) < half and along > rod['minM'] - 20:
            return True
    return False


rng, bad, hits = random.Random(1), {}, 0
for i in range(60000):
    direction = Vector([rng.gauss(0, 1) for _ in range(3)]).normalized()
    if i % 2:
        a, r = rng.uniform(0, math.tau), rng.uniform(0, FLOOR - 4)
        origin = Vector((rng.uniform(D['spokeSlabMaxX'] + 2, HALF - 4), r * math.cos(a), r * math.sin(a)))
        if in_column(origin):
            continue
    else:
        origin = Vector([rng.gauss(0, 1) for _ in range(3)]).normalized() * 600
        direction = (Vector([rng.uniform(-220, 220) for _ in range(3)]) - origin).normalized()
    hit, normal, index, _ = tree.ray_cast(origin, direction)
    if hit is None:
        continue
    hits += 1
    if normal.dot(direction) > 0:
        bad.setdefault((round(hit.x), round(math.hypot(hit.y, hit.z))), []).append(index)
# One ray in ten thousand may slip through a hairline between quads of different length.
expect(sum(map(len, bad.values())) <= hits / 10000, f'{hits} rays hit front faces first; back faces at (x, radius): {list(bad)[:12]} ({sum(map(len, bad.values()))})')
print('TOTAL', sum(len(m[3]) for m in visual.values()), 'visual triangles')
if problems:
    raise SystemExit('CHECK FAILED: ' + '; '.join(problems))
print('CHECK PASSED')
