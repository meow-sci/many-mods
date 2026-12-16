"""Module grounds (block-out): asphalt paths 6 m wide on their spline centre lines, the plaza, parking bays with the
parked carts (props of `cart`) and their interactables, low path lamps, trees and shrubs on the lawn, bollards.

Paths and plaza are 0.3 m slabs with their top at z = 0, so they stand 0.15 m over the terrain (a kerb a kitten
steps over and a cart drives over)."""
import math

import kit
from kit import Module, layout as lay, L

M = Module('grounds', zone='grounds')
W = L['paths']['width']
T0 = lay.TERRAIN
TOP, BOT = 0.0, -.3

# -- paths: open sweeps in pieces of about 60 m, a hull collider per segment ------------------------------------------------
k = 0
lamps = []
for pts, closed in lay.paths():
    if closed:
        pts = pts + [pts[0]]
    seg = 0.0
    chunk = [pts[0]]
    for a, b in zip(pts, pts[1:]):
        chunk.append(b)
        seg += math.dist(a, b)
        if seg > 60 or b is pts[-1]:
            path = [(x, y, TOP) for x, y in chunk]
            with M.piece(f'Path{k}', 'Asphalt', zone='grounds', interior=False) as s:
                s.sweep(path, [(-W / 2, BOT), (W / 2, BOT), (W / 2, 0), (-W / 2, 0)], (0, 0, 1), cap=True)
            k += 1
            chunk, seg = [b], 0.0
    for a, b in zip(pts, pts[1:]):
        d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
        n = (-d[1] * W / 2, d[0] * W / 2)
        ext = (d[0] * .3, d[1] * .3)              # a little overlap so segment joints have no seams
        quad = [(a[0] - ext[0] + n[0], a[1] - ext[1] + n[1]), (a[0] - ext[0] - n[0], a[1] - ext[1] - n[1]),
                (b[0] + ext[0] - n[0], b[1] + ext[1] - n[1]), (b[0] + ext[0] + n[0], b[1] + ext[1] + n[1])]
        M.collider_hull([(x, y, z) for x, y in quad for z in (BOT, TOP)])
    # lamps every 24 m on alternate sides
    run = 0.0
    side = 1
    for a, b in zip(pts, pts[1:]):
        run += math.dist(a, b)
        if run >= 24:
            run = 0.0
            d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
            lamps.append((b[0] - d[1] * (W / 2 + .6) * side, b[1] + d[0] * (W / 2 + .6) * side))
            side = -side

# -- plaza: ear-clipped into triangles, one prism and hull collider each -----------------------------------------------------
plaza = [tuple(p) for p in L['plaza']]
if lay.poly_area(plaza) < 0:
    plaza = plaza[::-1]
with M.piece('Plaza', 'Paver', zone='grounds', interior=False) as s:
    for i, j, l in lay.triangulate(plaza):
        tri = [plaza[i], plaza[j], plaza[l]]
        s.prism_z(tri, BOT + .01, TOP + .01)
        M.collider_hull([(x, y, z) for x, y in tri for z in (BOT, TOP + .01)])

# -- parking: an asphalt pad under each row, white lines, the parked carts and their interactables --------------------------
bw, bl = L['parking']['bay']
with M.piece('Parking', 'Asphalt', zone='grounds', interior=False) as s:
    for row in L['parking']['rows']:
        a, h = math.radians(row['along']), math.radians(row['heading'])
        o = row['from']
        ua, uh = (math.cos(a), math.sin(a)), (math.cos(h), math.sin(h))
        n = row['bays']
        quad = [(o[0], o[1]), (o[0] + ua[0] * bw * n, o[1] + ua[1] * bw * n),
                (o[0] + ua[0] * bw * n + uh[0] * bl, o[1] + ua[1] * bw * n + uh[1] * bl), (o[0] + uh[0] * bl, o[1] + uh[1] * bl)]
        if lay.poly_area(quad) < 0:
            quad = quad[::-1]
        s.prism_z(quad, BOT, TOP + .005)
        M.collider_hull([(x, y, z) for x, y in quad for z in (BOT, TOP + .005)])
with M.piece('BayLines', 'Signs', zone='grounds', interior=False, shadow=False) as s:
    for row in L['parking']['rows']:
        a, h = math.radians(row['along']), math.radians(row['heading'])
        o = row['from']
        for i in range(row['bays'] + 1):
            p = (o[0] + math.cos(a) * bw * i, o[1] + math.sin(a) * bw * i)
            q = (p[0] + math.cos(h) * bl, p[1] + math.sin(h) * bl)
            d = (math.cos(a) * .05, math.sin(a) * .05)
            quad = [(p[0] - d[0], p[1] - d[1]), (p[0] + d[0], p[1] + d[1]), (q[0] + d[0], q[1] + d[1]), (q[0] - d[0], q[1] - d[1])]
            if lay.poly_area(quad) < 0:
                quad = quad[::-1]
            s.prism_z(quad, TOP, TOP + .012)
for b in lay.bays():
    if b['parked']:
        c, h = b['centre'], math.degrees(b['heading'])
        M.place('Cart', (c[0], c[1], TOP + .005), h)
        M.interactable(f"cart-{b['row']}-{b['index']}", 'box', (c[0], c[1], .9), (2.6, 1.4, 1.8), h)


# -- lamps, trees, shrubs, bollards on the lawn, kept off paths, buildings, pad, rail and dish ------------------------------
path_pts = [p for pts, _ in lay.paths() for p in pts]
rail_pts = [lay.RAIL.at(s)[:2] for s in lay.RAIL.samples(5.0)]


def free(p, margin):
    if any(math.dist(p, q) < W / 2 + margin for q in path_pts):
        return False
    if lay.inside_poly(p, plaza):
        return False
    for b in lay.BUBBLES.values():
        if math.dist(p, b.c) < b.floor_r + 8 + margin:
            return False
    if math.hypot(*p) < L['pad']['bermRadius'] + 4 + margin:
        return False
    if any(math.dist(p, q) < 14 + margin for q in rail_pts):
        return False
    if math.dist(p, L['dish']['centre']) < L['dish']['clearRadius'] + margin:
        return False
    return all(math.dist(p, b['centre']) > 4 + margin for b in lay.bays())


lamps = [p for p in lamps if not lay.inside_poly(p, plaza) and math.hypot(*p) > L['pad']['radius'] + 2
         and all(math.dist(p, b.c) > b.floor_r + 6 for b in lay.BUBBLES.values())]
for p in lamps:
    M.place('PathLamp', (p[0], p[1], T0), 0)
    M.collider_cylinder((p[0], p[1], T0), (p[0], p[1], 1.2), .12)
for p in lamps[::3]:
    M.light('point', (p[0], p[1], 1.2), range=10, intensity=120, when='night')

rng = kit.random.Random(7)
trees = []
for pts, _ in lay.paths():
    for a, b in zip(pts[::6], pts[6::6]):
        d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
        for side in (-1, 1):
            off = W / 2 + 7 + rng.uniform(0, 6)
            p = (a[0] - d[1] * off * side, a[1] + d[0] * off * side)
            if free(p, 2.5) and all(math.dist(p, q) > 9 for q in trees):
                trees.append(p)
for i, p in enumerate(trees):
    if i % 3 == 2:
        M.place('Shrub', (p[0], p[1], T0), rng.uniform(0, 360), rng.uniform(.8, 1.3))
    else:
        M.place('Tree', (p[0], p[1], T0), rng.uniform(0, 360), rng.uniform(.85, 1.2))
        M.collider_cylinder((p[0], p[1], T0), (p[0], p[1], 3.0), .3)

# bollards across the plaza's edge where the paths meet it (a row along the plaza's south-east side)
for t in range(1, 6):
    a, b = plaza[4], plaza[5]
    p = lay.lerp((*a, 0), (*b, 0), t / 6)
    M.place('Bollard', (p[0], p[1], TOP), 0)
    M.collider_cylinder((p[0], p[1], TOP), (p[0], p[1], .8), .12)

# Props this module owns.
with M.prop('PathLamp', 'Props', distance=120) as s:
    s.cylinder((0, 0, 0), (0, 0, 1.0), .08, 8)
    s.cylinder((0, 0, 1.0), (0, 0, 1.2), .16, 8)
with M.prop('Bollard', 'Props') as s:
    s.cylinder((0, 0, 0), (0, 0, .8), .12, 8)
with M.prop('Tree', 'Foliage') as s:
    s.cylinder((0, 0, 0), (0, 0, 3.0), .3, 8, r1=.2)
    s.cylinder((0, 0, 2.5), (0, 0, 9.0), 3.0, 10, r1=.2)
with M.prop('Shrub', 'Foliage') as s:
    s.cylinder((0, 0, 0), (0, 0, 1.2), 1.0, 8, r1=.5)
with M.prop('Plant', 'Foliage') as s:
    s.cylinder((0, 0, 0), (0, 0, .7), .35, 8, r1=.15)

c = (-280.0, -75.0)
M.visit('plaza', 'Plaza', (c[0], c[1], TOP), 194)
for p in ((-280, -75), (-245, -95), (-275, -130), (-235, -150)):
    M.light('point', (p[0], p[1], 5.0), range=18, intensity=500, when='night')
