"""Check the exported assets/Meshes/Home2.glb against assets/home2-dims.json, in game axes (+X spin axis, end A at -X).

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
LIP, IN_X, OUT_X = HALF - D['lipThicknessM'], D['spokeInnerX'], D['spokeOuterX']
CABLES = sorted({abs(rod['x']) for rod in D['counterweights']['rods'] if rod['along'] == 'radius'})
# Where the fixed meshes may be, as (x from, x to, radius from, radius to), for both ends: the shell with what is painted a hair over
# its floor, the lips, a hub with its spokes and what stands on their outer faces, the spine with its stations, the cables.
RECTANGLES = [(-HALF, HALF, FLOOR - .05, OUTER), (LIP, HALF, FLOOR - D['lipHeightM'], FLOOR), (IN_X - .2, OUT_X + .45, 0, FLOOR + .4),
              (-IN_X, IN_X, 0, D['spotlights']['lampRadiusM']), *((x - 1.3, x + 1.3, 0, FLOOR) for x in CABLES)]
MOVING = ('Home2_Turntable', 'Home2_Sled', 'Home2_CabinA', 'Home2_CabinB', 'Home2_Ladder', 'Home2_Head', 'Home2_Strip', 'Home2_WeightEnd',
          'Home2_WeightWall', 'Home2_LampEnd', 'Home2_RoadLightLit', 'Home2_TubeLightLit')      # round their own origin
FIXED = ('Home2_Shell', 'Home2_Floor', 'Home2_Farm', 'Home2_EndA', 'Home2_EndB', 'Home2_Spine', 'Home2_Tubes')
FREE = (*MOVING, 'Home2_Tubes', 'Home2_Tubes_VM')                                       # not bodies of revolution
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


meshes = read(MOD / 'assets' / 'Meshes' / 'Home2.glb')
visual = {n: m for n, m in meshes.items() if not n.endswith('_VM')}
expect(set(meshes) == {*FIXED, *MOVING, *(f'{n}_VM' for n in FIXED if n not in ('Home2_Floor', 'Home2_Farm'))}, f'mesh names: {sorted(meshes)}')
expect(not (MOD / 'assets' / 'Meshes' / 'Home2_Collision.glb').exists(), 'no collision mesh: every collider is a box or a cylinder')
expect(not (MOD / 'assets' / 'Textures' / 'Floor_Emissive.png').exists(), 'nothing painted on the floor glows')
for name, (p, n, uv, tri) in meshes.items():
    x, r = p[:, 0], np.hypot(p[:, 1], p[:, 2])
    a, b, c = (p[tri[:, i]].astype(float) for i in range(3))
    face = np.cross(b - a, c - a)
    area = np.linalg.norm(face, axis=1) / 2
    agree = np.einsum('ij,ij->i', face, n[tri].mean(1)) > 0
    print(f'{name}: {len(tri)} triangles, {len(p)} vertices, x {x.min():.2f}..{x.max():.2f}, radius {r.min():.2f}..{r.max():.3f}')
    expect(agree.all() and area.min() > 1e-6, f'{name}: winding follows the normals ({(~agree).sum()} wrong), '
                                              f'smallest triangle {area.min():.2e} m2')
    if name in FREE:
        continue
    alone = np.zeros(len(p), bool)
    for x0, x1, r0, r1 in RECTANGLES:
        alone |= (np.abs(x) >= x0 - EPS) & (np.abs(x) <= x1 + EPS) & (r >= r0 - EPS) & (r <= r1 + EPS)
    expect(alone.all(), f'{name}: {(~alone).sum()} vertices outside the places of the fixed meshes')

# The floor is two meshes, one for each of its texture sheets.
(p, n, _, tri), (q, m, _, more) = visual['Home2_Floor'], visual['Home2_Farm']
p, n, tri = np.concatenate([p, q]), np.concatenate([n, m]), np.concatenate([tri, more + len(p)])
expect(len(tri) == 48224, f'the floor has {len(tri)} triangles: one quad for every half facet and cell, paint does not add any')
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
        wanted += [on_floor(x, a + s * math.degrees(math.atan(row['sideM'] / FLOOR))) for s in (-1, 1) for a in row['anglesDeg'] for x in steps(row['firstM'], row['lastM'], row['spacingM'])]
    else:
        wanted += [on_floor(x + s * row['sideM'], a) for s in (-1, 1) for x in row['xsM'] for span in row['spansDeg'] for a in steps(*span, row['spacingDeg'])]
wanted = np.array(wanted)
found = painted('Home2_Floor', 'Floor', 'road', lights['rows'][0]['spacingM'], lights['rows'][0]['sideM'])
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

for name, sign in (('Home2_EndA', -1), ('Home2_EndB', 1)):
    p, *_ = visual[name]
    expect((p[:, 0] * sign).max() == HALF and (p[:, 0] * sign).min() > 0, f'{name} is at game {"+" if sign > 0 else "-"}X')
p, *_ = visual['Home2_Farm']
expect(abs(p[:, 0].min() + p[:, 0].max()) < 1e-3 and np.abs(visual['Home2_Floor'][0][:, 0]).max() == HALF, 'the farmland ends as far from both ends; the floor reaches both')

# Each moving piece round its own origin, in the axes the mod's code expects.
elev, strip = D['elevators'], visual['Home2_Strip'][0]
for name, spoke in (('Home2_CabinA', -1), ('Home2_CabinB', 1)):
    p, *_ = visual[name]
    wide = (elev['farM'] - elev['nearM']) / 2
    expect(abs(p[:, 0].min() + elev['depthM']) < .01 and p[:, 0].max() < .3 and p[:, 1].min() > -.3 and abs(p[:, 1].max() - elev['heightM']) < .01
           and np.allclose([p[:, 2].min(), p[:, 2].max()], [-wide, wide], atol=.01), f'{name}: {elev["depthM"]} m out of the end (-X), {elev["heightM"]} m to the axis (+Y), {2 * wide} m wide')
    wall = p[(p[:, 0] < -1) & (p[:, 1] > 2)]                     # high and far out there is only the wall and the rails' ends
    expect((wall[:, 2] * spoke).max() == wide and (wall[:, 2] * spoke > wide - .15).sum() >= 4, f'{name}: its wall is at Z = {spoke * wide:+.0f}')
p, *_ = visual['Home2_Ladder']
expect(np.allclose([p[:, 0].min(), p[:, 0].max(), p[:, 1].min(), p[:, 1].max(), p[:, 2].min()], [-.225, .225, 0, 3, 0], atol=1e-3) and p[:, 2].max() < .2
       and len(visual['Home2_Ladder'][3]) <= 150, 'the ladder: 0.45 m wide along X, 3 m up Y, off a wall at Z = 0, at most 150 triangles')
expect(abs(strip[:, 0].min() + 11) < 1e-3 and abs(strip[:, 0].max() - 11) < 1e-3 and strip[:, 1].min() > -1e-3 and len(visual['Home2_Strip'][3]) < 48,
       'a piece of the light bar: 22 m, its lit side about +Y, a few dozen triangles')
p, n, uv, tri = visual['Home2_Head']
first, last, _ = sheets.rows('Structure')['lens']
lens = ((uv[tri][..., 1] > first / sheets.SIZE) & (uv[tri][..., 1] < last / sheets.SIZE)).all(1)
expect(lens.any() and (n[tri[lens]][..., 0] > .999).all(), 'the searchlight head shines along +X')
p, *_ = visual['Home2_WeightEnd']
size = next(rod['sizeM'] for rod in D['counterweights']['rods'] if rod['along'] == 'radius')
expect(np.abs(p[:, 1]).max() <= size[1] / 2 + .51 and np.hypot(p[:, 0], p[:, 2]).max() <= size[0] / 2 + 1e-3, 'the end weight: a drum along Y')
p, *_ = visual['Home2_Sled']
expect(np.allclose(np.abs(p).max(0), [.3, 5, 3]), 'the sled: 0.6 m thick along X, 10 m along Y, 6 m along Z')
p, *_ = visual['Home2_Turntable']
expect(p[:, 0].min() > -.05 and np.hypot(p[:, 1], p[:, 2]).max() < D['turntableRadiusM'], 'the turntable fits its well, its deck at X = 0')

# With back faces culled a hole shows as a ray whose first hit is a back face. Fly rays through the free space.
points, triangles = [], []
for name, (p, _, _, tri) in visual.items():
    if name in MOVING:
        continue
    triangles += (tri + len(points)).tolist()
    points += [Vector(q) for q in p.tolist()]
tree = BVHTree.FromPolygons(points, triangles)


def in_solid(p):
    """Whether a ray would start inside the spine, a station, a head's post or a cable."""
    return math.hypot(p.y, p.z) < D['spotlights']['lampRadiusM'] + .5 or min(abs(abs(p.x) - x) for x in CABLES) < 1.5


rng, bad, hits = random.Random(1), {}, 0
for i in range(60000):
    direction = Vector([rng.gauss(0, 1) for _ in range(3)]).normalized()
    if i % 2:
        a, r = rng.uniform(0, math.tau), rng.uniform(0, FLOOR - 4)
        origin = Vector((rng.uniform(-IN_X + 2, IN_X - 2), r * math.cos(a), r * math.sin(a)))
        if in_solid(origin):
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
drawn = {'Home2_Sled': 5, 'Home2_CabinA': 4, 'Home2_CabinB': 4, 'Home2_Ladder': 24, 'Home2_Head': 2 * (round((D['spotlights']['lastM'] - D['spotlights']['firstM']) / D['spotlights']['spacingM']) + 1),
         'Home2_Strip': D['sunStrip']['pieces'], 'Home2_WeightEnd': len(CABLES) * D['spokeCount'], 'Home2_LampEnd': len(CABLES) * D['spokeCount'],
         'Home2_WeightWall': len(tubes), 'Home2_RoadLightLit': D['litRoadLights'], 'Home2_TubeLightLit': 5 * len(tubes)}
total = sum(len(m[3]) * drawn.get(n, 1) for n, m in visual.items())
print('TOTAL', total, 'triangles with everything drawn: five sleds, eight cabins and their ladders, every head, piece of the light bar, weight and lit light')
expect(total <= 220000, 'the whole drum is at most 220,000 triangles')
if problems:
    raise SystemExit('CHECK FAILED: ' + '; '.join(problems))
print('CHECK PASSED')
