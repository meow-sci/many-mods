"""Check the exported assets/Meshes/Home2.glb against assets/home2-dims.json, in game axes (+X spin axis, end A at -X, end B at +X).
Both ends dock and end B is end A turned half a turn about the line of spoke 1: that is asserted vertex for vertex, so what is checked of
end A's hub, track, cabins' ways and stops holds for end B.

    blender --background --factory-startup --python-exit-code 1 --python art/check.py
"""
import json
import math
import random
import re
import struct
import sys
from pathlib import Path

import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

MOD = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(MOD / 'art'), str(MOD / 'tools')]
import gen_drum  # noqa: E402
import sheets  # noqa: E402

D = json.loads((MOD / 'assets' / 'home2-dims.json').read_text())
FLOOR, HALF, OUTER = D['floorRadiusM'], D['lengthM'] / 2, D['floorRadiusM'] + D['shellThicknessM']
LIP, IN_X, OUT_X = HALF - D['lipThicknessM'], D['spokeInnerX'], D['spokeOuterX']
CABLES = sorted({abs(rod['x']) for rod in D['counterweights']['rods'] if rod['along'] == 'radius'})
# Where the fixed meshes may be, as (x from, x to, radius from, radius to), for both ends: the shell with what is painted a hair over
# its floor, the lips, a hub with its spokes and what stands on their outer faces, the spine with its stations, the cables.
RECTANGLES = [(-HALF, HALF, FLOOR - .05, OUTER), (LIP, HALF, FLOOR - D['lipHeightM'], FLOOR), (IN_X - .2, OUT_X + .45, 0, FLOOR + .4),
              (-IN_X, IN_X, 0, D['spotlights']['lampRadiusM']), *((x - 1.3, x + 1.3, 0, FLOOR) for x in CABLES),
              (HALF, HALF + D['endBeams']['reachM'], FLOOR - D['endBeams']['shadeM'] - .5, OUTER),     # the end beams, their floodlights and the shades
              (HALF - 101, HALF - 19, OUTER - 1, OUTER + .2)]                                         # the ends' letters on the hull
CABINS = ('Home2_CabinOdd', 'Home2_CabinEven')
CABIN_LABELS = tuple(f'Home2_CabinLabel{i}{e}' for e in sheets.ENDS for i in range(1, 2 * D['spokeCount'] + 1))
SLED_LABELS = tuple(f'Home2_SledLabel{i}{e}' for e in sheets.ENDS for i in range(1, D['sleds']['perEnd'] + 1))
LETTERS = ('Home2_EndA_Letters', 'Home2_EndB_Letters')                                  # in place, on the Labels sheet
MOVING = ('Home2_Turntable', 'Home2_Sled', *CABINS, *CABIN_LABELS, *SLED_LABELS, 'Home2_Ladder', 'Home2_HubLadder', 'Home2_Head', 'Home2_Strip', 'Home2_WeightEnd',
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


TURN = np.array(gen_drum.turn_matrix(D))


def turned(points):
    """Points of one end at the other (gen_drum.turn)."""
    return np.asarray(points, float) @ TURN.T


def plates(name):
    """The plates of a mesh on the Labels sheet, one for each triangle: (corners, the name of the cell its UVs lie in, the direction of
    the glyphs' right and of their top in the mesh, the face's normal, metres wide and high of the whole cell as drawn)."""
    p, n, uv, tri = visual[name]
    out = []
    for c, w, facing in zip(p[tri].astype(float), uv[tri].astype(float) * sheets.LABEL_SIZE, n[tri].astype(float).mean(1)):
        cell = next((label for label, _ in sheets.label_names() if all(sheets.label_cell(label)[0] - .01 <= u <= sheets.label_cell(label)[0] + sheets.label_cell(label)[2] + .01
                                                                        and sheets.label_cell(label)[1] - .01 <= v <= sheets.label_cell(label)[1] + sheets.label_cell(label)[3] + .01
                                                                        for u, v in w)), None)
        slope = np.array([c[1] - c[0], c[2] - c[0]]).T @ np.linalg.inv(np.array([w[1] - w[0], w[2] - w[0]]).T)       # metres for one pixel along U, along V (down the image)
        inner = [s - 2 * sheets.GUTTER for s in sheets.label_cell(cell)[2:]] if cell else (0, 0)
        out.append((c, cell, slope[:, 0] / np.linalg.norm(slope[:, 0]), -slope[:, 1] / np.linalg.norm(slope[:, 1]), facing / np.linalg.norm(facing),
                    (np.linalg.norm(slope[:, 0]) * inner[0], np.linalg.norm(slope[:, 1]) * inner[1])))
    return out


def reads(plate, top):
    """Upright along `top` for who looks at the face, not mirrored."""
    _, _, right, up, facing, _ = plate
    return np.cross(up, facing) @ right > .999 and up @ np.asarray(top, float) > .999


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
expect(set(meshes) == {*FIXED, *LETTERS, *MOVING, *LIT, *(f'{n}_VM' for n in FIXED if n not in ('Home2_Floor', 'Home2_Farm'))}, f'mesh names: {sorted(meshes)}')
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

# The shades and their masks: from the middle of a lens only its spoke (from LIT_SPOKE_FROM inwards) and the hub's outer face are seen;
# beside them, and into the drum, the light is stopped within the shade.
lit_from, spoke_half, hub = 135., D['spokeWidthM'] / 2, D['hubRadiusM']
count, clear, hidden, tested = 0, 0, 0, [0, 0]
for name, sign in (('Home2_EndA', -1), ('Home2_EndB', 1)):
    p, _, _, tri = visual[name]
    end = BVHTree.FromPolygons([Vector(q) for q in p.tolist()], tri.tolist())
    for lens in middle:
        if lens[0] * sign < 0:
            continue
        count += 1
        eye, a = Vector(lens), math.radians(D['spokePhaseDeg']) + math.tau / D['spokeCount'] * round((math.atan2(lens[2], lens[1]) - math.radians(D['spokePhaseDeg'])) / (math.tau / D['spokeCount']))

        def far(r, t, x=sign * OUT_X):
            """How far the light gets towards the point at r along the lamp's spoke and t across it."""
            hit, _, _, reach = end.ray_cast(eye, (Vector((x, r * math.cos(a) - t * math.sin(a), r * math.sin(a) + t * math.cos(a))) - eye).normalized())
            return reach if hit else 1e9
        lit = [(r, t) for r in (lit_from - 5, 100, 60, 30) for t in (-spoke_half + .5, 0, spoke_half - .5)] + \
            [((hub - 2) * math.cos(math.tau * i / 16), (hub - 2) * math.sin(math.tau * i / 16)) for i in range(16)] + [(0, 0), (10, 10), (-12, 5)]
        dark = [(r, t) for r in (lit_from + 5, 100, 60, 30) for t in (-spoke_half - .5, spoke_half + .5)] + [(lit_from + 5, 0), (200, 0)] + \
            [((hub + 1) * math.cos(math.tau * i / 16), (hub + 1) * math.sin(math.tau * i / 16)) for i in range(2, 15)]
        clear += sum(far(r, t) > FLOOR - lit_from for r, t in lit)
        hidden += sum(far(r, t) < beams['shadeM'] + .5 for r, t in dark) + sum(far(r, 0, x) < beams['shadeM'] + .5 for x in (0, sign * 150, sign * 300) for r in (0, 100, 200))
        tested = [tested[0] + len(lit), tested[1] + len(dark) + 9]
expect(count == 16 and [clear, hidden] == tested, f'{count} shades: from the middle of each lens {clear} of {tested[0]} places on its spoke and on the hub\'s outer face are free, '
       f'{hidden} of {tested[1]} beside them and inside the drum are behind the shade or its mask')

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
deep, high, wide, thin = elev['depthM'], elev['heightM'], (elev['farM'] - elev['nearM']) / 2, elev['wallM']
tile = sheets.SHEETS['Structure'][0]
for number, name in enumerate(CABINS, 1):                               # the odd cabins' body, then the even ones'
    p, n, uv, tri = visual[name]
    spoke = -1 if number % 2 else 1
    low, top = p.min(0), p.max(0)
    sill = elev['sillM']
    expect(np.allclose(low, [-deep, 0, -wide - (sill if spoke > 0 else 0)], atol=.02) and np.allclose(top, [0, high, wide + (sill if spoke < 0 else 0)], atol=.02)
           and len(tri) <= 60, f'{name}: {deep} m out of the end (-X), {high} m to the axis (+Y), {2 * wide:.1f} m wide and the sill of {sill} m at the open side, '
           f'inside the box of the dimensions, {len(tri)} triangles')
    corners = p[tri].astype(float)
    flat = np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0])
    area = np.linalg.norm(flat, axis=1) / 2
    wall = (np.abs(corners[..., 2] * spoke - wide).max(1) < thin + .001) & (np.abs(flat[:, 2]) > .99 * 2 * area)
    inner = np.abs(corners[wall][..., 2] * spoke - wide).max()
    opening = (np.abs(corners[..., 2] * spoke + wide).max(1) < .002)
    closed = all(area[(np.abs(flat[:, axis]) > .99 * 2 * area) & (np.abs(corners[..., axis] - at).max(1) < .07)].sum() > 2 * .9 * size
                 for axis, at, size in ((0, 0, high * 2 * wide), (0, -deep, high * 2 * wide), (1, 0, deep * 2 * wide), (1, high, deep * 2 * wide)))
    # The five boxes of the colliders, each wallM thick: the outer faces are the box of the dimensions, the inner ones lie between each other.
    out = corners[..., 2] * -spoke                                      # from the cabin's middle to its open side
    slab = (out.max(1) > wide + 1e-3)                                   # the sill

    def faces_at(axis, at):
        return area[(np.abs(flat[:, axis]) > .999 * 2 * area) & (np.abs(corners[..., axis] - at).max(1) < 1e-4) & ~slab].sum()
    room = (deep - 2 * thin, high - 2 * thin, 2 * wide - thin)
    boxes = [(0, 0, high * 2 * wide), (0, -deep, high * 2 * wide), (1, 0, deep * 2 * wide), (1, high, deep * 2 * wide), (2, spoke * wide, deep * high),
             (0, -thin, room[1] * room[2]), (0, -deep + thin, room[1] * room[2]), (1, thin, room[0] * room[2]), (1, high - thin, room[0] * room[2]),
             (2, spoke * (wide - thin), room[0] * room[1]), (2, -spoke * wide, 2 * thin * (deep + high - 2 * thin))]
    exact = all(abs(faces_at(axis, at) - size) < 1e-3 for axis, at, size in boxes)
    # The sill, as the last plate of CabinPlate.All in src/Math/Elevators.cs: its top from the floor's top at the opening down to sillEndM, sillM further out.
    q = np.unique(np.round(np.stack([corners[slab][..., 1].ravel(), out[slab].ravel()], 1), 5), axis=0)
    fall, long = thin - elev['sillEndM'], math.hypot(thin - elev['sillEndM'], sill)
    lean = np.array([sill, fall]) / long * elev['sillThickM']
    want = np.array([[thin, wide], [elev['sillEndM'], wide + sill], [thin - lean[0], wide - lean[1]], [elev['sillEndM'] - lean[0], wide + sill - lean[1]]])
    ends = corners[slab][..., 0]
    expect(len(q) == 4 and nearest(want, q).max() < 1e-4 and slab.sum() == 10 and ends.min() == -deep and ends.max() == 0 and q[:, 0].min() > 0,
           f'{name}: the sill at the open side over the whole depth, its top from Y = {thin} at the opening to {elev["sillEndM"]} at {sill} m out, {elev["sillThickM"]} m thick')
    expect(exact, f'{name}: its faces are exactly the five boxes of its colliders, {thin} m thick, inside and outside and round the opening')
    expect(abs(area[wall].sum() - deep * high - room[0] * room[1]) < .01 and abs(inner - thin) < 1e-4 and closed and area[opening].sum() < 2 * (deep + high) * .07,
           f'{name}: a solid wall at Z = {spoke * wide:+.0f} with its inner face {inner * 1000:.0f} mm from that plane, floor, ceiling and both walls across the axis '
           f'solid with two faces each, the side at Z = {-spoke * wide:+.0f} open')
    t = uv[tri].astype(float)
    # The warning sign: inside on both walls across the axis, its top to the axis, read from left to right, clear of number, frame and ladders.
    band = sheets.rows('Structure')['sign']
    plate = ((t[..., 1] > (band[0] - .5) / sheets.SIZE) & (t[..., 1] < (band[1] + .5) / sheets.SIZE)).all(1)
    ok, faces = bool((t[plate][..., 0] * tile < sheets.SIGN_U).all()), set()
    for c, w, facing in zip(corners[plate], t[plate], n[tri[plate]].astype(float).mean(1)):
        slope = np.array([c[1] - c[0], c[2] - c[0]]).T @ np.linalg.inv(np.array([w[1] - w[0], w[2] - w[0]]).T)       # metres for one U, for one V
        right, down = slope[:, 0] / np.linalg.norm(slope[:, 0]), slope[:, 1] / np.linalg.norm(slope[:, 1])
        size = np.linalg.norm(slope[:, 0]) * sheets.SIGN_U / tile, np.linalg.norm(slope[:, 1]) * (band[1] - band[0]) / sheets.SIZE
        ok &= np.cross(right, -down) @ facing > .999 and -down @ np.array((0, 1, 0)) > .999 and abs(size[0] - sheets.SIGN[0]) < .03 and abs(size[1] - sheets.SIGN[1]) < .01
        z = c[:, 2] * -spoke                                            # from the middle towards the open side
        ok &= z.min() > -wide + thin + .2 + .03 and z.max() < wide - .3 - .2 - 1.1 - .05 and c[:, 1].min() > .5 and c[:, 1].max() < high - .5
        faces.add((int(round(facing[0])), round(float(c[:, 0].mean()), 3)))
    expect(ok and plate.sum() == 4 and faces == {(-1, round(-thin - .012, 3)), (1, round(-deep + thin + .012, 3))},
           f'{name}: the sign USE GRAB HANDLES inside on both walls across the axis, {sheets.SIGN[0]} m wide, upright, not mirrored, beside the number and clear of the ladders')

# The cabins' names, 1A to 8B: which plate, upright for a kitten on the cabin's floor, not mirrored, where the body leaves room for it.
for name in CABIN_LABELS:
    found = plates(name)
    spoke = -1 if int(name[-2]) % 2 else 1
    ok, faces = len(found) == 10, set()
    for plate in found:
        c, cell, _, _, facing, size = plate
        ok &= cell == name[-2:] and reads(plate, (1, 0, 0) if facing[1] > .9 else (0, 1, 0))       # on the roof its top is towards the drum's middle
        ok &= abs(size[0] - sheets.LABEL_METRES['cabin'][0]) < .01 and abs(size[1] - sheets.LABEL_METRES['cabin'][1]) < .01
        z = c[:, 2] * -spoke                                            # from the middle towards the open side
        ok &= z.max() < wide - .3 - .2 + .01 and z.min() > wide - .3 - .2 - 1.1 - .01
        faces.add((tuple(np.round(facing).astype(int)), bool((np.abs(c[:, 0]) > .03).all() and (np.abs(c[:, 0] + deep) > .03).all() and facing[1] < .9)))
    expect(ok and faces == {((1, 0, 0), False), ((-1, 0, 0), False), ((0, 1, 0), False), ((1, 0, 0), True), ((-1, 0, 0), True)},
           f'{name}: the name {name[-2:]} on both walls across the axis outside and inside and on the roof, upright, not mirrored, beside the sign')
# The sleds' names: on both standing rooms, the top towards the sled's +Y, and on both long sides, the top towards +X (out of the end).
for name in SLED_LABELS:
    found = plates(name)
    ok, faces = len(found) == 8, set()
    for plate in found:
        c, cell, _, _, facing, size = plate
        top = facing[0] > .9
        ok &= cell == f'SLED {name[-2:]}' and reads(plate, (0, 1, 0) if top else (1, 0, 0)) and abs(size[0] / size[1] - 2) < .01
        ok &= (np.abs(c[:, 1]).min() > 3 and np.abs(c[:, 1]).max() < 5 and np.abs(c[:, 2]).max() < 3) if top else (np.abs(c[:, 0]).max() < .3 and np.abs(c[:, 1]).max() < 5)
        faces.add((tuple(np.round(facing).astype(int)), int(np.sign(c[:, 1].mean())) if top else 0))
    expect(ok and faces == {((1, 0, 0), -1), ((1, 0, 0), 1), ((0, 0, 1), 0), ((0, 0, -1), 0)},
           f'{name}: SLED {name[-2:]} on both standing rooms, its top towards +Y, and on both long sides, upright, not mirrored')
# The ends' letters: on the board on each spoke's outer face, the top away from the axis; on each spoke's inner face, the top to the
# axis; on the hull over each strip of land, the top towards +X at both ends. Each end shows its own letter, never mirrored.
board = D['endLetters']
for name, sign in zip(LETTERS, (-1, 1)):
    ok, kinds = True, {'board': set(), 'inner': set(), 'hull': set()}
    for plate in plates(name):
        c, cell, _, up, facing, size = plate
        middle = c.mean(0)
        r, a = math.hypot(middle[1], middle[2]), math.degrees(math.atan2(middle[2], middle[1])) % 360
        out = np.array([0, middle[1], middle[2]]) / r
        ok &= cell == name[9]
        if r > FLOOR + 1:                                               # on the hull: the letter itself; the board's rim is a piece of dark plate
            if facing @ out > .99:
                ok &= reads(plate, (1, 0, 0)) and r > OUTER
                kinds['hull'].add(round(a / 2.5))
        elif facing[0] * sign > 0:
            ok &= reads(plate, out) and abs(abs(middle[0]) - OUT_X - board['thickM']) < 1e-3 and abs(size[0] - board['sizeM']) < .05 and abs(size[1] - board['sizeM']) < .05
            kinds['board'].add(round((a - D['spokePhaseDeg']) / 90) % 4)
        else:
            ok &= reads(plate, -out) and abs(abs(middle[0]) - IN_X + .02) < 1e-3 and abs(size[0] - board['innerSizeM'][0]) < .05 and abs(size[1] - board['innerSizeM'][1]) < .05
            kinds['inner'].add(round((a - D['spokePhaseDeg']) / 90) % 4)
    land = {round((60 * strip + 30 + 2.5 * i) / 2.5) for strip in (0, 2, 4) for i in range(-3, 4)}
    expect(ok and kinds['board'] == kinds['inner'] == {0, 1, 2, 3} and kinds['hull'] == land,
           f'{name}: the letter {name[9]} on the board of each spoke\'s outer face (top away from the axis), on each spoke\'s inner face (top to the axis) '
           f'and three times on the hull over the land (top towards +X), never mirrored')
# End B is end A turned, vertex for vertex; so are its letters on the spokes.
(pa, na, _, ta), (pb, nb, _, tb) = visual['Home2_EndA'], visual['Home2_EndB']
def apart(a, b):
    """The farthest that a point of a is from the nearest point of b."""
    tree = KDTree(len(b))
    for i, point in enumerate(b):
        tree.insert(point[:3], i)
    tree.balance()
    return max(tree.find(point[:3])[2] for point in a)


one, other = pa.astype(float), turned(pb)
gap = max(apart(one, other), apart(other, one))
area = [np.linalg.norm(np.cross(q[t[:, 1]] - q[t[:, 0]], q[t[:, 2]] - q[t[:, 0]]), axis=1).sum() / 2 for q, t in ((pa.astype(float), ta), (pb.astype(float), tb))]
expect(len(ta) == len(tb) and gap < 2e-3 and abs(area[0] - area[1]) < 1.,
       f'Home2_EndB is Home2_EndA turned half a turn about the line of spoke 1: {len(tb)} triangles, the same vertices within {gap * 1000:.2f} mm')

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
# The hub's ladders, where the part's XML puts them (the game's turn: about X, then Y, then Z, all fixed).
text = (MOD / 'assets' / 'Home2.xml').read_text(encoding='utf-8')
shape = gen_drum.hub_ladder(D)
rise = OUT_X - elev['innerX']
p, _, ladder_uv, ladder_tri = visual['Home2_HubLadder']
p = p.astype(float)
outside = (p[:, 2] > -1e-4) | (p[:, 1] > rise - 1e-4)
expect(np.abs(p[:, 0]).max() < shape['half'] + 1e-4 and abs(p[:, 1].min()) < 1e-4 and outside.all() and p[:, 2].max() < .2 and p[:, 2].min() > -2
       and len(ladder_tri) <= 400, f'the hub ladder: {2 * shape["half"]} m wide along X, from Y = 0 up to {p[:, 1].max():.2f}, over the edge at Y = {rise} to Z = {p[:, 2].min():.2f}, '
       f'all of it outside the spoke\'s box, {len(ladder_tri)} triangles')
block = text[text.index('<SubPart Id="Home2_Subpart_HubLadder">'):text.index('<!-- /gen:HubLadder -->')]
grabs = np.array([[float(v) for v in g] for g in re.findall(r'<Grab Key="rung\d+"><Position X="([^"]+)" Y="([^"]+)" Z="([^"]+)" /><Normal X="([^"]+)" Y="([^"]+)" Z="([^"]+)" /></Grab>', block)])
band = sheets.rows('Structure')['hazard']
yellow = ((ladder_uv[ladder_tri][..., 1] > (band[0] - .5) / sheets.SIZE) & (ladder_uv[ladder_tri][..., 1] < (band[1] + .5) / sheets.SIZE)).all(1)
rungs = p[ladder_tri[yellow]].mean(1).reshape(-1, 8, 3).mean(1)       # a rung is four yellow quads
reach = (np.linalg.norm(grabs[:, 3:], axis=1) > .99).all() and (grabs[:, 2] > 0).sum() >= 20 and ((grabs[:, 1] > rise) & (grabs[:, 2] < 0)).sum() >= 4 \
    and np.linalg.norm(np.diff(grabs[:, :3], axis=0), axis=1).max() < .45
expect(len(grabs) == len(rungs) <= 60 and np.abs(grabs[:, :3] - rungs).max() < 1e-3 and reach,
       f'{len(grabs)} grabs of the hub ladder in the XML, a rung of the mesh on each, in climbing order no more than 0.45 m apart, up the side and in over the face')
placed, ladders = [], []
for letter, key, x, y, z, ax, ay, az in re.findall(r'<SubPart Key="HubLadder(B?)-(\d+)" Ref="Home2_Subpart_HubLadder"><Transform><Position X="([^"]+)" Y="([^"]+)" Z="([^"]+)" />'
                                           r'<Rotation X="([^"]+)" Y="([^"]+)" Z="([^"]+)" /></Transform></SubPart>', text):
    (ca, sa), (cb, sb), (cc, sc) = ((math.cos(float(v)), math.sin(float(v))) for v in (ax, ay, az))
    turn = np.array([[cc, -sc, 0], [sc, cc, 0], [0, 0, 1]]) @ np.array([[cb, 0, sb], [0, 1, 0], [-sb, 0, cb]]) @ np.array([[1, 0, 0], [0, ca, -sa], [0, sa, ca]])
    q = p @ turn.T + np.array([float(x), float(y), float(z)])
    if letter:                                                          # end B's: as end A's when turned back
        q = turned(q)
    spoke_at = math.radians(D['spokePhaseDeg']) + quarter * (int(key) // 2)
    along, aside = q[:, 1] * math.cos(spoke_at) + q[:, 2] * math.sin(spoke_at), (q[:, 2] * math.cos(spoke_at) - q[:, 1] * math.sin(spoke_at)) * (1 if int(key) % 2 else -1)
    placed.append(np.abs(along - elev['ladderRadiusM']).max() < shape['half'] + 1e-3 and abs(-q[:, 0].max() - elev['innerX']) < 1e-3
                  and abs(-q[:, 0].min() - OUT_X - p[:, 1].max() + rise) < 1e-3 and ((aside > half - 1e-3) | (-q[:, 0] > OUT_X - 1e-3)).all() and aside.max() < half + .2
                  and aside.min() > 2.5 and np.linalg.det(turn) > .999)
    if not letter:
        ladders.append(q)
expect(len(placed) == 4 * D['spokeCount'] and all(placed) and elev['topRadiusM'] - high - elev['ladderRadiusM'] > shape['half'] and
       elev['ladderRadiusM'] - (elev['topRadiusM'] - high - 1.5) > shape['half'] + .1,
       f'{len(placed)} hub ladders in the part, end B\'s being end A\'s turned: on the sunk deck against a spoke\'s side at ladderRadiusM, the side of falling angle first, up to the spoke\'s outer face '
       'and over it, clear of the sleds\' rails, between the cable\'s arm and the cabin\'s place')
# Nothing fixed stands where a cabin runs: its box of nearM to farM from a spoke's line and its depth from innerX + gapM, all the way from its
# place at the hub to its rest on the floor. No vertex is in it and no face crosses it.
points, triangles = [], []
for name in (*FIXED, *LETTERS, 'ladders'):
    q, tri = (np.concatenate(ladders), np.concatenate([ladder_tri + i * len(p) for i in range(len(ladders))])) if name == 'ladders' else (visual[name][0], visual[name][3])
    triangles += (tri + len(points)).tolist()
    points += [Vector(v) for v in q.tolist()]
fixed = BVHTree.FromPolygons(points, triangles)
q = np.array(points)
x, r, a = -q[:, 0], np.hypot(q[:, 1], q[:, 2]), np.arctan2(q[:, 2], q[:, 1])
turn = np.remainder(a - math.radians(D['spokePhaseDeg']) + quarter / 2, quarter) - quarter / 2
along, aside = r * np.cos(turn), np.abs(r * np.sin(turn))
near, far, top, rest = elev['innerX'] + elev['gapM'], elev['innerX'] + elev['gapM'] + deep, elev['topRadiusM'] - high, elev['restRadiusM']
inside = (aside > elev['nearM'] + 1e-3) & (aside < elev['farM'] - 1e-3) & (x > near + 1e-3) & (x < far - 1e-3) & (along > top + 1e-3) & (along < rest - 1e-3)
crossed, box = 0, [(0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5)]
for k in range(D['spokeCount']):
    spoke_at = math.radians(D['spokePhaseDeg']) + quarter * k
    for side in (-1, 1):
        corners = [Vector((-xx, s * math.cos(spoke_at) - side * t * math.sin(spoke_at), s * math.sin(spoke_at) + side * t * math.cos(spoke_at)))
                   for xx in (near, far) for s in (top, rest) for t in (elev['nearM'], elev['farM'])]
        crossed += len(fixed.overlap(BVHTree.FromPolygons(corners, box)))
        # The sill beyond the open side: a slab under the floor's level, as high as the floor is thick.
        corners = [Vector((-xx, s * math.cos(spoke_at) - side * t * math.sin(spoke_at), s * math.sin(spoke_at) + side * t * math.cos(spoke_at)))
                   for xx in (near, far) for s in (top + high - thin, rest - elev['sillEndM'] + elev['sillThickM']) for t in (elev['farM'], elev['farM'] + elev['sillM'])]
        crossed += len(fixed.overlap(BVHTree.FromPolygons(corners, box)))
floor_at = FLOOR - (elev['farM'] - math.tan(math.pi / D['floorFacets']) * FLOOR) * math.sin(math.tau / D['floorFacets'])
expect(not inside.any() and crossed == 0 and 0 < floor_at - rest <= .03,
       f"{inside.sum()} vertices and {crossed} faces of the drum and of the hub's ladders in the way of the cabins and their sills from the hub to their rest on the floor, "
       f'which is {(floor_at - rest) * 1000:.0f} mm above the floor\'s highest facet under them')
# The stop plates on the floor lie under a cabin at rest.
p, _, uv, tri = visual['Home2_EndA']
r = np.hypot(p[:, 1], p[:, 2]).astype(float)
low = (r > FLOOR - .2) & (np.abs(-p[:, 0] - (near + far) / 2) < deep / 2 + 1e-3) & (r < FLOOR / math.cos(math.pi / D['floorFacets']) - 1e-4)
turn = np.remainder(np.arctan2(p[low][:, 2], p[low][:, 1]) - math.radians(D['spokePhaseDeg']) + quarter / 2, quarter) - quarter / 2
over = FLOOR / np.cos(np.remainder(np.arctan2(p[low][:, 2], p[low][:, 1]) - math.radians(D['floorFacetPhaseDeg']) + math.pi / D['floorFacets'], math.tau / D['floorFacets'])
                      - math.pi / D['floorFacets']) - r[low]
expect(low.sum() >= 16 * D['spokeCount'] and over.min() > .001 and over.max() <= .0101 and (r[low] * np.cos(turn)).min() > rest + .001,
       f'{low.sum()} corners of the cabins\' stop plates lie {over.min() * 1000:.0f} to {over.max() * 1000:.0f} mm over the floor\'s facets, under the cabins at rest')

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
drawn = {'Home2_Sled': 2 * D['sleds']['perEnd'], 'Home2_Turntable': 2, 'Home2_CabinOdd': 2 * D['spokeCount'], 'Home2_CabinEven': 2 * D['spokeCount'],
         'Home2_Ladder': 48, 'Home2_HubLadder': 4 * D['spokeCount'], 'Home2_Head': 2 * (round((D['spotlights']['lastM'] - D['spotlights']['firstM']) / D['spotlights']['spacingM']) + 1),
         'Home2_Strip': D['sunStrip']['slices'], 'Home2_WeightEnd': len(CABLES) * D['spokeCount'], 'Home2_LampEnd': len(CABLES) * D['spokeCount'],
         'Home2_WeightWall': len(tubes), 'Home2_RoadLightLit': D['litRoadLights'], 'Home2_TubeLightLit': 5 * len(tubes)}
total = sum(len(m[3]) * drawn.get(n, 1) for n, m in visual.items())
print('TOTAL', total, 'triangles with everything drawn at both ends: eight sleds, sixteen cabins and their ladders, the ladders at the hubs, every name, every head, slice of the light bar, weight, safety light and lit light')
expect(total <= 220000, 'the whole drum is at most 220,000 triangles')
if problems:
    raise SystemExit('CHECK FAILED: ' + '; '.join(problems))
print('CHECK PASSED')
