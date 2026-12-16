"""Module admin, Mission Control (block-out): atrium floor, reception desk with the emblem wall, lounges, planters, the
probe model, wall screens; the stair along the dome to the second floor; the second floor on seven arched ribs with its
three tiers (consoles, consoles, viewing tier), the gallery arm to the VAB glass, glass balustrades; offices under it
(cube farm, meeting rooms, coffee corner) and the corridor to the Astronaut Hall.

Frame: u toward the pad (axis), v to its left; azimuths from u, counter-clockwise."""
import math

import kit
from kit import Module, layout as lay, L

M = Module('admin')
A = lay.ADMIN
F0 = lay.FLOOR
MZ = L['admin']['mezzanine']
GA = L['admin']['gallery']
RC = L['admin']['reception']
Z = MZ['z']
SR, SW, SA0, SA1 = lay.stair_arc()
RAD = lay.RAD
YAW = math.degrees(A.a)

M.slab('Floor', lay.floor_outline('admin'), F0, .75, 'Terrazzo')

# The second floor and its gallery stop 0.6 m short of the glass wall to the VAB (the gallery arm would poke into the egg).
WO, WAL, WN = lay.wall_frame(lay.BUBBLES['vab'], lay.BUBBLES['admin'])          # WN points from the VAB into admin
WALL_N, WALL_D = (-WN[0], -WN[1]), -(WO[0] * WN[0] + WO[1] * WN[1] + .6)        # keep n.p <= d
cut_edges = []


def to_admin_side(site):
    """Clip a site polygon to the admin side of the VAB wall; remember edges on the cut."""
    out = lay.clip_halfplane(site, WALL_N, WALL_D)
    for a, b in zip(out, out[1:] + out[:1]):
        if all(abs(WALL_N[0] * q[0] + WALL_N[1] * q[1] - WALL_D) < 1e-6 for q in (a, b)) and math.dist(a, b) > .05:
            cut_edges.append((a, b))
    return out


# -- second floor: wedges from the centre, clipped to frontU..backU; narrower over the stair; wider where the gallery joins
def deck_r(az):
    a = math.degrees(az) % 360
    if 360 + math.degrees(SA1) - .01 <= a <= 360 + math.degrees(SA0) - 11.0:
        return SR - SW / 2 - .3
    if 90 <= a <= GA['azimuth'][1]:
        return GA['outer']
    return MZ['outer']


def wedge(a0, a1, rfun, clips):
    n = max(2, int(math.ceil(abs(a1 - a0) / math.radians(2))))
    pts = [(0.0, 0.0)] + [(rfun((a0 + a1) / 2) * math.cos(a0 + (a1 - a0) * i / n), rfun((a0 + a1) / 2) * math.sin(a0 + (a1 - a0) * i / n))
                          for i in range(n + 1)]
    for nrm, d in clips:
        pts = lay.clip_halfplane(pts, nrm, d)
        if len(pts) < 3:
            return []
    return pts


breaks = sorted(set([90 + 10 * i for i in range(19)] + [GA['azimuth'][1], 360 + math.degrees(SA1), 360 + math.degrees(SA0) - 11.0]))
deck_clips = [((1, 0), MZ['frontU']), ((-1, 0), -MZ['backU'])]
with_tiers = []
for a0, a1 in zip(breaks, breaks[1:]):
    poly = wedge(math.radians(a0), math.radians(a1), deck_r, deck_clips)
    if len(poly) < 3:
        continue
    mid = math.radians((a0 + a1) / 2)
    bis = (math.cos(mid), math.sin(mid))
    for part, (n, d) in (('In', (bis, 21.0)), ('Out', ((-bis[0], -bis[1]), -21.0))):      # inner and outer halves
        half_ = lay.clip_halfplane(poly, n, d)
        if len(half_) < 3:
            continue
        site = [A.site(u, v) for u, v in half_]
        if lay.poly_area(site) < 0:
            site = site[::-1]
        site = to_admin_side(site)
        if len(site) < 3 or abs(lay.poly_area(site)) < .05:
            continue
        with M.piece(f'Deck{part}{int(a0) // 20}', 'CarpetTile', interior=True) as s:
            s.prism_z(site, Z - .5, Z)
        M.collider_hull([(x, y, z) for x, y in site for z in (Z - .5, Z)])

# Tiers 2 and 3, raised; aisle steps at both ends; rails at their front and back edges.
TR, TD = MZ['tierRise'], MZ['tierDepth']
u1 = MZ['frontU'] - TD
TV = 18.0
with M.piece('Tiers', 'CarpetTile', interior=True) as s:
    for k in (1, 2):
        lo, hi = (u1 - k * TD, -TV, Z), (u1 - (k - 1) * TD, TV, Z + k * TR)
        kit.lsolid(M, s, A, lo, hi)
for sgn in (-1, 1):
    v = sgn * (TV + 1.2)
    M.stair(f'Aisle{"N" if sgn > 0 else "S"}', kit.lpath(A, [(MZ['frontU'] - .4, v, Z), (u1 - .2, v, Z + TR), (u1 - 1.2, v, Z + TR),
                                                             (u1 - TD - .2, v, Z + 2 * TR), (u1 - 2 * TD, v, Z + 2 * TR)]),
            2.2, material='CarpetTile', rail=False)
with M.piece('TierRails', 'GreySteel', interior=True) as s:
    for k in (1, 2):
        u = u1 - (k - 1) * TD - .1
        kit.rail_line(s, kit.lpath(A, [(u, -TV, Z + k * TR), (u, TV, Z + k * TR)]), height=.9)
        kit.lcollider(M, A, (u - .1, -TV, Z + k * TR), (u + .1, TV, Z + k * TR + .9))
    u = u1 - 2 * TD + .1
    kit.rail_line(s, kit.lpath(A, [(u, -TV, Z + 2 * TR), (u, TV, Z + 2 * TR)]), height=.9)
    kit.lcollider(M, A, (u - .1, -TV, Z + 2 * TR), (u + .1, TV, Z + 2 * TR + .9))

# Consoles on tiers 1 and 2 (facing the pad), theatre seats on tier 3, the rail console at the end of the front row.
for k, (uc, zc) in enumerate(((MZ['frontU'] - 2.0, Z), (u1 - 2.0, Z + TR))):
    for i in range(-8, 9):
        v = i * 1.6
        M.place('Console', A.site(uc, v, zc), YAW)
        M.place('Chair', A.site(uc - 1.3, v, zc), YAW + 180 + (i * 37 % 21 - 10))
        M.place('Monitor', A.site(uc + .1, v, zc + .5), YAW)
for uc in (u1 - TD - 2.5, u1 - TD - 4.5):
    for i in range(-10, 11):
        M.place('TheatreSeat', A.site(uc, i * 1.0, Z + 2 * TR), YAW)
rc = (MZ['frontU'] - 2.0, -16.0)
with M.piece('RailConsole', 'Screens', interior=True) as s:
    kit.lsolid(M, s, A, (rc[0] - .4, rc[1] - 1.0, Z), (rc[0] + .4, rc[1] + 1.0, Z + .8))
M.interactable('rail-console', 'box', A.site(rc[0], rc[1], Z + .5), (1.0, 2.2, 1.2), YAW)

# Gallery arm along the north side to the VAB glass (where it does not lie over the second floor).
with M.piece('Gallery', 'Terrazzo', interior=True) as s:
    a0, a1 = GA['azimuth']
    for k in range(int(a0), int(a1), 8):
        b0, b1 = math.radians(k), math.radians(min(k + 8, a1))
        n = 4
        poly = [(GA['inner'] * math.cos(b0 + (b1 - b0) * i / n), GA['inner'] * math.sin(b0 + (b1 - b0) * i / n)) for i in range(n + 1)]
        poly += [(GA['outer'] * math.cos(b1 - (b1 - b0) * i / n), GA['outer'] * math.sin(b1 - (b1 - b0) * i / n)) for i in range(n + 1)]
        poly = lay.clip_halfplane(poly[::-1] if lay.poly_area(poly) < 0 else poly, (-1, 0), -MZ['frontU'])
        if len(poly) < 3:
            continue
        site = to_admin_side([A.site(u, v) for u, v in poly])
        if len(site) < 3:
            continue
        s.prism_z(site, Z - .5, Z)
        M.collider_hull([(x, y, z) for x, y in site for z in (Z - .5, Z)])
    for az in (45, 75):
        c = A.polar(39.0, math.radians(az))
        s.cyl_z(c, .45, F0, Z - .5, 12)
        M.collider_cylinder((c[0], c[1], F0), (c[0], c[1], Z - .5), .45)

# Glass balustrades: front edge, outer edges, the stair slot, the gallery's edges, the back.
with M.piece('Balustrades', 'Glass', interior=True, smooth=None) as s:
    def arc(r, b0, b1, step=6):
        n = max(1, int(abs(b1 - b0) / step))
        return [A.polar(r, math.radians(b0 + (b1 - b0) * i / n)) for i in range(n + 1)]

    def run(pts):
        for p, q in zip(pts, pts[1:]):
            fp, fq = (WALL_N[0] * x[0] + WALL_N[1] * x[1] - WALL_D for x in (p, q))
            if fp > 0 and fq > 0:
                continue
            if fp > 0 or fq > 0:                          # cut at the line
                t = fp / (fp - fq)
                m = (p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t)
                p, q = (m, q) if fp > 0 else (p, m)
            if math.dist(p[:2], q[:2]) > .05:
                kit.glass_wall(M, s, p, q, Z, Z + 1.0)

    vf = math.sqrt(MZ['outer'] ** 2 - MZ['frontU'] ** 2)
    run([A.site(MZ['frontU'] + .05, -SR + SW / 2 + .5), A.site(MZ['frontU'] + .05, GA['inner'] - .3)])
    run(arc(GA['inner'], GA['azimuth'][0], math.degrees(math.acos(MZ['frontU'] / GA['inner']))))
    run(arc(GA['outer'] - .1, GA['azimuth'][0], GA['azimuth'][1]))
    run([A.polar(GA['inner'], math.radians(GA['azimuth'][0])), A.polar(GA['outer'], math.radians(GA['azimuth'][0]))])
    a_back = math.degrees(math.acos(MZ['backU'] / MZ['outer']))
    run(arc(MZ['outer'] - .1, GA['azimuth'][1], a_back))
    run([A.site(MZ['backU'] + .05, v) for v in (math.sqrt(MZ['outer'] ** 2 - MZ['backU'] ** 2), -math.sqrt(MZ['outer'] ** 2 - MZ['backU'] ** 2))])
    run(arc(MZ['outer'] - .1, 360 - a_back, 360 + math.degrees(SA1) - 4))
    run(arc(SR - SW / 2 - .35, 360 + math.degrees(SA1) + .5, 360 + math.degrees(SA0) - 11.0))
    for a, b in cut_edges:                                 # along the cut at the VAB glass
        kit.glass_wall(M, s, a, b, Z, Z + 1.0)

# Stair along the dome, landing half way, onto the second floor.
half = (SA0 - SA1) / 2
land = 4.0 / SR
def arcpts(a0, a1, z0, z1, n):
    return [A.polar(SR, a0 + (a1 - a0) * i / n, z0 + (z1 - z0) * i / n) for i in range(n + 1)]
p1 = arcpts(SA0, SA0 - (half - land / 2), F0, (F0 + Z) / 2, 8)
p2 = arcpts(SA0 - (half + land / 2), SA1, (F0 + Z) / 2, Z, 8)
path = [A.polar(SR, SA0 + math.radians(3), F0)] + p1 + p2 + [A.polar(SR, SA1 - math.radians(1.5), Z)]
M.stair('Stair', path, SW, material='GreySteel')

# Seven arched box-section ribs under the second floor.
with M.piece('Ribs', 'WhiteSteel', interior=True) as s:
    for k in range(7):
        v = -27 + 9 * k
        pts = [A.site(-14 + 15 * math.cos(t), v, F0 + (Z - .5 - F0) * math.sin(t))
               for t in (math.pi / 2 * i / 12 for i in range(13))]
        s.sweep(pts, [(-.4, -.5), (.4, -.5), (.4, .5), (-.4, .5)], A.vec(0, 1) + (0,), cap=True)
        for p, q in zip(pts[:4], pts[1:4]):
            M.collider_box(lay.lerp(p, q, .5), (math.dist(p, q) + .2, .8, 1.0),
                           rot=(lay.norm(lay.sub(q, p)), (*A.vec(0, 1), 0), lay.norm(lay.cross(lay.sub(q, p), (*A.vec(0, 1), 0)))))

# Atrium: reception desk on its ring, emblem wall, lounges, planters, the probe model, wall screens, signs.
with M.piece('Reception', 'OakSlats', interior=True) as s:
    c = (RC['u'], 0)
    for k in range(5):
        b0, b1 = math.radians(-70 + 28 * k), math.radians(-70 + 28 * (k + 1))
        pts = [A.site(c[0] + r * math.cos(b), c[1] + r * math.sin(b)) for b in (b0, b1) for r in (RC['radius'] - .8, RC['radius'])]
        s.hull([(x, y, z) for x, y in pts for z in (F0, F0 + .75)])
        M.collider_hull([(x, y, z) for x, y in pts for z in (F0, F0 + .75)])
with M.piece('Emblem', 'Signs', interior=True) as s:
    kit.lsolid(M, s, A, (RC['u'] - 4.8, -4.0, F0), (RC['u'] - 4.5, 4.0, F0 + 4.5))
for b in (-30, 0, 30):
    M.place('Chair', A.site(RC['u'] + 5.4 * math.cos(math.radians(b)), 5.4 * math.sin(math.radians(b)), F0), YAW + b)
    M.desk(A.site(RC['u'] + 6.6 * math.cos(math.radians(b)), 6.6 * math.sin(math.radians(b)), F0 + .75), YAW + b + 180)
for (u, v) in ((34, 16), (36, -14)):
    for i, (du, dv, yaw) in enumerate(((0, 2, -90), (0, -2, 90), (2, 0, 180))):
        M.place('Sofa', A.site(u + du, v + dv, F0), YAW + yaw)
    M.place('Table', A.site(u, v, F0), YAW)
with M.piece('Planters', 'CastConcrete', interior=True) as s:
    for (u, v) in ((40, 28), (40, -28), (6, 22), (6, -22)):
        c = A.site(u, v)
        s.cyl_z(c, 2.6, F0, F0 + .6, 20)
        M.collider_cylinder((c[0], c[1], F0), (c[0], c[1], F0 + .6), 2.6)
        for k in range(4):
            M.place('Plant', A.site(u + 1.3 * math.cos(k * 1.6), v + 1.3 * math.sin(k * 1.6), F0 + .6), k * 70)
with M.piece('Probe', 'Builds', interior=True) as s:
    kit.lbox(s, A, (4.5, 8.5, 24.0), (7.5, 11.5, 27.0))
    kit.lbox(s, A, (2.0, 9.8, 25.3), (10.0, 10.2, 25.7))
with M.piece('WallScreens', 'Screens', interior=True) as s:
    for sgn in (-1, 1):
        lo, hi = sorted((sgn * 20.0, sgn * 30.0))
        kit.lbox(s, A, (-.15, lo, 15.0), (.15, hi, 23.0))
        for v in (sgn * 20.5, sgn * 29.5):
            kit.lsolid(M, s, A, (-.2, v - .2, F0), (.2, v + .2, 15.0))

# Offices under the second floor: cube farm along the corridor to the Astronaut Hall, meeting rooms, coffee, copier.
for u in (-10, -14, -18, -22, -26, -30):
    for v in (7.0, 8.8, 10.6, -9.0, -10.8, -12.6):
        yaw = YAW + (0 if v > 0 else 180)
        M.place('Cubicle', A.site(u, v, F0), yaw)
        M.place('Chair', A.site(u - .6, v, F0), yaw + 180 + (u * 7 % 30 - 15))
        M.desk(A.site(u + .25, v, F0 + .48), yaw)
        M.place('Monitor', A.site(u + .45, v, F0 + .48), yaw)
with M.piece('MeetingRooms', 'Glass', interior=True, smooth=None) as s:
    for (u, v) in ((-32, 14), (-32, -18)):
        corners = [A.site(u + du, v + dv) for du, dv in ((-3, -2.5), (3, -2.5), (3, 2.5), (-3, 2.5))]
        for p, q in zip(corners, corners[1:] + corners[:1]):
            kit.glass_wall(M, s, p, q, F0, F0 + 2.6)
        M.place('Table', A.site(u, v, F0), YAW)
        for dv in (-1.0, 0, 1.0):
            M.place('Chair', A.site(u - 1.1, v + dv, F0), YAW)
            M.place('Chair', A.site(u + 1.1, v + dv, F0), YAW + 180)
with M.piece('Coffee', 'Props', interior=True) as s:
    kit.lsolid(M, s, A, (-16, 21.5, F0), (-12, 22.5, F0 + .6))
    kit.lsolid(M, s, A, (-12.5, -19, F0), (-11.5, -17.8, F0 + .7))
M.place('Bin', A.site(-11.0, 21.0, F0), 0)
M.place('Bin', A.site(-6.5, -6.0, F0), 0)

# Props this module owns (kitten size: 0.65 of human).
with M.prop('Mug', 'Props') as s:
    s.cylinder((0, 0, 0), (0, 0, .07), .03, 8)
with M.prop('PaperPad', 'Props') as s:
    s.box((-.1, -.07, 0), (.1, .07, .01))
with M.prop('Pen', 'Props') as s:
    s.box((-.06, -.004, 0), (.06, .004, .008))
with M.prop('Keyboard', 'Props') as s:
    s.box((-.06, -.2, 0), (.06, .2, .02))
with M.prop('Mouse', 'Props') as s:
    s.box((-.04, -.025, 0), (.04, .025, .02))
with M.prop('Monitor', 'Screens') as s:
    s.box((-.05, -.3, .1), (0, .3, .45))
    s.box((-.08, -.04, 0), (-.03, .04, .1))
with M.prop('DeskPhone', 'Props') as s:
    s.box((-.07, -.09, 0), (.07, .09, .05))
with M.prop('Lamp', 'Props') as s:
    s.cylinder((0, 0, 0), (0, 0, .3), .04, 8)
with M.prop('Bin', 'Props') as s:
    s.cylinder((0, 0, 0), (0, 0, .3), .14, 8)
with M.prop('Chair', 'Props') as s:
    s.box((-.25, -.25, .28), (.25, .25, .33))
    s.box((-.3, -.25, .33), (-.25, .25, .7))
    s.cylinder((0, 0, 0), (0, 0, .28), .04, 6)
    s.box((-.25, -.03, 0), (.25, .03, .04))
with M.prop('Cubicle', 'Props') as s:
    s.box((-.8, -.8, .44), (.8, .8, .48))
    s.box((.75, -.8, 0), (.8, .8, 1.1))
    s.box((-.8, -.8, 0), (.75, -.75, 1.1))
    s.box((-.8, .75, 0), (.75, .8, 1.1))
with M.prop('Console', 'Props') as s:
    s.box((-.4, -.78, 0), (.4, .78, .5))
    s.hull([(x, y, z) for y in (-.78, .78) for x, z in ((-.4, .5), (.4, .5), (.25, .75), (.4, .75))])
with M.prop('TheatreSeat', 'Props') as s:
    s.box((-.25, -.3, .26), (.25, .3, .32))
    s.box((-.3, -.3, .26), (-.25, .3, .72))
    s.box((-.25, -.32, 0), (.25, -.28, .5))
with M.prop('Sofa', 'Props') as s:
    s.box((-.45, -1.0, 0), (.45, 1.0, .3))
    s.box((-.45, -1.0, .3), (-.25, 1.0, .6))
with M.prop('Table', 'Props') as s:
    s.box((-.5, -.8, .42), (.5, .8, .47))
    s.box((-.1, -.1, 0), (.1, .1, .42))
for c in 'ABCD':
    with M.prop(f'DeskCluster{c}', 'Props') as s:
        s.cylinder((.05, .25, 0), (.05, .25, .07), .03, 8)
        s.box((-.1, -.1, 0), (.1, .05, .01))
        s.box((-.05, -.18, 0), (.07, -.17, .008))
        s.box((.12, .05, 0), (.15, .12, .1))

# Lights and visit places.
for r, n, z in ((18, 6, 22), (34, 10, 12)):
    for k in range(n):
        M.light('point', A.polar(r, math.tau * k / n, z), range=26, intensity=2500)
for u in (-12, -24, -34):
    for v in (-14, 0, 14):
        M.light('point', A.site(u, v, Z - 1.5), range=12, intensity=300)
M.light('point', A.site(-10, 0, Z + 5), range=20, intensity=900)
M.visit('reception', 'Reception', A.site(RC['u'] + RC['radius'] + 2.0, 0, F0), YAW + 180)
M.visit('mission-control', 'Mission Control', A.site(MZ['frontU'] - 4.6, 3.0, Z), YAW)
