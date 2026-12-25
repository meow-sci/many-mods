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
              (-IN_X, IN_X, 0, D['spotlights']['lampRadiusM']), *((x - 1.3, x + 1.3, 0, FLOOR) for x in CABLES),
              (HALF, HALF + D['endBeams']['reachM'], FLOOR, OUTER)]                     # the end beams and their floodlights
CABINS = tuple(f'Home2_Cabin{i}' for i in range(1, 2 * D['spokeCount'] + 1))
MOVING = ('Home2_Turntable', 'Home2_Sled', *CABINS, 'Home2_Ladder', 'Home2_Head', 'Home2_Strip', 'Home2_WeightEnd',
          'Home2_WeightWall', 'Home2_LampEnd', 'Home2_RoadLightLit', 'Home2_TubeLightLit')      # round their own origin
FIXED = ('Home2_Shell', 'Home2_Floor', 'Home2_Farm', 'Home2_EndA', 'Home2_EndB', 'Home2_Spine', 'Home2_Tubes')
SAFETY = tuple(f'Home2_SafetyLights{i:02d}' for i in range(D['safetySlices']))
LIT = ('Home2_EndLamps', *SAFETY)                                                       # lit lenses, in place in the drum's frame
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
expect(set(meshes) == {*FIXED, *MOVING, *LIT, *(f'{n}_VM' for n in FIXED if n not in ('Home2_Floor', 'Home2_Farm'))}, f'mesh names: {sorted(meshes)}')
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

# The safety lights: of each pair across a road one, on alternating sides along the road, as RoadLightMap in src/Math/FloorLights.cs.
lit = []
for row in lights['rows']:
    if row['along'] == 'axis':
        aside = math.degrees(math.atan(row['sideM'] / FLOOR))
        lit += [(x, a + (1 if k % 2 else -1) * aside) for a in row['anglesDeg'] for k, x in enumerate(steps(row['firstM'], row['lastM'], row['spacingM']))]
    else:
        lit += [(x + (1 if k % 2 else -1) * row['sideM'], a) for x in row['xsM'] for span in row['spansDeg'] for k, a in enumerate(steps(*span, row['spacingDeg']))]
expect(2 * len(lit) == len(wanted), f'{len(lit)} safety lights are wanted: half of the {len(wanted)} road lights')
places = {i: [] for i in range(len(SAFETY))}
for x, deg in lit:
    spot, a = np.array(on_floor(x, deg)), math.radians(deg)
    places[int(deg % 360 // (360 / len(SAFETY)))].append(spot - lights['liftM'] * np.array([0, math.cos(a), math.sin(a)]))
count, worst, shape = 0, 0., True
for i, name in enumerate(SAFETY):
    p, n, _, tri = visual[name]
    quads = p.astype(float).reshape(-1, 4, 3)
    middle = quads.mean(1)
    want = np.array(places[i])
    count += len(middle)
    angle = np.arctan2(middle[:, 2], middle[:, 1])
    inwards = np.stack([np.zeros(len(angle)), -np.cos(angle), -np.sin(angle)], 1)
    shape &= len(tri) == 2 * len(middle) == 2 * len(want) and np.abs(np.linalg.norm(quads - middle[:, None], axis=2) - lights['sizeM'] / math.sqrt(2)).max() < 1e-3 \
        and (np.einsum('ijk,ik->ij', n.reshape(-1, 4, 3), inwards) > .99999).all() and np.abs(np.einsum('ijk,ik->ij', quads - middle[:, None], inwards)).max() < 1e-3
    worst = max(worst, nearest(middle, want).max(), nearest(want, middle).max())
expect(count == len(lit) and worst < .005, f'{count} safety lights in {len(SAFETY)} slices, each in its own slice on a wanted light, liftM above the floor, at most {worst * 1000:.2f} mm off')
expect(shape, 'every safety light is a square of the road lights\' size, square to the radius through its middle, facing the axis')

# The end beams' floodlights: a lens beside each beam's head at both ends, turned to the middle of the hub's outer face.
beams = D['endBeams']
p, n, _, tri = visual['Home2_EndLamps']
quads = p.astype(float).reshape(-1, 4, 3)
middle, normal = quads.mean(1), n.astype(float).reshape(-1, 4, 3).mean(1)
want = []
for sign in (-1, 1):
    for k in range(D['spokeCount']):
        a = math.radians(D['spokePhaseDeg'] + k * 360 / D['spokeCount'])
        want += [(sign * (HALF + beams['lampOutM']), beams['radiusM'] * math.cos(a) - side * beams['lampAsideM'] * math.sin(a),
                  beams['radiusM'] * math.sin(a) + side * beams['lampAsideM'] * math.cos(a)) for side in (-1, 1)]
want = np.array(want)
aim = np.stack([np.sign(middle[:, 0]) * OUT_X, np.zeros(len(middle)), np.zeros(len(middle))], 1) - middle
off = np.degrees(np.arccos(np.clip(np.einsum('ij,ij->i', normal, aim) / np.linalg.norm(aim, axis=1) / np.linalg.norm(normal, axis=1), -1, 1)))
expect(len(tri) == 2 * len(want) == 32 and nearest(want, middle).max() < .005 and off.max() < 1.,
       f'{len(middle)} lit lenses of the end beams on the places of the dimensions file ({nearest(want, middle).max() * 1000:.2f} mm off), '
       f'facing the middle of the hub\'s outer face within {off.max():.3f} degrees')
size = np.linalg.norm(quads - middle[:, None], axis=2) * math.sqrt(2)
expect(1.0 < size.min() and size.max() < 1.4, f'each lens is a square of {size.min():.2f} m')
for name, sign in (('Home2_EndA', -1), ('Home2_EndB', 1)):
    p, *_ = visual[name]
    far = p[p[:, 0] * sign > HALF + 1e-3].astype(float)
    r, a = np.hypot(far[:, 1], far[:, 2]), np.degrees(np.arctan2(far[:, 2], far[:, 1]))
    turn = (a - D['spokePhaseDeg']) % (360 / D['spokeCount'])
    aside = np.minimum(turn, 360 / D['spokeCount'] - turn) * math.pi / 180 * beams['radiusM']
    housing = aside > beams['sizeM'] / 2 + .01
    expect(abs(np.abs(far[:, 0]).max() - HALF - beams['reachM']) < 1e-3 and aside[~housing].size and np.abs(r[~housing] - beams['radiusM']).max() < beams['sizeM'] / 2 + .01
           and aside.max() < beams['lampAsideM'] + 1., f'{name}: a beam at each spoke\'s angle, reachM out of the end, inside its collider apart from the lamps')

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
    expect(abs((p[:, 0] * sign).max() - HALF - beams['reachM']) < 1e-3 and (p[:, 0] * sign).min() > 0, f'{name} is at game {"+" if sign > 0 else "-"}X')
p, *_ = visual['Home2_Farm']
expect(abs(p[:, 0].min() + p[:, 0].max()) < 1e-3 and np.abs(visual['Home2_Floor'][0][:, 0]).max() == HALF, 'the farmland ends as far from both ends; the floor reaches both')

# Each moving piece round its own origin, in the axes the mod's code expects.
elev, strip = D['elevators'], visual['Home2_Strip'][0]
deep, high, wide = elev['depthM'], elev['heightM'], (elev['farM'] - elev['nearM']) / 2
first, last, _ = sheets.rows('Structure')['digits']
tile = sheets.SHEETS['Structure'][0]
for number, name in enumerate(CABINS, 1):
    p, n, uv, tri = visual[name]
    spoke = -1 if number % 2 else 1
    low, top = p.min(0), p.max(0)
    expect(np.allclose(low, [-deep, 0, -wide], atol=.02) and np.allclose(top, [0, high, wide], atol=.02) and len(tri) <= 60,
           f'{name}: {deep} m out of the end (-X), {high} m to the axis (+Y), {2 * wide} m wide, inside the box of the dimensions, {len(tri)} triangles')
    corners = p[tri].astype(float)
    flat = np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0])
    area = np.linalg.norm(flat, axis=1) / 2
    wall = (np.abs(corners[..., 2] * spoke - wide).max(1) < .031) & (np.abs(flat[:, 2]) > .99 * 2 * area)
    inner = np.abs(corners[wall][..., 2] * spoke - wide).max()
    opening = (np.abs(corners[..., 2] * spoke + wide).max(1) < .002)
    closed = all(area[(np.abs(flat[:, axis]) > .99 * 2 * area) & (np.abs(corners[..., axis] - at).max(1) < .07)].sum() > 2 * .9 * size
                 for axis, at, size in ((0, 0, high * 2 * wide), (0, -deep, high * 2 * wide), (1, 0, deep * 2 * wide), (1, high, deep * 2 * wide)))
    expect(abs(area[wall].sum() - 2 * deep * high) < .01 and inner <= .0301 and closed and area[opening].sum() < 2 * (deep + high) * .07,
           f'{name}: a solid wall at Z = {spoke * wide:+.0f} with its inner face {inner * 1000:.0f} mm from that plane, floor, ceiling and both walls across the axis '
           f'solid with two faces each, the side at Z = {-spoke * wide:+.0f} open')
    # The number plates: which digit, upright for a kitten on the cabin's floor, not mirrored.
    t = uv[tri].astype(float)
    plate = ((t[..., 1] > (first - .5) / sheets.SIZE) & (t[..., 1] < (last + .5) / sheets.SIZE)).all(1)
    ok, faces = True, set()
    for c, w, facing in zip(corners[plate], t[plate], n[tri[plate]].astype(float).mean(1)):
        slope = np.array([c[1] - c[0], c[2] - c[0]]).T @ np.linalg.inv(np.array([w[1] - w[0], w[2] - w[0]]).T)       # metres for one U, for one V
        down, right = slope[:, 0] / np.linalg.norm(slope[:, 0]), slope[:, 1] / np.linalg.norm(slope[:, 1])
        up = (1, 0, 0) if facing[1] > .9 else (0, 1, 0)                 # on the roof a digit's top is towards the drum's middle
        ok &= np.cross(right, -down) @ facing > .999 and -down @ np.array(up) > .999 and int(w[:, 0].mean() * tile // 2) + 1 == number
        ok &= abs(np.linalg.norm(slope[:, 0]) / tile / (np.linalg.norm(slope[:, 1]) * (last - first) / sheets.SIZE) - 1) < .03      # 2 m by 1 m of the band, not stretched
        faces.add((tuple(np.round(facing).astype(int)), bool((np.abs(c[:, 0]) > .03).all() and (np.abs(c[:, 0] + deep) > .03).all() and facing[1] < .9)))
    expect(ok and faces == {((1, 0, 0), False), ((-1, 0, 0), False), ((0, 1, 0), False), ((1, 0, 0), True), ((-1, 0, 0), True)},
           f'{name}: the digit {number} on both walls across the axis outside and inside and on the roof, upright, not mirrored')

# End A's hub against its colliders (docking_hub in tools/gen_drum.py): looking along the axis from outside, the first face is the round
# deck or a spoke at spokeOuterX, a ramp, or the sunk deck at the cabins' innerX.
p, _, _, tri = visual['Home2_EndA']
hub = BVHTree.FromPolygons([Vector(q) for q in p.tolist()], tri.tolist())
rng, worst, count, quarter = random.Random(4), 0., 0, math.tau / D['spokeCount']
table, half = D['turntableRadiusM'], D['spokeWidthM'] / 2
for _ in range(6000):
    r, a = rng.uniform(table + .1, D['hubRadiusM'] - .3), rng.uniform(0, math.tau)
    turn = math.remainder(a - math.radians(D['spokePhaseDeg']), quarter)
    along, aside = r * math.cos(turn), abs(r * math.sin(turn))
    diagonal = abs(turn) - quarter / 2
    up, off = r * math.cos(diagonal), abs(r * math.sin(diagonal))
    if abs(aside - half) < .3 or abs(r - elev['deckRadiusM']) < .2 or abs(off - elev['rampWidthM'] / 2) < .2 or abs(up - elev['rampFootM']) < .2:
        continue                                                        # on an edge
    if aside < half:
        if aside > half - 1.7 and along > elev['deckRadiusM'] or abs(aside - 2) < .25:
            continue                                                    # the beam's rounded corner, a rail
        want = OUT_X
    elif r < elev['deckRadiusM']:
        want = OUT_X
    elif off < elev['rampWidthM'] / 2 and up < elev['rampFootM']:
        want = OUT_X - (up - elev['deckRadiusM']) / (elev['rampFootM'] - elev['deckRadiusM']) * (OUT_X - elev['innerX'])
    elif abs(aside - (elev['nearM'] + elev['farM']) / 2) < .4 or abs(along - (elev['topRadiusM'] - high - 1.5)) < .25 and aside < elev['farM']:
        continue                                                        # a guide cable, the arm that holds it above the cabin
    else:
        want = elev['innerX']
    hit, *_ = hub.ray_cast(Vector((-HALF - 50, r * math.cos(a), r * math.sin(a))), Vector((1, 0, 0)))
    worst, count = max(worst, abs(-hit.x - want) if hit else 99.), count + 1
expect(worst < .05, f"end A's hub is its colliders: round deck, spokes, ramps and sunk deck within {worst * 1000:.0f} mm at {count} places")
# Nothing fixed stands where a cabin runs: nearM to farM from a spoke's line, its depth from innerX, from above its place at the hub to the floor.
p, *_ = visual['Home2_EndA']
x, r, a = -p[:, 0].astype(float), np.hypot(p[:, 1], p[:, 2]).astype(float), np.arctan2(p[:, 2], p[:, 1]).astype(float)
turn = np.remainder(a - math.radians(D['spokePhaseDeg']) + quarter / 2, quarter) - quarter / 2
along, aside = r * np.cos(turn), np.abs(r * np.sin(turn))
inside = (aside > elev['nearM'] + .02) & (aside < elev['farM'] - .02) & (x > elev['innerX'] + .02) & (x < elev['innerX'] + deep - .02) \
    & (along > elev['topRadiusM'] - high) & (along < FLOOR - .5)
expect(not inside.any(), f"{inside.sum()} vertices of end A in the cabins' way")

p, *_ = visual['Home2_Ladder']
expect(np.allclose([p[:, 0].min(), p[:, 0].max(), p[:, 1].min(), p[:, 1].max(), p[:, 2].min()], [-.225, .225, 0, 3, 0], atol=1e-3) and p[:, 2].max() < .2
       and len(visual['Home2_Ladder'][3]) <= 150, 'the ladder: 0.45 m wide along X, 3 m up Y, off a wall at Z = 0, at most 150 triangles')
sun, spots = D['sunStrip'], D['spotlights']
turn = np.degrees(np.arctan2(strip[:, 2], strip[:, 1]))
expect(np.allclose(np.abs(turn), sun['sliceDeg'] / 2, atol=1e-3) and np.allclose(np.hypot(strip[:, 1], strip[:, 2]), sun['radiusM'], atol=1e-3)
       and (visual['Home2_Strip'][1][:, 1] > .9999).all() and sun['slices'] * sun['sliceDeg'] == 360,
       f'a slice of the light bar: {sun["sliceDeg"]} degrees about +Y at its radius, flat quads facing +Y')
pieces = np.unique(np.round(strip[:, 0], 3))
between = round((spots['lastM'] - spots['firstM']) / spots['spacingM'])
clear = all(abs(x - (spots['firstM'] + round((x - spots['firstM']) / spots['spacingM']) * spots['spacingM'])) >= 2 - 1e-3 for x in pieces)
expect(len(visual['Home2_Strip'][3]) == 2 * (2 * between + 2) and len(pieces) == 2 * (2 * between + 2) and clear and abs(pieces.min() + pieces.max()) < 1e-3
       and pieces.max() < IN_X, f'it reaches over the whole spine in {len(pieces) // 2} pieces from x = {pieces.min():.0f} to {pieces.max():.0f}, clear of every station')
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
    if name in MOVING or name in LIT:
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
drawn = {'Home2_Sled': 5, 'Home2_Ladder': 24, 'Home2_Head': 2 * (round((D['spotlights']['lastM'] - D['spotlights']['firstM']) / D['spotlights']['spacingM']) + 1),
         'Home2_Strip': D['sunStrip']['slices'], 'Home2_WeightEnd': len(CABLES) * D['spokeCount'], 'Home2_LampEnd': len(CABLES) * D['spokeCount'],
         'Home2_WeightWall': len(tubes), 'Home2_RoadLightLit': D['litRoadLights'], 'Home2_TubeLightLit': 5 * len(tubes)}
total = sum(len(m[3]) * drawn.get(n, 1) for n, m in visual.items())
print('TOTAL', total, 'triangles with everything drawn: five sleds, eight cabins and their ladders, every head, slice of the light bar, weight, safety light and lit light')
expect(total <= 220000, 'the whole drum is at most 220,000 triangles')
if problems:
    raise SystemExit('CHECK FAILED: ' + '; '.join(problems))
print('CHECK PASSED')
