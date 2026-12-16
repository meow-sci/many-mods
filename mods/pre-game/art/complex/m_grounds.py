"""Module grounds: the cart roads (grounds_roads.py: asphalt, flush kerbs, junction mouths, paint, drains, sign posts),
the plaza (grounds_plaza.py), parking rows with their carts (props of `cart`), charging posts and signs, path lamps,
tree groups and the forest edge, and the props of the grounds (grounds_props.py).

Roads and plaza are 0.3 m slabs with their top at z = 0, 0.15 m over the terrain. Trees stay off the line of sight from
Mission Control to the pad and out of the proving grounds and the engine test site."""
import math

import kit
from kit import Module, layout as lay, L

M = Module('grounds', zone='grounds')
W = L['paths']['width']
T0 = lay.TERRAIN
TOP, BOT = 0.0, -.3

# -- roads: asphalt, flush kerbs, mouths, paint, drains, sign posts (grounds_roads.py) -----------------------------------------
import grounds_roads  # noqa: E402
NET = grounds_roads.build(M, kit)
lamps = []
for pts, closed in lay.paths():
    run, side = 0.0, 1
    for a, b in zip(pts, pts[1:]):
        run += math.dist(a, b)
        if run >= 24:
            run = 0.0
            d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
            lamps.append((b[0] - d[1] * (W / 2 + .9) * side, b[1] + d[0] * (W / 2 + .9) * side))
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
for b in lay.bays():
    if b['parked']:
        c, h = b['centre'], math.degrees(b['heading'])
        M.place(('Cart', 'Cart', 'CartBlue', 'Cart', 'CartOrange')[b['index'] % 5], (c[0], c[1], TOP + .005), h)
        M.place('CartScreen', (c[0], c[1], TOP + .005), h)
        M.interactable(f"cart-{b['row']}-{b['index']}", 'box', (c[0], c[1], .9), (2.6, 1.4, 1.8), h)
for b in lay.bays():                      # a charging post at the head of every bay
    c, h = b['centre'], b['heading']
    p = (c[0] + math.cos(h) * (bl / 2 + .35), c[1] + math.sin(h) * (bl / 2 + .35))
    M.place('ChargePost', (p[0], p[1], TOP), math.degrees(h) + 180)
for row in L['parking']['rows']:          # a P sign at the start of every row
    a, h = math.radians(row['along']), math.radians(row['heading'])
    o = row['from']
    p = (o[0] - math.cos(a) * .8 + math.cos(h) * bl, o[1] - math.sin(a) * .8 + math.sin(h) * bl)
    with M.piece('SignPosts', 'Grounds', interior=False) as s, s.surface('Galvanised'):
        s.cylinder((p[0], p[1], T0 - .3), (p[0], p[1], 2.4), .04, 8)
    for sg in (1, -1):
        f = (math.cos(h + math.pi) * sg, math.sin(h + math.pi) * sg)
        with M.piece('SignPlates', 'Signs', interior=False) as s, s.cell('Parking', axis=(f[0], f[1], 0)):
            q = (p[0] + f[0] * .05, p[1] + f[1] * .05)
            s.obox((q[0], q[1], 2.1), (f[0] * .01, f[1] * .01, 0), (-f[1] * .25, f[0] * .25, 0), (0, 0, .25))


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
         and not grounds_roads.near_mouth(p, NET, W / 2 + grounds_roads.FLARE + 3) and all(math.dist(p, b['centre']) > 3 for b in lay.bays())
         and all(math.dist(p, b.c) > b.floor_r + 6 for b in lay.BUBBLES.values())]
for p in lamps:
    M.place('PathLamp', (p[0], p[1], T0), 0)
for p in lamps[::3]:
    M.light('point', (p[0], p[1], 1.2), range=10, intensity=120, when='night')

rng = kit.random.Random(7)
FL = L['flatten']
ELLIPSES = [(L[k]['centre'], L[k]['semi']) for k in ('proving', 'engineTest')]


def in_ellipse(p, grow=0.0):
    return any(((p[0] - c[0]) / (a + grow)) ** 2 + ((p[1] - c[1]) / (b + grow)) ** 2 < 1 for c, (a, b) in ELLIPSES)


def sight(p):
    """Distance from the line of sight Mission Control -> pad (kept clear of anything tall)."""
    a, b = L['domes']['admin']['centre'], (0.0, 0.0)
    ab = (b[0] - a[0], b[1] - a[1])
    t = max(0, min(1, ((p[0] - a[0]) * ab[0] + (p[1] - a[1]) * ab[1]) / (ab[0] ** 2 + ab[1] ** 2)))
    return math.dist(p, (a[0] + ab[0] * t, a[1] + ab[1] * t))


def lawn(p, margin, tall=True):
    return (free(p, margin) and not in_ellipse(p, 8 + margin) and (not tall or sight(p) > 35)
            and math.dist(p, FL['centre']) < FL['clearRadius'] - 2)


trees = []


def plant(p, kind, scale):
    trees.append(p)
    M.place(kind, (p[0], p[1], T0), rng.uniform(0, 360), scale)
    if kind != 'Shrub':
        M.collider_cylinder((p[0], p[1], T0), (p[0], p[1], 3.0), .3 * scale)


# groups of three to seven trees with shrubs at their feet, set back from the roads, framing the views along them
for pts, _ in lay.paths():
    for a, b in zip(pts[::9], pts[9::9]):
        if rng.random() < .45:
            continue
        d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
        side = rng.choice((-1, 1))
        off = W / 2 + 12 + rng.uniform(0, 14)
        c = (a[0] - d[1] * off * side, a[1] + d[0] * off * side)
        kind = 'TreePalm' if rng.random() < .3 else 'Tree'
        for _ in range(rng.randint(3, 7)):
            p = (c[0] + rng.uniform(-9, 9), c[1] + rng.uniform(-9, 9))
            if lawn(p, 3) and all(math.dist(p, q) > (6 if kind == 'TreePalm' else 10) for q in trees):
                plant(p, kind, rng.uniform(.85, 1.2))
        for _ in range(rng.randint(2, 4)):
            p = (c[0] + rng.uniform(-11, 11), c[1] + rng.uniform(-11, 11))
            if lawn(p, 2, tall=False) and all(math.dist(p, q) > 3.5 for q in trees):
                plant(p, 'Shrub', rng.uniform(.8, 1.3))
# the forest edge: where the cleared ground meets the pines, a loose belt of oaks, palms and scrub
R = FL['clearRadius']
n = int(math.tau * R / 9)
for i in range(n):
    a = math.tau * (i + rng.uniform(-.3, .3)) / n
    for depth, kind in ((rng.uniform(4, 12), 'TreeFar' if rng.random() < .65 else 'TreePalmFar'), (rng.uniform(13, 24), 'Shrub')):
        p = (FL['centre'][0] + math.cos(a) * (R - depth), FL['centre'][1] + math.sin(a) * (R - depth))
        if kind == 'Shrub' and rng.random() < .4:
            continue
        if free(p, 3) and not in_ellipse(p, 10) and sight(p) > 35 and all(math.dist(p, q) > 5 for q in trees):
            plant(p, kind, rng.uniform(.9, 1.35) if kind != 'Shrub' else rng.uniform(1.0, 1.6))

# bollards across the plaza's edge where the paths meet it (a row along the plaza's south-east side)
for t in range(1, 6):
    a, b = plaza[4], plaza[5]
    p = lay.lerp((*a, 0), (*b, 0), t / 6)
    M.place('Bollard', (p[0], p[1], TOP), 0)

import grounds_props  # noqa: E402
grounds_props.build(M)

import grounds_plaza  # noqa: E402
grounds_plaza.build(M, NET)
