"""The ground station's yard around the telescope (module dish): concrete apron round the tower, a path from the end of
the grounds' spur through an open gate, a post-and-rail fence just inside the cleared circle, a covered cable trench to a
small control hut (door, a window lit at night, air conditioner, cable entry), an equipment cabinet on the apron, a lamp
post by the hut door, the GROUND STATION sign at the gate, and a few shrubs against the hut.

Ground: every surface lies on z = 0 (the top of the paths) as a slab 0.3 m deep, over the flattened terrain at -0.15, and
meets the grounds' path flush."""
import math

from kit import layout as lay, L

D = L['dish']
cx, cy = D['centre']
T0 = lay.TERRAIN
TOP = 0.0
APRON_R = 11.0
FENCE_R = D['clearRadius'] - 1.5
GATE_AZ = math.pi                         # the gate faces west, toward the end of the path
GATE_HALF = 2.6                           # m either side of the path's centre line
HUT = (cx - 22.0, cy - 15.0)              # centre of the control hut, inside the fence, south-west of the tower
HUT_SIZE = (4.6, 3.4, 2.9)                # along x, along y, height to the roof slab's top
PATH_W = 3.0
SPUR_END = L['paths']['spurs'][0][-1]     # (-128, -190): the grounds' path ends here


def P(r, a, z=TOP):
    return (cx + r * math.cos(a), cy + r * math.sin(a), z)


def build(M, kit):
    ground(M)
    fence(M)
    hut(M)
    yard_things(M)


def ground(M):
    with M.piece('Apron', 'CastConcrete', interior=False) as s:
        s.ring((cx, cy), 0.0, APRON_R, TOP - .3, TOP, n=32)
        # path from the spur's end to the apron, the cable trench covers from the apron to the hut
    M.collider_cylinder((cx, cy, TOP - .3), (cx, cy, TOP), APRON_R)
    x0 = SPUR_END[0] - 2.0
    x1 = cx - APRON_R + .6
    quad = [(x0, SPUR_END[1] - PATH_W / 2), (x1, cy - PATH_W / 2), (x1, cy + PATH_W / 2), (x0, SPUR_END[1] + PATH_W / 2)]
    with M.piece('YardPath', 'Paver', interior=False) as s:
        s.prism_z(quad, TOP - .3, TOP + .002)
    M.collider_hull([(px, py, z) for px, py in quad for z in (TOP - .3, TOP + .002)])
    # hut pad
    hx, hy = HUT
    w, d = HUT_SIZE[0] / 2 + 1.0, HUT_SIZE[1] / 2 + 1.0
    pad = [(hx - w, hy - d), (hx + w, hy - d), (hx + w, hy + d), (hx - w, hy + d)]
    with M.piece('Apron', 'CastConcrete', interior=False) as s:
        s.prism_z(pad, TOP - .3, TOP)
    M.collider_hull([(px, py, z) for px, py in pad for z in (TOP - .3, TOP)])
    # cable trench: precast covers 1 m long with 1 cm joints, flush with the ground, from the apron to the hut pad
    a = (cx - APRON_R * .8, cy - APRON_R * .6)
    b = (hx + w - .4, hy + d - .4)
    ln = math.dist(a, b)
    ux, uy = (b[0] - a[0]) / ln, (b[1] - a[1]) / ln
    with M.piece('Trench', 'Kerb', interior=False) as s:
        k = 0
        t = 0.0
        while t < ln - .5:
            t1 = min(ln, t + 1.0)
            c0, c1 = (a[0] + ux * (t + .005), a[1] + uy * (t + .005)), (a[0] + ux * (t1 - .005), a[1] + uy * (t1 - .005))
            n = (-uy * .35, ux * .35)
            q = [(c0[0] - n[0], c0[1] - n[1]), (c1[0] - n[0], c1[1] - n[1]), (c1[0] + n[0], c1[1] + n[1]), (c0[0] + n[0], c0[1] + n[1])]
            s.prism_z(q, TOP - .3, TOP + .01)
            t, k = t1, k + 1
    M.collider_hull([(a[0] - uy * .35 * sg, a[1] + ux * .35 * sg, z) for sg in (-1, 1) for z in (TOP - .3, TOP + .01)]
                    + [(b[0] - uy * .35 * sg, b[1] + ux * .35 * sg, z) for sg in (-1, 1) for z in (TOP - .3, TOP + .01)])


def fence(M):
    """Galvanised post-and-rail fence 1.2 m high, posts every 3.5 m, an open gate of two swung-back leaves on the path."""
    n = int(round(math.tau * FENCE_R / 3.5))
    gate = math.asin(GATE_HALF / FENCE_R)
    azs = [GATE_AZ + gate + (math.tau - 2 * gate) * i / n for i in range(n + 1)]
    with M.piece('Fence', 'Dish', interior=False) as s:
        with s.surface('Galvanised'):
            for i, a in enumerate(azs):
                p = P(FENCE_R, a, T0 - .2)
                s.box((p[0] - .05, p[1] - .05, p[2]), (p[0] + .05, p[1] + .05, T0 + 1.25))
                if i:
                    q0, q1 = P(FENCE_R, azs[i - 1]), P(FENCE_R, a)
                    for z in (.5, 1.1):
                        s.beam((q0[0], q0[1], T0 + z), (q1[0], q1[1], T0 + z), .05, .07, up=(0, 0, 1))
                    m = P(FENCE_R, (azs[i - 1] + a) / 2)
                    M.collider_box((m[0], m[1], T0 + .65), (math.dist(q0[:2], q1[:2]), .2, 1.6),
                                   yaw=math.degrees((azs[i - 1] + a) / 2) + 90)
            # the gate leaves, swung open against the fence inside
            for sg in (-1, 1):
                hinge = P(FENCE_R, GATE_AZ - sg * gate)
                tip = (hinge[0] + 2.4, hinge[1] + sg * .3, 0)
                for z in (.3, .7, 1.1):
                    s.beam((hinge[0], hinge[1], T0 + z), (tip[0], tip[1], T0 + z), .04, .05, up=(0, 0, 1))
                s.beam((tip[0], tip[1], T0 + .25), (tip[0], tip[1], T0 + 1.15), .05, .05)
                s.beam((hinge[0], hinge[1], T0 + .3), (tip[0], tip[1], T0 + 1.1), .03, .04, up=(0, 0, 1))
    # the sign at the gate, on two posts, facing the path
    g = P(FENCE_R + 1.4, GATE_AZ + gate + .03)
    with M.piece('Fence', 'Dish', interior=False) as s, s.surface('Galvanised'):
        for dy in (-.9, .9):
            s.box((g[0] - .04, g[1] + dy - .04, T0 - .2), (g[0] + .04, g[1] + dy + .04, T0 + 1.6))
    with M.piece('GateSign', 'Signs', interior=False) as s:
        with s.cell('GroundStation', axis=(-1, 0, 0)):
            s.box((g[0] - .1, g[1] - 1.1, T0 + 1.0), (g[0] - .05, g[1] + 1.1, T0 + 1.55))
    M.collider_box((g[0], g[1], T0 + .8), (.2, 2.3, 1.6))


def hut(M):
    hx, hy = HUT
    lx, ly, hz = HUT_SIZE
    x0, x1, y0, y1 = hx - lx / 2, hx + lx / 2, hy - ly / 2, hy + ly / 2
    with M.piece('Hut', 'Dish', interior=False) as s:
        with s.surface('RenderWall'):                                     # rendered block walls, splashed along the foot
            s.box((x0, y0, TOP - .1), (x1, y1, TOP + hz - .2))
        with s.surface('Concrete'):                                       # roof slab with a drip edge, plinth
            s.box((x0 - .15, y0 - .15, TOP + hz - .2), (x1 + .15, y1 + .15, TOP + hz))
            s.box((x0 - .05, y0 - .05, TOP - .1), (x1 + .05, y1 + .05, TOP + .25))
        with s.surface('BluePaint'):                                      # steel door on the west, in its frame
            s.box((x0 - .06, hy - .55, TOP + .25), (x0 + .02, hy + .55, TOP + 2.25))
        with s.surface('GreyPaint'):
            s.box((x0 - .08, hy - .62, TOP + .25), (x0 - .03, hy + .62, TOP + 2.32))
            s.box((x0 - .09, hy + .3, TOP + 1.05), (x0 - .06, hy + .45, TOP + 1.12))      # handle
            # window frame on the east wall, toward the dish
            s.box((x1, hy - .75, TOP + 1.05), (x1 + .06, hy + .75, TOP + 1.15))
            s.box((x1, hy - .75, TOP + 1.95), (x1 + .06, hy + .75, TOP + 2.05))
            s.box((x1, hy - .8, TOP + 1.05), (x1 + .06, hy - .7, TOP + 2.05))
            s.box((x1, hy + .7, TOP + 1.05), (x1 + .06, hy + .8, TOP + 2.05))
        with s.surface('PlasticWhite'):                                   # air conditioner on the south wall
            s.box((hx - .6, y0 - .45, TOP + .3), (hx + .4, y0, TOP + 1.0))
        with s.surface('Grille'):
            s.box((hx - .55, y0 - .47, TOP + .35), (hx + .35, y0 - .44, TOP + .95))
        with s.surface('BlackPaint'):                                     # cable entry and conduit up the wall
            s.box((x1 - .3, y1, TOP - .05), (x1 - .1, y1 + .25, TOP + .5))
            s.box((x1 - .25, y1, TOP + .5), (x1 - .15, y1 + .12, TOP + hz - .2))
        with s.surface('StencilWhite'):                                   # the station name on the north wall
            s.box((x0 + .4, y1, TOP + 1.6), (x1 - .4, y1 + .02, TOP + 2.3))
    M.collider_box((hx, hy, TOP + hz / 2), (lx + .3, ly + .3, hz))
    with M.piece('Glow', 'Props', interior=False, cell='LampGlow') as s:  # the lit window and the lamp's lens
        s.box((x1 + .005, hy - .7, TOP + 1.15), (x1 + .03, hy + .7, TOP + 1.95))
    M.light('point', (x1 + 1.0, hy, TOP + 1.6), range=8, intensity=90, color=(1, .82, .6), when='night', switch_group='dish')
    # lamp post by the door
    lp = (x0 - 1.6, hy - 1.8)
    with M.piece('Hut', 'Dish', interior=False) as s:
        with s.surface('GreyPaint'):
            s.cylinder((lp[0], lp[1], T0 - .2), (lp[0], lp[1], TOP + 4.0), .07, 8, r1=.05)
            s.beam((lp[0], lp[1], TOP + 3.95), (lp[0] + .9, lp[1] + .5, TOP + 3.95), .05, .05, up=(0, 0, 1))
            s.box((lp[0] + .7, lp[1] + .38, TOP + 3.8), (lp[0] + 1.1, lp[1] + .62, TOP + 3.98))
    with M.piece('Glow', 'Props', interior=False, cell='LampGlow') as s:
        s.box((lp[0] + .74, lp[1] + .42, TOP + 3.78), (lp[0] + 1.06, lp[1] + .58, TOP + 3.8))
    M.light('spot', (lp[0] + .9, lp[1] + .5, TOP + 3.75), dir=(0, 0, -1), range=12, outer=100, inner=60, intensity=260,
            color=(1, .85, .65), when='night', switch_group='dish')
    M.collider_cylinder((lp[0], lp[1], T0), (lp[0], lp[1], TOP + 4.0), .1)


def yard_things(M):
    # equipment cabinet on the apron, where the trench starts
    a = math.atan2(-.6, -.8)
    c = P(APRON_R - 1.4, a)
    yaw = math.degrees(a)
    with M.piece('Cabinet', 'Dish', interior=False) as s:
        ex, ey = (math.cos(a) * .3, math.sin(a) * .3, 0), (-math.sin(a) * .6, math.cos(a) * .6, 0)
        with s.surface('UsedGreyPaint'):                                 # handled door, dust along the foot
            s.obox((c[0], c[1], TOP + .8), ex, ey, (0, 0, .8))
        with s.surface('Concrete'):
            s.obox((c[0], c[1], TOP + .05), (ex[0] * 1.3, ex[1] * 1.3, 0), (ey[0] * 1.15, ey[1] * 1.15, 0), (0, 0, .05))
        with s.surface('StencilYellow'):                                  # warning label on the door
            f = (c[0] + math.cos(a) * .305, c[1] + math.sin(a) * .305)
            s.obox((f[0], f[1], TOP + 1.25), (math.cos(a) * .005, math.sin(a) * .005, 0),
                   (-math.sin(a) * .2, math.cos(a) * .2, 0), (0, 0, .08))
        with s.surface('Grille'):
            f = (c[0] + math.cos(a) * .305, c[1] + math.sin(a) * .305)
            s.obox((f[0], f[1], TOP + .45), (math.cos(a) * .005, math.sin(a) * .005, 0),
                   (-math.sin(a) * .45, math.cos(a) * .45, 0), (0, 0, .15))
    M.collider_box((c[0], c[1], TOP + .8), (.6, 1.2, 1.6), yaw=yaw)
    # shrubs along the hut's north side and bollards at the gate
    hx, hy = HUT
    for i, dx in enumerate((-1.6, -.2, 1.3)):
        M.place('Shrub', (hx + dx, hy + HUT_SIZE[1] / 2 + 1.6, TOP), 40 * i, .7 + .1 * (i % 2), collider=False)
    for sg in (-1, 1):
        p = P(FENCE_R + .8, GATE_AZ + sg * (math.asin(GATE_HALF / FENCE_R) + .02))
        M.place('Bollard', (p[0], p[1], TOP), 0)
