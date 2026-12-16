"""Module crew, the Astronaut Hall: the barracks and training hall of the astronaut corps, inside its bubble (the shell is
module shells).

Ground floor, training (crew_training.py): the centrifuge in its round pit, the neutral buoyancy pool with a sunken
capsule mock-up and its crane, the capsule simulator on six hydraulic legs, the multi-axis gimbal trainer, the climbing
tower, gym, suit-up room, medical corner and lockers under the upper floor. Upper floor, living (crew_living.py): bunk
rooms, lockers, the kitchen and long table, the common room, the wall of mission patches and crew photographs, the
telescope at the glass. Here: floors, the upper floor on arched white steel ribs (the language of Mission Control's),
its balustrades and stair, lights, signs and the visit places.

Frame (crew_geo.py): u toward the entrance (south), v to its left (east). The doorway from Mission Control is at about
(-9, 24); the walk from it to the entrance, through (20, 8), is kept clear."""
import math

import kit
from kit import Module, layout as lay
from crew_geo import C, F0, UZ, Fr, LS, ROOT, place, col_box, col_cyl, col_hull, local_floor, floor_tiles, clip_convex, slab, disc
import crew_props
import crew_training
import crew_living

M = Module('crew')
T = crew_training                      # sizes the floor needs: the pits
UPPER_EDGE = -8.0                      # the upper floor lies west of v = -8 ...
UPPER_R = 29.5                         # ... inside this radius
STAIR_U, STAIR_W = 20.0, 3.0
RIBS = (-24.0, -14.0, -4.0, 6.0, 16.0)
RIB_SPRING, RIB_CROWN = -6.0, -17.0    # v where a rib stands on the floor and where it meets the slab
SLAB = .45                             # upper floor thickness (structure and carpet)

# -- ground floor: polished concrete with the centrifuge pit and the pool cut out ----------------------------------------------
outline = local_floor()
holes = [(T.CF[0], T.CF[1], T.PIT_R + .6, T.PIT_R), (T.PC[0], T.PC[1], T.POOL_R + .6, T.POOL_R)]
slab(M, 'Floor', 'FloorConcrete', floor_tiles(outline, holes), F0 - .75, F0)

# -- upper floor: concrete slab, carpet on top, a white fascia on its edge --------------------------------------------------------
upper = [(UPPER_R * math.cos(math.radians(a)), UPPER_R * math.sin(math.radians(a))) for a in range(180, 361, 4)]
upper = lay.clip_halfplane(upper, (0, 1), UPPER_EDGE)
upper = upper if lay.poly_area(upper) > 0 else upper[::-1]
utiles = floor_tiles(upper, step=14.0)
slab(M, 'UpperSlab', 'CastConcrete', utiles, UZ - SLAB, UZ - .04)
KITCHEN = (-3.5, 9.5)                  # u range of the tiled kitchen and dining floor
with M.piece('UpperCarpet', 'CarpetTile', interior=True) as s:
    for t in utiles:
        for part in (lay.clip_box(list(t), -40, -40, KITCHEN[0], 0), lay.clip_box(list(t), KITCHEN[1], -40, 40, 0)):
            if len(part) >= 3 and abs(lay.poly_area(part)) > .01:
                LS(s).prism_z(part, UZ - .05, UZ)
with M.piece('UpperTiles', 'Terrazzo', interior=True) as s:
    for t in utiles:
        part = lay.clip_box(list(t), KITCHEN[0], -40, KITCHEN[1], 0)
        if len(part) >= 3 and abs(lay.poly_area(part)) > .01:
            LS(s).prism_z(part, UZ - .05, UZ)
umax = math.sqrt(UPPER_R ** 2 - UPPER_EDGE ** 2)
with M.piece('Fascia', 'WhiteSteel', interior=True) as s:
    ls = LS(s)
    for k in range(4):                                                  # in four lengths, so each is culled alone
        a, b = -umax + 2 * umax * k / 4, -umax + 2 * umax * (k + 1) / 4
        ls.box((a, UPPER_EDGE - .02, UZ - .7), (b - .01, UPPER_EDGE + .05, UZ + .06))
    a0 = math.atan2(UPPER_EDGE, -umax) % math.tau
    a1 = math.atan2(UPPER_EDGE, umax) % math.tau
    for k in range(4):
        b0, b1 = a0 + (a1 - a0) * k / 4, a0 + (a1 - a0) * (k + 1) / 4 - .0005
        ls.ring((0, 0), UPPER_R - .05, UPPER_R + .02, UZ - .7, UZ + .06, b0, b1, n=10)
    # linear lights under the slab, in the spheres' broken-line manner
with M.piece('DeckLights', 'Props', interior=True, cell='LampGlow') as s:
    ls = LS(s)
    for i, u in enumerate(range(-22, 27, 4)):
        for j, v in enumerate((-10.5, -14.5)):
            if math.hypot(u, v - 1) > UPPER_R - 1.5:
                continue
            ang = 25 if (i + j) % 2 else -25
            f = Fr(u, v, ang)
            LS(s, f).box((-1.0, -.04, UZ - SLAB - .05), (1.0, .04, UZ - SLAB))

# -- arched ribs under the upper floor: box section, a quarter ellipse from the hall floor up under the slab, then on to its
#    back edge, and a round post there; as Mission Control's ribs, smaller --------------------------------------------------------
RW, RH = .5, .7
with M.piece('Ribs', 'WhiteSteel', interior=True) as s:
    ls = LS(s)
    zc = UZ - SLAB - RH / 2
    for u in RIBS:
        vend = -math.sqrt(UPPER_R ** 2 - u * u) + .5
        n = 12
        pts = [(u, RIB_SPRING + (RIB_CROWN - RIB_SPRING) * (1 - math.cos(t)), F0 + (zc - F0) * math.sin(t))
               for t in (math.pi / 2 * i / n for i in range(n + 1))]
        if vend < RIB_CROWN - .5:
            pts.append((u, vend, zc))
        ls.sweep(pts, [(-RW / 2, -RH / 2), (RW / 2, -RH / 2), (RW / 2, RH / 2), (-RW / 2, RH / 2)], up=(1, 0, 0))
        ls.box((u - .45, RIB_SPRING - .35, F0), (u + .45, RIB_SPRING + .35, F0 + .06))               # base plate
        for p, q in zip(pts[:5], pts[1:5]):                              # the low part, where a kitten could bump
            d = lay.norm(ROOT.d(lay.sub(q, p)))
            side = ROOT.d((1, 0, 0))
            M.collider_box(lay.lerp(ROOT.p(p), ROOT.p(q), .5), (math.dist(p, q) + .2, RW, RH),
                           rot=(d, side, lay.norm(lay.cross(d, side))))
        post = (u, max(vend, RIB_CROWN - 1.0))
        if vend < RIB_CROWN - 1.5:
            ls.cyl((post[0], post[1], F0), (post[0], post[1], zc - RH / 2), .2, 12)
            col_cyl(M, ROOT, (post[0], post[1], F0), (post[0], post[1], zc), .2)
    # edge beam along the fascia, carried by the arches
    for k in range(4):
        a, b = -umax + .5 + (2 * umax - 1) * k / 4, -umax + .5 + (2 * umax - 1) * (k + 1) / 4
        ls.box((a, UPPER_EDGE + .02, UZ - SLAB - .35), (b - .01, UPPER_EDGE + .3, UZ - SLAB))

# -- balustrades: glass panes with a steel hand rail on the hall edge (gap at the stair) and along the outer curve --------------
with M.piece('Balustrade', 'Glass', interior=True, smooth=None) as s:
    edge = [(-umax + .2, STAIR_U - STAIR_W / 2 - .05), (STAIR_U + STAIR_W / 2 + .05, umax - .2)]
    for a, b in edge:
        kit.glass_wall(M, s, C.site(a, UPPER_EDGE + .12), C.site(b, UPPER_EDGE + .12), UZ, UZ + .95, pane=3.0)
    n = 36
    pts = []
    for k in range(n + 1):
        a = a1 + (a0 - a1) * k / n
        pts.append(((UPPER_R - .2) * math.cos(a), (UPPER_R - .2) * math.sin(a)))
    pts = [p for p in pts if p[1] < UPPER_EDGE + .1]
    for p, q in zip(pts, pts[1:]):
        kit.glass_wall(M, s, C.site(*p), C.site(*q), UZ, UZ + .95, pane=3.0)
with M.piece('HandRail', 'GreySteel', interior=True) as s:
    ls = LS(s)
    for a, b in edge:
        k = int((b - a) / 3.0)
        for i in range(k + 1):
            u = a + (b - a) * i / k
            ls.box((u - .03, UPPER_EDGE + .06, UZ), (u + .03, UPPER_EDGE + .18, UZ + .97))
            if i < k:
                ls.beam((u, UPPER_EDGE + .12, UZ + 1.0), (a + (b - a) * (i + 1) / k - .01, UPPER_EDGE + .12, UZ + 1.0), .06, .05)
    for p, q in zip(pts, pts[1:]):
        ls.beam((p[0], p[1], UZ + 1.0), (q[0], q[1], UZ + 1.0), .06, .05)
        ls.box((p[0] - .03, p[1] - .03, UZ), (p[0] + .03, p[1] + .03, UZ + .97))

# -- the stair from the hall to the upper floor, along -v at u = 20 --------------------------------------------------------------
rise = UZ - F0
run = rise / math.tan(math.radians(32))
M.stair('Stair', kit.lpath(C, [(STAIR_U, UPPER_EDGE + run + .3, F0), (STAIR_U, UPPER_EDGE + .1, UZ)]), STAIR_W)
with M.piece('StairStringers', 'WhiteSteel', interior=True) as s:
    ls = LS(s)
    for du in (-STAIR_W / 2 - .06, STAIR_W / 2 + .06):
        ls.hull([(STAIR_U + du + dd, v, z) for dd in (-.05, .05) for v, z in
                 ((UPPER_EDGE + run + .3, F0), (UPPER_EDGE + run + .3, F0 + .3), (UPPER_EDGE + .1, UZ + .05), (UPPER_EDGE + .1, UZ - .45))])

# -- the training hall and the living floor -------------------------------------------------------------------------------------
crew_props.build(M)
crew_training.build(M)
crew_living.build(M, KITCHEN)
import crew_decor  # noqa: E402
crew_decor.build(M)

# -- lights: cool and bright in the training hall (masts, under the slab), warm upstairs (crew_living) ---------------------------
COOL, WARM = (.86, .93, 1.0), (1.0, .82, .62)
for (u, v), aim in (((-10.8, -3.2), T.CF), ((11.5, 9.6), T.PC), ((-2.0, 14.6), (2.0, 19.0))):
    with M.piece('LightMasts', 'WhiteSteel', interior=True) as s:
        ls = LS(s)
        ls.cyl((u, v, F0), (u, v, 9.0), .14, 10, r1=.09)
        ls.box((u - .35, v - .35, F0), (u + .35, v + .35, F0 + .08))
        ls.box((u - .6, v - .06, 8.7), (u + .6, v + .06, 8.82))
    col_cyl(M, ROOT, (u, v, F0), (u, v, 3.0), .2)
    with M.piece('MastLamps', 'Props', interior=True, cell='PaintedWhiteMetal') as s:
        ls = LS(s)
        for du in (-.55, .55):
            ls.cyl((u + du, v, 8.62), (u + du + (aim[0] - u) * .02, v + (aim[1] - v) * .02, 8.35), .2, 8, r1=.24)
            with ls.cell('LampGlow', axis=(0, 0, -1)):
                ls.cyl((u + du + (aim[0] - u) * .02, v + (aim[1] - v) * .02, 8.36),
                       (u + du + (aim[0] - u) * .021, v + (aim[1] - v) * .021, 8.33), .2, 8)
    M.light('spot', C.site(u, v, 8.3), dir=lay.norm(lay.sub(C.site(aim[0], aim[1], F0), C.site(u, v, 8.3))), range=20,
            outer=80, inner=50, color=COOL, intensity=1500)
for (u, v) in ((11.5, 9.6), (-10.8, -3.2), (-2.0, 14.6)):                                    # the masts' own glow over the floor
    M.light('point', C.site(u, v, 4.6), range=18, color=COOL, intensity=400)
# wash lights under the upper floor's edge, over the walk along the bays
with M.piece('EdgeLamps', 'Props', interior=True, cell='PaintedWhiteMetal') as s:
    ls = LS(s)
    for u in (-17.0, -2.5, 4.0):
        ls.box((u - .45, -8.3, UZ - SLAB - .12), (u + .45, -7.9, UZ - SLAB))
        with ls.cell('LampGlow', axis=(0, 0, -1)):
            ls.box((u - .42, -8.27, UZ - SLAB - .13), (u + .42, -7.93, UZ - SLAB - .12))
for u in (-17.0, -2.5, 4.0):
    M.light('spot', C.site(u, -7.6, UZ - SLAB - .2), dir=(0, 0, -1), outer=150, inner=90, range=15, color=COOL, intensity=650)
for u in (-19.0, -9.0, 1.0, 11.0, 22.0):
    M.light('point', C.site(u, -12.5, UZ - SLAB - 1.6), range=10, color=COOL, intensity=320)

M.visit('astronaut-hall', 'Astronaut Hall', C.site(20.0, 8.0, F0), C.a * 180 / math.pi + 180)
M.visit('crew-quarters', 'Crew Quarters', C.site(21.0, -10.0, UZ), C.a * 180 / math.pi + 180 - 40)
